using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using SimpleReports.Diagnostics;
using SimpleReports.Fonts;
using SimpleReports.PageModel;

namespace SimpleReports.Pdf.Writer
{
    /// <summary>
    /// The parsed fonts of the process (PW-F25). A font is found by the hash and face index of the Page Model, so a cached
    /// one needs no file access, and two fonts with the same name never mix. Entries are immutable and stay until the
    /// process ends; a host uses a handful of fonts.
    /// </summary>
    internal static class FontCache
    {
        private static readonly ConcurrentDictionary<string, FontProgram> Fonts = new ConcurrentDictionary<string, FontProgram>(StringComparer.Ordinal);

        public static string Key(FontEntry font) => font.Hash + "|" + font.Index.ToString(CultureInfo.InvariantCulture);

        /// <summary>Throws <see cref="ReportException"/> with SR5012 when the file is missing, damaged or not the one the layout used.</summary>
        public static FontProgram Get(FontEntry font)
        {
            string key = Key(font);
            if (Fonts.TryGetValue(key, out FontProgram? program)) return program;

            byte[] data;
            try
            {
                data = File.ReadAllBytes(font.Path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                throw Error("The font file " + font.Path + " cannot be read: " + e.Message);
            }
            string hash;
            using (SHA256 sha = SHA256.Create())
                hash = "sha256:" + BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
            if (hash != font.Hash) throw Error("The font file " + font.Path + " is not the one the pages were laid out with (" + font.Hash + ").");
            try
            {
                program = FontProgram.Load(data, font.Index);
            }
            catch (InvalidDataException e)
            {
                throw Error("The font file " + font.Path + " cannot be used: " + e.Message);
            }
            return Fonts.GetOrAdd(key, program);
        }

        private static ReportException Error(string message) =>
            new ReportException(new[] { new Diagnostic(DiagnosticCodes.PageModelFile, DiagnosticSeverity.Error, message, SourceLocation.None) });
    }
}
