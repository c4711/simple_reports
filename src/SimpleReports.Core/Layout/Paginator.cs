using System;
using System.Collections.Generic;
using System.Linq;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Engine;
using SimpleReports.Expressions;
using SimpleReports.Fonts;
using SimpleReports.PageModel;

namespace SimpleReports.Layout
{
    /// <summary>
    /// Places section instances on pages and produces the Page Model (architecture §8.3, §8.4).
    /// Phase 0b spike scope: fixed-height sections, single-line text, page header and footer on
    /// every page, report header before the first page header, placeholders for the page count.
    /// Growing elements, keepTogether and the other AD19/AD31 rules come with WP8.
    /// </summary>
    internal sealed class Paginator
    {
        private readonly ReportDefinition _definition;
        private readonly ReportRun _run;
        private readonly FontResolver _fonts;
        private readonly DiagnosticBag _diagnostics;

        private readonly List<FontEntry> _fontEntries = new List<FontEntry>();
        private readonly Dictionary<string, FontEntry> _fontByPath = new Dictionary<string, FontEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<TextStyle, FontFace?> _faceByStyle = new Dictionary<TextStyle, FontFace?>();

        private readonly List<PageBuilder> _pages = new List<PageBuilder>();
        private PageBuilder? _page;
        private double _cursor;
        private bool _pageHeaderPending;
        private int _lastRow = -1;
        private bool _failed;

        public Paginator(ReportDefinition definition, ReportRun run, FontResolver fonts, DiagnosticBag diagnostics)
        {
            _definition = definition;
            _run = run;
            _fonts = fonts;
            _diagnostics = diagnostics;
        }

        private PageSetup Setup => _definition.Page;

        private double FooterTop =>
            Setup.Height - Setup.MarginBottom - Sections(SectionKind.PageFooter).Sum(s => s.Height);

        private IEnumerable<SectionDefinition> Sections(SectionKind kind) =>
            _definition.Sections.Where(s => s.Kind == kind && !s.Suppress);

        public PageModelDocument? Layout(IReadOnlyList<SectionInstance> instances)
        {
            foreach (SectionInstance instance in instances)
            {
                if (instance.Section.Suppress) continue;
                if (_page == null) StartPage();

                if (_pageHeaderPending && instance.Section.Kind != SectionKind.ReportHeader) PlacePageHeader(instance.Row);

                bool pageHasBody = _cursor > _page!.BodyTop + 0.001;
                if (_cursor + instance.Section.Height > FooterTop + 0.001 && pageHasBody)
                {
                    FinishPage();
                    StartPage();
                    if (instance.Section.Kind != SectionKind.ReportHeader) PlacePageHeader(instance.Row);
                }

                Place(instance.Section, instance.Row, _cursor);
                _cursor += instance.Section.Height;
                if (instance.Row >= 0) _lastRow = instance.Row;
            }

            if (_page == null) StartPage();
            if (_pageHeaderPending) PlacePageHeader(_lastRow);
            FinishPage();

            ResolvePlaceholders();
            if (_failed) return null;

            var pages = _pages.Select((p, i) => new Page(i + 1, i + 1, Setup.Width, Setup.Height, Setup.Landscape, p.Items.Select(x => x!).ToArray())).ToArray();
            return new PageModelDocument(_definition.Name, _fontEntries.ToArray(), pages);
        }

        private void StartPage()
        {
            _page = new PageBuilder(_pages.Count + 1);
            _pages.Add(_page);
            _cursor = Setup.MarginTop;
            _page.BodyTop = _cursor;
            _pageHeaderPending = true;
        }

        private void PlacePageHeader(int row)
        {
            _pageHeaderPending = false;
            foreach (SectionDefinition s in Sections(SectionKind.PageHeader))
            {
                Place(s, row, _cursor);
                _cursor += s.Height;
            }
            _page!.BodyTop = _cursor;
        }

        private void FinishPage()
        {
            double y = FooterTop;
            foreach (SectionDefinition s in Sections(SectionKind.PageFooter))
            {
                Place(s, _lastRow, y);
                y += s.Height;
            }
            _page = null;
        }

        // ------------------------------------------------------------------ elements

        private void Place(SectionDefinition section, int row, double top)
        {
            PageBuilder page = _page!;
            double left = Setup.MarginLeft;
            foreach (ReportElement element in section.Elements)
            {
                string source = "section:" + section.Name + "/elem:" + (element.Name ?? ElementName(element));
                switch (element)
                {
                    case TextElement text:
                        AddText(page.Items, text, text.Text, left, top, source);
                        break;

                    case FieldElement field:
                        {
                            CompiledField compiled = _run.Fields[field];
                            if (compiled.UsesTotalPageCount)
                            {
                                // Page-count phase (architecture §8.4): filled in once the total is known.
                                page.Placeholders.Add(new Placeholder(page.Items.Count, field, row, left, top, source));
                                page.Items.Add(null);
                            }
                            else
                            {
                                string? value = Evaluate(field, compiled, row, page.Number, 0);
                                if (value != null) AddText(page.Items, field, value, left, top, source);
                            }
                            break;
                        }

                    case LineElement line:
                        page.Items.Add(new LineItem(
                            Points.Round(left + line.X1), Points.Round(top + line.Y1), Points.Round(left + line.X2), Points.Round(top + line.Y2),
                            line.Width, line.Color, line.Style.ToString().ToLowerInvariant(), source));
                        break;
                }
            }
        }

        private static string ElementName(ReportElement element)
        {
            switch (element)
            {
                case FieldElement f: return f.Value.Text;
                case TextElement _: return "Text";
                default: return element.GetType().Name.Replace("Element", "");
            }
        }

        private string? Evaluate(FieldElement field, CompiledField compiled, int row, int pageNumber, int totalPages)
        {
            var context = new EvalContext
            {
                Row = row >= 0 && row < _run.Rows.Count ? _run.Rows[row] : NullRow(),
                RecordNumber = row + 1,
                PageNumber = pageNumber,
                TotalPageCount = totalPages,
                Now = _run.Now,
            };
            if (!_run.TryEvaluate(compiled.Evaluator, context, out Value value))
            {
                _failed = true;
                return null;
            }
            return _run.Semantics.Formatter.Format(value, field.Format);
        }

        private Value[]? _nullRow;

        /// <summary>The row for sections printed without a record (report header and footer of an empty report).</summary>
        private Value[] NullRow() => _nullRow ?? (_nullRow = new Value[_run.ColumnCount]);

        private void ResolvePlaceholders()
        {
            int total = _pages.Count;
            foreach (PageBuilder page in _pages)
                foreach (Placeholder p in page.Placeholders)
                {
                    string? value = Evaluate(p.Field, _run.Fields[p.Field], p.Row, page.Number, total);
                    if (value == null) continue;
                    var items = new List<PageItem?>();
                    AddText(items, p.Field, value, p.Left, p.Top, p.Source);
                    page.Items[p.Index] = items.Count > 0 ? items[0] : null;
                }
            foreach (PageBuilder page in _pages) page.Items.RemoveAll(i => i == null);
        }

        /// <summary>Single-line text (no wrapping in the spike), aligned in its box, clipped to the box when it overflows.</summary>
        private void AddText(List<PageItem?> items, TextBoxElement element, string text, double left, double top, string source)
        {
            text = text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
            if (text.Length == 0) return;

            TextStyle style = element.Style;
            FontFace? face = Face(style, element.Location);
            if (face == null)
            {
                _failed = true;
                return;
            }

            double width = face.Font.Measure(text, style.Size);
            (double ascent, double lineHeight) = face.Font.LineMetrics(style.Size);
            double boxX = left + element.X, boxY = top + element.Y;
            double x = boxX;
            if (style.Align == TextAlign.Right) x = boxX + element.W - width;
            else if (style.Align == TextAlign.Center) x = boxX + (element.W - width) / 2;

            Rect? clip = null;
            if (width > element.W + 0.005 || lineHeight > element.H + 0.005)
                clip = new Rect(Points.Round(boxX), Points.Round(boxY), element.W, element.H);

            items.Add(new TextItem(Points.Round(x), Points.Round(boxY + ascent), FontId(face), style.Size, style.Color, text,
                Points.Round(width), false, clip, source));
        }

        private FontFace? Face(TextStyle style, SourceLocation location)
        {
            if (!_faceByStyle.TryGetValue(style, out FontFace? face))
            {
                face = _fonts.Resolve(style.Font, style.Bold, style.Italic, location, _diagnostics);
                _faceByStyle.Add(style, face);
            }
            return face;
        }

        private string FontId(FontFace face)
        {
            if (!_fontByPath.TryGetValue(face.Path, out FontEntry? entry))
            {
                entry = new FontEntry("f" + (_fontEntries.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    face.Family, face.Bold, face.Italic, face.Path, face.Hash);
                _fontEntries.Add(entry);
                _fontByPath.Add(face.Path, entry);
            }
            return entry!.Id;
        }

        private sealed class PageBuilder
        {
            public PageBuilder(int number) { Number = number; }

            public int Number { get; }
            public double BodyTop { get; set; }
            public List<PageItem?> Items { get; } = new List<PageItem?>();
            public List<Placeholder> Placeholders { get; } = new List<Placeholder>();
        }

        private sealed class Placeholder
        {
            public Placeholder(int index, FieldElement field, int row, double left, double top, string source)
            {
                Index = index;
                Field = field;
                Row = row;
                Left = left;
                Top = top;
                Source = source;
            }

            public int Index { get; }
            public FieldElement Field { get; }
            public int Row { get; }
            public double Left { get; }
            public double Top { get; }
            public string Source { get; }
        }
    }
}
