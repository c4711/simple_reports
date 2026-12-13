using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace SimpleReports.WinForms
{
    /// <summary>
    /// Crisp Fluent-style vector icons drawn via GDI+ at any DPI (zero external resources or native binaries, B6).
    /// All bitmaps returned are owned by the caller and must be disposed.
    /// </summary>
    internal static class PreviewIcons
    {
        public static Bitmap Create(string kind, int size, Color color)
        {
            int s = Math.Max(12, size);
            var bmp = new Bitmap(s, s, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                float u = s / 16f;
                using (var pen = new Pen(color, Math.Max(1.2f, 1.35f * u)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                using (var brush = new SolidBrush(color))
                {
                    Draw(g, kind, u, pen, brush);
                }
            }
            return bmp;
        }

        private static void Draw(Graphics g, string kind, float u, Pen pen, Brush brush)
        {
            switch (kind)
            {
                case "print":
                    g.DrawRectangle(pen, 4.5f * u, 2f * u, 7f * u, 3.5f * u);
                    g.DrawRectangle(pen, 2f * u, 5.5f * u, 12f * u, 5.5f * u);
                    g.DrawRectangle(pen, 4.5f * u, 9f * u, 7f * u, 5f * u);
                    break;
                case "pdf":
                    g.DrawLines(pen, new[]
                    {
                        new PointF(3.5f * u, 2f * u),
                        new PointF(9.5f * u, 2f * u),
                        new PointF(12.5f * u, 5f * u),
                        new PointF(12.5f * u, 14f * u),
                        new PointF(3.5f * u, 14f * u),
                        new PointF(3.5f * u, 2f * u),
                    });
                    g.DrawLines(pen, new[]
                    {
                        new PointF(9.5f * u, 2f * u),
                        new PointF(9.5f * u, 5f * u),
                        new PointF(12.5f * u, 5f * u),
                    });
                    g.DrawLine(pen, 5.5f * u, 8.8f * u, 10.5f * u, 8.8f * u);
                    g.DrawLine(pen, 5.5f * u, 11.2f * u, 9f * u, 11.2f * u);
                    break;
                case "sidebar":
                    g.DrawRectangle(pen, 2f * u, 2.5f * u, 12f * u, 11f * u);
                    g.DrawLine(pen, 6f * u, 2.5f * u, 6f * u, 13.5f * u);
                    break;
                case "first":
                    g.DrawLine(pen, 4f * u, 3.5f * u, 4f * u, 12.5f * u);
                    g.DrawLines(pen, new[] { new PointF(11.5f * u, 3.5f * u), new PointF(6.5f * u, 8f * u), new PointF(11.5f * u, 12.5f * u) });
                    break;
                case "prev":
                    g.DrawLines(pen, new[] { new PointF(10.5f * u, 3.5f * u), new PointF(5.5f * u, 8f * u), new PointF(10.5f * u, 12.5f * u) });
                    break;
                case "next":
                    g.DrawLines(pen, new[] { new PointF(5.5f * u, 3.5f * u), new PointF(10.5f * u, 8f * u), new PointF(5.5f * u, 12.5f * u) });
                    break;
                case "last":
                    g.DrawLines(pen, new[] { new PointF(4.5f * u, 3.5f * u), new PointF(9.5f * u, 8f * u), new PointF(4.5f * u, 12.5f * u) });
                    g.DrawLine(pen, 12f * u, 3.5f * u, 12f * u, 12.5f * u);
                    break;
                case "zoomOut":
                    g.DrawLine(pen, 3.5f * u, 8f * u, 12.5f * u, 8f * u);
                    break;
                case "zoomIn":
                    g.DrawLine(pen, 3.5f * u, 8f * u, 12.5f * u, 8f * u);
                    g.DrawLine(pen, 8f * u, 3.5f * u, 8f * u, 12.5f * u);
                    break;
                case "fitWidth":
                    g.DrawRectangle(pen, 2f * u, 3f * u, 12f * u, 10f * u);
                    g.DrawLine(pen, 5f * u, 8f * u, 11f * u, 8f * u);
                    g.DrawLines(pen, new[] { new PointF(6.8f * u, 6.2f * u), new PointF(5f * u, 8f * u), new PointF(6.8f * u, 9.8f * u) });
                    g.DrawLines(pen, new[] { new PointF(9.2f * u, 6.2f * u), new PointF(11f * u, 8f * u), new PointF(9.2f * u, 9.8f * u) });
                    break;
                case "fitPage":
                    g.DrawRectangle(pen, 3.5f * u, 2f * u, 9f * u, 12f * u);
                    g.DrawLine(pen, 8f * u, 4.5f * u, 8f * u, 11.5f * u);
                    g.DrawLines(pen, new[] { new PointF(6.2f * u, 6.3f * u), new PointF(8f * u, 4.5f * u), new PointF(9.8f * u, 6.3f * u) });
                    g.DrawLines(pen, new[] { new PointF(6.2f * u, 9.7f * u), new PointF(8f * u, 11.5f * u), new PointF(9.8f * u, 9.7f * u) });
                    break;
                case "spread":
                    g.DrawRectangle(pen, 2f * u, 3f * u, 5f * u, 10f * u);
                    g.DrawRectangle(pen, 9f * u, 3f * u, 5f * u, 10f * u);
                    break;
                case "search":
                    g.DrawEllipse(pen, 2.5f * u, 2.5f * u, 8f * u, 8f * u);
                    g.DrawLine(pen, 9.5f * u, 9.5f * u, 13.5f * u, 13.5f * u);
                    break;
                case "up":
                    g.DrawLines(pen, new[] { new PointF(4f * u, 10f * u), new PointF(8f * u, 6f * u), new PointF(12f * u, 10f * u) });
                    break;
                case "down":
                    g.DrawLines(pen, new[] { new PointF(4f * u, 6f * u), new PointF(8f * u, 10f * u), new PointF(12f * u, 6f * u) });
                    break;
                case "close":
                    g.DrawLine(pen, 4.5f * u, 4.5f * u, 11.5f * u, 11.5f * u);
                    g.DrawLine(pen, 11.5f * u, 4.5f * u, 4.5f * u, 11.5f * u);
                    break;
                case "chevron":
                    g.FillPolygon(brush, new[] { new PointF(5f * u, 6.5f * u), new PointF(11f * u, 6.5f * u), new PointF(8f * u, 10.5f * u) });
                    break;
            }
        }
    }
}
