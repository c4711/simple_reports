# S3 – Text-position diff on five host reports

Status: **done: level 1 passes on all five, level 2 is 88.8–100 %** · Date: 2026-11-19 · Plan: [implementation_plan.md](../implementation_plan.md) §3

## Question

Can the whole parity chain run end to end on real host reports, and what level 1 and level 2 scores (spec §8.3, Q14) does it give? The chain is:

1. extract the report from Crystal;
2. render it with SimpleReports;
3. print it with Crystal through the reference path (AD27);
4. compare the two (AD35).

The go criterion for phase 0 is level 2 ≥ 80 % on the five spike reports (test plan §8).

## Setup

**Reports.** Five host reports with data in the local test database, called R1–R5 here. Names and data stay in `local/` (spec §10).

| | Kind | Rows | Pages | What it exercises |
|---|---|---|---|---|
| R1 | Code list | 724 | 13 | one group, suppress if duplicated, special fields |
| R2 | Accounting export | 118 | 3 | two groups, a running total, group and report summaries over a formula, `Next` in a conditional suppress, keep group together, `PageNofM` |
| R3 | Master data list | 300 (runtime selection) | 30 | landscape, four-line records, formulas with `if`/`else if`, null-to-default |
| R4 | Card statement | 1,985 | 76 | three tables with left outer links, two groups, repeated group headers, group and report summaries, conditional suppress |
| R5 | Agency invoice | 683 (runtime selection, two agencies) | 29 | 308 pt page header, several header and footer subsections, print at bottom of page, page number reset with `OnLastRecord`, repeated group headers, nested formulas with `Mid` and `ToText` |

- The reports come from K15's clean list, plus one invoice. The reports that need `Today` read staging tables, which are empty in the test copy.
- **Not covered:** subreports, pictures and growing multi-line paragraphs. The host reports with subreports have only 4–13 rows in the test copy; S4 decides whether that gap matters.

**Chain.** Throw-away parts live in `spikes/S3_parity/`. The product parts are in `src/` and `tools/`.

1. **Extraction:** `spikes/S3_parity/extract.py`, which is K15's extractor with the fixes listed under finding 1.
2. **Crystal reference:** `S3.Parity crystal` loads the `.rpt` and sets the same runtime record selection. It prints live against the local database through `PrintToPrinter` to "Microsoft Print to PDF" (AD27).
3. **Ours:** `S3.Parity ours` uses the facade with `ReportConnection` on the same database and the same selection, culture de-DE. It writes the PDF and the Page Model JSON.
4. **Diff:** `tools/SimpleReports.Compare` (`sr-compare`) is the first cut of `sr diff` (AD35, WP14 builds on it; since WP14 the commands are `sr diff` and `sr diff --batch`).
   - Level 1 is the page count.
   - Level 2 matches each line of a text object from our Page Model to the reference glyphs: same page, within one line vertically, whitespace removed, first-glyph anchor.
   - Two additions to K14's matcher:
     - each baseline is also searched in content-stream order, because an overflowing field interleaves with its neighbour when sorted by x;
     - a run found only on a neighbouring page is reported as **other page** instead of missing, which separates page-break differences from content differences.

## Results

| | Pages (ours / Crystal) | Level 1 | Runs | Level 2 | Moved | Other page | Missing | Extra glyphs |
|---|---|---|---|---|---|---|---|---|
| R1 | 13 / 13 | PASS | 1,611 | **100.0 %** | 0 | 0 | 0 | 0 |
| R2 | 3 / 3 | PASS | 820 | **100.0 %** | 0 | 0 | 0 | 0 |
| R3 | 30 / 30 | PASS | 3,886 | **100.0 %** | 0 | 0 | 0 | 0 |
| R4 | 76 / 76 | PASS | 19,494 | **99.9 %** | 12 | 0 | 6 | 38 of 177,652 |
| R5 | 29 / 29 | PASS | 3,898 | **88.8 %** | 319 | 69 | 49 | 453 of 37,278 |

- **Precision of passing runs:**
  - 99.5–100 % per report are within 1 pt of Crystal's line start, and in R1, R2, R3 and R5 96–99.9 % are within 0.2 pt.
  - The larger deviations (up to 1.6 pt, mostly in R4) are right-aligned numbers in Times New Roman. There Crystal's printed line start follows the printer's hinted widths (K2, K14).
  - In R4 and R5, about 860 passing runs matched an identical text one row away, which the one-line tolerance allows. They are the same ties as below.
- The first run of the chain scored 19–97 %; the findings below brought it to these figures.
- **Speed:** Crystal's print path took 2–33 s per report. Our data phase, layout and PDF took 0.1–0.6 s.

**Remaining differences:**

- **R5 (11 %) and R4 (18 runs):** almost all come from the **order of records with equal sort keys** (finding 11).
  - The page contents are the same rows, but some of them sit one position earlier or later.
  - On R5 this moves a few rows across page breaks. It also changes which record the page header shows (invoice number and date on 9 pages).
- **R4, 2 runs:** a street name with leading blanks. Our run starts at the blank, Crystal's first glyph after it. The diff should anchor after leading whitespace (WP14).

## Findings

Each finding was found on these reports, implemented and checked. In the table, (C) means the rule belongs to the converter and (E) to the engine. Items marked **spec** or **arch** need an update in those documents at S4.

| # | Finding | Where | Update |
|---|---|---|---|
| 1 | **Extraction gaps in K15's prototype.** `<Data>` lacked fields used only in formulas, sorts, links and running totals. Groups and sorts picked up nested references, which gave duplicate groups and the wrong group order. Running totals had no field and no conditions. Text objects lost their font, because the font sits on the paragraph elements. | C | WP13 |
| 2 | **Default alignment of numbers is right.** Crystal's "Default" horizontal alignment puts number fields on the right, and strings and dates on the left. The converter writes the alignment explicitly. | C | spec §3.6 |
| 3 | **A number keeps the place of its minus sign.** A non-negative left-aligned number starts one "-" width to the right (3.17 pt for Arial 10); a centred one moves by half of that. A negative number starts at the box edge. | E | arch §8.2 |
| 4 | **Number formats.** Integer fields without an explicit format, including `PageNumber`, print without decimals (`#,##0`). "No leading zero" without decimals still prints `0`. | C | spec §3.6, K8 |
| 5 | **`PageNofM` prints "Seite N von M"** with the German Crystal runtime. The engine takes the words from the report culture (German or English). Crystal itself takes them from its installed language, not from the culture. | E | **decided: spec Q36** |
| 6 | **Fields do not wrap; text objects wrap at spaces only.** A field that is too wide prints one line under a clip; Crystal draws the whole string. A text object wraps at spaces, never after a hyphen, and a word wider than the box stays whole on its line. This refines K14's observation. | E | arch §8.2 |
| 7 | **Suppress if duplicated** applies in the details only; Crystal printed every value in a group footer. It restarts on each page: the first record on a page shows its value again. | E | spec §3.4 |
| 8 | **Keep group together is checked at the group's start, also when the group header is suppressed.** R2's headers are all suppressed, and Crystal still moved whole groups. | E | arch AD31 |
| 9 | **AD19 open detail "fixed element straddling the cut" settled.** When a section without keepTogether does not fit, there are three cases: (a) all elements lie above the cut: the section prints and the next section starts a new page, so only empty space continues; (b) elements lie wholly below the cut: they move to the next page and keep their offset from the cut; (c) an element straddles the cut: the **whole section** moves, aligned so that its highest element starts at the top of the body. Rule (c) explains the 1.5 pt shift that Crystal shows on every second invoice page. | E | arch AD19 |
| 10 | **Repeated group headers.** The header repeats on a new page when the group continues there, but **not** when the header was cut at the bottom of the previous page (case 9a): the cut header "continues". Crystal has **no orphan control**: a group header can be the last thing on a page. This contradicts arch §8.3's rule that a group header moves to the next page if its first details line does not fit after it. | E | arch §8.3 |
| 11 | **Duplicate records are not merged; ties keep a server order we cannot reproduce.** The SQL that Crystal reports through `RowsetController.GetSQLStatement` starts with `SELECT DISTINCT` for all four reports checked, although "Select Distinct Records" is off. **The printout shows that the query Crystal actually runs does not merge:** R4 has one record that equals another in every used field, and Crystal printed both lines, with both in the group sum (checked 2026-11-21). A trial merge in the engine lowered R4 from 99.9 % to 98.0 % and was reverted. The order of records with equal sort keys still follows SQL Server's plan for Crystal's query, which our query and the stable in-memory sort (AD6) do not reproduce. | E, C | **decided: spec Q37, Q38** |

## Recommendations for S4

1. **Go criterion level 2 ≥ 80 % on the five spike reports: met** (minimum 88.8 %). **Level 1 passes on all five.**
2. **Finding 11, duplicates: decided** (spec Q37, 2026-11-21): the engine does not merge duplicate records, as Crystal's printout shows.
   **Ties: decided** (spec Q38, 2026-11-21): the converter warns when a report's sort keys are not unique, so the owner can add a final sort key (the host report then sorts deterministically in Crystal too). Implemented in WP13.
3. **Finding 5: decided** (spec Q36, 2026-11-21): the `PageNofM` words follow the report culture.
4. **Fold findings 2–10 into the spec and the architecture.** Each has a test in `tests/SimpleReports.Core.Tests/ParityRuleTests.cs`.
5. **RK20 and RK22** (line breaks, line pitch) could not be measured: none of the five has multi-line growing text with data. **RK23:** the Date fields over `datetime` columns in R4 printed as Crystal did. Check RK20 and RK22 on a report with growing paragraphs in WP6/WP8.
