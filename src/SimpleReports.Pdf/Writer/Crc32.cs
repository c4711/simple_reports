namespace SimpleReports.Pdf.Writer
{
    /// <summary>The checksum of PNG chunks, eight bytes a step.</summary>
    internal static class Crc32
    {
        private static readonly uint[][] Tables = Create();

        public static uint Of(byte[] d, int at, int length)
        {
            uint[] t0 = Tables[0], t1 = Tables[1], t2 = Tables[2], t3 = Tables[3], t4 = Tables[4], t5 = Tables[5], t6 = Tables[6], t7 = Tables[7];
            uint c = 0xFFFFFFFF;
            int end = at + length;
            for (; at <= end - 8; at += 8)
            {
                c ^= (uint)(d[at] | d[at + 1] << 8 | d[at + 2] << 16 | d[at + 3] << 24);
                c = t7[c & 255] ^ t6[c >> 8 & 255] ^ t5[c >> 16 & 255] ^ t4[c >> 24] ^ t3[d[at + 4]] ^ t2[d[at + 5]] ^ t1[d[at + 6]] ^ t0[d[at + 7]];
            }
            for (; at < end; at++) c = t0[(c ^ d[at]) & 255] ^ c >> 8;
            return ~c;
        }

        private static uint[][] Create()
        {
            var tables = new uint[8][];
            for (int k = 0; k < 8; k++) tables[k] = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ c >> 1 : c >> 1;
                tables[0][i] = c;
            }
            for (int i = 0; i < 256; i++)
                for (int k = 1; k < 8; k++) tables[k][i] = tables[k - 1][i] >> 8 ^ tables[0][tables[k - 1][i] & 255];
            return tables;
        }
    }
}
