using System.Collections.Generic;
using SimpleReports.Fonts;

namespace SimpleReports.Layout
{
    /// <summary>Line breaking as in Crystal (architecture §8.2, S3).</summary>
    internal static class TextLayout
    {
        private const double Tolerance = 0.005;

        /// <summary>The first line of a value, without trailing blanks: what a fixed-size field prints (S3).</summary>
        public static string FirstLine(string text)
        {
            int end = text.IndexOfAny(new[] { '\r', '\n' });
            return (end < 0 ? text : text.Substring(0, end)).TrimEnd(' ');
        }

        /// <summary>
        /// Breaks text into lines at spaces only, never after a hyphen (S3); a word wider than the box stays whole on its
        /// line. Each paragraph (line break in the text) starts a new line.
        /// </summary>
        public static List<string> Wrap(string text, FontFace face, double size, double width)
        {
            var result = new List<string>();
            foreach (string paragraph in text.Replace("\r\n", "\n").Split('\n'))
            {
                string p = paragraph.TrimEnd(' ', '\r');
                if (face.Font.Measure(p, size) <= width + Tolerance)
                {
                    result.Add(p);
                    continue;
                }

                int start = 0;
                while (start < p.Length)
                {
                    int lastBreak = -1;
                    int end = start;
                    while (end < p.Length)
                    {
                        if (face.Font.Measure(p.Substring(start, end - start + 1).TrimEnd(' '), size) > width + Tolerance) break;
                        if (p[end] == ' ') lastBreak = end;
                        end++;
                    }
                    if (end >= p.Length)
                    {
                        result.Add(p.Substring(start).TrimEnd(' '));
                        break;
                    }
                    int cut = lastBreak >= start ? lastBreak + 1 : NextSpace(p, end);
                    result.Add(p.Substring(start, cut - start).TrimEnd(' '));
                    start = cut;
                    while (start < p.Length && p[start] == ' ') start++;
                }
            }
            return result;
        }

        private static int NextSpace(string text, int from)
        {
            int space = text.IndexOf(' ', from);
            return space < 0 ? text.Length : space + 1;
        }
    }
}
