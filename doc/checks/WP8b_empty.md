# WP8 follow-up: summaries over no rows (Crystal cases e01–e06)

**Question** (T-CLI-05 task 02, finding 1, [record](T-CLI-05_2026-11-27_task02.md)): what do `Count` and `Sum` give in the report header and footer of a report, or of a subreport instance, that has **no rows**? SimpleReports gives null, so a condition `Count(…) = 0` is null and counts as false. Crystal's value over rows whose values are all null was known (Count 0, WP3 case m05; Sum null, q69); over no rows it was not.

**Answer (2026-11-27): Crystal gives null as well**, in the main report and in subreport instances, with no rows at all and with all rows removed by the record selection. A null suppress condition counts as false: the sections suppressed by `Count = 0` and by `Count > 0` both print. SimpleReports already behaves the same way; nothing changes in the engine. The documentation now says it (`Count`, `Sum`, `<Summary>`, `<Conditional>`, `<Subreport>`), and `LayoutRuleTests.SummariesOverNoRowsAreNullAsInCrystal` pins cases e01 and e04.

## Method

- Generator: `spikes/WP8b_empty/WP8b.Crystal` (throw-away, as `spikes/WP8_layout`): synthetic reports built through in-process RAS from SAP's blank item template (`local/k2/blank.rpt`), a `DataSet` with a table (id int, n double) as data, printed through Crystal's print path to "Microsoft Print to PDF" (AD27) and exported as text for reading the values; the PDF text (PyMuPDF, `spikes/WP8_layout/extract.py`) gives the same markers for e01 and e04. Crystal Reports runtime 13.0.4000 (SP 40).
- Run: `WP8b.Crystal.exe local\k2\blank.rpt spikes\WP8b_empty\out`; output in `spikes/WP8b_empty/out` (`.rpt`, `.pdf`, `.txt`).
- Markers in the report header and footer, so that the output tells 0 from null from "not printed":
  - `RH-PRINTED`: the section printed;
  - `RH-CNT[…]`, `RH-SUM[…]`: a string formula over `ToText(Count(…))`/`ToText(Sum(…))`; null as a whole, so nothing prints, when the summary is null;
  - `RH-ISNULL-CNT` / `RH-NOTNULL-CNT` (and `-SUM`): `IsNull` over a formula field that holds the summary;
  - `EQ0-PRINTED`, `GT0-PRINTED`: two more report header sections, suppressed by `Count({T.id}) = 0` and `Count({T.id}) > 0`.

## Results

| Case | Data | Count | Sum | Count = 0 section | Count > 0 section |
|---|---|---|---|---|---|
| e01_main_no_rows | main report, 0 rows | null | null | printed | printed |
| e02_main_selected_away | main report, 3 rows, selection `{T.id} < 0` | null | null | printed | printed |
| e03_main_null_values | main report, 2 rows, n null | 2 (of id) | null | printed | suppressed |
| e04_sub_no_rows | subreport instance (2 instances), 0 rows | null | null | printed | printed |
| e05_sub_selected_away | subreport, 3 rows, selection `{S.id} < 0` | null | null | printed | printed |
| e06_sub_with_rows | subreport, 3 rows (comparison) | 3 | not null (its text is cut off at the subreport's right edge) | printed | suppressed |

The report footer gives the same values as the report header in every case. Report header and footer print in all cases, also for a subreport instance without rows (no "suppress blank subreport").

SimpleReports, same reports: e01 and e04 as `LayoutRuleTests.SummariesOverNoRowsAreNullAsInCrystal`; equal markers.

## Consequences

- No engine change. Host reports with a "no items" text in a subreport must test the summary with `IsNull` (in SimpleReports through a formula, since `IsNull` takes a field); the converter (WP13) keeps such formulas as they are.
- Documentation: `Count`, `Sum`, `<Summary>`: null over no rows; `<Conditional>` (section and element): a null result counts as false; `<Subreport>`: report header and footer print for an instance without rows, with a "no items" pattern; `IsNull` and SR2003: summaries go through a formula.
