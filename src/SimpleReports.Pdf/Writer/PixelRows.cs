using System;

namespace SimpleReports.Pdf.Writer
{
    /// <summary>
    /// Pixels on their way into the PDF: every row has one spare byte in front for the type of the PNG predictor
    /// (PW-F36).
    /// </summary>
    internal sealed class PixelRows
    {
        /// <summary>The longest array of .NET.</summary>
        public const int MaxBytes = 0x7FFFFFC7;

        public PixelRows(int width, int height, int channels, int bits)
        {
            Channels = channels;
            Bits = bits;
            Height = height;
            long stride = ((long)width * channels * bits + 7) / 8 + 1;
            if (stride > MaxBytes / height) throw new ImageFormatException("it is too large.");
            Stride = (int)stride;
            Data = new byte[Stride * height];
        }

        public byte[] Data { get; }
        public int Channels { get; }
        public int Bits { get; }
        public int Height { get; }

        /// <summary>Bytes of a row, with the spare one.</summary>
        public int Stride { get; }

        /// <summary>
        /// Stores each row as the difference from the row above: smaller and faster to compress for pictures. Colour
        /// numbers of a palette gain nothing from it and stay as they are.
        /// </summary>
        public void Predict()
        {
            byte[] d = Data;
            for (int y = Height - 1; y > 0; y--)
            {
                int row = y * Stride, end = row + Stride, above = row - Stride + 1;
                d[row++] = 2;
#if NET
                Span<byte> target = d.AsSpan(row, end - row), source = d.AsSpan(above, end - row);
                while (target.Length >= System.Numerics.Vector<byte>.Count)
                {
                    (new System.Numerics.Vector<byte>(target) - new System.Numerics.Vector<byte>(source)).CopyTo(target);
                    target = target.Slice(System.Numerics.Vector<byte>.Count);
                    source = source.Slice(System.Numerics.Vector<byte>.Count);
                }
                for (int i = 0; i < target.Length; i++) target[i] -= source[i];
#else
                while (row < end) d[row++] -= d[above++];
#endif
            }
        }
    }
}
