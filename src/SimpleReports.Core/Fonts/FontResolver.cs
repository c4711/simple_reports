using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using SimpleReports.Diagnostics;

namespace SimpleReports.Fonts
{
    /// <summary>A resolved font file with its metrics and content hash (architecture §8.2).</summary>
    public sealed class FontFace
    {
        internal FontFace(string family, bool bold, bool italic, string path, string hash, TrueTypeFont font)
        {
            Family = family;
            Bold = bold;
            Italic = italic;
            Path = path;
            Hash = hash;
            Font = font;
        }

        /// <summary>The family of the file (after substitution).</summary>
        public string Family { get; }

        public bool Bold { get; }
        public bool Italic { get; }
        public string Path { get; }

        /// <summary><c>sha256:</c> plus the lower-case hex hash of the file.</summary>
        public string Hash { get; }

        internal TrueTypeFont Font { get; }
    }

    /// <summary>
    /// Resolves family + style to a font file from a list of folders, first match wins (spec §6).
    /// Missing corpus fonts fall back to their metric-compatible Liberation font with warning SR4001.
    /// Thread-safe; folder scans and loaded fonts are cached.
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

        private readonly IReadOnlyList<string> _folders;
        private readonly object _lock = new object();
        private Dictionary<string, string>? _index;
        private readonly Dictionary<string, FontFace> _faces = new Dictionary<string, FontFace>(StringComparer.OrdinalIgnoreCase);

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
                Dictionary<string, string> index = _index ?? (_index = BuildIndex());
                if (index.TryGetValue(Key(family, bold, italic), out string? path))
                    return Face(path!);

                if (Substitutes.TryGetValue(family, out string? substitute) && index.TryGetValue(Key(substitute!, bold, italic), out path))
                {
                    diagnostics.Warning("SR4001", "Font '" + family + Style(bold, italic) + "' not found; using '" + substitute + "' instead.", location);
                    return Face(path!);
                }

                diagnostics.Error("SR4002", "Font '" + family + Style(bold, italic) + "' not found in " + string.Join("; ", _folders) + ".", location);
                return null;
            }
        }

        private static string Style(bool bold, bool italic) =>
            bold && italic ? " Bold Italic" : bold ? " Bold" : italic ? " Italic" : "";

        private FontFace Face(string path)
        {
            if (_faces.TryGetValue(path, out FontFace? cached)) return cached!;
            byte[] data = File.ReadAllBytes(path);
            TrueTypeFont font = TrueTypeFont.Load(data);
            string hash;
            using (SHA256 sha = SHA256.Create())
                hash = "sha256:" + BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
            var face = new FontFace(font.Names.Family, font.Names.Bold, font.Names.Italic, path, hash, font);
            _faces.Add(path, face);
            return face;
        }

        private static string Key(string family, bool bold, bool italic) =>
            family.ToLowerInvariant() + "|" + (bold ? "b" : "") + (italic ? "i" : "");

        private Dictionary<string, string> BuildIndex()
        {
            var index = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string folder in _folders)
            {
                if (!Directory.Exists(folder)) continue;
                // Sorted for a deterministic choice when a folder holds two files for the same face.
                foreach (string file in Directory.GetFiles(folder, "*.ttf").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    FontNames names;
                    try
                    {
                        using (FileStream stream = File.OpenRead(file))
                            names = TrueTypeFont.ReadNames(stream);
                    }
                    catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is IndexOutOfRangeException || ex is ArgumentException || ex is UnauthorizedAccessException)
                    {
                        continue;
                    }
                    if (names.Family.Length == 0) continue;
                    string key = Key(names.Family, names.Bold, names.Italic);
                    if (!index.ContainsKey(key)) index.Add(key, file);
                    if (names.TypographicFamily != null)
                    {
                        string typoKey = Key(names.TypographicFamily, names.Bold, names.Italic);
                        if (!index.ContainsKey(typoKey)) index.Add(typoKey, file);
                    }
                }
            }
            return index;
        }
    }
}
