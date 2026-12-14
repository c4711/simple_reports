using System;
using System.IO;

namespace SimpleReports.Fonts
{
    /// <summary>
    /// The advance of every character of a text line in one font face, as layout measured it: unhinted widths plus
    /// TrueType 'kern' pairs from the font file (Q27, AD26). Renderers that place every glyph themselves (print, PDF
    /// kerning, and preview outlines, AD16 G1) take the advances from here, so a drawn line is exactly as wide as its
    /// Page Model width. Immutable and thread-safe.
    /// </summary>
    public sealed class FontMetrics
    {
        private readonly TrueTypeFont _font;

        private FontMetrics(TrueTypeFont font)
        {
            _font = font;
        }

        /// <summary>Reads face <paramref name="index"/> of a font file (0 for a TTF; the face of a TTC).</summary>
        public static FontMetrics Load(string path, int index)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            return new FontMetrics(TrueTypeFont.Load(File.ReadAllBytes(path), index));
        }

        /// <summary>Whether the font defines any horizontal kerning pairs.</summary>
        public bool HasKerning => _font.HasKerning;

        /// <summary>Kerning adjustment in pt between two adjacent code points (0 when no kern pair applies).</summary>
        public double Kern(int leftCodePoint, int rightCodePoint, double size) =>
            _font.Kern(leftCodePoint, rightCodePoint) * size / _font.UnitsPerEm;

        /// <summary>
        /// The advance in pt of each UTF-16 code unit of <paramref name="text"/> at <paramref name="size"/> pt,
        /// including kerning to the following character. A surrogate pair has the advance of its character on the high
        /// surrogate and 0 on the low one. The sum equals the width layout measured for the same text.
        /// </summary>
        public double[] Advances(string text, double size)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            var advances = new double[text.Length];
            double scale = size / _font.UnitsPerEm;
            int i = 0;
            while (i < text.Length)
            {
                int cp = text[i];
                int step = 1;
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    cp = char.ConvertToUtf32(text[i], text[i + 1]);
                    step = 2;
                }
                int units = _font.Advance(cp);
                int nextIndex = i + step;
                if (nextIndex < text.Length)
                {
                    int nextCp = text[nextIndex];
                    if (char.IsHighSurrogate(text[nextIndex]) && nextIndex + 1 < text.Length && char.IsLowSurrogate(text[nextIndex + 1]))
                        nextCp = char.ConvertToUtf32(text[nextIndex], text[nextIndex + 1]);
                    units += _font.Kern(cp, nextCp);
                }
                advances[i] = units * scale;
                i = nextIndex;
            }
            return advances;
        }
    }
}
