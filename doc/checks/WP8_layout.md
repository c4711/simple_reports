# WP8 – Crystal reference cases for the layout rules

Status: **done: every open layout rule settled by a Crystal case and reproduced** · Date: 2026-11-24 · Plan: [implementation_plan.md](../implementation_plan.md) §4.1, WP8

## Question

AD19 and AD31 left details open until a Crystal-generated case settled them (K4 recommendation P5, architecture §8.3), and the architecture asked whether a section formula can switch off a property set in the design (§8.1). RK20 and RK22 (line breaks and line pitch of growing text) were to be measured on a Crystal-generated report.

## Setup

- Generator: `spikes/WP8_layout/WP8.Crystal` (throw-away, as K4): synthetic reports built through in-process RAS from SAP's blank item template, with a `DataSet` as data, printed through Crystal's print path to "Microsoft Print to PDF" (AD27). `extract.py` dumps the text lines and drawings with PyMuPDF.
- Frame as in K4: US Letter, 0.25 in margins, the template's report header (29.25 pt), page header and footer 30 pt with markers; Details a is a spacer where a case needs the test section near the page end. Every section and object flag is set explicitly.
- The extracted reference is in `tests/layout/crystal/wp8_crystal.tsv`, together with K4's cases d1–d10 (prefix `k4_`). `CrystalCaseTests` rebuilds every case as a SimpleReports report and compares each Crystal text line with ours: same page, baseline and x within 0.5 pt (Arial and Times New Roman, so these tests run where the Windows fonts are).

| Case | What it settles |
|---|---|
| w01 | where the next section starts after a section whose growing element was split |
| w02, w02b | a fixed element straddling the cut; a section taller than a page |
| w03 | a "keep object together" element taller than a page |
| w04, w04b | report-header pages (K4 finding 6) |
| w05 | subreport split and continuation offset |
| w06a/b | area keepTogether off and on |
| w07 | keep group together, also for a group taller than a page |
| w08 | print at bottom of page |
| w09 | a section or object property set in the design and by a formula; a comment-only formula |
| w10 | underlay |
| w11 | a line and a box spanning sections across a page break |
| w12 | 120 growing paragraphs (RK20, RK22) |
| w13 | page number reset with `PageNofM` per segment |
| w14 | a suppress formula on `TotalPageCount` |
| w15 | repeated group header |

## Findings

1. **After a split growing element** the next section starts directly below the tallest continuation (w01: NEXT-SECTION one line pitch below A40). The section's design space below the element is not repeated. AD19 rule 4 holds as written.
2. **A fixed element straddling the cut** moves the whole section to the next page, starting at its highest element (w02), as S3 found on the host reports. A section taller than a page is cut and continues with the offset from the cut (w02b, K4 d6).
3. **"Keep object together" on an element taller than a page:** Crystal still moves the section to a new page and splits it there (w03: page 1 holds only the spacer; the 80 lines run over pages 2 and 3). AD19 rule 7 changes from "split where it is" to "move, then split"; SR4030 warns.
4. **Report-header pages** (K4 finding 6 confirmed): while the report header prints, there is **no page header and no page footer** (the footer's space is still reserved). The page header prints right after the report header ends, on the same page (w04 page 2). With `newPageAfter` on the report header, page 1 has only the report header (w04b).
5. **Subreports** split like a growing element (K4 d5). Their continuation starts **2.16 pt** below the top of the body and the section continues 1.92 pt below the subreport's last row (w05; K4 d5: 1.96 pt). Modeled as a gap of 2.16 pt above and below a continuation. The subreport's own page header and footer print once (K4 finding 5, confirmed).
6. **Area keepTogether** keeps the subsections of one record on one page (w06b moves record 15 whole); without it the subsections split between pages (w06a: Ra15, Rb15 on page 1, Rc15 on page 2).
7. **Keep group together** starts the group on a new page whenever it does not fit the rest of the page, **also when it is taller than a page** (w07: group E with 60 records starts on page 3 although page 2 had room). AD31 as written ("if it fits an empty page") was wrong.
8. **Print at bottom of page** places the section at the body bottom and the next section starts a new page, including the report footer (w08).
9. **A formula replaces the design value** of a section or object property: with suppress ticked and the formula `id mod 2 = 0`, odd records print (w09 Details a); new page after ticked with the formula `id = 3` breaks only after record 3; an object with suppress ticked and a formula prints whenever the formula is false. **A formula that is only a comment counts as no formula:** the design value applies (Details d stays suppressed). The S3 rule "design or formula" was only right where the formula was empty.
10. **Underlay:** the section prints at the cursor and the following sections print over it from the same top (w10).
11. **Spanning lines and boxes:** a line runs from its start to the body bottom and continues from the body top; a **box is closed on every page** it covers (w11, Crystal's default "close at page break").
12. **Page number reset:** `PageNumber` and `TotalPageCount` count per segment (w13); a `newPageAfter` on the last group footer leaves a page with only the report footer.
13. **`TotalPageCount` in a suppress formula** gives Crystal's fixed point (w14: the section is suppressed, 2 pages); our first pass uses 0 and the next passes the totals of the pass before (architecture §8.4).

### RK20 and RK22: growing paragraphs (w12)

| Column | Identical line breaks | Other line count | Line pitch Crystal / ours |
|---|---|---|---|
| Arial 10 pt, 200 pt wide | 90 of 120 (75 %) | 7 (5.8 %) | 11.40 / 11.40 |
| Times New Roman 12 pt, 150 pt wide | 101 of 120 (84 %) | 6 (5.0 %) | 14.21 / 14.16 |
| **Pages** | | | **Crystal 18, ours 19** |

- The break rates match K2 (79 % identical, 5 % with another line count): AD26 holds. Our lines are on average slightly wider than Crystal's hinted break widths (Crystal kept lines up to 204 pt in the 200 pt box and refused one at 201.2 pt), so we break a little earlier: 7 + 6 more lines than Crystal.
- A break slack fitted to w12 (0.75 % of the box width: 109 and 108 identical) makes K2's 56 paragraphs worse (44 → 43 identical, line count differences 3 → 8). No width rule from the font file reproduces both; it stays as AD26 decided.
- The Times line pitch is 0.048 pt per line smaller than Crystal's (RK22, K4 finding 7: ±0.05 pt); in K4 d3 it adds up to 1.06 pt after 30 lines.
- **Consequence:** on a report made of dense growing paragraphs, the page count can differ by one (level 1 of the Q14 diff). RK20 rises to likelihood *high* for such reports; the fallback is AD26's GDI break widths at runtime. The S3 host reports have no multi-line growing text, so it shows only on host reports with growing paragraphs (WP15).

## Result

All 18 WP8 cases and K4's d1–d4 and d6–d10 reproduce with the per-element model, every text line within 0.5 pt of Crystal (K4 d3: 1.1 pt from RK22's pitch). The five S3 host reports render byte-identical Page Models. The rules are in architecture §8.3 (v1.12).
