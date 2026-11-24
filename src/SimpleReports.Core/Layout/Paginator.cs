using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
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
    /// Phase 0b scope: whole sections move to the next page (no splitting, AD19 comes with WP8);
    /// text wraps at word boundaries; growing elements grow their section; conditional suppress,
    /// suppress if blank / duplicated, new page before/after, keep group together, repeated group
    /// headers, print at bottom of page, page number reset, page-count placeholders.
    /// WP7: each section is evaluated on its own row set (the main report's or a subreport instance's); the section
    /// properties come resolved from the band processor unless they depend on the page; subreports are laid out in
    /// place inside their box and grow their section (splitting across pages comes with WP8); conditional color, bold
    /// and italic of text and color of lines.
    /// </summary>
    internal sealed class Paginator
    {
        private const double Epsilon = 0.001;
        private static readonly Regex ColorPattern = new Regex(@"\A#[0-9A-Fa-f]{6}\z", RegexOptions.CultureInvariant);

        private readonly ReportDefinition _definition;
        private readonly ReportRun _run;
        private readonly Records _main;
        private readonly FontResolver _fonts;
        private readonly DiagnosticBag _diagnostics;

        private readonly List<FontEntry> _fontEntries = new List<FontEntry>();
        private readonly Dictionary<string, FontEntry> _fontByPath = new Dictionary<string, FontEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<TextStyle, FontFace?> _faceByStyle = new Dictionary<TextStyle, FontFace?>();
        private readonly Dictionary<(TextStyle, string, bool, bool), TextStyle> _derivedStyles = new Dictionary<(TextStyle, string, bool, bool), TextStyle>();
        private readonly Dictionary<ReportElement, string> _lastValue = new Dictionary<ReportElement, string>();

        private readonly List<PageBuilder> _pages = new List<PageBuilder>();
        private PageBuilder? _page;
        private double _cursor;
        private bool _pageHeaderPending;
        private bool _breakPending;
        private bool _resetPending;
        private int _lastRow = -1;
        private bool _failed;

        /// <summary>Open group instances (by level): the index of their first header instance, for repeated headers.</summary>
        private readonly Dictionary<int, int> _openGroups = new Dictionary<int, int>();

        /// <summary>
        /// Group levels whose header was cut at the bottom of the current page (S3): the header continues on the next page,
        /// so it is not repeated there. A header that fit completely is repeated when its group continues.
        /// </summary>
        private readonly HashSet<int> _headerCut = new HashSet<int>();

        private IReadOnlyList<SectionInstance> _instances = Array.Empty<SectionInstance>();

        public Paginator(ReportDefinition definition, ReportRun run, FontResolver fonts, DiagnosticBag diagnostics)
        {
            _definition = definition;
            _run = run;
            _main = run.Main;
            _fonts = fonts;
            _diagnostics = diagnostics;
        }

        private PageSetup Setup => _definition.Page;

        private double FooterTop =>
            Setup.Height - Setup.MarginBottom - Sections(SectionKind.PageFooter).Sum(s => s.Height);

        private double EmptyBodyHeight =>
            FooterTop - Setup.MarginTop - Sections(SectionKind.PageHeader).Sum(s => s.Height);

        private IEnumerable<SectionDefinition> Sections(SectionKind kind) =>
            _definition.Sections.Where(s => s.Kind == kind && !s.Suppress);

        private bool PageHasBody => _page != null && _cursor > _page.BodyTop + Epsilon;

        public PageModelDocument? Layout(IReadOnlyList<SectionInstance> instances)
        {
            _instances = instances;
            for (int index = 0; index < instances.Count; index++)
            {
                SectionInstance instance = instances[index];
                SectionDefinition section = instance.Section;
                TrackGroups(instance, index);
                if (_page == null) StartPage();

                // AD31: keep group together - the whole group instance moves to a new page if it fits there.
                // Checked at the group's first header instance, also when that header is suppressed (S3).
                if (instance.FirstOfGroup && GroupKeepTogether(instance) && PageHasBody)
                {
                    double groupHeight = MeasureRange(index, instance.GroupEnd);
                    if (_cursor + groupHeight > FooterTop + Epsilon && groupHeight <= EmptyBodyHeight + Epsilon)
                        NewPage(instance.Row, index);
                }

                EvalContext context = Context(instance);
                if (Flag(instance, SectionFlag.Suppress, context)) continue;

                PreparedSection prepared = Prepare(instance);
                if (Flag(instance, SectionFlag.SuppressBlank, context) && prepared.IsBlank) continue;

                if (_breakPending && section.Kind != SectionKind.ReportHeader)
                {
                    NewPage(instance.Row, index);
                    context = Context(instance);
                    prepared = Prepare(instance);
                }

                if (_pageHeaderPending && section.Kind != SectionKind.ReportHeader) PlacePageHeader(instance.Row);

                if (Flag(instance, SectionFlag.NewPageBefore, context) && PageHasBody)
                {
                    NewPage(instance.Row, index);
                    prepared = Prepare(instance);
                }

                if (Flag(instance, SectionFlag.PrintAtBottomOfPage, context))
                {
                    index = PlaceAtBottom(index);
                    continue;
                }

                bool cut = false, split = false;
                if (_cursor + prepared.Height > FooterTop + Epsilon && PageHasBody)
                {
                    double c = FooterTop - _cursor;
                    if (Flag(instance, SectionFlag.KeepTogether, context))
                    {
                        NewPage(instance.Row, index);
                        prepared = Prepare(instance);
                    }
                    else if (prepared.ContentBottom <= c + Epsilon)
                    {
                        // AD19 (K4, S3): the section is cut at the body bottom; all its elements are above the cut, so only
                        // empty space continues and the next section starts on a new page.
                        cut = true;
                    }
                    else
                    {
                        // AD19 rule 3 (S3, open detail settled on the host reports): elements above the cut print here; elements
                        // below it move to the next page and keep their offset from the cut. If an element straddles the cut, the
                        // whole section moves, aligned so that its highest element starts at the top of the body.
                        // An element straddling the cut takes the whole section with it (S3: R4 and R5 page breaks).
                        var extents = prepared.Extents.ToList();
                        bool straddles = extents.Any(e => e.Top < c - Epsilon && e.Bottom > c + Epsilon);
                        double shift = straddles ? Math.Min(c, extents.Min(e => e.Top)) : c;
                        Func<double, double, bool> stays = (top, bottom) => !straddles && bottom <= c + Epsilon;
                        Place(prepared, _cursor, stays);
                        NewPage(instance.Row, index);
                        prepared = Prepare(instance);   // page-dependent values and duplicates restart on the new page
                        Place(prepared, _cursor - shift, (top, bottom) => !stays(top, bottom));
                        _cursor += prepared.Height - shift;
                        split = true;
                    }
                }

                if (!split)
                {
                    Place(prepared, _cursor);
                    _cursor = cut ? FooterTop : _cursor + prepared.Height;
                }
                if (cut && section.Kind == SectionKind.GroupHeader) _headerCut.Add(instance.Level);
                if (instance.Row >= 0) _lastRow = instance.Row;
                AfterPlaced(instance, context);
            }

            if (_page == null) StartPage();
            if (_pageHeaderPending) PlacePageHeader(_lastRow);
            FinishPage();

            ResolvePlaceholders();
            if (_failed) return null;

            var pages = _pages.Select(p => new Page(p.Number, p.LogicalNumber, Setup.Width, Setup.Height, Setup.Landscape, p.Items.Select(x => x!).ToArray())).ToArray();
            return new PageModelDocument(_definition.Name, _fontEntries.ToArray(), pages);
        }

        /// <summary>A section property: as the band processor resolved it, or evaluated now when it depends on the page.</summary>
        private bool Flag(SectionInstance instance, SectionFlag flag, EvalContext? context = null) =>
            instance.Resolved(flag) ?? instance.Records.Flag(instance.Section, flag, context ?? Context(instance));

        private void AfterPlaced(SectionInstance instance, EvalContext context)
        {
            if (Flag(instance, SectionFlag.NewPageAfter, context)) _breakPending = true;
            if (Flag(instance, SectionFlag.ResetPageNumberAfter, context)) _resetPending = true;
        }

        /// <summary>
        /// Places a run of consecutive "print at bottom of page" sections (AD31) so that the last one ends at the
        /// page-body bottom; the next content starts on a new page. Returns the index of the last instance handled.
        /// </summary>
        private int PlaceAtBottom(int first)
        {
            var run = new List<(SectionInstance Instance, PreparedSection Prepared, EvalContext Context)>();
            int index = first;
            for (; index < _instances.Count; index++)
            {
                SectionInstance instance = _instances[index];
                EvalContext context = Context(instance);
                if (!Flag(instance, SectionFlag.PrintAtBottomOfPage, context)) break;
                if (index > first) TrackGroups(instance, index);
                if (Flag(instance, SectionFlag.Suppress, context)) continue;
                PreparedSection prepared = Prepare(instance);
                if (Flag(instance, SectionFlag.SuppressBlank, context) && prepared.IsBlank) continue;
                run.Add((instance, prepared, context));
            }

            double height = run.Sum(r => r.Prepared.Height);
            if (_cursor + height > FooterTop + Epsilon && PageHasBody) NewPage(run.Count > 0 ? run[0].Instance.Row : _lastRow, first);
            double y = Math.Max(_cursor, FooterTop - height);
            foreach (var r in run)
            {
                Place(r.Prepared, y);
                y += r.Prepared.Height;
                if (r.Instance.Row >= 0) _lastRow = r.Instance.Row;
                AfterPlaced(r.Instance, r.Context);
            }
            _cursor = Math.Max(_cursor, y);
            if (run.Count > 0) _breakPending = true;
            return index - 1;
        }

        /// <summary>"Keep Group Together" (AD31) of the group the first header instance opens.</summary>
        private bool GroupKeepTogether(SectionInstance first) =>
            first.Level >= 0 && first.Level < _definition.Groups.Count && _definition.Groups[first.Level].KeepTogether;

        /// <summary>Height of the section instances first..last as they would print now (suppressed ones excluded).</summary>
        private double MeasureRange(int first, int last)
        {
            double height = 0;
            var saved = new Dictionary<ReportElement, string>(_lastValue);
            for (int i = first; i <= last && i < _instances.Count; i++)
            {
                SectionInstance instance = _instances[i];
                EvalContext context = Context(instance);
                if (Flag(instance, SectionFlag.Suppress, context)) continue;
                PreparedSection prepared = Prepare(instance);
                if (Flag(instance, SectionFlag.SuppressBlank, context) && prepared.IsBlank) continue;
                prepared.Commit(_lastValue);
                height += prepared.Height;
            }
            _lastValue.Clear();
            foreach (var kv in saved) _lastValue[kv.Key] = kv.Value;
            return height;
        }

        private void TrackGroups(SectionInstance instance, int index)
        {
            if (instance.Section.Kind == SectionKind.GroupHeader && instance.FirstOfGroup)
            {
                _openGroups[instance.Level] = index;
                foreach (int deeper in _openGroups.Keys.Where(l => l > instance.Level).ToList()) _openGroups.Remove(deeper);
            }
            else if (instance.Section.Kind == SectionKind.GroupFooter)
            {
                foreach (int level in _openGroups.Keys.Where(l => l >= instance.Level).ToList()) _openGroups.Remove(level);
            }
        }

        // ------------------------------------------------------------------ pages

        private void NewPage(int row, int nextIndex)
        {
            FinishPage();
            StartPage();
            PlacePageHeader(row);

            // Repeat the headers of open groups (outer first), unless the next instance starts that group itself.
            foreach (int level in _openGroups.Keys.OrderBy(l => l))
            {
                int first = _openGroups[level];
                if (_headerCut.Contains(level)) continue;
                if (first >= nextIndex) continue;
                for (int i = first; i < _instances.Count; i++)
                {
                    SectionInstance h = _instances[i];
                    if (h.Section.Kind != SectionKind.GroupHeader || h.Level != level || (i > first && h.FirstOfGroup)) break;
                    if (!h.Section.Options.RepeatOnNewPage) continue;
                    EvalContext context = Context(h);
                    if (Flag(h, SectionFlag.Suppress, context)) continue;
                    PreparedSection prepared = Prepare(h);
                    if (Flag(h, SectionFlag.SuppressBlank, context) && prepared.IsBlank) continue;
                    Place(prepared, _cursor);
                    _cursor += prepared.Height;
                }
            }
            _page!.BodyTop = _cursor;
            _headerCut.Clear();
        }

        private void StartPage()
        {
            int logical = 1, segment = 0;
            if (_pages.Count > 0)
            {
                PageBuilder previous = _pages[_pages.Count - 1];
                logical = _resetPending ? 1 : previous.LogicalNumber + 1;
                segment = _resetPending ? previous.Segment + 1 : previous.Segment;
            }
            _resetPending = false;
            _breakPending = false;
            _lastValue.Clear();   // S3: Crystal prints a duplicated value again at the top of a new page
            _page = new PageBuilder(_pages.Count + 1, logical, segment);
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
                if (_main.IsTrue(s.Options.Conditionals.Get("suppress"), Context(_main, row))) continue;
                PreparedSection prepared = Prepare(s, _main, row);
                Place(prepared, _cursor);
                _cursor += s.Height;
            }
            _page!.BodyTop = _cursor;
        }

        private void FinishPage()
        {
            if (_page == null) return;
            double y = FooterTop;
            foreach (SectionDefinition s in Sections(SectionKind.PageFooter))
            {
                if (_main.IsTrue(s.Options.Conditionals.Get("suppress"), Context(_main, _lastRow))) continue;
                Place(Prepare(s, _main, _lastRow), y);
                y += s.Height;
            }
            _page = null;
        }

        private EvalContext Context(SectionInstance instance) => Context(instance.Records, instance.Row);

        private EvalContext Context(Records records, int row) => records.Context(row, _page?.LogicalNumber ?? 1, 0);

        // ------------------------------------------------------------------ sections and elements

        private PreparedSection Prepare(SectionInstance instance) => Prepare(instance.Section, instance.Records, instance.Row);

        private PreparedSection Prepare(SectionDefinition section, Records records, int row)
        {
            var prepared = new PreparedSection(section);
            EvalContext context = Context(records, row);
            CompiledReport report = records.Report;
            double growth = 0;
            foreach (ReportElement element in section.Elements)
            {
                if (element.Options.Suppress || records.IsTrue(element.Options.Conditionals.Get("suppress"), context)) continue;
                string source = Source(records, section, element);
                switch (element)
                {
                    case TextElement text:
                        growth = Math.Max(growth, PrepareText(prepared, text, Style(text, records, context), text.Text, source));
                        break;

                    case FieldElement field:
                        {
                            CompiledField compiled = report.Fields[field];
                            TextStyle style = Style(field, records, context);
                            if (compiled.UsesTotalPageCount)
                            {
                                // Page-count phase (architecture §8.4): filled in once the total is known.
                                prepared.Placeholders.Add(new Placeholder(field, style, records, row, source));
                                prepared.HasContent = true;
                                break;
                            }
                            if (!report.TryEvaluate(compiled.Evaluator, context, out Value value))
                            {
                                _failed = true;
                                break;
                            }
                            string text = value.IsNull && field.NullText != null ? field.NullText : report.Semantics.Formatter.Format(value, field.Format);
                            // S3: Crystal applies "suppress if duplicated" in the details; in group footers it printed every value.
                            if (field.Options.SuppressIfDuplicated && section.Kind == SectionKind.Details)
                            {
                                bool duplicate = _lastValue.TryGetValue(field, out string? last) && last == text;
                                prepared.Duplicates[field] = text;
                                if (duplicate) break;
                            }
                            // S3: a left-aligned or centred number keeps the place of its minus sign free (dx = width of "-",
                            // half of it when centred, in all S3 reports).
                            bool reserveSign = value.IsNumeric && style.Align != TextAlign.Right && !text.StartsWith("-", StringComparison.Ordinal);
                            growth = Math.Max(growth, PrepareText(prepared, field, style, text, source, reserveSign));
                            break;
                        }

                    case LineElement line:
                        {
                            string color = Color(line.Options.Conditionals.Get("color"), line.Color, records, context);
                            prepared.Lines.Add(new PreparedLine(line.X1, line.Y1, line.X2, line.Y2, line.Width, color, line.Style, source));
                            prepared.ContentBottom = Math.Max(prepared.ContentBottom, Math.Max(line.Y1, line.Y2));
                            break;
                        }

                    case SubreportElement subreport:
                        growth = Math.Max(growth, PrepareSubreport(prepared, subreport, records, row));
                        break;
                }
            }
            prepared.Height = section.Height + growth;
            return prepared;
        }

        private static string Source(Records records, SectionDefinition section, ReportElement element)
        {
            string source = "section:" + section.Name + "/elem:" + (element.Name ?? ElementName(element));
            return records.Report.Definition.IsSubreport ? "subreport:" + records.Report.Definition.Name + "/" + source : source;
        }

        /// <summary>
        /// Lays out a subreport instance in place (spec §3.7): its sections one below the other inside the element's box,
        /// starting at the box's top. A blank instance with "suppress blank subreport" prints nothing. Returns how much it
        /// grows the parent section. The instance does not split across pages yet (AD19 rule 1 comes with WP8): a
        /// section with a subreport moves to the next page as a whole, like any section.
        /// </summary>
        private double PrepareSubreport(PreparedSection prepared, SubreportElement element, Records records, int row)
        {
            if (!records.Report.Subreports.TryGetValue(element, out CompiledSubreport? compiled)) return 0;
            SubreportInstance? instance = _run.Instance(compiled!, records, row);
            if (instance == null)
            {
                _failed = true;
                return 0;
            }
            if (instance.IsBlank && element.SuppressBlank) return 0;

            double y = 0;
            foreach (SectionInstance section in instance.Sections)
            {
                EvalContext context = Context(section);
                if (Flag(section, SectionFlag.Suppress, context)) continue;
                PreparedSection inner = Prepare(section);
                if (Flag(section, SectionFlag.SuppressBlank, context) && inner.IsBlank) continue;
                prepared.Add(inner, element.X, element.Y + y);
                y += inner.Height;
            }
            return Math.Max(0, y - element.H);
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

        /// <summary>The element's style with its conditional color, bold and italic (spec §3.4) applied.</summary>
        private TextStyle Style(TextBoxElement element, Records records, EvalContext context)
        {
            TextStyle style = element.Style;
            Conditionals conditionals = element.Options.Conditionals;
            if (conditionals.Formulas.Count == 0) return style;
            string color = Color(conditionals.Get("color"), style.Color, records, context);
            bool bold = Bool(conditionals.Get("bold"), style.Bold, records, context);
            bool italic = Bool(conditionals.Get("italic"), style.Italic, records, context);
            if (color == style.Color && bold == style.Bold && italic == style.Italic) return style;
            var key = (style, color, bold, italic);
            if (!_derivedStyles.TryGetValue(key, out TextStyle? derived))
            {
                derived = new TextStyle(style.Font, style.Size, bold, italic, style.Underline, style.Strike, color, style.BackColor, style.Align, style.VerticalAlign, style.Format);
                _derivedStyles.Add(key, derived);
            }
            return derived!;
        }

        /// <summary>A conditional boolean element property: its formula's value when it has one (null: false), else the design value.</summary>
        private static bool Bool(FormulaSource? formula, bool design, Records records, EvalContext context) =>
            formula == null ? design : records.IsTrue(formula, context);

        /// <summary>A conditional color: the formula's "#RRGGBB" string; null or "" keeps the design color; anything else is SR2501.</summary>
        private string Color(FormulaSource? formula, string design, Records records, EvalContext context)
        {
            if (formula == null || !records.Report.Conditions.TryGetValue(formula, out CompiledCondition? compiled)) return design;
            if (!records.Report.TryEvaluate(compiled!.Evaluate, context, out Value value))
            {
                _failed = true;
                return design;
            }
            string text = value.AsString.Trim();
            if (value.IsNull || (value.Kind == ValueKind.String && text.Length == 0)) return design;
            if (value.Kind == ValueKind.String && ColorPattern.IsMatch(text)) return text.ToUpperInvariant();
            records.Report.Error(DiagnosticCodes.FormulaRuntime, "The color formula gave '" + text + "', which is not a color written #RRGGBB, e.g. '#FF0000'"
                + (context.RecordNumber > 0 ? " (record " + context.RecordNumber.ToString(CultureInfo.InvariantCulture) + ")" : "") + ".", formula.Location);
            _failed = true;
            return design;
        }

        /// <summary>Lays out the lines of a text element relative to its section; returns how much it grows the section.</summary>
        private double PrepareText(PreparedSection prepared, TextBoxElement element, TextStyle style, string text, string source, bool reserveSign = false)
        {
            if (text.Length == 0) return 0;
            FontFace? face = Face(style, element.Location);
            if (face == null)
            {
                _failed = true;
                return 0;
            }

            (double ascent, double lineHeight) = face.Font.LineMetrics(style.Size);
            bool canGrow = element.Options.CanGrow;
            // S3: a fixed-size field prints one line, clipped at its box (Crystal draws the whole text under a clip);
            // text objects and growing elements wrap (K14).
            List<string> lines = !canGrow && element is FieldElement
                ? new List<string> { FirstLine(text) }
                : Wrap(text, face, style.Size, element.W);
            int keep = lines.Count;
            if (element.Options.MaxLines > 0) keep = Math.Min(keep, element.Options.MaxLines);
            if (!canGrow)
            {
                // A fixed box shows the lines that fit its height, at least one (open detail, K14).
                int fit = Math.Max(1, (int)Math.Floor((element.H + Epsilon) / lineHeight));
                keep = Math.Min(keep, fit);
            }
            lines = lines.Take(keep).ToList();
            if (lines.All(l => l.Length == 0)) return 0;

            prepared.HasContent = true;
            prepared.ContentBottom = Math.Max(prepared.ContentBottom, element.Y + Math.Max(element.H, canGrow ? lines.Count * lineHeight : 0));
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].Length == 0) continue;
                double width = face.Font.Measure(lines[i], style.Size);
                double sign = reserveSign ? face.Font.Measure("-", style.Size) : 0;
                double x = element.X + sign;
                if (style.Align == TextAlign.Right) x = element.X + element.W - width;
                else if (style.Align == TextAlign.Center) x = element.X + (element.W - width + sign) / 2;
                bool overflow = width > element.W + 0.005;
                prepared.Texts.Add(new PreparedText(x, element.Y + ascent + i * lineHeight, FontId(face), style, lines[i], width,
                    overflow ? new ClipBox(element.X, element.Y, element.W, element.H) : null, source)
                {
                    Top = element.Y,
                    Bottom = element.Y + Math.Max(element.H, canGrow ? lines.Count * lineHeight : 0),
                });
            }
            double height = lines.Count * lineHeight;
            return canGrow ? Math.Max(0, height - element.H) : 0;
        }

        private static int NextSpace(string text, int from)
        {
            int space = text.IndexOf(' ', from);
            return space < 0 ? text.Length : space + 1;
        }

        private static string FirstLine(string text)
        {
            int end = text.IndexOfAny(new[] { '\r', '\n' });
            return (end < 0 ? text : text.Substring(0, end)).TrimEnd(' ');
        }

        /// <summary>Breaks text into lines at spaces; a word wider than the box gets a line of its own.</summary>
        private static List<string> Wrap(string text, FontFace face, double size, double width)
        {
            var result = new List<string>();
            foreach (string paragraph in text.Replace("\r\n", "\n").Split('\n'))
            {
                string p = paragraph.TrimEnd(' ', '\r');
                if (face.Font.Measure(p, size) <= width + 0.005)
                {
                    result.Add(p);
                    continue;
                }

                int start = 0;
                while (start < p.Length)
                {
                    int lastBreak = -1;
                    int end = start;
                    while (end < p.Length)
                    {
                        if (face.Font.Measure(p.Substring(start, end - start + 1).TrimEnd(' '), size) > width + 0.005) break;
                        if (p[end] == ' ') lastBreak = end;   // S3: Crystal does not break after hyphens
                        end++;
                    }
                    if (end >= p.Length)
                    {
                        result.Add(p.Substring(start).TrimEnd(' '));
                        break;
                    }
                    // A word wider than the box stays whole (S3: Crystal prints it on one line instead of breaking it).
                    int cut = lastBreak >= start ? lastBreak + 1 : NextSpace(p, end);
                    result.Add(p.Substring(start, cut - start).TrimEnd(' '));
                    start = cut;
                    while (start < p.Length && p[start] == ' ') start++;
                }
            }
            return result;
        }

        private void Place(PreparedSection prepared, double top, Func<double, double, bool>? select = null)
        {
            PageBuilder page = _page!;
            double left = Setup.MarginLeft;
            foreach (PreparedText t in prepared.Texts)
            {
                if (select != null && !select(t.Top, t.Bottom)) continue;
                Rect? clip = t.Clip == null ? null
                    : new Rect(Points.Round(left + t.Clip.X), Points.Round(top + t.Clip.Y), t.Clip.W, t.Clip.H);
                page.Items.Add(new TextItem(Points.Round(left + t.X), Points.Round(top + t.Baseline), t.Font, t.Style.Size, t.Style.Color, t.Text,
                    Points.Round(t.Width), false, clip, t.Source));
            }
            foreach (PreparedLine line in prepared.Lines)
                if (select == null || select(Math.Min(line.Y1, line.Y2), Math.Max(line.Y1, line.Y2)))
                    page.Items.Add(new LineItem(
                    Points.Round(left + line.X1), Points.Round(top + line.Y1), Points.Round(left + line.X2), Points.Round(top + line.Y2),
                    line.Width, line.Color, line.Style.ToString().ToLowerInvariant(), line.Source));
            foreach (Placeholder p in prepared.Placeholders)
            {
                if (select != null && !select(p.Top, p.Bottom)) continue;
                p.Index = page.Items.Count;
                p.Left = left + p.DX;
                p.PageTop = top + p.DY;
                page.Placeholders.Add(p);
                page.Items.Add(null);
            }
            prepared.Commit(_lastValue);
        }

        private void ResolvePlaceholders()
        {
            foreach (PageBuilder page in _pages)
            {
                int total = _pages.Count(p => p.Segment == page.Segment);
                foreach (Placeholder p in page.Placeholders)
                {
                    EvalContext context = p.Records.Context(p.Row, page.LogicalNumber, total);
                    CompiledReport report = p.Records.Report;
                    if (!report.TryEvaluate(report.Fields[p.Field].Evaluator, context, out Value value))
                    {
                        _failed = true;
                        continue;
                    }
                    var prepared = new PreparedSection(null);
                    PrepareText(prepared, p.Field, p.Style, report.Semantics.Formatter.Format(value, p.Field.Format), p.Source);
                    PreparedText? t = prepared.Texts.FirstOrDefault();
                    page.Items[p.Index] = t == null ? null
                        : new TextItem(Points.Round(p.Left + t.X), Points.Round(p.PageTop + t.Baseline), t.Font, t.Style.Size, t.Style.Color, t.Text,
                            Points.Round(t.Width), false, null, t.Source);
                }
            }
            foreach (PageBuilder page in _pages) page.Items.RemoveAll(i => i == null);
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
                entry = new FontEntry("f" + (_fontEntries.Count + 1).ToString(CultureInfo.InvariantCulture),
                    face.Family, face.Bold, face.Italic, face.Path, face.Hash);
                _fontEntries.Add(entry);
                _fontByPath.Add(face.Path, entry);
            }
            return entry!.Id;
        }

        // ------------------------------------------------------------------ types

        private sealed class PreparedSection
        {
            public PreparedSection(SectionDefinition? section) { Section = section; }

            public SectionDefinition? Section { get; }
            public double Height { get; set; }

            /// <summary>The bottom of the lowest element, relative to the section top.</summary>
            public double ContentBottom { get; set; }
            public bool HasContent { get; set; }
            public bool IsBlank => !HasContent && Lines.Count == 0;
            public List<PreparedText> Texts { get; } = new List<PreparedText>();
            public List<PreparedLine> Lines { get; } = new List<PreparedLine>();

            /// <summary>Top and bottom of every printed element, relative to the section top.</summary>
            public IEnumerable<(double Top, double Bottom)> Extents =>
                Texts.Select(t => (t.Top, t.Bottom))
                    .Concat(Lines.Select(l => (Math.Min(l.Y1, l.Y2), Math.Max(l.Y1, l.Y2))))
                    .Concat(Placeholders.Select(p => (p.Top, p.Bottom)));
            public List<Placeholder> Placeholders { get; } = new List<Placeholder>();

            /// <summary>Values of "suppress if duplicated" fields, remembered once the section is placed.</summary>
            public Dictionary<ReportElement, string> Duplicates { get; } = new Dictionary<ReportElement, string>();

            public void Commit(Dictionary<ReportElement, string> last)
            {
                foreach (var kv in Duplicates) last[kv.Key] = kv.Value;
            }

            /// <summary>Adds the content of a nested section (a subreport's) at offset (dx, dy) from this section's top left.</summary>
            public void Add(PreparedSection inner, double dx, double dy)
            {
                foreach (PreparedText t in inner.Texts)
                    Texts.Add(new PreparedText(t.X + dx, t.Baseline + dy, t.Font, t.Style, t.Text, t.Width,
                        t.Clip == null ? null : new ClipBox(t.Clip.X + dx, t.Clip.Y + dy, t.Clip.W, t.Clip.H), t.Source)
                    {
                        Top = t.Top + dy,
                        Bottom = t.Bottom + dy,
                    });
                foreach (PreparedLine l in inner.Lines)
                    Lines.Add(new PreparedLine(l.X1 + dx, l.Y1 + dy, l.X2 + dx, l.Y2 + dy, l.Width, l.Color, l.Style, l.Source));
                foreach (Placeholder p in inner.Placeholders)
                {
                    p.DX += dx;
                    p.DY += dy;
                    Placeholders.Add(p);
                }
                foreach (var kv in inner.Duplicates) Duplicates[kv.Key] = kv.Value;
                HasContent |= inner.HasContent;
                if (inner.HasContent || inner.Lines.Count > 0) ContentBottom = Math.Max(ContentBottom, dy + inner.ContentBottom);
            }
        }

        /// <summary>A clip rectangle relative to the section top left.</summary>
        private sealed class ClipBox
        {
            public ClipBox(double x, double y, double w, double h)
            {
                X = x;
                Y = y;
                W = w;
                H = h;
            }

            public double X { get; }
            public double Y { get; }
            public double W { get; }
            public double H { get; }
        }

        private sealed class PreparedText
        {
            public PreparedText(double x, double baseline, string font, TextStyle style, string text, double width, ClipBox? clip, string source)
            {
                X = x;
                Baseline = baseline;
                Font = font;
                Style = style;
                Text = text;
                Width = width;
                Clip = clip;
                Source = source;
            }

            public double X { get; }
            public double Baseline { get; }
            public string Font { get; }
            public TextStyle Style { get; }
            public string Text { get; }
            public double Width { get; }
            public ClipBox? Clip { get; }

            /// <summary>The element's box, relative to the section top (for page cuts).</summary>
            public double Top { get; set; }

            public double Bottom { get; set; }
            public string Source { get; }
        }

        private sealed class PreparedLine
        {
            public PreparedLine(double x1, double y1, double x2, double y2, double width, string color, LineStyle style, string source)
            {
                X1 = x1;
                Y1 = y1;
                X2 = x2;
                Y2 = y2;
                Width = width;
                Color = color;
                Style = style;
                Source = source;
            }

            public double X1 { get; }
            public double Y1 { get; }
            public double X2 { get; }
            public double Y2 { get; }
            public double Width { get; }
            public string Color { get; }
            public LineStyle Style { get; }
            public string Source { get; }
        }

        private sealed class PageBuilder
        {
            public PageBuilder(int number, int logicalNumber, int segment)
            {
                Number = number;
                LogicalNumber = logicalNumber;
                Segment = segment;
            }

            public int Number { get; }
            public int LogicalNumber { get; }

            /// <summary>Pages between page-number resets; TotalPageCount counts the pages of one segment.</summary>
            public int Segment { get; }

            public double BodyTop { get; set; }
            public List<PageItem?> Items { get; } = new List<PageItem?>();
            public List<Placeholder> Placeholders { get; } = new List<Placeholder>();
        }

        private sealed class Placeholder
        {
            public Placeholder(FieldElement field, TextStyle style, Records records, int row, string source)
            {
                Field = field;
                Style = style;
                Records = records;
                Row = row;
                Source = source;
            }

            public FieldElement Field { get; }
            public TextStyle Style { get; }
            public Records Records { get; }
            public int Row { get; }
            public string Source { get; }

            /// <summary>Offset of the field's section within the placed section (a subreport's sections lie inside its box).</summary>
            public double DX { get; set; }

            public double DY { get; set; }

            /// <summary>The field's box, relative to the placed section's top.</summary>
            public double Top => DY + Field.Y;

            public double Bottom => DY + Field.Y + Field.H;

            public int Index { get; set; }
            public double Left { get; set; }
            public double PageTop { get; set; }
        }
    }

    internal static class ListExtensions
    {
        public static int IndexOf<T>(this IReadOnlyList<T> list, T item)
            where T : class
        {
            for (int i = 0; i < list.Count; i++)
                if (ReferenceEquals(list[i], item)) return i;
            return -1;
        }
    }
}
