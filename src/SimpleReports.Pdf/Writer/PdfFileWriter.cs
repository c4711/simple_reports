using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace SimpleReports.Pdf.Writer
{
    /// <summary>
    /// The container of a PDF 1.7 file (doc/pdf_writer_spec.md PW-F01, PW-F04): objects, compressed streams, the
    /// cross-reference table and the trailer. Bytes go out in order and are never changed afterwards.
    /// </summary>
    internal sealed class PdfFileWriter
    {
        private const int FlushAt = 1 << 16;

        private readonly Stream _output;
        private readonly PdfBuffer _buffer = new PdfBuffer(FlushAt * 2);
        private readonly MemoryStream _compressed = new MemoryStream();
        private readonly List<long> _offsets = new List<long> { 0 };
        private long _written;

        public PdfFileWriter(Stream output)
        {
            _output = output;
            _buffer.Text("%PDF-1.7\n%").Byte(0xE2).Byte(0xE3).Byte(0xCF).Byte(0xD3).Text("\n");
        }

        private long Position => _written + _buffer.Length;

        /// <summary>The number of an object that is written later.</summary>
        public int NewObject()
        {
            _offsets.Add(0);
            return _offsets.Count - 1;
        }

        /// <summary>Starts an object; write its content into the returned buffer, then call <see cref="End"/>.</summary>
        public PdfBuffer Begin(int id)
        {
            if (_offsets[id] != 0) throw new InvalidOperationException("PDF object written twice.");
            _offsets[id] = Position;
            return _buffer.Integer(id).Text(" 0 obj\n");
        }

        public void End()
        {
            _buffer.Text("\nendobj\n");
            if (_buffer.Length >= FlushAt) Flush();
        }

        /// <summary>A compressed stream object; <paramref name="entries"/> are further entries of its dictionary.</summary>
        public void Stream(int id, string entries, byte[] data, int length, PdfCompression compression)
        {
            _compressed.SetLength(0);
            Compress(_compressed, data, length, compression);
            int size = (int)_compressed.Length;
            Begin(id).Text("<<").Text(entries).Text("/Filter/FlateDecode/Length ").Integer(size).Text(">>\nstream\n");
            Write(_compressed.GetBuffer(), 0, size);
            _buffer.Text("\nendstream");
            End();
        }

        /// <summary>A stream object of finished data, whose filter is among the <paramref name="entries"/>.</summary>
        public void Stream(int id, PdfBuffer entries, List<ArraySegment<byte>> parts)
        {
            long length = 0;
            foreach (ArraySegment<byte> part in parts) length += part.Count;
            Begin(id).Text("<<").Bytes(entries.Data, entries.Length).Text("/Length ").Integer(length).Text(">>\nstream\n");
            foreach (ArraySegment<byte> part in parts) Write(part.Array!, part.Offset, part.Count);
            _buffer.Text("\nendstream");
            End();
        }

        /// <summary>A stream object of data as it is.</summary>
        public void Stream(int id, PdfBuffer entries, byte[] data) => Stream(id, entries, new List<ArraySegment<byte>> { new ArraySegment<byte>(data) });

        /// <summary>Large data goes out directly, so the buffer need not grow for it.</summary>
        private void Write(byte[] data, int offset, int count)
        {
            if (count < FlushAt)
            {
                _buffer.Bytes(data, offset, count);
                return;
            }
            Flush();
            _output.Write(data, offset, count);
            _written += count;
        }

        public void Finish(int catalog, int info, string documentId)
        {
            long table = Position;
            _buffer.Text("xref\n0 ").Integer(_offsets.Count).Text("\n0000000000 65535 f \n");
            for (int i = 1; i < _offsets.Count; i++)
            {
                if (_offsets[i] == 0) throw new InvalidOperationException("PDF object without content.");
                Digits10(_offsets[i]);
                _buffer.Text(" 00000 n \n");
            }
            _buffer.Text("trailer\n<</Size ").Integer(_offsets.Count).Text("/Root ").Reference(catalog).Text("/Info ").Reference(info)
                .Text("/ID[<").Text(documentId).Text("><").Text(documentId).Text(">]>>\nstartxref\n").Integer(table).Text("\n%%EOF\n");
            Flush();
        }

        private void Flush()
        {
            _output.Write(_buffer.Data, 0, _buffer.Length);
            _written += _buffer.Length;
            _buffer.Clear();
        }

        private void Digits10(long value)
        {
            if (value > 9999999999) throw new NotSupportedException("A PDF file cannot be larger than 10 GB.");
            for (long unit = 1000000000; unit > 0; unit /= 10) _buffer.Byte((byte)('0' + value / unit % 10));
        }

        /// <summary>zlib format, levels of PW-F36.</summary>
        public static void Compress(MemoryStream output, byte[] data, int length, PdfCompression compression)
        {
#if NET
            using (ZLibStream zlib = compression == PdfCompression.Small
                ? new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true)
                : new ZLibStream(output, new ZLibCompressionOptions { CompressionLevel = 2 }, leaveOpen: true))
                zlib.Write(data, 0, length);
#else
            output.WriteByte(0x78);
            output.WriteByte(compression == PdfCompression.Small ? (byte)0x9C : (byte)0x01);
            using (var deflate = new DeflateStream(output, compression == PdfCompression.Small ? CompressionLevel.Optimal : CompressionLevel.Fastest, leaveOpen: true))
                deflate.Write(data, 0, length);
            uint a = 1, b = 0;   // Adler-32
            for (int i = 0; i < length;)
            {
                for (int end = Math.Min(length, i + 5552); i < end; i++)
                {
                    a += data[i];
                    b += a;
                }
                a %= 65521;
                b %= 65521;
            }
            output.WriteByte((byte)(b >> 8));
            output.WriteByte((byte)b);
            output.WriteByte((byte)(a >> 8));
            output.WriteByte((byte)a);
#endif
        }
    }

    internal enum PdfCompression
    {
        /// <summary>For page content.</summary>
        Small,

        /// <summary>For fonts and converted images.</summary>
        Fast,
    }
}
