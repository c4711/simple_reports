using System;
using System.IO;

namespace SimpleReports.Fonts
{
    /// <summary>
    /// The advance of every character of a text line in one font face, as layout measured it: unhinted widths from the
    /// font file, no kerning (Q27, AD26). Renderers that place every glyph themselves (print and preview, AD16 G1) take
    /// the advances from here, so a drawn line is exactly as wide as its Page Model width. Immutable and thread-safe.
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

        /// <summary>
        /// The advance in pt of each UTF-16 code unit of <paramref name="text"/> at <paramref name="size"/> pt. A surrogate
        /// pair has the advance of its character on the high surrogate and 0 on the low one. The sum equals the width
        /// layout measured for the same text.
        /// </summary>
        public double[] Advances(string text, double size)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            var advances = new double[text.Length];
            double scale = size / _font.UnitsPerEm;
            for (int i = 0; i < text.Length; i++)
            {
                int cp = text[i];
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    cp = char.ConvertToUtf32(text[i], text[i + 1]);
                    advances[i] = _font.Advance(cp) * scale;
                    i++;
                    continue;
                }
                advances[i] = _font.Advance(cp) * scale;
            }
            return advances;
        }
    }
}
