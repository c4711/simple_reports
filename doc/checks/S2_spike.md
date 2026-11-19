# S2 – Minimal vertical slice

Status: **passed** · Date: 2026-11-19 · Plan: [implementation_plan.md](../implementation_plan.md) §3

## Question

Does the architecture hold end to end, from an x86 VB.NET 4.8 host through the facade, `ReportConnection` and SQL Server Express to the Page Model and a PDF, with a runtime selection formula pushed down as `WHERE`?

## What was built

The slice is written in the product structure (`src/`), not as a throw-away spike. Each part implements only what the spike report needs; WP2–WP11 widen it.

| Part | Spike scope |
|---|---|
| Definition (`Core/Definition`) | Secure XML reader (no DTD), units, styles with `basedOn`, page, options, parameters, `<Data>`, selection, groups, sort, all seven section kinds, `Text`, `Field`, `Line`; diagnostics with line and column |
| Expressions (`Core/Expressions`) | Lexer, parser (`if`, `or`, `and`, `not`, comparisons, `in`, `startswith`, `&`, arithmetic, `{alias.field}`, `{?p}`, special fields), closure compiler (AD4), `CrystalSemantics` for comparison and nulls, functions `IsNull`, `UpperCase`, `Trim`; SR1101 with a suggestion |
| Data (`Core/Data`, `Data.Sql`, `Data.SqlServer`) | Public filter model (AD13), selection translator pushing conjuncts the way Crystal does, in-memory re-check of the whole selection (AD33), stable in-memory sort (AD6), groups on any change; SQL builder with join tree, parameters only, validated and quoted identifiers, table replacement; `ReportConnection` with `WithDatabase` |
| Fonts (`Core/Fonts`) | TrueType reader (cmap 4/12, advance widths, VDMX), line height like GDI at 600 dpi (AD25), font folder index, Liberation fallback with SR4001 |
| Layout (`Core/Layout`) | Fixed-height sections, single-line text aligned in its box and clipped when it overflows, report header before the first page header, page header and footer on every page, `PageNofM` through placeholders (§8.4) |
| Page Model, PDF | Appendix A types and JSON writer; PDFsharp 6.2.4 renderer with the content-addressed font resolver (AD15) and the determinism post-processor (AD23) |
| Facade (`SimpleReports`) | `ReportEngine`, `Report` with `SetParameter` (name and index), `RecordSelection`, `ReplaceTable`, `RowCount`, `RenderPdf`, `DumpLayout`, `Diagnostics` |

Test material (all synthetic): `samples/spike/orders.report.xml`, `tests/sql/spike.sql` (8 customers, 150 orders, 40 archived orders), the same rows in memory in `tests/Shared/SpikeData.cs`.

## Results

| Criterion | Result |
|---|---|
| **T-HOST-01 (reduced)** | `tests/HostSmoke.VB` (net48, x86, Option Strict) passes against `.\SQLEXPRESS`: 32-bit process; `WithDatabase`; `SetParameter(0, …)`; `RowCount` with the report's selection and with a runtime selection (52 rows) equal to direct SQL counts; PDF written; `ReplaceTable("orders", "orders_archive")`; an unknown field raises `ReportException` with SR1101 and a suggestion. Runs in `build.ps1`; skipped with a warning when SQL Server is unreachable, failed with `-RequireSql`. |
| **T-PDF-01** on the spike report | PdfPig finds every text line of the Page Model (2 pages, > 300 lines) within 0.1 pt, on net48 and net8.0. Fonts embedded as subsets (`SRAAAA+…`). |
| Selection → `WHERE` | `{ord.Amount} >= 100 and ({cust.Country} = 'DE' or … in [...]) and not (… startswith 'op') and UpperCase(…) <> 'X'` gives three pushed conjuncts with parameters; the function call stays in memory; the in-memory re-check gives the formula's rows. |
| T-DET-01 (bonus) | Two renders give byte-identical PDFs and Page Model JSON within one runtime. |

`build.ps1`: 0 warnings, 24 tests per runtime pass (net48 and net8.0), host smoke passes, about 11 s.

## Open details found (not blocking)

1. **`PageNofM` text.** The spike prints `Page N of M`. Crystal's text comes from its language resources (German runtime: probably `Seite N von M`). To be pinned with a Crystal reference in S3 or WP7.
2. **Default font.** Elements without a font use Arial 10 pt, which is assumed to be Crystal's default. The converter writes the font explicitly, so this only matters for hand-written reports.
3. **`&` with numbers** uses the default number format `#,##0.00` (e.g. `Customer 1,00`). This matches Crystal's `ToText` default as far as K8 measured; the conformance suite (WP3) pins it.
4. **Date pushdown.** AD33's day-range rule for Date comparisons on DateTime columns is not implemented yet; Date parameters are pushed as plain `datetime2` comparisons. Needed in WP5.
5. **Not in the slice:** `canGrow` and line breaking, keepTogether, summaries, running totals, `Previous`/`Next`, subreports, formula references, boxes, images, WinForms, `SetData`, the XSD, the definition cache, the banned-API analyzer. The reader rejects `canGrow` and `underline` explicitly instead of ignoring them.
6. **.NET 10 SDK** is still missing on the dev PC (needed for the CLI, WP12).
