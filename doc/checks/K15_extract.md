# Check K15 – Extraction prototype on the host reports

Status: **passed: all 46 host reports convert into well-formed drafts; 24 without any open item, the rest need two keywords and the images** · Date: 2026-11-19 · Plan: [implementation_plan.md](../implementation_plan.md) §2, group C

## Question

Does extraction from Crystal (spec §8.2) cover the host reports? The plan's criterion: all load, and there is a list of unsupported items per report. K15 also had to settle spec Q34, the "Advance" link type.

## Which reports are host reports

- **Scan:** K15 scanned the three hosts' VB code for report names in string literals **outside comments** (`spikes/K15_extract/live_reports.py`).
- **Result:** **46 report files are called from live code**, all of them in the corpus and all reading SQL Server through the host's ODBC data source.
- **The earlier list of 55** (K7, from the host analysis of 2026-11-04) also counted names that occur only in commented-out code. The 9 extra reports all read **Access** files and are never loaded. This matches the first host's own report inventory ("all reports called from live code read SQL Server").
- Report names built at run time would not be found by a literal search; none were seen in the wrappers (K12).
- **Q21 therefore becomes 46 host reports.**
- The K7, K11 and K13 figures were computed on the 55 and are slightly conservative; their conclusions do not change.

## Setup

- **Prototype:** `spikes/K15_extract/extract.py` (throw-away). It reads K7's RAS XML dump of each report and writes two files per report (both stay in `local/k15/`):
  - a **draft definition** in the structure of spec §3.2;
  - a **conversion log**.
- **What the draft covers:**
  - page and margins; the report options (Q31); `<Data>` with tables, used fields and their stored types, and links;
  - parameters, record selection, formulas, groups, sorts, running totals;
  - all sections and subsections with their properties and conditional formulas;
  - text, field, line, box, image and subreport elements with font, alignment, border, number and date formats (K7/K8 rules);
  - embedded subreports.
- **Each draft is parsed again**, so it is at least well-formed XML. The XSD does not exist yet (WP2).
- **Every formula, selection and conditional formula** is checked against the formula subset of spec §4: function library, keywords, no variables, loops or evaluation-time keywords.
- **Images:** `K15.Sql pictures` reads them through the RAS object model, and `K14.Diff images` reads them from a Crystal PDF export.
- **Q34:** `K15.Sql <report>` prints the SQL Crystal generates.

## Results

| | Host reports (46) |
|---|---|
| Converted, well-formed draft | **46 of 46** |
| Without any unsupported or untranslated item | **24** |
| Tables / links / subreports | 161 / 95 / 20 |
| Formulas / conditional formulas | 436 / 369 |
| Text / field / line / box / image elements | 762 / 994 / 246 / 10 / 41 |
| Hidden ("drill-down") areas converted to suppress | 128 |
| Unsupported features (out of spec scope) | **none** |

**Open items (reports affected):**

| Item | Reports | Resolution |
|---|---|---|
| Formula keyword `Today` (Crystal's synonym for `CurrentDate`) | 20 | **Add to the function library** (spec §4); it is not in the corpus list because the first inventory only counted calls with parentheses |
| `OnLastRecord` in a conditional page-number reset | 2 | **Add to the library** (`OnFirstRecord`/`OnLastRecord`, evaluated in the layout phase like `Next`) |
| Picture bytes: **the RAS XML serialization and the RAS object model both return no picture data** | 13 (41 images) | Extract images from a **Crystal PDF export** of the report: it embeds each picture at its original pixel size (checked on a host report: 364×144, 916×51 and 2480×354 px, PdfPig gives PNG). Map them to the picture objects by position |
| Printer-default paper written as A4 | 8 | Approximation as decided (K7) |
| Trailing whitespace run in another font dropped | 2 | As decided (K7) |

Everything else maps to the spec as it stands after Q30–Q35:

- every field source: database field, formula, parameter, running total, summary, group name, special field;
- every conditional slot used by host reports: suppress, new page before/after, page-number reset, font colour/style, background;
- every summary and running-total kind;
- every number and date format;
- every link (equal, left outer).

### Q34 – the "Advance" link type

- **What it is:** Crystal's generated SQL for the report with an "Advance" link shows a link whose field pairs use **different operators**: `ON (a.k = b.k) AND (a.c = b.v) AND (a.n <= b.n)`. "Advance" marks links with per-pair operators. The RAS model stores only the type, not the operators; the engine API reports "Equal".
- **Host impact:** none. The one report from the old list with such a link reads Access and is not called. No live host report has one.
- **For phase 2** (43 corpus reports), the converter must take the operators from Crystal's SQL. `K15.Sql` shows how: load the report, set dummy parameter values, call `RowsetController.GetSQLStatement`. The `<Link>` element needs an operator per field pair.

## Consequences

1. **Q21: 46 host reports** (spec §11, §13, H10).
2. **Function library (spec §4):** add `Today` and `OnLastRecord`/`OnFirstRecord`. Conformance cases follow in WP3 (K8 harness).
3. **Q34 resolved:** "Advance" = per-pair link operators. Phase 2 only; the `<Link>` model gets an optional operator per pair; the converter reads it from Crystal's SQL.
4. **Images (spec §8.2):** the converter takes pictures from a Crystal PDF export of the report, not from the report model.
5. **WP13** builds on `extract.py`: the draft structure, the checks and the log levels (unsupported, untranslated, approximated) are the starting point for `CrystalBridge extract`; the XSD from WP2 replaces the well-formedness check.
6. **S3** can pick its five representative reports from the 24 clean ones plus one with `Today`.
