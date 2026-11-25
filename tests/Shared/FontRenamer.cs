using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SimpleReports.Tests
{
    /// <summary>
    /// Gives a TrueType font another family name for the tests (T-PDF-04, T-GDI-06): <paramref name="from"/> becomes
    /// <paramref name="to"/> in the family, full, PostScript and typographic names (name IDs 1, 4, 6, 16), in both
    /// spellings ("Liberation Serif" and "LiberationSerif"). Two different fonts can so share one family name.
    /// </summary>
    internal static class FontRenamer
    {
        public static byte[] Rename(byte[] font, string from, string to)
        {
            int tables = U16(font, 4);
            int entry = -1;
            for (int i = 0; i < tables; i++)
                if (Encoding.ASCII.GetString(font, 12 + 16 * i, 4) == "name") entry = 12 + 16 * i;
            if (entry < 0) throw new InvalidDataException("no name table");
            int n = U32(font, entry + 8);
            int count = U16(font, n + 2);
            int strings = n + U16(font, n + 4);

            var records = new List<(int[] Head, byte[] Text)>();
            for (int i = 0; i < count; i++)
            {
                int r = n + 6 + 12 * i;
                int platform = U16(font, r), nameId = U16(font, r + 6);
                byte[] text = new byte[U16(font, r + 8)];
                Array.Copy(font, strings + U16(font, r + 10), text, 0, text.Length);
                if (nameId == 1 || nameId == 4 || nameId == 6 || nameId == 16)
                {
                    Encoding encoding = platform == 1 ? Encoding.ASCII : Encoding.BigEndianUnicode;
                    string value = encoding.GetString(text).Replace(from, to).Replace(from.Replace(" ", ""), to.Replace(" ", ""));
                    text = encoding.GetBytes(value);
                }
                records.Add((new[] { platform, U16(font, r + 2), U16(font, r + 4), nameId }, text));
            }

            var table = new MemoryStream();
            Put16(table, 0);
            Put16(table, count);
            Put16(table, 6 + 12 * count);
            int at = 0;
            foreach (var record in records)
            {
                foreach (int v in record.Head) Put16(table, v);
                Put16(table, record.Text.Length);
                Put16(table, at);
                at += record.Text.Length;
            }
            foreach (var record in records) table.Write(record.Text, 0, record.Text.Length);

            int start = (font.Length + 3) & ~3;
            byte[] name = table.ToArray();
            var result = new byte[start + ((name.Length + 3) & ~3)];
            Array.Copy(font, result, font.Length);
            Array.Copy(name, 0, result, start, name.Length);
            Put32(result, entry + 8, start);
            Put32(result, entry + 12, name.Length);
            return result;
        }

        private static int U16(byte[] d, int p) => (d[p] << 8) | d[p + 1];

        private static int U32(byte[] d, int p) => (d[p] << 24) | (d[p + 1] << 16) | (d[p + 2] << 8) | d[p + 3];

        private static void Put16(Stream s, int v)
        {
            s.WriteByte((byte)(v >> 8));
            s.WriteByte((byte)v);
        }

        private static void Put32(byte[] d, int p, int v)
        {
            d[p] = (byte)(v >> 24);
            d[p + 1] = (byte)(v >> 16);
            d[p + 2] = (byte)(v >> 8);
            d[p + 3] = (byte)v;
        }
    }
}
