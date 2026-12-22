using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;

namespace SimpleReports.Pdf.Writer
{
    /// <summary>
    /// An image file, ready for the PDF (PW-F30 to PW-F37). Loading does all the work that can fail; converted pixels are
    /// kept compressed until they are written.
    /// </summary>
    internal sealed class PdfImage
    {
        private readonly string _hash;
        private readonly string _format;
        private readonly byte[]? _palette;
        private readonly List<ArraySegment<byte>> _data;
        private readonly string? _maskFormat;
        private readonly List<ArraySegment<byte>>? _mask;

        private PdfImage(byte[] file, string hash)
        {
            _hash = hash;
            if (JpegHeader.Is(file))
            {
                var jpeg = new JpegHeader(file);
                _format = Format(jpeg.Width, jpeg.Height, 8) + "/Filter/DCTDecode" + Space(jpeg.Colors);
                _data = One(file);
            }
            else if (PngImage.Is(file))
            {
                var png = new PngImage(file);
                png.Unpack(out PixelRows? colors, out PixelRows? alpha);
                _palette = png.Palette;
                _format = Format(png.Width, png.Height, png.Bits) + (_palette == null ? Space(png.Colors) : "");
                if (colors != null)
                {
                    // An interlaced image has time to spare (PW-S18), so it is packed smaller.
                    _data = Pack(colors, _palette == null, png.Interlaced ? PdfCompression.Small : PdfCompression.Fast);
                    _format += Flate(png.Width, colors);
                }
                else
                {
                    _data = png.Packed!;
                    _format += Flate(png.Width, png.Colors, png.Bits);
                }
                if (alpha != null)
                {
                    _mask = Pack(alpha, true);
                    _maskFormat = Format(png.Width, png.Height, 8) + "/ColorSpace/DeviceGray" + Flate(png.Width, alpha);
                }
            }
            else if (BmpImage.Is(file))
            {
                var bmp = new BmpImage(file);
                _palette = bmp.Palette;
                _data = Pack(bmp.Rows, _palette == null);
                _format = Format(bmp.Width, bmp.Height, bmp.Rows.Bits) + (_palette == null ? Space(3) : "") + Flate(bmp.Width, bmp.Rows);
            }
            else
            {
                throw new ImageFormatException("it is not a BMP, JPEG or PNG file.");
            }
        }

        /// <summary>
        /// The images of a Page Model by their IDs; files with the same content share one (PW-F34). Throws
        /// <see cref="ReportException"/> with one diagnostic per file: SR5012 when it is missing or not the one the layout
        /// used, SR5013 when it is damaged or of an unsupported type.
        /// </summary>
        public static Dictionary<string, PdfImage> Load(IReadOnlyList<ImageEntry> entries)
        {
            var images = new Dictionary<string, PdfImage>(StringComparer.Ordinal);
            var byHash = new Dictionary<string, PdfImage>(StringComparer.Ordinal);
            var errors = new List<Diagnostic>();
            foreach (ImageEntry entry in entries)
            {
                if (!byHash.TryGetValue(entry.Hash, out PdfImage? image))
                {
                    try
                    {
                        byte[] file = File.ReadAllBytes(entry.Path);
                        string hash;
                        using (SHA256 sha = SHA256.Create())
                            hash = "sha256:" + BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
                        if (hash != entry.Hash)
                        {
                            errors.Add(Error(DiagnosticCodes.PageModelFile, "The image file " + entry.Path + " is not the one the pages were laid out with (" + entry.Hash + ").", null));
                            continue;
                        }
                        image = new PdfImage(file, hash);
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                    {
                        errors.Add(Error(DiagnosticCodes.PageModelFile, "The image file " + entry.Path + " cannot be read: " + e.Message, null));
                        continue;
                    }
                    catch (ImageFormatException e)
                    {
                        errors.Add(Error(DiagnosticCodes.ImageNotUsable, "The image file " + entry.Path + " cannot be used in a PDF: " + e.Message, "Save the image again as a PNG with 8 bits per colour value."));
                        continue;
                    }
                    byHash.Add(entry.Hash, image);
                }
                images[entry.Id] = image;
            }
            if (errors.Count > 0) throw new ReportException(errors.ToArray());
            return images;
        }

        /// <summary>The image's number in the document's resources ("/I0") and its object; set when it is first drawn.</summary>
        public int Id { get; set; } = -1;
        public int Object { get; set; }

        /// <param name="smooth">Viewers may smooth the enlarged image, as in the files PDFsharp wrote; PDF/A forbids it.</param>
        public void Write(PdfFileWriter file, ContentHash hash, bool smooth)
        {
            // The hash of the file stands for its bytes, which Load has compared with it.
            hash.Add(_hash);
            PdfBuffer entries = new PdfBuffer(1024).Text(_format);
            if (_palette != null)
            {
                entries.Text("/ColorSpace[/Indexed/DeviceRGB ").Integer(_palette.Length / 3 - 1).Text("(");
                foreach (byte value in _palette) entries.StringByte(value);
                entries.Text(")]");
            }
            if (smooth) entries.Text("/Interpolate true");
            if (_mask != null)
            {
                int mask = file.NewObject();
                file.Stream(mask, new PdfBuffer(256).Text(_maskFormat!), _mask);
                entries.Text("/SMask ").Reference(mask);
            }
            file.Stream(Object, entries, _data);
        }

        private static string Format(int width, int height, int bits) =>
            "/Type/XObject/Subtype/Image/Width " + Number(width) + "/Height " + Number(height) + "/BitsPerComponent " + Number(bits);

        private static string Space(int colors) => colors == 1 ? "/ColorSpace/DeviceGray" : "/ColorSpace/DeviceRGB";

        private static string Flate(int width, PixelRows rows) => Flate(width, rows.Channels, rows.Bits);

        /// <summary>Compressed rows with the row types of PNG.</summary>
        private static string Flate(int width, int colors, int bits) =>
            "/Filter/FlateDecode/DecodeParms<</Predictor 15/Colors " + Number(colors) + "/BitsPerComponent " + Number(bits) + "/Columns " + Number(width) + ">>";

        private static string Number(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

        private static List<ArraySegment<byte>> Pack(PixelRows rows, bool predict, PdfCompression compression = PdfCompression.Fast)
        {
            if (predict) rows.Predict();
            using (var packed = new MemoryStream())
            {
                PdfFileWriter.Compress(packed, rows.Data, rows.Data.Length, compression);
                return new List<ArraySegment<byte>> { new ArraySegment<byte>(packed.GetBuffer(), 0, (int)packed.Length) };
            }
        }

        private static List<ArraySegment<byte>> One(byte[] data) => new List<ArraySegment<byte>> { new ArraySegment<byte>(data) };

        private static Diagnostic Error(string code, string message, string? hint) => new Diagnostic(code, DiagnosticSeverity.Error, message, SourceLocation.None, hint);
    }
}
