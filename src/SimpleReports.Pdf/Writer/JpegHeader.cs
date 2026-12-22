namespace SimpleReports.Pdf.Writer
{
    /// <summary>The size and colours of a JPEG file. The file itself goes into the PDF unchanged and is not decoded (PW-F30).</summary>
    internal sealed class JpegHeader
    {
        public JpegHeader(byte[] f)
        {
            for (int at = 2; ;)
            {
                while (at < f.Length && f[at] == 0xFF && at + 1 < f.Length && f[at + 1] == 0xFF) at++;   // fill bytes
                if (at + 4 > f.Length) throw ImageFormatException.Damaged("it ends too early");
                if (f[at] != 0xFF) throw ImageFormatException.Damaged("its header is not valid");
                int marker = f[at + 1], length = f[at + 2] << 8 | f[at + 3];
                if (length < 2) throw ImageFormatException.Damaged("its header is not valid");
                if (at + 2 + length > f.Length) throw ImageFormatException.Damaged("it ends too early");
                if (marker == 0xDA)
                {
                    if (Colors == 0) throw ImageFormatException.Damaged("its header is not valid");
                    return;
                }
                if (marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC)
                {
                    if (marker > 0xC2) throw new ImageFormatException("this kind of JPEG (lossless or arithmetic coding) is not supported.");
                    if (length < 8) throw ImageFormatException.Damaged("its header is not valid");
                    if (f[at + 4] != 8) throw new ImageFormatException("a JPEG with " + f[at + 4] + " bits per colour value is not supported.");
                    Height = f[at + 5] << 8 | f[at + 6];
                    Width = f[at + 7] << 8 | f[at + 8];
                    Colors = f[at + 9];
                    if (Width == 0 || Height == 0) throw ImageFormatException.Damaged("its size is not valid");
                    if (Colors == 4) throw new ImageFormatException("a JPEG in CMYK colours is not supported.");
                    if (Colors != 1 && Colors != 3) throw ImageFormatException.Damaged("its header is not valid");
                }
                at += 2 + length;
            }
        }

        public static bool Is(byte[] f) => f.Length >= 3 && f[0] == 0xFF && f[1] == 0xD8 && f[2] == 0xFF;

        public int Width { get; }
        public int Height { get; }
        public int Colors { get; }
    }
}
