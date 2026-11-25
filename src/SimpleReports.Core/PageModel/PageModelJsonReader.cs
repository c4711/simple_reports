using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using SimpleReports.Data;
using SimpleReports.Diagnostics;

namespace SimpleReports.PageModel
{
    /// <summary>
    /// Reads the Page Model JSON that <see cref="PageModelJsonWriter"/> writes (Appendix A), so a dumped or golden layout
    /// can be drawn again without the report and its data. <c>Write(Read(json))</c> gives the same text.
    /// <para>
    /// Versions (Appendix A.4): another major version is SR5010. A document of a later minor version may carry fields
    /// and primitives this reader does not know; they are skipped. In a document of this or an earlier minor version
    /// an unknown field or primitive is an error, so typos are found. Every other problem is SR5011, naming the
    /// place in the document (e.g. <c>pages[2].items[5].x</c>).
    /// </para>
    /// <para>
    /// Font and image files: the document names them by file name and content hash. With folders, each file is
    /// looked up by name in the folders in order and must have the listed hash (SR5012 otherwise, for all files at
    /// once); renderers can then draw the document. Without folders, the entries keep the bare file names.
    /// </para>
    /// </summary>
    public static class PageModelJsonReader
    {
        /// <summary>Reads a Page Model without resolving its files (for inspection and comparison).</summary>
        public static PageModelDocument Read(string json) => Read(json, null, null);

        /// <summary>
        /// Reads a Page Model and resolves its font and image files in <paramref name="folders"/> (first match wins).
        /// Throws <see cref="ReportException"/> with SR5010, SR5011 or SR5012.
        /// </summary>
        public static PageModelDocument Read(string json, IEnumerable<string>? folders) => Read(json, folders, null);

        /// <summary>
        /// Reads a Page Model file. Its files are looked up in the file's own folder first, then in
        /// <paramref name="folders"/>. Diagnostics name the file.
        /// </summary>
        public static PageModelDocument ReadFile(string path, IEnumerable<string> folders)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            if (folders == null) throw new ArgumentNullException(nameof(folders));
            string full = Path.GetFullPath(path);
            string json;
            try
            {
                json = File.ReadAllText(full);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw Fail(DiagnosticCodes.InvalidPageModel, "Cannot read the Page Model file: " + ex.Message, path);
            }
            var search = new List<string> { Path.GetDirectoryName(full)! };
            search.AddRange(folders);
            return Read(json, search, path);
        }

        private static PageModelDocument Read(string json, IEnumerable<string>? folders, string? file)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            object? root;
            try
            {
                root = Json.Parse(json);
            }
            catch (FormatException ex)
            {
                throw Fail(DiagnosticCodes.InvalidPageModel, ex.Message, file);
            }

            var reader = new Reader(file);
            PageModelDocument document = reader.Document(root);
            return folders == null ? document : Resolve(document, folders.Select(Path.GetFullPath).ToArray(), file);
        }

        // ------------------------------------------------------------------ files

        private static PageModelDocument Resolve(PageModelDocument document, IReadOnlyList<string> folders, string? file)
        {
            var bag = new DiagnosticBag();
            var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var fonts = new List<FontEntry>(document.Fonts.Count);
            foreach (FontEntry f in document.Fonts)
            {
                string? path = Locate("font", f.Path, f.Hash, folders, hashes, bag, file);
                fonts.Add(new FontEntry(f.Id, f.Family, f.Bold, f.Italic, path ?? f.Path, f.Index, f.Hash));
            }
            var images = new List<ImageEntry>(document.Images.Count);
            foreach (ImageEntry m in document.Images)
            {
                string? path = Locate("image", m.Path, m.Hash, folders, hashes, bag, file);
                images.Add(new ImageEntry(m.Id, path ?? m.Path, m.Hash, m.PixelWidth, m.PixelHeight));
            }
            bag.ThrowIfErrors();
            return new PageModelDocument(document.Version, document.Report, fonts, images, document.Pages);
        }

        private static string? Locate(string kind, string name, string hash, IReadOnlyList<string> folders, Dictionary<string, string> hashes, DiagnosticBag bag, string? file)
        {
            string? different = null;
            foreach (string folder in folders)
            {
                string candidate = Path.Combine(folder, name);
                if (!File.Exists(candidate)) continue;
                if (!hashes.TryGetValue(candidate, out string? actual))
                {
                    using (SHA256 sha = SHA256.Create())
                    using (FileStream stream = File.OpenRead(candidate))
                        actual = "sha256:" + BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                    hashes.Add(candidate, actual);
                }
                if (string.Equals(actual, hash, StringComparison.OrdinalIgnoreCase)) return candidate;
                different = different ?? candidate;
            }
            string message = different != null
                ? "The " + kind + " file " + different + " differs from the one the Page Model was made with (hash " + hash + ")."
                : "The " + kind + " file '" + name + "' is not in " + (folders.Count == 0 ? "any folder" : string.Join("; ", folders)) + ".";
            bag.Error(DiagnosticCodes.PageModelFile, message, new SourceLocation(file, 0, 0));
            return null;
        }

        private static ReportException Fail(string code, string message, string? file) =>
            new ReportException(new[] { new Diagnostic(code, DiagnosticSeverity.Error, message, new SourceLocation(file, 0, 0)) });

        // ------------------------------------------------------------------ structure

        private sealed class Reader
        {
            private readonly string? _file;
            private bool _lenient;
            private readonly HashSet<string> _fontIds = new HashSet<string>(StringComparer.Ordinal);
            private readonly HashSet<string> _imageIds = new HashSet<string>(StringComparer.Ordinal);

            public Reader(string? file)
            {
                _file = file;
            }

            public PageModelDocument Document(object? root)
            {
                JsonObject doc = Object(root, "the document");
                string version = String(doc, "pageModelVersion", "the document");
                string[] parts = version.Split('.');
                if (parts.Length != 2 || !parts.All(p => p.Length > 0 && p.All(c => c >= '0' && c <= '9')))
                    throw Error("pageModelVersion '" + version + "' is not of the form major.minor");
                string[] current = PageModelDocument.CurrentVersion.Split('.');
                if (parts[0] != current[0])
                    throw Fail(DiagnosticCodes.UnknownPageModelVersion, "Unknown Page Model major version " + version + "; this version reads " + current[0] + ".x.", _file);
                _lenient = int.Parse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture) > int.Parse(current[1], NumberStyles.None, CultureInfo.InvariantCulture);

                Known(doc, "the document", "pageModelVersion", "report", "fonts", "images", "pages");
                string report = String(doc, "report", "the document");

                var fonts = new List<FontEntry>();
                List<object?> fontList = Array(Required(doc, "fonts", "the document"), "fonts");
                for (int i = 0; i < fontList.Count; i++) fonts.Add(Font(fontList[i], "fonts[" + Int(i) + "]"));

                var images = new List<ImageEntry>();
                if (Optional(doc, "images") is object imageValue)
                {
                    List<object?> imageList = Array(imageValue, "images");
                    for (int i = 0; i < imageList.Count; i++) images.Add(Image(imageList[i], "images[" + Int(i) + "]"));
                }

                var pages = new List<Page>();
                List<object?> pageList = Array(Required(doc, "pages", "the document"), "pages");
                for (int i = 0; i < pageList.Count; i++) pages.Add(PageAt(pageList[i], "pages[" + Int(i) + "]"));

                return new PageModelDocument(version, report, fonts, images, pages);
            }

            private FontEntry Font(object? value, string at)
            {
                JsonObject o = Object(value, at);
                Known(o, at, "id", "family", "bold", "italic", "file", "index", "hash");
                string id = String(o, "id", at);
                if (!_fontIds.Add(id)) throw Error(at + ": font id '" + id + "' is used twice");
                int index = Optional(o, "index") != null ? Integer(o, "index", at) : 0;
                if (index < 0) throw Error(at + ".index must not be negative");
                return new FontEntry(id, String(o, "family", at), Bool(o, "bold", at), Bool(o, "italic", at), FileName(o, "file", at), index, String(o, "hash", at));
            }

            private ImageEntry Image(object? value, string at)
            {
                JsonObject o = Object(value, at);
                Known(o, at, "id", "source", "hash", "pixelWidth", "pixelHeight");
                string id = String(o, "id", at);
                if (!_imageIds.Add(id)) throw Error(at + ": image id '" + id + "' is used twice");
                return new ImageEntry(id, FileName(o, "source", at), String(o, "hash", at), Integer(o, "pixelWidth", at), Integer(o, "pixelHeight", at));
            }

            private Page PageAt(object? value, string at)
            {
                JsonObject o = Object(value, at);
                Known(o, at, "number", "logicalNumber", "width", "height", "orientation", "items");
                string orientation = String(o, "orientation", at);
                if (orientation != "portrait" && orientation != "landscape") throw Error(at + ".orientation must be portrait or landscape, not '" + orientation + "'");
                var items = new List<PageItem>();
                List<object?> list = Array(Required(o, "items", at), at + ".items");
                for (int i = 0; i < list.Count; i++)
                {
                    PageItem? item = Item(list[i], at + ".items[" + Int(i) + "]");
                    if (item != null) items.Add(item);
                }
                return new Page(Integer(o, "number", at), Integer(o, "logicalNumber", at), Number(o, "width", at), Number(o, "height", at), orientation == "landscape", items);
            }

            private PageItem? Item(object? value, string at)
            {
                JsonObject o = Object(value, at);
                string kind = String(o, "kind", at);
                string? source = Optional(o, "src") != null ? String(o, "src", at) : null;
                switch (kind)
                {
                    case "text":
                        {
                            Known(o, at, "kind", "x", "baseline", "font", "size", "color", "text", "width", "underline", "strike", "rotation", "clip", "src");
                            if (Optional(o, "rotation") != null && Number(o, "rotation", at) != 0)
                                throw Error(at + ": rotated text is not supported by this version");
                            string font = String(o, "font", at);
                            if (!_fontIds.Contains(font)) throw Error(at + ".font '" + font + "' is not in fonts");
                            return new TextItem(Number(o, "x", at), Number(o, "baseline", at), font, Number(o, "size", at), Color(o, "color", at),
                                String(o, "text", at), Number(o, "width", at), Flag(o, "underline", at), Flag(o, "strike", at), Clip(o, at), source);
                        }
                    case "line":
                        Known(o, at, "kind", "x1", "y1", "x2", "y2", "width", "color", "style", "src");
                        return new LineItem(Number(o, "x1", at), Number(o, "y1", at), Number(o, "x2", at), Number(o, "y2", at), Number(o, "width", at),
                            Color(o, "color", at), Style(String(o, "style", at), at + ".style"), source);
                    case "rect":
                        {
                            Known(o, at, "kind", "x", "y", "w", "h", "stroke", "strokeWidth", "strokeStyle", "fill", "radius", "src");
                            string? stroke = Optional(o, "stroke") != null ? Color(o, "stroke", at) : null;
                            double strokeWidth = 0;
                            string strokeStyle = "solid";
                            if (stroke != null)
                            {
                                strokeWidth = Number(o, "strokeWidth", at);
                                if (Optional(o, "strokeStyle") != null) strokeStyle = Style(String(o, "strokeStyle", at), at + ".strokeStyle");
                            }
                            else if (Optional(o, "strokeWidth") != null || Optional(o, "strokeStyle") != null)
                            {
                                throw Error(at + ": strokeWidth and strokeStyle need a stroke");
                            }
                            string? fill = Optional(o, "fill") != null ? Color(o, "fill", at) : null;
                            double radius = Optional(o, "radius") != null ? Number(o, "radius", at) : 0;
                            return new RectItem(Number(o, "x", at), Number(o, "y", at), Number(o, "w", at), Number(o, "h", at), stroke, strokeWidth, strokeStyle, fill, radius, source);
                        }
                    case "image":
                        {
                            Known(o, at, "kind", "x", "y", "w", "h", "image", "fit", "clip", "src");
                            string image = String(o, "image", at);
                            if (!_imageIds.Contains(image)) throw Error(at + ".image '" + image + "' is not in images");
                            string fit = String(o, "fit", at);
                            if (fit != "stretch" && fit != "contain" && fit != "none") throw Error(at + ".fit must be stretch, contain or none, not '" + fit + "'");
                            return new ImageItem(Number(o, "x", at), Number(o, "y", at), Number(o, "w", at), Number(o, "h", at), image, fit, Clip(o, at), source);
                        }
                    default:
                        if (_lenient) return null;   // a primitive of a later minor version (A.4)
                        throw Error(at + ": unknown kind '" + kind + "'");
                }
            }

            private Rect? Clip(JsonObject o, string at)
            {
                object? value = Optional(o, "clip");
                if (value == null) return null;
                List<object?> list = Array(value, at + ".clip");
                if (list.Count != 4) throw Error(at + ".clip must be [x, y, w, h]");
                var n = new double[4];
                for (int i = 0; i < 4; i++)
                {
                    if (!(list[i] is JsonNumber number)) throw Error(at + ".clip must be [x, y, w, h]");
                    n[i] = ParseNumber(number, at + ".clip");
                }
                return new Rect(n[0], n[1], n[2], n[3]);
            }

            // -------------------------------------------------------------- values

            private void Known(JsonObject o, string at, params string[] names)
            {
                if (_lenient) return;
                foreach (KeyValuePair<string, object?> p in o)
                    if (System.Array.IndexOf(names, p.Key) < 0) throw Error(at + ": unknown property '" + p.Key + "'");
            }

            private static object? Optional(JsonObject o, string name)
            {
                foreach (KeyValuePair<string, object?> p in o)
                    if (p.Key == name) return p.Value;
                return null;
            }

            private object Required(JsonObject o, string name, string at) =>
                Optional(o, name) ?? throw Error(at + ": missing property '" + name + "'");

            private JsonObject Object(object? value, string at) =>
                value as JsonObject ?? throw Error(at + " must be an object");

            private List<object?> Array(object value, string at) =>
                value as List<object?> ?? throw Error(at + " must be an array");

            private string String(JsonObject o, string name, string at) =>
                Required(o, name, at) as string ?? throw Error(at + "." + name + " must be a string");

            private string FileName(JsonObject o, string name, string at)
            {
                string value = String(o, name, at);
                if (value.Length == 0 || value.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || value == "." || value == "..")
                    throw Error(at + "." + name + " must be a bare file name, not '" + value + "'");
                return value;
            }

            private bool Bool(JsonObject o, string name, string at) =>
                Required(o, name, at) is bool b ? b : throw Error(at + "." + name + " must be true or false");

            private bool Flag(JsonObject o, string name, string at) =>
                Optional(o, name) != null && Bool(o, name, at);

            private double Number(JsonObject o, string name, string at) =>
                Required(o, name, at) is JsonNumber n ? ParseNumber(n, at + "." + name) : throw Error(at + "." + name + " must be a number");

            private double ParseNumber(JsonNumber n, string at)
            {
                if (!double.TryParse(n.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || double.IsInfinity(value))
                    throw Error(at + " is out of range");
                return value;
            }

            private int Integer(JsonObject o, string name, string at)
            {
                if (Required(o, name, at) is JsonNumber n && int.TryParse(n.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value))
                    return value;
                throw Error(at + "." + name + " must be a whole number");
            }

            private string Color(JsonObject o, string name, string at)
            {
                string value = String(o, name, at);
                bool hex = value.Skip(1).All(c => (c >= '0' && c <= '9') || (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f'));
                if (value.Length == 0 || value[0] != '#' || (value.Length != 7 && value.Length != 9) || !hex)
                    throw Error(at + "." + name + " must be a color #RRGGBB or #RRGGBBAA, not '" + value + "'");
                return value;
            }

            private string Style(string value, string at)
            {
                if (value != "solid" && value != "dash" && value != "dot") throw Error(at + " must be solid, dash or dot, not '" + value + "'");
                return value;
            }

            private static string Int(int i) => i.ToString(CultureInfo.InvariantCulture);

            private ReportException Error(string message) => Fail(DiagnosticCodes.InvalidPageModel, "Invalid Page Model: " + message + ".", _file);
        }
    }
}
