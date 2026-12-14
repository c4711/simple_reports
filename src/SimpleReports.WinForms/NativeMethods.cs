using System;
using System.Runtime.InteropServices;
using System.Text;

namespace SimpleReports.WinForms
{
    /// <summary>The GDI calls of AD16 (G1, G2): process-private fonts and text with explicit per-glyph advances.</summary>
    internal static class NativeMethods
    {
        public const uint FR_PRIVATE = 0x10;

        public const int LOGPIXELSX = 88;
        public const int LOGPIXELSY = 90;
        public const int PHYSICALOFFSETX = 112;
        public const int PHYSICALOFFSETY = 113;

        public const uint TA_LEFT = 0;
        public const uint TA_BASELINE = 24;
        public const int TRANSPARENT = 1;
        public const uint ETO_CLIPPED = 0x4;

        public const int FW_NORMAL = 400;
        public const int FW_BOLD = 700;
        public const uint DEFAULT_CHARSET = 1;
        public const uint OUT_TT_ONLY_PRECIS = 7;
        public const uint CLIP_DEFAULT_PRECIS = 0;
        public const uint ANTIALIASED_QUALITY = 4;
        public const uint CLEARTYPE_QUALITY = 5;
        public const uint DEFAULT_PITCH = 0;

        public const uint GDI_ERROR = 0xFFFFFFFF;
        public const uint BI_RGB = 0;
        public const uint DIB_RGB_COLORS = 0;

        /// <summary>'ttcf' in GetFontData's byte order: the whole font collection.</summary>
        public const uint TtcfTable = 0x66637474;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public uint bmiColors;
        }

        /// <summary>The active window of the calling thread's message queue, or zero.</summary>
        [DllImport("user32.dll", ExactSpelling = true)]
        public static extern IntPtr GetActiveWindow();

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        public static extern int AddFontResourceExW(string name, uint fl, IntPtr res);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        public static extern IntPtr CreateFontW(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline,
            uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitchAndFamily, string faceName);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DeleteObject(IntPtr obj);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        public static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        public static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        public static extern int SaveDC(IntPtr hdc);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool RestoreDC(IntPtr hdc, int savedDc);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        public static extern uint SetTextAlign(IntPtr hdc, uint align);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        public static extern int SetBkMode(IntPtr hdc, int mode);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        public static extern uint SetTextColor(IntPtr hdc, uint color);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ExtTextOutW(IntPtr hdc, int x, int y, uint options, ref RECT clip, string text, uint count, int[]? dx);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ExtTextOutW(IntPtr hdc, int x, int y, uint options, IntPtr clip, string text, uint count, int[]? dx);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        public static extern int GetDeviceCaps(IntPtr hdc, int index);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        public static extern uint GetFontData(IntPtr hdc, uint table, uint offset, byte[]? buffer, uint length);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        public static extern int GetTextFaceW(IntPtr hdc, int count, StringBuilder faceName);
    }
}
