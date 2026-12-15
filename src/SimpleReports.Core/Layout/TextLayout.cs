using System.Collections.Generic;
using SimpleReports.Fonts;

namespace SimpleReports.Layout
{
    /// <summary>One broken line: its text without trailing spaces, that text's width, and the width alignment uses.</summary>
    internal readonly struct TextLine
    {
        public TextLine(string text, double width, double alignWidth)
        {
            Text = text;
            Width = width;
            AlignWidth = alignWidth;
        }

        public string Text { get; }

        /// <summary>Advance width of <see cref="Text"/> in pt.</summary>
        public double Width { get; }

        /// <summary>
        /// The width centred and right-aligned lines are placed by: the text plus the spaces that end the line (the
        /// spaces of a line break, and a paragraph's trailing spaces where they are kept). WP6 cases t01/t03.
        /// </summary>
        public double AlignWidth { get; }
    }

    /// <summary>Line breaking as in Crystal (architecture §8.2; S3, WP6).</summary>
    internal static class TextLayout
    {
        private const double Tolerance = 0.005;

        /// <summary>Crystal's default tab stop interval: 0.25 inch = 18 pt = 360 twips (measured WP25 Report B).</summary>
        public const double TabStop = 18.0;

        /// <summary>Next tab stop strictly past <paramref name="offset"/> (pt from the line's left edge).</summary>
        public static double NextTabStop(double offset) => (System.Math.Floor(offset / TabStop + 1e-6) + 1) * TabStop;

        /// <summary>Advance width of a single line in pt, expanding <c>\t</c> to <see cref="TabStop"/> stops.</summary>
        public static double MeasureLine(string text, TrueTypeFont font, double size)
        {
            if (text.IndexOf('\t') < 0) return font.Measure(text, size);
            double x = 0;
            int start = 0;
            while (true)
            {
                int tab = text.IndexOf('\t', start);
                if (tab < 0)
                {
                    if (start < text.Length) x += font.Measure(text.Substring(start), size);
                    return x;
                }
                if (tab > start) x += font.Measure(text.Substring(start, tab - start), size);
                x = NextTabStop(x);
                start = tab + 1;
            }
        }

        /// <summary>The first line of a value, without trailing blanks: what a one-line field prints (S3).</summary>
        public static TextLine FirstLine(string text, FontFace face, double size)
        {
            int end = text.IndexOfAny(new[] { '\r', '\n' });
            string line = (end < 0 ? text : text.Substring(0, end)).TrimEnd(' ');
            double width = MeasureLine(line, face.Font, size);
            return new TextLine(line, width, width);
        }

        /// <summary>
        /// Breaks text into lines (WP6 cases t01, t03): each paragraph (line break in the text) starts a new line; a
        /// line breaks at spaces, never after a hyphen; the spaces at a break end the line they follow and count for its
        /// alignment, and the next line starts at the next word. A word wider than the box starts a new line and is
        /// broken between characters: as many as fit, at least one; the rest continues on the next line.
        /// <paramref name="keepTrailingSpaces"/> keeps a paragraph's trailing spaces for alignment (text objects);
        /// fields drop them (S3).
        /// </summary>
        public static List<TextLine> Wrap(string text, FontFace face, double size, double width, bool keepTrailingSpaces)
        {
            var result = new List<TextLine>();
            TrueTypeFont font = face.Font;
            double scale = size / font.UnitsPerEm;
            long limit = (long)System.Math.Floor((width + Tolerance) / scale);
            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                string p = raw.TrimEnd('\r');
                if (!keepTrailingSpaces) p = p.TrimEnd(' ');
                int pos = 0;
                do
                {
                    long units = 0, wordEndUnits = 0;
                    int i = pos, wordEnd = -1, prevCp = -1;
                    bool inWord = false, overflow = false;
                    while (i < p.Length)
                    {
                        char c = p[i];
                        if (c == ' ' || c == '\t')
                        {
                            if (inWord)
                            {
                                wordEnd = i;
                                wordEndUnits = units;
                                inWord = false;
                            }
                            if (c == '\t')
                            {
                                units = (long)System.Math.Round(NextTabStop(units * scale) / scale);
                                prevCp = -1;
                            }
                            else
                            {
                                if (prevCp >= 0) units += font.Kern(prevCp, ' ');
                                units += font.Advance(' ');
                                prevCp = ' ';
                            }
                            i++;
                            continue;
                        }
                        int cp = c, length = 1;
                        if (char.IsHighSurrogate(c) && i + 1 < p.Length && char.IsLowSurrogate(p[i + 1]))
                        {
                            cp = char.ConvertToUtf32(c, p[i + 1]);
                            length = 2;
                        }
                        long next = units + (prevCp >= 0 ? font.Kern(prevCp, cp) : 0) + font.Advance(cp);
                        if (next > limit)
                        {
                            overflow = true;
                            break;
                        }
                        units = next;
                        prevCp = cp;
                        inWord = true;
                        i += length;
                    }

                    if (!overflow)
                    {
                        string rest = p.Substring(pos);
                        string trimmed = rest.TrimEnd(' ');
                        double w = inWord ? units * scale : MeasureLine(trimmed, font, size);
                        result.Add(new TextLine(trimmed, w, units * scale));
                        break;
                    }

                    if (wordEnd > pos)
                    {
                        // Break after the last whole word; the spaces after it end this line.
                        int next = wordEnd;
                        while (next < p.Length && (p[next] == ' ' || p[next] == '\t')) next++;
                        double alignW = MeasureLine(p.Substring(pos, next - pos), font, size);
                        result.Add(new TextLine(p.Substring(pos, wordEnd - pos), wordEndUnits * scale, alignW));
                        pos = next;
                    }
                    else
                    {
                        // The first word does not fit the box: break it between characters, at least one per line.
                        int cut = i > pos ? i : pos + (char.IsHighSurrogate(p[pos]) && pos + 1 < p.Length ? 2 : 1);
                        string part = p.Substring(pos, cut - pos);
                        double w = MeasureLine(part, font, size);
                        result.Add(new TextLine(part.TrimEnd(' '), MeasureLine(part.TrimEnd(' '), font, size), w));
                        pos = cut;
                    }
                }
                while (pos < p.Length);
            }
            return result;
        }

        /// <summary>The first code point of <paramref name="text"/> the font has no glyph for, or -1.</summary>
        public static int MissingGlyph(string text, FontFace face)
        {
            for (int i = 0; i < text.Length; i++)
            {
                int cp = text[i];
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    cp = char.ConvertToUtf32(text[i], text[i + 1]);
                    i++;
                }
                if (cp < 0x20 || cp == 0x7F || (cp >= 0x80 && cp < 0xA0)) continue;
                if (!face.Font.HasGlyph(cp)) return cp;
            }
            return -1;
        }
    }
}
