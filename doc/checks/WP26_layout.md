# WP26.2 – Layout rules against Crystal

Status: **done 2026-12-02** · Plan: [implementation_plan.md](../implementation_plan.md) §4.1 (WP26.2, WP26.3) · Before: [WP26_templates.md](WP26_templates.md), [WP8_layout.md](WP8_layout.md), [WP6_text.md](WP6_text.md)

## Question

WP26.2 had to settle, with Crystal cases first: numbers too wide for their field (Q42); the named paper sizes; WP6's two page-split findings (t01: a section continued with empty space; t06 S18: a fixed three-line text split by lines); repeated group headers in a subreport over several pages; a running total over zero records; "Arial (W1)" (Q35).

## Setup

- Generator: `spikes/WP26_templates/WP26.Layout` (throw-away, built on the WP8 generator): synthetic reports from SAP's blank item template with a `DataSet`, printed through Crystal's print path to "Microsoft Print to PDF" (AD27), text and drawings extracted with `spikes/WP8_layout/extract.py`. Crystal 13.0.39, de-DE. 221 cases; PDFs and `.rpt` files stay in `local/`.
- Frame as in WP8: US Letter, 0.25 in margins, report header 29.25 pt, page header and footer 30 pt, so page 1's body has 13,335 twips. (The first cases m1/m2 assumed 13,920; they were replaced by m3/m4.)
- Reference: `tests/layout/crystal/wp26_crystal.tsv`. `Wp26CaseTests` rebuilds 79 cases and compares each Crystal text line with ours: same page, baseline and x within 0.5 pt.

| Cases | What they settle |
|---|---|
| n1–n3 | when a number is too wide, how many `#`, alignment, height, can grow, formats |
| p1 | A3, A4, A5, Letter, Legal, both fanfold sizes, portrait and landscape: size, and a body filled exactly or one twip over |
| s1–s5, e, e2–e5 | the empty rest of a section below the cut: its size, at the report's end, before page breaks, with keep together, repeated headers, other footers and margins |
| m3, m4 | fixed texts of 2, 3 and 5 lines straddling the cut, with neighbours, below the top, in a taller box, fields |
| k1–k6 | "keep object together" on one-line and multi-line texts and fields, lines and boxes crossing the cut |
| u, v | growing text and subreports in a section with design space below them; where a subreport may start |
| g1 | a subreport over four pages with a group, repeated header off and on, two levels |
| r1 | running totals over no evaluated record (generated reports crash the RAS SDK; measured on a host report instead, below) |
| a1 | "Arial (W1)" in a generated report |

## Findings

1. **Numbers (Q42).** A number or currency field prints `#` when its text plus the width of a minus sign (only when the text has none) is wider than the field: 12 columns (Arial 8, 10, 14, Times 12; positive, negative, integer, currency) agree on 0.5 pt steps with the unhinted widths in whole twips. The count of `#` is the field width divided by the width of "#", both in whole twips rounded down (6 fonts and sizes, 40 widths each). The `#` start at the field's left edge on one line, whatever the alignment, the height and can grow. Texts and dates are cut off. With "Allow Field Clipping" (the owner's `clip_on` template) the number is cut off at the left. Not reproduced: one field of a host report (S3 R2) that is 0.26 pt too wide by unhinted widths prints its number; Crystal's printer-hinted widths fit there.
2. **Paper sizes.** A4 is 11,906 × 16,838 twips (595.3 × 841.9 pt), A3 16,838 × 23,810, A5 8,390 × 11,906, in both orientations; a body filled exactly fits, one twip more starts a page. Letter and Legal are whole twips already. The PDF printer has no fanfold paper (Crystal fell back to A4), so the fanfold sizes stay as the inch sizes of the spec. The report's stored size is only used with "dissociate page size", which the template has and the host reports do not.
3. **The empty rest of a section continues in full** on the next page (s1: 16 cuts, 2 heights; s5: 30 records): it takes its space there, a page of its own at the end of the report or before a page break (e), also for a section taller than a page. WP6's t01 (35.4 pt) is this rest; its cut lay lower than WP6 assumed. S3's rule "the next section starts on the next page" came from host reports whose rest was below 0.5 pt (Crystal places sections on printer pixels); the engine keeps a 0.5 pt threshold, and a header cut that way is not repeated.
4. **A fixed text is split between its lines** (m3: 33 cuts; WP6's t06 S18): the lines that fit print, the rest continues at the top of the next body in what is left of the box; the section continues with its rest or what the text needs, whichever is more. It moves when not even its first line fits. A line counts up to the box's bottom (a Times 10 line in an 11.3 pt box fits).
5. **"Keep object together" and the highest moving element** (k1–k3, k6, m4): an element with the flag whose box crosses the cut moves, as does one whose first line does not fit. Everything at or below the highest moving element moves with it and keeps its distance to it, also elements that would fit; elements above stay. When that is everything, the whole section moves (S3's rule (c), since the host reports' objects have the flag). Lines and boxes are cut, a box closed on both pages (k4, k5).
6. **Not reproduced: Crystal's duplicated text.** A fixed text whose lines all fit but whose box crosses the cut by more than a line prints its lines again at the top of the next page (m4 "tall"), and a field's remaining box of less than 1.5 lines prints its remaining text unwrapped (m4 "field" at 26 pt). Both look like Crystal defects; the engine prints each line once. **Owner, 2026-12-02: not reproduced**, as recommended.
7. **Subreports** (u, v, g1): a subreport taller than its box ends its section **2 pt below its last row**; the design space below its box is not added (until WP26 the engine added the growth to the design height: v1–v6). It starts on a page only where its design height and 2 pt fit (v4); a row needs more than 0 and at most 1.5 pt below it (v7); a continuation, also of a subreport that moves whole, starts 2 pt below the body top (u2–u4). With "repeat group header" the continuation starts with the open groups' headers, nested ones included (g1).
8. **Running totals over no evaluated record** (a host report with sum, count and maximum on an evaluate formula, both null options switched with the engine API): sum and maximum are null, count is 0; with "convert other nulls to default" all are 0, also for `IsNull`. The engine gave null for sum and maximum already; with the option it now gives the default.
9. **"Arial (W1)"** (Q35): a generated report draws it as Times New Roman (RAS stores no font family); the host report that uses it draws it as **Microsoft Sans Serif** (its embedded font in the S3 R5 printout), whose widths are within 0.2 pt of Arial over a line. The converter writes Microsoft Sans Serif.

## Host reports (S3 R1–R5, rendered anew)

| Report | Before WP26 | After WP26 |
|---|---|---|
| R1 | pass | pass |
| R2 | pass | levels 1 and 2 pass (99.8 %); content: one number at the `#` threshold (finding 1) |
| R3 | pass | pass |
| R4 | pass | pass (99.9 %, tied sort keys) |
| R5 | fail (`#`, the font, ties) | levels 1 and 2 pass (99.9 %); content differs only where the database returns tied rows in another order (Q38) |

## Also measured (WP26.1, WP26.3)

- **Crystal's SQL for linked subreports:** a linked parameter takes no value; the bridge unlinks the subreport in the temporary copy after writing made-up values into its selection. 15 of the 20 subreports of the six host subreport reports give their SQL; one subreport (in five reports) gives "invalid field name" also without links, selection, sort and objects; its linked tables all print fields, so Crystal cannot leave one out.
- **Empty runs:** `extract --database` prints each report with selection `1 = 2` and sets `suppressIfNoRecords` where Crystal prints nothing ([WP26_templates.md](WP26_templates.md): 33 of 46).
