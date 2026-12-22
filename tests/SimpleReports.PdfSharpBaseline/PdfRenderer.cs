// Frozen copy for WP31 (T-PERF-06), taken from src/SimpleReports.Pdf at 0.4.0. Do not improve or fix it.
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
using SimpleReports.Fonts;
using SimpleReports.PageModel;
using SimpleReports.Pdf;

namespace SimpleReports.PdfSharpBaseline
{
    /// <summary>
    /// Draws a Page Model with PDFsharp 6.2.4 (architecture §9.1). Every text line is one show-text
    /// operation at its Page Model position; nothing is measured here. Output is deterministic (AD23, AD47).
    /// </summary>
    public static class PdfRenderer
    {
        /// <summary>Validates <paramref name="options"/> upfront and returns any <c>SR5050</c>–<c>SR5055</c> diagnostics.</summary>
        public static Diagnostic[] ValidateOptions(PdfOptions options) =>
            PdfOptionsValidator.Validate(options, out _);

        public static void Render(PageModelDocument model, Stream output, PdfOptions options)
        {
            Diagnostic[] optionErrors = PdfOptionsValidator.Validate(options, out string? resolvedFacturXLevel);
            if (optionErrors.Length > 0)
                throw new ReportException(optionErrors);

            if (!string.Equals(model.Version.Split('.')[0], PageModelDocument.CurrentVersion.Split('.')[0], StringComparison.Ordinal))
                throw new ReportException(new[] { new Diagnostic(DiagnosticCodes.UnknownPageModelVersion, DiagnosticSeverity.Error, "Unknown Page Model major version " + model.Version + ".", SourceLocation.None) });
            if (model.Pages.Count == 0)
                throw new ReportException(new[] { new Diagnostic(DiagnosticCodes.NoPages, DiagnosticSeverity.Error, "The report has no pages: there are no records, and it suppresses printing then (suppressIfNoRecords). A PDF needs at least one page.", SourceLocation.None) });

            bool isPdfA3 = options.Conformance == PdfConformance.PdfA3b;
            PdfAttachment[] attachments = options.Attachments ?? Array.Empty<PdfAttachment>();
            bool hasAttachments = attachments.Length > 0;

            var keys = new Dictionary<string, string>(StringComparer.Ordinal);
            var metrics = new Dictionary<string, FontMetrics>(StringComparer.Ordinal);
            foreach (FontEntry font in model.Fonts)
            {
                keys[font.Id] = ContentFontResolver.Register(font.Path, font.Index);
                metrics[font.Id] = FontMetrics.Load(font.Path, font.Index);
            }

            var document = new PdfDocument();
            string date = isPdfA3
                ? PdfA3Writer.FormatPdfDate(options.CreationDate, options.UtcOffset)
                : "D:" + options.CreationDate.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
            document.Info.Elements.SetString("/CreationDate", date);
            document.Info.Elements.SetString("/ModDate", date);
            document.Info.Creator = "SimpleReports";
            string title = options.Title ?? model.Report;
            document.Info.Title = title;
            if (!string.IsNullOrEmpty(options.Author))
                document.Info.Author = options.Author!;

            byte[] contentHash = (isPdfA3 || hasAttachments)
                ? PdfA3Writer.ComputeContentHash(model, options, resolvedFacturXLevel)
                : ModelHash(model);
            string id = BitConverter.ToString(contentHash, 0, 16).Replace("-", "");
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
                if (isPdfA3)
                    PdfA3Writer.AddPageTransparencyGroup(document, pdfPage);
                using (XGraphics g = XGraphics.FromPdfPage(pdfPage))
                {
                    foreach (PageItem item in page.Items)
                    {
                        switch (item)
                        {
                            case TextItem text:
                                DrawText(g, text, keys, metrics, fonts);
                                break;
                            case LineItem line:
                                g.DrawLine(Pen(line.Color, line.Width, line.Style), line.X1, line.Y1, line.X2, line.Y2);
                                break;
                            case RectItem rect:
                                DrawRect(g, rect);
                                break;
                            case ImageItem image:
                                DrawImage(g, image, imagePaths, images, isPdfA3);
                                break;
                        }
                    }
                }
            }
            foreach (XImage image in images.Values) image.Dispose();

            if (isPdfA3)
                PdfA3Writer.AddOutputIntent(document);
            if (hasAttachments)
                PdfA3Writer.AddAttachments(document, attachments, date);

            byte[] bytes;
            using (var buffer = new MemoryStream())
            {
                document.Save(buffer, false);
                bytes = buffer.ToArray();
            }
            bytes = PdfPostProcessor.MakeDeterministic(bytes, contentHash);
            if (isPdfA3)
            {
                byte[] xmpBytes = PdfA3Writer.BuildXmp(options, title, document.Info.Producer, contentHash, resolvedFacturXLevel);
                bytes = PdfA3Writer.AppendXmpUpdate(bytes, xmpBytes);
            }
            output.Write(bytes, 0, bytes.Length);
        }

        private static void DrawText(XGraphics g, TextItem text, Dictionary<string, string> keys, Dictionary<string, FontMetrics> metrics, Dictionary<(string, double, XFontStyleEx), XFont> fonts)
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
            var brush = new XSolidBrush(Color(text.Color));
            FontMetrics fm = metrics[text.Font];
            if (text.Text.Length <= 1 || !fm.HasKerning)
            {
                g.DrawString(text.Text, font!, brush, text.X, text.Baseline, XStringFormats.BaseLineLeft);
            }
            else
            {
                DrawKernedString(g, text.Text, font!, brush, fm, text.Size, text.X, text.Baseline);
            }
            if (state != null) g.Restore(state);
        }

        /// <summary>
        /// Draws <paramref name="s"/> split only at non-zero TrueType kern boundaries so PDFsharp positions every
        /// kerned glyph at the exact Page Model coordinate without extra operators when no kerning applies.
        /// </summary>
        private static void DrawKernedString(XGraphics g, string s, XFont font, XBrush brush, FontMetrics fm, double size, double x, double baseline)
        {
            // Quick check: avoid allocating advances when no adjacent pair in the line has kerning.
            bool hasPair = false;
            for (int i = 0; i < s.Length;)
            {
                int cp = s[i];
                int step = char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]) ? 2 : 1;
                if (step == 2) cp = char.ConvertToUtf32(s[i], s[i + 1]);
                int next = i + step;
                if (next < s.Length)
                {
                    int nextCp = char.IsHighSurrogate(s[next]) && next + 1 < s.Length && char.IsLowSurrogate(s[next + 1])
                        ? char.ConvertToUtf32(s[next], s[next + 1])
                        : s[next];
                    if (fm.Kern(cp, nextCp, size) != 0)
                    {
                        hasPair = true;
                        break;
                    }
                }
                i = next;
            }
            if (!hasPair)
            {
                g.DrawString(s, font, brush, x, baseline, XStringFormats.BaseLineLeft);
                return;
            }

            double[] advances = fm.Advances(s, size);
            int segStart = 0;
            double segX = x;
            double curX = x;
            for (int i = 0; i < s.Length;)
            {
                int cp = s[i];
                int step = char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]) ? 2 : 1;
                if (step == 2) cp = char.ConvertToUtf32(s[i], s[i + 1]);
                curX += advances[i];
                int next = i + step;
                if (next < s.Length)
                {
                    int nextCp = char.IsHighSurrogate(s[next]) && next + 1 < s.Length && char.IsLowSurrogate(s[next + 1])
                        ? char.ConvertToUtf32(s[next], s[next + 1])
                        : s[next];
                    if (fm.Kern(cp, nextCp, size) != 0)
                    {
                        g.DrawString(s.Substring(segStart, next - segStart), font, brush, segX, baseline, XStringFormats.BaseLineLeft);
                        segStart = next;
                        segX = curX;
                    }
                }
                i = next;
            }
            if (segStart < s.Length)
                g.DrawString(s.Substring(segStart), font, brush, segX, baseline, XStringFormats.BaseLineLeft);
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

        private static void DrawImage(XGraphics g, ImageItem item, Dictionary<string, string> paths, Dictionary<string, XImage> images, bool isPdfA3)
        {
            if (!images.TryGetValue(item.Image, out XImage? image))
            {
                image = XImage.FromFile(paths[item.Image]);
                if (isPdfA3) image.Interpolate = false;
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
        private static readonly Dictionary<string, string> KeyByFullName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly object InstallLock = new object();

        /// <summary>
        /// Registers face <paramref name="index"/> of a font file (a TTC face as a single font) and returns its key, the
        /// hash of the face's bytes. PDFsharp keeps one font per full name (name ID 4) in a process and fails on a second
        /// font with the same full name but other bytes: another version of a font in another engine's folder, or a TTC
        /// face that is also installed as a TTF. Such a font is registered under its own full name plus the first eight
        /// digits of its key (e.g. "Liberation Sans 1a2b3c4d"), so every file is drawn with its own glyphs (T-PDF-04);
        /// the PDF names it so.
        /// </summary>
        public static string Register(string path, int index = 0)
        {
            EnsureInstalled();
            return KeyByPath.GetOrAdd(path + "|" + index.ToString(CultureInfo.InvariantCulture), _ =>
            {
                byte[] data = SimpleReports.Fonts.FontFiles.ReadFace(path, index);
                string key;
                using (SHA256 sha = SHA256.Create())
                    key = "sr" + BitConverter.ToString(sha.ComputeHash(data), 0, 16).Replace("-", "").ToLowerInvariant();
                lock (InstallLock)
                {
                    if (Fonts.ContainsKey(key)) return key;
                    string name = SimpleReports.Fonts.FontFiles.FullName(data);
                    if (KeyByFullName.TryGetValue(name, out string? owner) && owner != key)
                    {
                        name = name + " " + key.Substring(2, 8);
                        data = SimpleReports.Fonts.FontFiles.WithFullName(data, name);
                    }
                    KeyByFullName[name] = key;
                    Fonts[key] = data;
                }
                return key;
            });
        }

        /// <summary>
        /// Sets this resolver as PDFsharp's global one, unless another component has set its own (SR5020). Checked on
        /// every render, so a resolver set later is found too.
        /// </summary>
        private static void EnsureInstalled()
        {
            if (GlobalFontSettings.FontResolver is ContentFontResolver) return;
            lock (InstallLock)
            {
                IFontResolver? current = GlobalFontSettings.FontResolver;
                if (current is ContentFontResolver) return;
                if (current != null)
                    throw new ReportException(new[]
                    {
                        new Diagnostic(DiagnosticCodes.ForeignFontResolver, DiagnosticSeverity.Error,
                            "Another component has set PDFsharp's global font resolver (" + current.GetType().FullName + "); SimpleReports needs its own.",
                            SourceLocation.None, "Remove the other PDFsharp font resolver from the host process; SimpleReports cannot share PDFsharp with it."),
                    });
                GlobalFontSettings.FontResolver = new ContentFontResolver();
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
