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
    /// Places section instances on pages and produces the Page Model (architecture §8.3, §8.4). Each instance is built
    /// into a block (<see cref="BlockBuilder"/>) and split at the bottom of the body by the AD19 rules (<see cref="Splitter"/>).
    /// The paginator adds page headers and footers, repeated group headers, keep group together, area keepTogether,
    /// print at bottom of page, underlay sections, page breaks and page number resets, lines and boxes that span
    /// sections, and the page-count placeholders. One instance of this class is one layout pass.
    /// </summary>
    internal sealed class Paginator
    {
        private const double Epsilon = 0.001;
        private const int NoPage = int.MaxValue;

        private readonly ReportDefinition _definition;
        private readonly Records _main;
        private readonly LayoutContext _ctx;
        private readonly BlockBuilder _builder;
        private readonly IReadOnlyList<int>? _previousTotals;

        private readonly List<PageBuilder> _pages = new List<PageBuilder>();
        private PageBuilder? _page;
        private double _cursor;
        private bool _pageHeaderPending;
        private bool _breakPending;

        /// <summary>The instance that starts the page of the waiting break; -1: not looked up yet, <see cref="NoPage"/>: none does.</summary>
        private int _breakAt = -1;

        private bool _resetPending;
        private int _lastRow = -1;

        /// <summary>Open group instances (by level): the index of their first header instance, for repeated headers.</summary>
        private readonly Dictionary<int, int> _openGroups = new Dictionary<int, int>();

        /// <summary>
        /// Group levels whose header was cut at the bottom of the current page (S3): the header continues on the next page,
        /// so it is not repeated there. A header that fit completely is repeated when its group continues.
        /// </summary>
        private readonly HashSet<int> _headerCut = new HashSet<int>();

        /// <summary>Spanning lines and boxes waiting for their end section (Q11).</summary>
        private readonly List<OpenSpan> _spans = new List<OpenSpan>();

        private IReadOnlyList<SectionInstance> _instances = Array.Empty<SectionInstance>();

        /// <param name="previousTotals">The TotalPageCount of every page from the previous pass (§8.4), or null in the first.</param>
        /// <param name="frames">Record element and section frames on the pages (<see cref="Page.Frames"/>), for overlays.</param>
        public Paginator(ReportDefinition definition, ReportRun run, FontResolver fonts, DiagnosticBag diagnostics, IReadOnlyList<int>? previousTotals = null,
            bool frames = false)
        {
            _definition = definition;
            _main = run.Main;
            _ctx = new LayoutContext(definition, run, fonts, diagnostics) { Frames = frames };
            _builder = new BlockBuilder(_ctx);
            _previousTotals = previousTotals;
        }

        /// <summary>After <see cref="Layout"/>: the TotalPageCount of every page (pages of its page-number segment).</summary>
        public IReadOnlyList<int> Totals => _pages.Select(p => _pages.Count(q => q.Segment == p.Segment)).ToList();

        private PageSetup Setup => _definition.Page;

        private double FooterTop =>
            Setup.Height - Setup.MarginBottom - Sections(SectionKind.PageFooter).Sum(s => s.Height);

        private IEnumerable<SectionDefinition> Sections(SectionKind kind) =>
            _definition.Sections.Where(s => s.Kind == kind && (!s.Suppress || _main.HasFormula(s.Options.Conditionals.Get("suppress"))));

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

                bool reportHeader = section.Kind == SectionKind.ReportHeader;
                if (_breakPending && !reportHeader)
                {
                    if (_breakAt < 0) _breakAt = FindBreak(index);
                    if (index < _breakAt)
                    {
                        // Prints neither on the old page nor on the new one: its spans run to the bottom of the body (sp_newpage_*, pb_span_*).
                        EndSpans(section, instance.Records, FooterTop, printed: false);
                        continue;
                    }
                    NewPage(instance.Row, index);
                }

                // AD31: keep group together - the whole group instance starts on a new page when it does not fit the rest
                // of the page, also when it is taller than a page (WP8 case w07). Checked at the group's first header
                // instance, also when that header is suppressed (S3).
                if (instance.FirstOfGroup && GroupKeepTogether(instance) && PageHasBody)
                {
                    double groupHeight = MeasureRange(index, instance.GroupEnd, design: false);
                    if (_cursor + groupHeight > FooterTop + Epsilon) NewPage(instance.Row, index);
                }

                // AD31: area keepTogether - the subsections of one instance (Details a/b/c of a record) move together when
                // their design heights do not fit (w06).
                if (AreaStart(index, out int areaEnd) && PageHasBody)
                {
                    double areaHeight = MeasureRange(index, areaEnd, design: true);
                    if (_cursor + areaHeight > FooterTop + Epsilon) NewPage(instance.Row, index);
                }

                if (_builder.Flag(instance, SectionFlag.Suppress))
                {
                    EndSpans(section, instance.Records, _breakPending ? FooterTop : _cursor, printed: false);
                    continue;
                }
                Block block = _builder.Build(instance);
                if (_builder.Flag(instance, SectionFlag.SuppressBlank) && block.IsBlank)
                {
                    if (block.Spans.Count > 0 && _pageHeaderPending && !reportHeader) PlacePageHeader(instance.Row);
                    EndSpans(section, instance.Records, _cursor, printed: false);
                    StartSpans(block, _cursor, printed: false);
                    continue;
                }

                if (_pageHeaderPending && !reportHeader) PlacePageHeader(instance.Row);

                if (_builder.Flag(instance, SectionFlag.NewPageBefore) && PageHasBody)
                {
                    NewPage(instance.Row, index);
                    block = _builder.Build(instance);
                }

                if (_builder.Flag(instance, SectionFlag.PrintAtBottomOfPage))
                {
                    index = PlaceAtBottom(index);
                    continue;
                }

                if (reportHeader && block.Height > Epsilon) _page!.HasReportHeader = true;
                if (_builder.Flag(instance, SectionFlag.Underlay))
                {
                    // Underlay: the following sections print over this one; the cursor does not move (w10).
                    Place(block, _cursor);
                    EndSpans(section, instance.Records, _cursor);
                }
                else
                {
                    Flow(instance, index, block);
                }
                if (instance.Row >= 0) _lastRow = instance.Row;
                AfterPlaced(instance);
            }

            if (_page == null) StartPage();
            // A break that still waits starts no page: nothing prints after it (pb_*, pd_rh_*).
            if (_pageHeaderPending) PlacePageHeader(_lastRow);
            FinishPage();   // ends the spans to the page footer; the others (their end section never printed) end at the body bottom
            _spans.Clear();

            ResolvePlaceholders();
            if (_ctx.Failed) return null;

            var pages = _pages.Select(p => new Page(p.Number, p.LogicalNumber, Setup.Width, Setup.Height, Setup.Landscape, p.Items.Select(x => x!).ToArray(),
                p.Frames.ToArray())).ToArray();
            return new PageModelDocument(_definition.Name, _ctx.FontEntries.ToArray(), _ctx.ImageEntries.ToArray(), pages);
        }

        /// <summary>
        /// Where the page of the waiting break starts (WP33, cases pb_*, pc_*, pd_*). Crystal starts it only when a section
        /// from <paramref name="index"/> on is not suppressed with the page number of the old page; a blank section counts.
        /// The new page then takes up the first section after the break that is not suppressed with its own page number, also
        /// one that was suppressed on the old page. When all are suppressed there, the page stays empty.
        /// </summary>
        private int FindBreak(int index)
        {
            int trigger = FirstPrinted(index);
            if (trigger == NoPage) return NoPage;
            int page = _ctx.PageNumber, total = _ctx.TotalPages;
            _ctx.PageNumber = _resetPending ? 1 : page + 1;
            _ctx.TotalPages = PreviousTotal(_pages.Count + 1);
            int first = FirstPrinted(index);
            _ctx.PageNumber = page;
            _ctx.TotalPages = total;
            return first == NoPage ? trigger : first;
        }

        private int FirstPrinted(int index)
        {
            for (int i = index; i < _instances.Count; i++)
                if (!_builder.Flag(_instances[i], SectionFlag.Suppress)) return i;
            return NoPage;
        }

        /// <summary>The TotalPageCount of a page (from 1) in the previous layout pass.</summary>
        private int PreviousTotal(int page) =>
            _previousTotals == null || _previousTotals.Count == 0 ? 0 : _previousTotals[Math.Min(page, _previousTotals.Count) - 1];

        /// <summary>
        /// Places a block from the cursor, splitting it across pages (AD19). A continuation is built again on its new page
        /// (page-dependent values and "suppress if duplicated" restart there, S3) and cut the same way.
        /// </summary>
        private void Flow(SectionInstance instance, int index, Block block)
        {
            var path = new List<(bool Move, double Value, bool AtTop)>();
            bool first = true;
            while (true)
            {
                double c = FooterTop - _cursor;
                // Page 1 after a ReportHeader has less room than a clean page: a keepTogether element moves to Page 2 (WP27 kt2_top_p1_80).
                bool atTop = !PageHasBody && (instance.Section.Kind == SectionKind.ReportHeader || !_page!.HasReportHeader);
                SplitResult r = Splitter.Split(block, c, atTop, f => _ctx.WarnOnce(f.Element, DiagnosticCodes.BlockCut,
                    "An element with keepTogether is taller than the page body; it is split across pages."));
                switch (r.Kind)
                {
                    case SplitKind.Fits:
                        // A header that ends a fraction of a point below the body counts as cut there: not repeated (S3 R4).
                        if (_cursor + block.Height > FooterTop + Epsilon && instance.Section.Kind == SectionKind.GroupHeader) _headerCut.Add(instance.Level);
                        Place(block, _cursor);
                        if (first) EndSpans(instance.Section, instance.Records, _cursor);
                        _cursor += block.Height;
                        return;

                    case SplitKind.Move:
                        NewPage(instance.Row, index, instance.Section.Kind != SectionKind.ReportHeader);
                        path.Add((true, r.Shift, atTop));
                        block = Rebuild(instance, path) ?? block.Shifted(-r.Shift);
                        continue;

                    default:
                        Place(r.Head!, _cursor);
                        if (first) EndSpans(instance.Section, instance.Records, _cursor);
                        first = false;
                        if (instance.Section.Kind == SectionKind.GroupHeader) _headerCut.Add(instance.Level);   // it continues there (S3)
                        path.Add((false, c, atTop));
                        NewPage(instance.Row, index, instance.Section.Kind != SectionKind.ReportHeader);
                        block = Rebuild(instance, path) ?? r.Tail!;
                        continue;
                }
            }
        }

        /// <summary>The instance's block built on the current page and cut as before; null when it no longer splits the same way.</summary>
        private Block? Rebuild(SectionInstance instance, List<(bool Move, double Value, bool AtTop)> path)
        {
            Block? b = _builder.Build(instance);
            foreach (var op in path)
            {
                if (b == null) return null;
                if (op.Move)
                {
                    b = b.Shifted(-op.Value);
                    continue;
                }
                SplitResult r = Splitter.Split(b, op.Value, op.AtTop, f => { });
                b = r.Kind == SplitKind.Split ? r.Tail : null;
            }
            return b;
        }

        private void AfterPlaced(SectionInstance instance)
        {
            if (_builder.Flag(instance, SectionFlag.NewPageAfter)) _breakPending = true;
            if (_builder.Flag(instance, SectionFlag.ResetPageNumberAfter)) _resetPending = true;
        }

        /// <summary>
        /// Places a run of consecutive "print at bottom of page" sections (AD31) so that the last one ends at the
        /// page-body bottom; the next content starts on a new page (w08). Returns the index of the last instance handled.
        /// </summary>
        private int PlaceAtBottom(int first)
        {
            // No block: not printed, but spans can end there, and those of a blank section start there.
            var run = new List<(SectionInstance Instance, Block? Block, Block? Blank)>();
            int index = first;
            for (; index < _instances.Count; index++)
            {
                SectionInstance instance = _instances[index];
                if (!_builder.Flag(instance, SectionFlag.PrintAtBottomOfPage)) break;
                if (index > first) TrackGroups(instance, index);
                Block? block = _builder.Flag(instance, SectionFlag.Suppress) ? null : _builder.Build(instance);
                bool blank = block != null && block.IsBlank && _builder.Flag(instance, SectionFlag.SuppressBlank);
                run.Add((instance, blank ? null : block, blank ? block : null));
            }

            int printed = run.FindIndex(r => r.Block != null);
            if (printed < 0)
            {
                // Nothing prints: the next content follows directly, without a page break (sp_area_empty).
                foreach (var r in run)
                {
                    EndSpans(r.Instance.Section, r.Instance.Records, _cursor, printed: false);
                    if (r.Blank != null) StartSpans(r.Blank, _cursor, printed: false);
                }
                return index - 1;
            }

            double height = run.Sum(r => r.Block?.Height ?? 0);
            if (_cursor + height > FooterTop + Epsilon && PageHasBody) NewPage(run[printed].Instance.Row, first);
            double y = Math.Max(_cursor, FooterTop - height);
            for (int i = 0; i < run.Count; i++)
            {
                var r = run[i];
                if (r.Block == null)
                {
                    // Before the first printed section, the place is still the end of the content above.
                    EndSpans(r.Instance.Section, r.Instance.Records, i < printed ? _cursor : y, printed: false);
                    if (r.Blank != null) StartSpans(r.Blank, y, printed: false);
                    continue;
                }
                Place(r.Block, y);
                EndSpans(r.Instance.Section, r.Instance.Records, y);
                y += r.Block.Height;
                if (r.Instance.Row >= 0) _lastRow = r.Instance.Row;
                AfterPlaced(r.Instance);
            }
            _cursor = Math.Max(_cursor, y);
            _breakPending = true;
            return index - 1;
        }

        /// <summary>"Keep Group Together" (AD31) of the group the first header instance opens.</summary>
        private bool GroupKeepTogether(SectionInstance first) =>
            first.Level >= 0 && first.Level < _definition.Groups.Count && _definition.Groups[first.Level].KeepTogether;

        /// <summary>
        /// True when <paramref name="index"/> starts the subsections of one area instance (same kind, group and row) and
        /// one of them has areaKeepTogether; <paramref name="end"/> is the last of them.
        /// </summary>
        private bool AreaStart(int index, out int end)
        {
            end = index;
            SectionInstance first = _instances[index];
            if (first.Section.Kind == SectionKind.ReportHeader || first.Section.Kind == SectionKind.ReportFooter
                || first.Section.Kind == SectionKind.PageHeader || first.Section.Kind == SectionKind.PageFooter) return false;
            if (index > 0 && SameArea(_instances[index - 1], first)) return false;
            bool keep = first.Section.Options.AreaKeepTogether;
            while (end + 1 < _instances.Count && SameArea(first, _instances[end + 1]))
            {
                end++;
                keep |= _instances[end].Section.Options.AreaKeepTogether;
            }
            return keep && end > index;
        }

        private static bool SameArea(SectionInstance a, SectionInstance b) =>
            a.Section.Kind == b.Section.Kind && a.Section.Group == b.Section.Group && a.Row == b.Row && a.Records == b.Records
            && !(b.Section.Kind == SectionKind.GroupHeader && b.FirstOfGroup);

        /// <summary>
        /// Height of the section instances first..last as they would print now (suppressed ones excluded): their grown
        /// heights, or with <paramref name="design"/> their design heights (keepTogether is checked on those, AD19 rule 6).
        /// </summary>
        private double MeasureRange(int first, int last, bool design)
        {
            double height = 0;
            var saved = new Dictionary<ReportElement, string>(_ctx.LastValue);
            for (int i = first; i <= last && i < _instances.Count; i++)
            {
                SectionInstance instance = _instances[i];
                if (instance.Section.Kind == SectionKind.GroupHeader && instance.FirstOfGroup) _ctx.LastValue.Clear();
                if (_builder.Flag(instance, SectionFlag.Suppress)) continue;
                Block block = _builder.Build(instance);
                if (_builder.Flag(instance, SectionFlag.SuppressBlank) && block.IsBlank) continue;
                foreach (var kv in block.Duplicates) _ctx.LastValue[kv.Key] = kv.Value;
                height += design ? block.DesignHeight : block.Height;
            }
            _ctx.LastValue.Clear();
            foreach (var kv in saved) _ctx.LastValue[kv.Key] = kv.Value;
            return height;
        }

        private void TrackGroups(SectionInstance instance, int index)
        {
            if (instance.Section.Kind == SectionKind.GroupHeader && instance.FirstOfGroup)
            {
                _openGroups[instance.Level] = index;
                foreach (int deeper in _openGroups.Keys.Where(l => l > instance.Level).ToList()) _openGroups.Remove(deeper);
                // WP15.2-1: Crystal resets "suppress if duplicated" in Details on every group break (even when the group header is suppressed).
                _ctx.LastValue.Clear();
            }
            else if (instance.Section.Kind == SectionKind.GroupFooter)
            {
                foreach (int level in _openGroups.Keys.Where(l => l >= instance.Level).ToList()) _openGroups.Remove(level);
            }
        }

        // ------------------------------------------------------------------ pages

        /// <param name="header">
        /// False while the report header continues: Crystal prints no page header there, and the page footer only on a
        /// page that has a page header (K4 finding 6, WP8 case w04).
        /// </param>
        private void NewPage(int row, int nextIndex, bool header = true)
        {
            FinishPage();
            StartPage();
            if (!header) return;
            PlacePageHeader(row);

            // Repeat the headers of open groups (outer first), unless the next instance starts that group itself.
            foreach (int level in _openGroups.Keys.OrderBy(l => l))
            {
                int first = _openGroups[level];
                if (_headerCut.Contains(level)) continue;
                if (first >= nextIndex) continue;
                // WP15.3-1: Only repeat group-header subsections already processed before nextIndex; never repeat subsections still about to print.
                for (int i = first; i < nextIndex && i < _instances.Count; i++)
                {
                    SectionInstance h = _instances[i];
                    if (h.Section.Kind != SectionKind.GroupHeader || h.Level != level || (i > first && h.FirstOfGroup)) break;
                    if (!h.Section.Options.RepeatOnNewPage) continue;
                    if (_builder.Flag(h, SectionFlag.Suppress)) continue;
                    Block block = _builder.Build(h);
                    if (_builder.Flag(h, SectionFlag.SuppressBlank) && block.IsBlank) continue;
                    Place(block, _cursor, spans: false);   // its spans continue from the original header
                    _cursor += block.Height;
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
            _breakAt = -1;
            _ctx.LastValue.Clear();   // S3: Crystal prints a duplicated value again at the top of a new page
            _page = new PageBuilder(_pages.Count + 1, logical, segment);
            _pages.Add(_page);
            _ctx.PageNumber = logical;
            _ctx.TotalPages = PreviousTotal(_pages.Count);
            _cursor = Setup.MarginTop;
            _page.BodyTop = _cursor;
            _page.BodyStart = 0;
            _pageHeaderPending = true;
            ContinueSpans();
        }

        private void PlacePageHeader(int row)
        {
            _pageHeaderPending = false;
            _page!.HeaderPrinted = true;
            foreach (SectionDefinition s in Sections(SectionKind.PageHeader))
            {
                if (_main.Flag(s, SectionFlag.Suppress, _ctx.Context(_main, row))) continue;
                Block block = _builder.Build(s, _main, row);
                Place(block, _cursor);
                _cursor += s.Height;
            }
            _page.BodyTop = _cursor;
            _page.BodyStart = _page.Items.Count;
        }

        private void FinishPage()
        {
            if (_page == null) return;
            if (_page.HeaderPrinted)
            {
                double y = FooterTop, end = _cursor;   // the end of what is printed so far (sp_pagefooter)
                foreach (SectionDefinition s in Sections(SectionKind.PageFooter))
                {
                    if (_main.Flag(s, SectionFlag.Suppress, _ctx.Context(_main, _lastRow)))
                    {
                        EndSpans(s, _main, end, printed: false);
                        continue;
                    }
                    EndSpans(s, _main, y);
                    Place(_builder.Build(s, _main, _lastRow), y);
                    y += s.Height;
                    end = y;
                }
            }
            InterruptSpans();
            _page = null;
        }

        // ------------------------------------------------------------------ placing

        /// <summary>Turns a block placed at <paramref name="top"/> into page items, in layer order (fills, text, strokes, placeholders).</summary>
        private void Place(Block block, double top, bool spans = true)
        {
            var collected = new List<(Prim Prim, double Dx, double Dy)>();
            Collect(block, Setup.MarginLeft, top, Setup.BodyWidth, collected);
            PageBuilder page = _page!;
            foreach (var (prim, dx, dy) in collected.Select((c, i) => (c, i)).OrderBy(x => (int)x.c.Prim.Layer).ThenBy(x => x.c.Prim.Seq).ThenBy(x => x.i).Select(x => x.c))
            {
                if (prim is PFrame f)
                {
                    page.Frames.Add(new ElementFrame(Points.Round(dx + f.X), Points.Round(dy + f.Y), Points.Round(f.W), Points.Round(f.H), f.Source));
                    continue;
                }
                if (prim is PPlaceholder p)
                {
                    page.Placeholders.Add(new Placeholder(p, page.Items.Count, dx, dy));
                    page.Items.Add(null);
                    continue;
                }
                page.Items.Add(Item(prim, dx, dy));
            }
            foreach (var kv in block.Duplicates) _ctx.LastValue[kv.Key] = kv.Value;
            if (spans) StartSpans(block, top);
        }

        /// <summary>
        /// Starts the spans of a section at <paramref name="top"/>. Those of a blank section that takes no space start, too,
        /// directly at its place, without their offset (bl_details2).
        /// </summary>
        private void StartSpans(Block block, double top, bool printed = true)
        {
            foreach (SpanStart span in block.Spans) _spans.Add(new OpenSpan(span, _page!, printed ? top + span.Y : top));
        }

        private void Collect(Block block, double left, double top, double width, List<(Prim, double, double)> output)
        {
            if (_ctx.Frames && block.Source != null) output.Add((new PFrame(block.BackSeq, block.Source, 0, 0, width, block.Height), left, top));
            if (block.BackColor != null)
                output.Add((new PRect(block.BackSeq, "section:" + block.Section?.Name, 0, 0, Setup.BodyWidth, block.Height, null, 0, LineStyle.Solid, block.BackColor, 0), Setup.MarginLeft, top));
            foreach (Piece piece in block.Pieces)
            {
                double dy = top + piece.DY;
                foreach (Prim prim in piece.Prims) output.Add((prim, left, dy));
            }
            foreach (Flow flow in block.Flows)
            {
                if (flow.Decor != null)
                    foreach (Prim prim in flow.Decor(flow)) output.Add((prim, left, top));
                double y = Splitter.RowsTop(flow);
                foreach (Row row in flow.Rows)
                {
                    if (row.Inner != null) Collect(row.Inner, left + row.DX, top + y, (flow.Element as SubreportElement)?.W ?? width, output);
                    else
                    {
                        double dy = top + (y - row.Origin);
                        foreach (Prim prim in row.Prims) output.Add((prim, left, dy));
                    }
                    y += row.Height;
                }
            }
        }

        private static Rect? Clip(ClipBox? clip, double dx, double dy) =>
            clip == null ? null : new Rect(Points.Round(dx + clip.X), Points.Round(dy + clip.Y), clip.W, clip.H);

        private static PageItem Item(Prim prim, double dx, double dy)
        {
            switch (prim)
            {
                case PText t:
                    return new TextItem(Points.Round(dx + t.X), Points.Round(dy + t.Baseline), t.Font, t.Style.Size, t.Style.Color, t.Text,
                        Points.Round(t.Width), t.Style.Underline, t.Style.Strike, Clip(t.Clip, dx, dy), t.Source);
                case PLine l:
                    return new LineItem(Points.Round(dx + l.X1), Points.Round(dy + l.Y1), Points.Round(dx + l.X2), Points.Round(dy + l.Y2),
                        l.Width, l.Color, Style(l.Style), l.Source);
                case PRect r:
                    return new RectItem(Points.Round(dx + r.X), Points.Round(dy + r.Y), Points.Round(r.W), Points.Round(r.H),
                        r.Stroke, r.StrokeWidth, Style(r.StrokeStyle), r.Fill, r.Radius, r.Source);
                case PImage m:
                    return new ImageItem(Points.Round(dx + m.X), Points.Round(dy + m.Y), Points.Round(m.W), Points.Round(m.H), m.Image, m.Fit,
                        Clip(m.Clip, dx, dy), m.Source);
                default:
                    throw new InvalidOperationException("Unknown prim " + prim.GetType().Name);
            }
        }

        private static string Style(LineStyle style) => style.ToString().ToLowerInvariant();

        private void ResolvePlaceholders()
        {
            foreach (PageBuilder page in _pages)
            {
                int total = _pages.Count(p => p.Segment == page.Segment);
                foreach (Placeholder p in page.Placeholders)
                {
                    PPlaceholder prim = p.Prim;
                    EvalContext context = prim.Records.Context(prim.Row, page.LogicalNumber, total);
                    CompiledReport report = prim.Records.Report;
                    if (!report.TryEvaluate(report.Fields[prim.Field].Evaluator, context, out Value value))
                    {
                        _ctx.Failed = true;
                        continue;
                    }
                    var block = new Block(null, 0);
                    _builder.Text(block, prim.Field, prim.Style, report.Semantics.Formatter.Format(value, prim.Field.Format), prim.Source,
                        number: value.IsNumeric && !prim.Field.AllowClipping);
                    PText? t = block.Pieces.SelectMany(x => x.Prims).OfType<PText>().FirstOrDefault()
                        ?? block.Flows.SelectMany(f => f.Rows).SelectMany(r => r.Prims).OfType<PText>().FirstOrDefault();
                    page.Items[p.Index] = t == null ? null
                        : new TextItem(Points.Round(p.Dx + t.X), Points.Round(p.Dy + t.Baseline), t.Font, t.Style.Size, t.Style.Color, t.Text,
                            Points.Round(t.Width), t.Style.Underline, t.Style.Strike, null, t.Source);
                }
            }
            foreach (PageBuilder page in _pages) page.Items.RemoveAll(i => i == null);
        }

        // ------------------------------------------------------------------ spanning lines and boxes (Q11)

        /// <summary>
        /// Ends the open spans whose target is this section, which is at <paramref name="top"/>. In a section that does not
        /// print (suppressed or blank), they end at its place, directly below the last printed section, without the end
        /// offset (sp_* cases).
        /// </summary>
        private void EndSpans(SectionDefinition section, Records records, double top, bool printed = true)
        {
            for (int i = 0; i < _spans.Count; i++)
            {
                OpenSpan span = _spans[i];
                if (span.Start.Target != section.Name || span.Start.Records != records) continue;
                EmitSpan(span, printed ? top + span.Start.EndOffset : top);
                _spans.RemoveAt(i--);
            }
        }

        /// <summary>At a page break: the open spans are drawn to the bottom of the body; they continue on the next page.</summary>
        private void InterruptSpans()
        {
            foreach (OpenSpan span in _spans)
            {
                if (span.Page != _page) continue;
                EmitSpan(span, FooterTop);
                span.Interrupted = true;
            }
        }

        private void ContinueSpans()
        {
            foreach (OpenSpan span in _spans)
                if (span.Interrupted)
                {
                    span.Page = _page!;
                    span.Y = double.NaN;   // from the top of the body, known once the page header is placed
                    span.Interrupted = false;
                }
        }

        /// <summary>
        /// Draws the part of a span on its current page down to <paramref name="end"/>: a line segment, or a closed box
        /// (Crystal closes a box at a page break, w11). The items go under the body's content.
        /// </summary>
        private void EmitSpan(OpenSpan span, double end)
        {
            PageBuilder page = span.Page;
            double top = double.IsNaN(span.Y) ? page.BodyTop : span.Y;
            if (double.IsNaN(span.Y) && end <= top + Epsilon) return;   // it ended with the page before (sp_newpage_*)
            double left = Setup.MarginLeft;
            SpanStart s = span.Start;
            var items = new List<PageItem>();
            if (s.Element is LineElement line)
            {
                items.Add(new LineItem(Points.Round(left + s.X), Points.Round(top), Points.Round(left + s.X2), Points.Round(Math.Max(top, end)),
                    line.Width, line.Color, Style(line.Style), s.Source));
            }
            else if (s.Element is BoxElement box)
            {
                foreach (Prim prim in _builder.BoxPrims(box, s.Seq, s.Source, 0, Math.Max(0, end - top), s.Records, null))
                    items.Add(Item(prim, left, top));
            }
            int at = Math.Min(page.BodyStart, page.Items.Count);
            page.Items.InsertRange(at, items);
            foreach (Placeholder p in page.Placeholders)
                if (p.Index >= at) p.Index += items.Count;
        }

        // ------------------------------------------------------------------ types

        private sealed class OpenSpan
        {
            public OpenSpan(SpanStart start, PageBuilder page, double y)
            {
                Start = start;
                Page = page;
                Y = y;
            }

            public SpanStart Start { get; }
            public PageBuilder Page { get; set; }

            /// <summary>The start on <see cref="Page"/>; NaN: the top of its body.</summary>
            public double Y { get; set; }

            public bool Interrupted { get; set; }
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

            /// <summary>The index of the first body item (after the page header): spans are drawn from here.</summary>
            public int BodyStart { get; set; }

            public bool HeaderPrinted { get; set; }
            public bool HasReportHeader { get; set; }
            public List<PageItem?> Items { get; } = new List<PageItem?>();
            public List<Placeholder> Placeholders { get; } = new List<Placeholder>();
            public List<ElementFrame> Frames { get; } = new List<ElementFrame>();
        }

        private sealed class Placeholder
        {
            public Placeholder(PPlaceholder prim, int index, double dx, double dy)
            {
                Prim = prim;
                Index = index;
                Dx = dx;
                Dy = dy;
            }

            public PPlaceholder Prim { get; }
            public int Index { get; set; }

            /// <summary>Offsets of the prim's coordinate system on the page.</summary>
            public double Dx { get; }

            public double Dy { get; }
        }
    }

    /// <summary>
    /// The layout phase (architecture §8.4): one pass, or up to three when a layout-affecting formula uses
    /// TotalPageCount; each further pass uses the page totals of the one before. SR4020 when they do not settle.
    /// </summary>
    internal static class LayoutPhase
    {
        public const int MaxPasses = 3;

        public static PageModelDocument? Run(ReportDefinition definition, ReportRun run, FontResolver fonts, DiagnosticBag diagnostics,
            IReadOnlyList<SectionInstance> instances, bool frames = false)
        {
            // AD46 (Q43): no records and "suppress printing if no records": no pages at all.
            if (definition.Options.SuppressIfNoRecords && run.Rows.Count == 0)
                return new PageModelDocument(definition.Name, Array.Empty<FontEntry>(), Array.Empty<ImageEntry>(), Array.Empty<Page>());
            bool dependsOnTotal = UsesTotalPageCount(run.Compiled);
            IReadOnlyList<int>? totals = null;
            for (int pass = 1; ; pass++)
            {
                var bag = new DiagnosticBag();
                run.Compiled.Coverage?.BeginPass();
                var paginator = new Paginator(definition, run, fonts, bag, totals, frames);
                PageModelDocument? model = paginator.Layout(instances);
                IReadOnlyList<int> now = paginator.Totals;
                bool settled = !dependsOnTotal || (totals != null && totals.SequenceEqual(now));
                if (model == null || settled || pass == MaxPasses)
                {
                    diagnostics.AddRange(bag.Items);
                    if (model != null && !settled)
                        diagnostics.Add(new Diagnostic(DiagnosticCodes.PageCountNotStable, DiagnosticSeverity.Warning,
                            "The page count did not settle after " + MaxPasses + " layout passes: a formula that uses TotalPageCount changes the layout "
                            + "(last pass: " + now.Count + " pages). The result of the last pass is used.", SourceLocation.None));
                    return model;
                }
                totals = now;
            }
        }

        /// <summary>A section or element condition (of the report or a subreport) uses TotalPageCount.</summary>
        private static bool UsesTotalPageCount(CompiledReport report) =>
            report.Conditions.Values.Any(c => (c.Flags & FormulaFlags.TotalPageCount) != 0)
            || report.Subreports.Values.Any(s => UsesTotalPageCount(s.Report));
    }
}
