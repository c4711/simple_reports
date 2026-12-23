using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;

namespace SimpleReports.WinForms
{
    /// <summary>
    /// AD16 G2: the Page Model's font files, loaded process-privately (<c>AddFontResourceEx</c>, <c>FR_PRIVATE</c>) so
    /// the printer driver can embed them without an installation. Content-addressed like the PDF writer's font cache (AD49):
    /// each file is added once per process, keyed by its hash, and never removed. This is the second documented
    /// exception to "no static mutable state" (architecture §12).
    /// </summary>
    internal static class GdiFonts
    {
        private static readonly ConcurrentDictionary<string, string> Registered = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);

        /// <summary>The number of font files added to the process; a file added twice counts once (T-GDI-06).</summary>
        public static int Count => Registered.Count;

        /// <summary>Adds the font's file to the process unless a file with the same hash was added before.</summary>
        public static void Register(FontEntry font)
        {
            Registered.GetOrAdd(font.Hash, _ =>
            {
                if (NativeMethods.AddFontResourceExW(font.Path, NativeMethods.FR_PRIVATE, IntPtr.Zero) == 0)
                    throw new ReportException(new[]
                    {
                        new Diagnostic(DiagnosticCodes.PrinterFontMismatch, DiagnosticSeverity.Error,
                            "Windows could not load the font file " + font.Path + " for printing (" + font.Family + Style(font) + ").", SourceLocation.None),
                    });
                return font.Path;
            });
        }

        /// <summary>A GDI font for a Page Model font at an em height in device pixels; the caller deletes it.</summary>
        public static IntPtr Create(FontEntry font, int emPixels, bool underline, bool strike) =>
            Create(font, emPixels, underline, strike, false);

        /// <summary>A GDI font for a Page Model font at an em height in device pixels, optionally using ClearType hinting for screen preview (B7).</summary>
        public static IntPtr Create(FontEntry font, int emPixels, bool underline, bool strike, bool clearType) =>
            NativeMethods.CreateFontW(-Math.Max(1, emPixels), 0, 0, 0, font.Bold ? NativeMethods.FW_BOLD : NativeMethods.FW_NORMAL, font.Italic ? 1u : 0u,
                underline ? 1u : 0u, strike ? 1u : 0u, NativeMethods.DEFAULT_CHARSET, NativeMethods.OUT_TT_ONLY_PRECIS, NativeMethods.CLIP_DEFAULT_PRECIS,
                clearType ? NativeMethods.CLEARTYPE_QUALITY : NativeMethods.ANTIALIASED_QUALITY, NativeMethods.DEFAULT_PITCH, font.Family);

        /// <summary>
        /// AD16 G2: checks that GDI selects each font's own file for its face name, weight and style. The data GDI
        /// reports for the selected font (the whole collection for a TTC face) must have the Page Model's hash;
        /// otherwise another font of the same name is loaded or installed, and the printout would use its glyphs (SR5030).
        /// </summary>
        public static List<Diagnostic> Verify(IEnumerable<FontEntry> fonts)
        {
            var problems = new List<Diagnostic>();
            IntPtr dc = NativeMethods.CreateCompatibleDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) throw new InvalidOperationException("CreateCompatibleDC failed.");
            try
            {
                foreach (FontEntry font in fonts)
                {
                    IntPtr handle = Create(font, 100, false, false);
                    IntPtr old = NativeMethods.SelectObject(dc, handle);
                    try
                    {
                        byte[]? data = Data(dc, NativeMethods.TtcfTable) ?? Data(dc, 0);
                        string? hash = data == null ? null : Hash(data);
                        if (!string.Equals(hash, font.Hash, StringComparison.OrdinalIgnoreCase))
                        {
                            var face = new StringBuilder(64);
                            NativeMethods.GetTextFaceW(dc, face.Capacity, face);
                            problems.Add(new Diagnostic(DiagnosticCodes.PrinterFontMismatch, DiagnosticSeverity.Error,
                                "Windows selects another font than the Page Model's file for '" + font.Family + Style(font) + "': it chose '" + face
                                + "' (" + (data == null ? "no TrueType data" : data.Length.ToString(CultureInfo.InvariantCulture) + " bytes, " + hash) + ") instead of "
                                + font.Path + " (" + font.Hash + ").",
                                SourceLocation.None,
                                "Another font with the same name is installed or was loaded by this process from another file. Use one version of the font, "
                                + "or put the report's font folder first and remove the other copy."));
                        }
                    }
                    finally
                    {
                        NativeMethods.SelectObject(dc, old);
                        NativeMethods.DeleteObject(handle);
                    }
                }
            }
            finally
            {
                NativeMethods.DeleteDC(dc);
            }
            return problems;
        }

        private static byte[]? Data(IntPtr dc, uint table)
        {
            uint size = NativeMethods.GetFontData(dc, table, 0, null, 0);
            if (size == NativeMethods.GDI_ERROR || size == 0) return null;
            var data = new byte[size];
            return NativeMethods.GetFontData(dc, table, 0, data, size) == size ? data : null;
        }

        private static string Hash(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
                return "sha256:" + BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }

        private static string Style(FontEntry font) =>
            font.Bold && font.Italic ? " Bold Italic" : font.Bold ? " Bold" : font.Italic ? " Italic" : "";
    }
}
