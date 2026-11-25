using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;

namespace SimpleReports.Pdf
{
    public sealed class PdfOptions
    {
        public PdfOptions(DateTime creationDate)
        {
            CreationDate = creationDate;
        }

        /// <summary>Written as the document's creation and modification date (no clock reads, G5).</summary>
        public DateTime CreationDate { get; }

        public string? Title { get; set; }
    }

    /// <summary>
    /// Draws a Page Model with PDFsharp 6.2.4 (architecture §9.1). Every text line is one show-text
    /// operation at its Page Model position; nothing is measured here. Output is deterministic (AD23).
    /// </summary>
    public static class PdfRenderer
    {
        public static void Render(PageModelDocument model, Stream output, PdfOptions options)
        {
            if (!string.Equals(model.Version.Split('.')[0], PageModelDocument.CurrentVersion.Split('.')[0], StringComparison.Ordinal))
                throw new ReportException(new[] { new Diagnostic("SR5010", DiagnosticSeverity.Error, "Unknown Page Model major version " + model.Version + ".", SourceLocation.None) });

            var keys = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (FontEntry font in model.Fonts) keys[font.Id] = ContentFontResolver.Register(font.Path, font.Index);

            var document = new PdfDocument();
            string date = "D:" + options.CreationDate.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
            document.Info.Elements.SetString("/CreationDate", date);
            document.Info.Elements.SetString("/ModDate", date);
            document.Info.Creator = "SimpleReports";
            document.Info.Title = options.Title ?? model.Report;

            byte[] modelHash = ModelHash(model);
            string id = BitConverter.ToString(modelHash, 0, 16).Replace("-", "");
            document.Internals.FirstDocumentID = id;
            document.Internals.SecondDocumentID = id;

            var fonts = new Dictionary<(string, double, XFontStyleEx), XFont>();
            var images = new Dictionary<string, XImage>(StringComparer.Ordinal);
            var imagePaths = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (ImageEntry image in model.Images) imagePaths[image.Id] = image.Path;
            foreach (Page page in model.Pages)
            {
                PdfPage pdfPage = document.AddPage();
                pdfPage.Width = XUnit.FromPoint(page.Width);
                pdfPage.Height = XUnit.FromPoint(page.Height);
                using (XGraphics g = XGraphics.FromPdfPage(pdfPage))
                {
                    foreach (PageItem item in page.Items)
                    {
                        switch (item)
                        {
                            case TextItem text:
                                DrawText(g, text, keys, fonts);
                                break;
                            case LineItem line:
                                g.DrawLine(Pen(line.Color, line.Width, line.Style), line.X1, line.Y1, line.X2, line.Y2);
                                break;
                            case RectItem rect:
                                DrawRect(g, rect);
                                break;
                            case ImageItem image:
                                DrawImage(g, image, imagePaths, images);
                                break;
                        }
                    }
                }
            }
            foreach (XImage image in images.Values) image.Dispose();

            byte[] bytes;
            using (var buffer = new MemoryStream())
            {
                document.Save(buffer, false);
                bytes = buffer.ToArray();
            }
            bytes = PdfPostProcessor.MakeDeterministic(bytes, modelHash);
            output.Write(bytes, 0, bytes.Length);
        }

        private static void DrawText(XGraphics g, TextItem text, Dictionary<string, string> keys, Dictionary<(string, double, XFontStyleEx), XFont> fonts)
        {
            // Underline and strike-through are drawn by PDFsharp from the font's own metrics.
            XFontStyleEx style = (text.Underline ? XFontStyleEx.Underline : XFontStyleEx.Regular) | (text.Strike ? XFontStyleEx.Strikeout : XFontStyleEx.Regular);
            if (!fonts.TryGetValue((text.Font, text.Size, style), out XFont? font))
            {
                font = new XFont(keys[text.Font], text.Size, style, new XPdfFontOptions(PdfFontEncoding.Unicode));
                fonts.Add((text.Font, text.Size, style), font);
            }

            XGraphicsState? state = null;
            if (text.Clip != null)
            {
                state = g.Save();
                g.IntersectClip(new XRect(text.Clip.X, text.Clip.Y, text.Clip.W, text.Clip.H));
            }
            g.DrawString(text.Text, font!, new XSolidBrush(Color(text.Color)), text.X, text.Baseline, XStringFormats.BaseLineLeft);
            if (state != null) g.Restore(state);
        }

        private static XPen Pen(string color, double width, string style)
        {
            var pen = new XPen(Color(color), width);
            if (style == "dash") pen.DashStyle = XDashStyle.Dash;
            else if (style == "dot") pen.DashStyle = XDashStyle.Dot;
            return pen;
        }

        private static void DrawRect(XGraphics g, RectItem rect)
        {
            XPen? pen = rect.Stroke == null ? null : Pen(rect.Stroke, rect.StrokeWidth, rect.StrokeStyle);
            XBrush? brush = rect.Fill == null ? null : new XSolidBrush(Color(rect.Fill));
            if (pen == null && brush == null) return;
            if (rect.Radius > 0)
            {
                double d = 2 * rect.Radius;
                if (pen != null && brush != null) g.DrawRoundedRectangle(pen, brush, rect.X, rect.Y, rect.W, rect.H, d, d);
                else if (pen != null) g.DrawRoundedRectangle(pen, rect.X, rect.Y, rect.W, rect.H, d, d);
                else g.DrawRoundedRectangle(brush!, rect.X, rect.Y, rect.W, rect.H, d, d);
                return;
            }
            if (pen != null && brush != null) g.DrawRectangle(pen, brush, rect.X, rect.Y, rect.W, rect.H);
            else if (pen != null) g.DrawRectangle(pen, rect.X, rect.Y, rect.W, rect.H);
            else g.DrawRectangle(brush!, rect.X, rect.Y, rect.W, rect.H);
        }

        private static void DrawImage(XGraphics g, ImageItem item, Dictionary<string, string> paths, Dictionary<string, XImage> images)
        {
            if (!images.TryGetValue(item.Image, out XImage? image))
            {
                image = XImage.FromFile(paths[item.Image]);
                images.Add(item.Image, image);
            }
            XGraphicsState? state = null;
            if (item.Clip != null)
            {
                state = g.Save();
                g.IntersectClip(new XRect(item.Clip.X, item.Clip.Y, item.Clip.W, item.Clip.H));
            }
            g.DrawImage(image!, item.X, item.Y, item.W, item.H);
            if (state != null) g.Restore(state);
        }

        private static XColor Color(string rgb)
        {
            int value = int.Parse(rgb.Substring(1, 6), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return XColor.FromArgb(255, (value >> 16) & 0xFF, (value >> 8) & 0xFF, value & 0xFF);
        }

        /// <summary>
        /// SHA-256 of the Page Model JSON. The document /ID and the XMP UUIDs derive from it, so the same
        /// input gives the same file (AD23) and the net48 and net10 builds agree on them (T-DET-02).
        /// </summary>
        internal static byte[] ModelHash(PageModelDocument model)
        {
            using (SHA256 sha = SHA256.Create())
                return sha.ComputeHash(Encoding.UTF8.GetBytes(PageModelJsonWriter.Write(model)));
        }
    }

    /// <summary>
    /// AD15: PDFsharp's process-wide font resolver, set once. It is a registry of font files keyed by
    /// their content hash, so engines with different font folders coexist.
    /// </summary>
    internal sealed class ContentFontResolver : IFontResolver
    {
        private static readonly ConcurrentDictionary<string, byte[]> Fonts = new ConcurrentDictionary<string, byte[]>(StringComparer.Ordinal);
        private static readonly ConcurrentDictionary<string, string> KeyByPath = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, string> KeyByFaceName = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly object InstallLock = new object();
        private static ContentFontResolver? _instance;

        /// <summary>
        /// Registers face <paramref name="index"/> of a font file (a TTC face as a single font) and returns its key.
        /// PDFsharp keeps one font per face name in a process and fails on a second file with the same face name but other
        /// bytes (another version of a font, or a TTC face that is also installed as a TTF): such a file gets the key of
        /// the first one, so its text is drawn with the first file's glyphs. Positions come from the Page Model either way.
        /// </summary>
        public static string Register(string path, int index = 0)
        {
            EnsureInstalled();
            return KeyByPath.GetOrAdd(path + "|" + index.ToString(CultureInfo.InvariantCulture), _ =>
            {
                byte[] data = SimpleReports.Fonts.FontFiles.ReadFace(path, index);
                return KeyByFaceName.GetOrAdd(SimpleReports.Fonts.FontFiles.FaceName(data), __ => Add(data));
            });
        }

        private static string Add(byte[] data)
        {
            string key;
            using (SHA256 sha = SHA256.Create())
                key = "sr" + BitConverter.ToString(sha.ComputeHash(data), 0, 16).Replace("-", "").ToLowerInvariant();
            Fonts.TryAdd(key, data);
            return key;
        }

        private static void EnsureInstalled()
        {
            if (_instance != null) return;
            lock (InstallLock)
            {
                if (_instance != null) return;
                IFontResolver? current = GlobalFontSettings.FontResolver;
                if (current != null && !(current is ContentFontResolver))
                    throw new ReportException(new[]
                    {
                        new Diagnostic("SR5020", DiagnosticSeverity.Error,
                            "Another component has set PDFsharp's global font resolver; SimpleReports needs its own (AD15).", SourceLocation.None),
                    });
                var instance = new ContentFontResolver();
                if (current == null) GlobalFontSettings.FontResolver = instance;
                _instance = instance;
            }
        }

        public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
            Fonts.ContainsKey(familyName) ? new FontResolverInfo(familyName) : null;

        public byte[]? GetFont(string faceName) => Fonts.TryGetValue(faceName, out byte[]? data) ? data : null;
    }

    /// <summary>
    /// AD23 post-save layer, determinism part: PDFsharp writes random subset tags, random XMP UUIDs
    /// and a runtime-specific trailer comment, all in uncompressed parts. Same-length replacements keep
    /// every xref offset valid.
    /// </summary>
    internal static class PdfPostProcessor
    {
        private static readonly Encoding Latin1 = Encoding.GetEncoding(28591);
        private static readonly Regex SubsetTag = new Regex(@"(?<=/)[A-Z]{6}(?=\+)", RegexOptions.CultureInvariant);
        private static readonly Regex Trailer = new Regex(@"% Created with PDFsharp[^\r\n]*", RegexOptions.CultureInvariant);
        private static readonly Regex Uuid = new Regex(@"uuid:[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", RegexOptions.CultureInvariant);

        /// <param name="seed">
        /// The Page Model hash. The XMP UUIDs derive from it, not from the file bytes: PDFsharp's Deflate
        /// output differs between the net48 and net10 builds (AD24), so a hash of the file would differ too.
        /// </param>
        public static byte[] MakeDeterministic(byte[] pdf, byte[] seed)
        {
            string s = Latin1.GetString(pdf);

            var tags = new Dictionary<string, string>(StringComparer.Ordinal);
            s = SubsetTag.Replace(s, m =>
            {
                if (!tags.TryGetValue(m.Value, out string? tag))
                {
                    int n = tags.Count;
                    tag = "SR" + (char)('A' + n / 17576 % 26) + (char)('A' + n / 676 % 26) + (char)('A' + n / 26 % 26) + (char)('A' + n % 26);
                    tags.Add(m.Value, tag);
                }
                return tag;
            });

            s = Trailer.Replace(s, m => "% SimpleReports".PadRight(m.Length));

            int k = 0;
            s = Uuid.Replace(s, m => XmpUuid(seed, k++));

            byte[] result = Latin1.GetBytes(s);
            if (result.Length != pdf.Length) throw new InvalidOperationException("The PDF post-processor changed the file length.");
            return result;
        }

        /// <summary>The n-th XMP UUID (0 = DocumentID, 1 = InstanceID) for a Page Model hash.</summary>
        internal static string XmpUuid(byte[] seed, int n)
        {
            string hex = BitConverter.ToString(seed, (n % 2) * 16, 16).Replace("-", "").ToLowerInvariant();
            return "uuid:" + hex.Substring(0, 8) + "-" + hex.Substring(8, 4) + "-" + hex.Substring(12, 4) + "-" + hex.Substring(16, 4) + "-" + hex.Substring(20, 12);
        }
    }
}
