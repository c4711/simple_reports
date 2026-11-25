using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SimpleReports.Tests
{
    /// <summary>
    /// Builds a TrueType collection (TTC) from single fonts for the tests (T-FONT-01): the repository ships only TTF files,
    /// and Microsoft's collections may not be committed (spec §6).
    /// </summary>
    internal static class FontCollections
    {
        public static byte[] Build(params string[] paths)
        {
            List<byte[]> fonts = paths.Select(File.ReadAllBytes).ToList();
            int header = 12 + 4 * fonts.Count;
            var output = new MemoryStream();
            var offsets = new List<int>();
            output.Write(new byte[header], 0, header);
            foreach (byte[] font in fonts)
            {
                // Each face keeps its own copy of its tables; the table offsets move by where the face starts.
                int start = (int)output.Length;
                offsets.Add(start);
                var copy = (byte[])font.Clone();
                int tables = (copy[4] << 8) | copy[5];
                for (int i = 0; i < tables; i++)
                {
                    int entry = 12 + 16 * i + 8;
                    int offset = (copy[entry] << 24) | (copy[entry + 1] << 16) | (copy[entry + 2] << 8) | copy[entry + 3];
                    Put(copy, entry, offset + start);
                }
                output.Write(copy, 0, copy.Length);
                while (output.Length % 4 != 0) output.WriteByte(0);
            }
            byte[] result = output.ToArray();
            result[0] = (byte)'t'; result[1] = (byte)'t'; result[2] = (byte)'c'; result[3] = (byte)'f';
            Put(result, 4, 0x00010000);
            Put(result, 8, fonts.Count);
            for (int i = 0; i < offsets.Count; i++) Put(result, 12 + 4 * i, offsets[i]);
            return result;
        }

        private static void Put(byte[] data, int at, int value)
        {
            data[at] = (byte)(value >> 24);
            data[at + 1] = (byte)(value >> 16);
            data[at + 2] = (byte)(value >> 8);
            data[at + 3] = (byte)value;
        }
    }
}
