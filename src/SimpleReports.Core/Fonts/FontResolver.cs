using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using SimpleReports.Diagnostics;

namespace SimpleReports.Fonts
{
    /// <summary>A resolved font face with its metrics and the content hash of its file (architecture §8.2).</summary>
    public sealed class FontFace
    {
        internal FontFace(string family, bool bold, bool italic, string path, int index, string hash, TrueTypeFont font)
        {
            Family = family;
            Bold = bold;
            Italic = italic;
            Path = path;
            Index = index;
            Hash = hash;
            Font = font;
        }

        /// <summary>The family of the file (after substitution).</summary>
        public string Family { get; }

        public bool Bold { get; }
        public bool Italic { get; }
        public string Path { get; }

        /// <summary>The face in a font collection (TTC); 0 for a single font.</summary>
        public int Index { get; }

        /// <summary><c>sha256:</c> plus the lower-case hex hash of the file.</summary>
        public string Hash { get; }

        internal TrueTypeFont Font { get; }
    }

    /// <summary>Font files that renderers need as single TrueType fonts.</summary>
    public static class FontFiles
    {
        /// <summary>
        /// The face <paramref name="index"/> of a font file as a standalone TrueType font: a TTF unchanged, the face of a
        /// TTC with a table directory of its own.
        /// </summary>
        public static byte[] ReadFace(string path, int index)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            return TrueTypeFont.ExtractFace(File.ReadAllBytes(path), index);
        }

        /// <summary>The full name (name ID 4) of a single font, e.g. "Liberation Sans Bold"; PDF writers tell fonts apart by it.</summary>
        public static string FullName(byte[] font)
        {
            if (font == null) throw new ArgumentNullException(nameof(font));
            return TrueTypeFont.ReadFullName(font);
        }

        /// <summary>A copy of a single font with another full name (name ID 4); everything else is unchanged.</summary>
        public static byte[] WithFullName(byte[] font, string fullName)
        {
            if (font == null) throw new ArgumentNullException(nameof(font));
            if (fullName == null) throw new ArgumentNullException(nameof(fullName));
            return TrueTypeFont.WithFullName(font, fullName);
        }
    }

    /// <summary>
    /// Resolves family + style to a font face from a list of folders, first match wins (spec §6, architecture §8.2):
    /// the configured folders in order, then whatever the host appends (the Windows fonts folder). TrueType files
    /// (<c>.ttf</c>) and collections (<c>.ttc</c>) are read. A missing corpus font falls back to its metric-compatible
    /// Liberation font with warning SR4001; nothing found is SR4002. Thread-safe; the folder scan and the loaded faces
    /// are cached for the resolver's lifetime, and a loaded face is immutable.
    /// </summary>
    public sealed class FontResolver
    {
        private static readonly IReadOnlyDictionary<string, string> Substitutes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Arial", "Liberation Sans" },
            { "Microsoft Sans Serif", "Liberation Sans" },
            { "Times New Roman", "Liberation Serif" },
            { "Courier New", "Liberation Mono" },
        };

        private static readonly string[] Patterns = { "*.ttf", "*.ttc" };

        private readonly IReadOnlyList<string> _folders;
        private readonly object _lock = new object();
        private Dictionary<string, (string Path, int Index)>? _index;
        private readonly Dictionary<string, FontFace> _faces = new Dictionary<string, FontFace>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public FontResolver(IEnumerable<string> folders)
        {
            _folders = folders.Select(System.IO.Path.GetFullPath).ToArray();
        }

        public IReadOnlyList<string> Folders => _folders;

        /// <summary>Resolves a font; adds SR4001 when a substitute is used and SR4002 when nothing is found.</summary>
        public FontFace? Resolve(string family, bool bold, bool italic, SourceLocation location, DiagnosticBag diagnostics)
        {
            lock (_lock)
            {
                Dictionary<string, (string, int)> index = _index ?? (_index = BuildIndex());
                if (index.TryGetValue(Key(family, bold, italic), out var file))
                    return Face(file.Item1, file.Item2);

                if (Substitutes.TryGetValue(family, out string? substitute) && index.TryGetValue(Key(substitute!, bold, italic), out file))
                {
                    diagnostics.Warning(DiagnosticCodes.FontFallback, "Font '" + family + Style(bold, italic) + "' not found; using '" + substitute + "' instead.", location);
                    return Face(file.Item1, file.Item2);
                }

                diagnostics.Error(DiagnosticCodes.FontNotFound, "Font '" + family + Style(bold, italic) + "' not found in " + string.Join("; ", _folders) + ".", location);
                return null;
            }
        }

        private static string Style(bool bold, bool italic) =>
            bold && italic ? " Bold Italic" : bold ? " Bold" : italic ? " Italic" : "";

        private FontFace Face(string path, int faceIndex)
        {
            string key = path + "|" + faceIndex.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (_faces.TryGetValue(key, out FontFace? cached)) return cached!;
            byte[] data = File.ReadAllBytes(path);
            if (!_hashes.TryGetValue(path, out string? hash))
            {
                using (SHA256 sha = SHA256.Create())
                    hash = "sha256:" + BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
                _hashes.Add(path, hash);
            }
            TrueTypeFont font = TrueTypeFont.Load(data, faceIndex);
            var face = new FontFace(font.Names.Family, font.Names.Bold, font.Names.Italic, path, faceIndex, hash!, font);
            _faces.Add(key, face);
            return face;
        }

        private static string Key(string family, bool bold, bool italic) =>
            family.ToLowerInvariant() + "|" + (bold ? "b" : "") + (italic ? "i" : "");

        private Dictionary<string, (string, int)> BuildIndex()
        {
            var index = new Dictionary<string, (string, int)>(StringComparer.Ordinal);
            foreach (string folder in _folders)
            {
                if (!Directory.Exists(folder)) continue;
                // Sorted for a deterministic choice when a folder holds two files for the same face.
                IEnumerable<string> files = Patterns.SelectMany(p => Directory.GetFiles(folder, p)).OrderBy(f => f, StringComparer.OrdinalIgnoreCase);
                foreach (string file in files)
                {
                    IReadOnlyList<FontNames> faces;
                    try
                    {
                        using (FileStream stream = File.OpenRead(file))
                            faces = TrueTypeFont.ReadFaceNames(stream);
                    }
                    catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is IndexOutOfRangeException || ex is ArgumentException || ex is UnauthorizedAccessException)
                    {
                        continue;
                    }
                    for (int i = 0; i < faces.Count; i++)
                    {
                        FontNames names = faces[i];
                        if (names.Family.Length == 0) continue;
                        string key = Key(names.Family, names.Bold, names.Italic);
                        if (!index.ContainsKey(key)) index.Add(key, (file, i));
                        if (names.TypographicFamily != null)
                        {
                            string typoKey = Key(names.TypographicFamily, names.Bold, names.Italic);
                            if (!index.ContainsKey(typoKey)) index.Add(typoKey, (file, i));
                        }
                    }
                }
            }
            return index;
        }
    }
}
