using System;
using System.Globalization;
using SimpleReports.PageModel;

namespace SimpleReports.Pdf.Writer
{
    /// <summary>
    /// The content stream of one page. The Page Model counts from the top, PDF from the bottom. Colour, font and line
    /// width are written only when they change (PW-F15).
    /// </summary>
    internal sealed class PageContent
    {
        private readonly PdfBuffer _content;
        private readonly Func<string, PdfFont> _font;
        private double _height;
        private bool _inText;
        private string _fontId = "", _fill = "", _stroke = "";
        private double _size, _lineWidth;
        private long _x, _y;

        /// <param name="font">The font of a Page Model font ID; asked for fonts that are really drawn.</param>
        public PageContent(PdfBuffer content, Func<string, PdfFont> font)
        {
            _content = content;
            _font = font;
        }

        public void Write(Page page)
        {
            _content.Clear();
            _height = page.Height;
            _inText = false;
            _fontId = "";
            _fill = _stroke = "#000000";   // the state a page starts with
            _size = 0;
            _lineWidth = 1;
            foreach (PageItem item in page.Items)
            {
                switch (item)
                {
                    case TextItem text: Text(text); break;
                    case LineItem line: Line(line); break;
                    default: throw Gap(item.GetType().Name);
                }
            }
            EndText();
        }

        private void Text(TextItem text)
        {
            if (text.Clip != null) throw Gap("clipped text");
            if (text.Underline || text.Strike) throw Gap("underline and strike-through");
            if (text.Text.Length == 0) return;
            if (!_inText)
            {
                _content.Text("BT\n");
                _inText = true;
                _x = _y = 0;
            }
            PdfFont font = _font(text.Font);
            if (text.Font != _fontId || text.Size != _size)
            {
                _content.Text("/F").Integer(font.Id).Text(" ").Number(text.Size).Text(" Tf\n");
                _fontId = text.Font;
                _size = text.Size;
            }
            if (text.Color != _fill)
            {
                Color(text.Color);
                _content.Text(" rg\n");
                _fill = text.Color;
            }
            // Relative to the line before: in a list the distances repeat, which makes the file smaller. Whole
            // thousandths, so rounding errors do not add up.
            long x = PdfBuffer.ToThousandths(text.X), y = PdfBuffer.ToThousandths(_height - text.Baseline);
            _content.Thousandths(x - _x).Text(" ").Thousandths(y - _y).Text(" Td\n");
            _x = x;
            _y = y;
            font.Show(_content, text.Text);
        }

        private void Line(LineItem line)
        {
            if (line.Style != "solid") throw Gap("dashed and dotted lines");
            EndText();
            if (line.Width != _lineWidth)
            {
                _content.Number(line.Width).Text(" w\n");
                _lineWidth = line.Width;
            }
            if (line.Color != _stroke)
            {
                Color(line.Color);
                _content.Text(" RG\n");
                _stroke = line.Color;
            }
            _content.Number(line.X1).Text(" ").Number(_height - line.Y1).Text(" m ").Number(line.X2).Text(" ").Number(_height - line.Y2).Text(" l S\n");
        }

        /// <summary>Lines and images are not allowed between BT and ET.</summary>
        private void EndText()
        {
            if (!_inText) return;
            _content.Text("ET\n");
            _inText = false;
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
