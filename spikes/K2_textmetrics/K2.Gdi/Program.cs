using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

static class Program
{
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFontW(int h, int w, int esc, int orient, int weight, uint italic, uint underline, uint strike, uint charset, uint outPrec, uint clipPrec, uint quality, uint pitch, string face);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool GetCharWidth32W(IntPtr hdc, uint first, uint last, [Out] int[] widths);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool GetTextMetricsW(IntPtr hdc, out TEXTMETRIC tm);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct TEXTMETRIC { public int tmHeight, tmAscent, tmDescent, tmInternalLeading, tmExternalLeading, tmAveCharWidth, tmMaxCharWidth, tmWeight, tmOverhang, tmDigitizedAspectX, tmDigitizedAspectY; public char tmFirstChar, tmLastChar, tmDefaultChar, tmBreakChar; public byte tmItalic, tmUnderlined, tmStruckOut, tmPitchAndFamily, tmCharSet; }

    static void Main()
    {
        var inv = CultureInfo.InvariantCulture;
        IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
        Console.WriteLine("font\tbold\tsize\tres\tppem\ttmHeight\ttmAscent\ttmDescent\ttmIntLead\ttmExtLead\twidths32_255");
        foreach (var (face, bold) in new[] { ("Arial", false), ("Arial", true), ("Times New Roman", false), ("Microsoft Sans Serif", false) })
            foreach (int size in new[] { 7, 8, 9, 10, 11, 12, 14 })
                foreach (int res in new[] { 96, 300, 600, 1200, 1440 })
                {
                    int ppem = (int)Math.Round(size * res / 72.0, MidpointRounding.AwayFromZero);
                    IntPtr f = CreateFontW(-ppem, 0, 0, 0, bold ? 700 : 400, 0, 0, 0, 1, 0, 0, 0, 0, face);
                    IntPtr old = SelectObject(dc, f);
                    GetTextMetricsW(dc, out var tm);
                    var w = new int[224];
                    GetCharWidth32W(dc, 32, 255, w);
                    SelectObject(dc, old); DeleteObject(f);
                    Console.WriteLine(string.Join("\t", face, bold ? 1 : 0, size, res, ppem, tm.tmHeight, tm.tmAscent, tm.tmDescent, tm.tmInternalLeading, tm.tmExternalLeading, string.Join(",", w)));
                }
    }
}
