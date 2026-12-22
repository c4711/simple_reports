using System;
using System.Globalization;
using SimpleReports.PageModel;

namespace SimpleReports.Pdf.Writer
{
    /// <summary>
    /// The content stream of one page. The Page Model counts from the top, PDF from the bottom. Colour, font and line
    /// style are written only when they change (PW-F15). Shapes, dash patterns, corners and text decorations are the ones
    /// PDFsharp drew (PW-F12 to PW-F14, measured in doc/checks/WP31.1_baseline.md).
    /// </summary>
    internal sealed class PageContent
    {
        /// <summary>Distance of a Bézier curve's control points for a quarter circle, as a part of the radius.</summary>
        private const double Circle = 0.5522847498307936;

        private readonly PdfBuffer _content;
        private readonly Func<string, PdfFont> _font;
        private readonly Func<string, PdfImage> _image;
        private double _height;
        private bool _inText;
        private string _fontId = "", _fill = "", _stroke = "", _dash = "";
        private double _size, _lineWidth;
        private long _x, _y;

        /// <param name="font">The font of a Page Model font ID; asked for fonts that are really drawn.</param>
        /// <param name="image">The image of a Page Model image ID.</param>
        public PageContent(PdfBuffer content, Func<string, PdfFont> font, Func<string, PdfImage> image)
        {
            _content = content;
            _font = font;
            _image = image;
        }

        public void Write(Page page)
        {
            _content.Clear();
            _height = page.Height;
            _inText = false;
            _fontId = "";
            _fill = _stroke = "#000000";   // the state a page starts with
            _dash = "solid";
            _size = 0;
            _lineWidth = 1;
            foreach (PageItem item in page.Items)
            {
                switch (item)
                {
                    case TextItem text: Text(text); break;
                    case LineItem line: Line(line); break;
                    case RectItem rect: Box(rect); break;
                    case ImageItem image: Image(image); break;
                }
            }
            EndText();
        }

        // ------------------------------------------------------------------ text

        private void Text(TextItem text)
        {
            if (text.Text.Length == 0) return;

            // Font and colour come before the clip's "q", so they stay after its "Q".
            if (text.Clip != null) EndText();
            PdfFont font = _font(text.Font);
            if (text.Font != _fontId || text.Size != _size)
            {
                _content.Text("/F").Integer(font.Id).Text(" ").Number(text.Size).Text(" Tf\n");
                _fontId = text.Font;
                _size = text.Size;
            }
            Fill(text.Color);
            if (text.Clip != null) Clip(text.Clip);

            if (!_inText)
            {
                _content.Text("BT\n");
                _inText = true;
                _x = _y = 0;
            }
            // Relative to the line before: in a list the distances repeat, which makes the file smaller. Whole
            // thousandths, so rounding errors do not add up.
            long x = PdfBuffer.ToThousandths(text.X), y = PdfBuffer.ToThousandths(_height - text.Baseline);
            _content.Thousandths(x - _x).Text(" ").Thousandths(y - _y).Text(" Td\n");
            _x = x;
            _y = y;
            int width = font.Show(_content, text.Text);

            if (text.Underline) Decoration(text, font, width, font.Program.UnderlinePosition, font.Program.UnderlineThickness);
            if (text.Strike) Decoration(text, font, width, font.Program.StrikeoutPosition, font.Program.StrikeoutThickness);
            if (text.Clip != null)
            {
                EndText();
                _content.Text("Q\n");
            }
        }

        /// <summary>A filled bar in the text's colour; <paramref name="position"/> is its upper edge above the baseline.</summary>
        private void Decoration(TextItem text, PdfFont font, int width, int position, int thickness)
        {
            if (width <= 0 || thickness <= 0) return;
            EndText();
            double scale = text.Size / font.Program.UnitsPerEm;
            Rectangle(text.X, text.Baseline - position * scale, width * scale, thickness * scale);
            _content.Text(" f\n");
        }

        /// <summary>Lines, boxes and images are not allowed between BT and ET.</summary>
        private void EndText()
        {
            if (!_inText) return;
            _content.Text("ET\n");
            _inText = false;
        }

        // ------------------------------------------------------------------ lines and boxes

        private void Line(LineItem line)
        {
            EndText();
            Pen(line.Color, line.Width, line.Style);
            Point(line.X1, line.Y1).Text(" m ");
            Point(line.X2, line.Y2).Text(" l S\n");
        }

        private void Box(RectItem rect)
        {
            if (rect.Stroke == null && rect.Fill == null) return;
            EndText();
            if (rect.Fill != null) Fill(rect.Fill);
            if (rect.Stroke != null) Pen(rect.Stroke, rect.StrokeWidth, rect.StrokeStyle);
            if (rect.Radius > 0) Rounded(rect.X, rect.Y, rect.W, rect.H, rect.Radius);
            else Rectangle(rect.X, rect.Y, rect.W, rect.H);
            _content.Text(rect.Fill == null ? " S\n" : rect.Stroke == null ? " f\n" : " B\n");
        }

        /// <summary>Clockwise from the end of the upper edge: a dash pattern starts there.</summary>
        private void Rounded(double x, double y, double w, double h, double r)
        {
            double right = x + w, bottom = y + h, c = r * (1 - Circle);
            Point(right - r, y).Text(" m ");
            Curve(right - c, y, right, y + c, right, y + r);
            Point(right, bottom - r).Text(" l ");
            Curve(right, bottom - c, right - c, bottom, right - r, bottom);
            Point(x + r, bottom).Text(" l ");
            Curve(x + c, bottom, x, bottom - c, x, bottom - r);
            Point(x, y + r).Text(" l ");
            Curve(x, y + c, x + c, y, x + r, y);
            _content.Text("h");
        }

        private void Curve(double x1, double y1, double x2, double y2, double x3, double y3)
        {
            Point(x1, y1).Text(" ");
            Point(x2, y2).Text(" ");
            Point(x3, y3).Text(" c ");
        }

        private PdfBuffer Point(double x, double y) => _content.Number(x).Text(" ").Number(_height - y);

        private void Rectangle(double x, double y, double w, double h) =>
            Point(x, y + h).Text(" ").Number(w).Text(" ").Number(h).Text(" re");

        /// <summary>An image is one unit high and wide; the matrix gives it its size and place.</summary>
        private void Image(ImageItem item)
        {
            PdfImage image = _image(item.Image);
            if (item.W <= 0 || item.H <= 0) return;
            EndText();
            if (item.Clip != null) Clip(item.Clip);
            else _content.Text("q ");
            _content.Number(item.W).Text(" 0 0 ").Number(item.H).Text(" ");
            Point(item.X, item.Y + item.H).Text(" cm /I").Integer(image.Id).Text(" Do Q\n");
        }

        // ------------------------------------------------------------------ graphics state

        private void Clip(Rect clip)
        {
            _content.Text("q ");
            Rectangle(clip.X, clip.Y, clip.W, clip.H);
            _content.Text(" W n\n");
        }

        private void Fill(string color)
        {
            if (color == _fill) return;
            Color(color);
            _content.Text(" rg\n");
            _fill = color;
        }

        private void Pen(string color, double width, string style)
        {
            // A dash pattern is measured in line widths, so it changes with them. A hairline is always solid.
            if (width <= 0 || (style != "dash" && style != "dot")) style = "solid";
            if (style != _dash || (style != "solid" && width != _lineWidth))
            {
                _content.Text("[");
                if (style == "dash") _content.Number(3 * width).Text(" ");
                if (style != "solid") _content.Number(width);
                _content.Text("]0 d\n");
                _dash = style;
            }
            if (width != _lineWidth)
            {
                _content.Number(width).Text(" w\n");
                _lineWidth = width;
            }
            if (color != _stroke)
            {
                Color(color);
                _content.Text(" RG\n");
                _stroke = color;
            }
        }

        private void Color(string rgb)
        {
            int value = int.Parse(rgb.Substring(1, 6), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            _content.Number((value >> 16) / 255.0).Text(" ").Number(((value >> 8) & 0xFF) / 255.0).Text(" ").Number((value & 0xFF) / 255.0);
        }

        /// <summary>What later steps of WP31 add; the tests hold the list (ExpectedGaps).</summary>
        internal static NotSupportedException Gap(string what) => new NotSupportedException("The new PDF writer cannot do this yet: " + what + ".");
    }
}
