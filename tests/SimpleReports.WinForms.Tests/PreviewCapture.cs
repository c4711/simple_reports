using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Runtime.InteropServices;
using System.Text;
using SimpleReports.PageModel;

namespace SimpleReports.WinForms.Tests
{
    /// <summary>
    /// T-GDI-07: the preview pages exactly as <c>PrintPreviewDialog</c> gets them, a <see cref="PreviewPrintController"/>
    /// recording the document's drawing into one metafile per page, and the records in them.
    /// </summary>
    internal static class PreviewCapture
    {
        /// <summary>One <c>EMR_EXTTEXTOUTW</c>: reference point and per-glyph advances in the metafile's device units.</summary>
        public sealed class TextRecord
        {
            public int X;
            public int Y;
            public string Text = "";
            public int[] Dx = new int[0];
        }

        public static PreviewPageInfo[] Capture(PageModelDocument model, string printer)
        {
            using (var document = new PageModelPrintDocument(model))
            {
                document.PrinterSettings.PrinterName = printer;
                var controller = new PreviewPrintController();
                document.PrintController = controller;
                document.Print();
                return controller.GetPreviewPageInfo();
            }
        }

        /// <summary>The text records of a preview page, in drawing order.</summary>
        public static List<TextRecord> TextRecords(Metafile metafile)
        {
            var records = new List<TextRecord>();
            using (var bitmap = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.EnumerateMetafile(metafile, new Point(0, 0), (type, flags, size, data, callback) =>
                {
                    if (type == EmfPlusRecordType.EmfExtTextOutW && data != IntPtr.Zero)
                    {
                        var bytes = new byte[size];
                        Marshal.Copy(data, bytes, 0, size);
                        records.Add(Parse(bytes));
                    }
                    return true;
                });
            }
            return records;
        }

        /// <summary>The number of records of one type in a preview page.</summary>
        public static int Count(Metafile metafile, EmfPlusRecordType type)
        {
            int count = 0;
            using (var bitmap = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.EnumerateMetafile(metafile, new Point(0, 0), (t, flags, size, data, callback) =>
                {
                    if (t == type) count++;
                    return true;
                });
            }
            return count;
        }

        /// <summary>
        /// EMR_EXTTEXTOUTW without its 8-byte header: rclBounds (16), iGraphicsMode, exScale, eyScale (12), then EMRTEXT:
        /// ptlReference (8), nChars, offString, options (12), rcl (16), offDx (4). The offsets count from the record start.
        /// </summary>
        private static TextRecord Parse(byte[] d)
        {
            const int Text = 28;
            int count = BitConverter.ToInt32(d, Text + 8);
            int offString = BitConverter.ToInt32(d, Text + 12) - 8;
            int offDx = BitConverter.ToInt32(d, Text + 36) - 8;
            var dx = new int[count];
            for (int i = 0; i < count; i++) dx[i] = BitConverter.ToInt32(d, offDx + 4 * i);
            return new TextRecord
            {
                X = BitConverter.ToInt32(d, Text),
                Y = BitConverter.ToInt32(d, Text + 4),
                Text = Encoding.Unicode.GetString(d, offString, 2 * count),
                Dx = dx,
            };
        }

        /// <summary>A preview page drawn into a bitmap at <paramref name="dpi"/>, as the preview control shows it.</summary>
        public static Bitmap Rasterize(PreviewPageInfo page, int dpi)
        {
            Size size = page.PhysicalSize;   // 1/100 inch
            var bitmap = new Bitmap(size.Width * dpi / 100, size.Height * dpi / 100, PixelFormat.Format24bppRgb);
            bitmap.SetResolution(dpi, dpi);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.White);
                g.DrawImage(page.Image, 0, 0, bitmap.Width, bitmap.Height);
            }
            return bitmap;
        }
    }
}
