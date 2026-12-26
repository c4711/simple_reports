# SimpleReports – Test Plan

Status: **Draft v0.42** (2026-12-26) · Based on: [feature_description.md](feature_description.md) v1.26 (the "spec") and [architecture.md](architecture.md) v1.37

Changes from v0.41 (2026-12-26, WP33, [checks/WP33_waiting_break.md](checks/WP33_waiting_break.md)): new T-LAY-25 (a page break waits and the next section does not print).

Changes from v0.40 (2026-12-23, WP31.10, [checks/WP31.10_removal.md](checks/WP31.10_removal.md)): PDFsharp is gone from the product: T-PDF-05 retired (T-PDF-08 replaces it), T-PDF-04 without SR5020 (§4.6); T-HOST-02 also checks the packages' dependencies (§4.7); T-PERF-07 runs in `build.ps1 -Full`, T-PERF-06 and T-PERF-08 on demand (§4.9).

Changes from v0.39 (2026-12-23): new T-DEF-08 (the hand-written authoring guide against the XSD).

Changes from v0.38 (2026-12-23, WP32, [checks/WP32_span_ends.md](checks/WP32_span_ends.md)): new T-LAY-24 (blank sections, reports without records).

Changes from v0.37 (2026-12-23, WP32, [checks/WP32_span_ends.md](checks/WP32_span_ends.md)): new T-LAY-23 (ends of spanning lines and boxes); T-CB-04 and the parity comparison (§5) cover lines and boxes.

Changes from v0.36 (2026-12-23, WP31.8): T-PERF-06 and T-PERF-08 are part of `build.ps1 -Full` (§4.9); T-SEC-04 has eight targets (§4.10).

Changes from v0.35 (2026-12-22, own PDF writer, spec Q45, AD49, [pdf_writer_spec.md](pdf_writer_spec.md), [WP31_plan.md](WP31_plan.md)): planned tests T-PDF-06…10 (§4.6), T-PERF-06…08 (§4.9) and new fuzz targets for T-SEC-04.

Changes from v0.34 (2026-12-16, electronic invoices B1 & B2 accepted, spec Q44, AD47, AD48, [einvoice_spec.md](einvoice_spec.md), [einvoice_plan.md](einvoice_plan.md)): added §4.13 Electronic Invoices (`T-EI-01`…`T-EI-06`), `Category=EInvoice` optional dev-only validator suite (`build.ps1 -RequireEInvoice`, `local/einvoice.json`) in §3 and §11.2, and traceability for Q44/AD47/AD48 in §9.

Changes from v0.33 (WP17 built): `T-PERF-01`…`05` as built in `tests/SimpleReports.Benchmarks` (`tests/perf/baseline.json`, wired into `build.ps1 -Full`) and `T-SEC-04` as built in `tests/SimpleReports.Fuzz` (5 s in `build.ps1`, 10 min in `build.ps1 -Full`, configurable via `SR_FUZZ_SECONDS`), with "As built (WP17)" notes in §4.9–§4.10 ([checks/WP17.1_perf.md](checks/WP17.1_perf.md), [checks/WP17.2_perf_fuzz.md](checks/WP17.2_perf_fuzz.md)).

Changes from v0.32 (2026-12-06): **WP25** (the 2 faulty host reports) moved to Phase 2; Phase 1 exit (§8) updated to the **44** Phase 1 host reports.

Changes from v0.31 (WP27.1 built): added `T-LAY-22` (`Wp271CaseTests`, 57 Crystal 13.0.39 subreport border & spacing cases in `tests/layout/crystal/wp27_1_crystal.tsv`, [checks/WP27.1_subreport_border.md](checks/WP27.1_subreport_border.md)) and `ConverterTests.SubreportBorderConvertsOnlyWhenNotNone`.

Changes from v0.30 (WP27 built): added `T-LAY-21` (`Wp27CaseTests`, 12 Crystal 13.0.39 multi-page `keepTogether` subreport cases in `tests/layout/crystal/wp27_crystal.tsv`, [checks/WP27_subreport_pagination.md](checks/WP27_subreport_pagination.md)).

Changes from v0.29 (WP18 built): T-SYN-01, T-SYN-02 and T-SYN-04 as built in `tests/SimpleReports.Synth.Tests` (unit + `Category=Sql` in `build.ps1`), plus two first end-to-end host parity runs ([checks/WP18_synth.md](checks/WP18_synth.md)).

Changes from v0.28 (WP26 built): the WP26 tests as built (§4.12, after the T-CB table); T-LAY-20 is the converter's font mapping plus the parity run of the host report that uses the font, since Crystal draws a generated "Arial (W1)" in another font than the host report's (no family in the RAS model).

Changes from v0.27 (pre-WP26 review): the tests of WP26 and WP18 have IDs of their own (T-LAY-17…20, T-DATA-10, T-API-06/07, T-CB-05/06, T-CLI-06, T-SYN-04); at least three parameter sets per host report (§5); T-PERF-02 and -04 before the first production switch (§7); golden files: reviewed by Claude, intended changes approved by the owner per feature (§4.4); traceability for Q35, Q42, Q43, AD45, AD46 (§9); commit messages checked (§10).

Changes from v0.26 (pre-WP15 review, [work_log.md](work_log.md)): host report count updated to 46 (§1, §8); §3 project names aligned with `SimpleReports.sln`; `T-LAY-07` single-line `TotalPageCount` placeholders documented as intentional unless a report needs multi-line (PQ4, §4.4); `T-SEC-04` random XML/formula fuzzer scheduled for WP17 (`build.ps1` 5 s, `-Full` 10 min; 24 h in WP22, PQ4, §4.10); §5 parity updated for `--select`/`--replace` (IMP-2), `sr render --coverage` on test-copy runs too (IMP-6), `crystal.empty.json` 0-page runs (spec Q43, PQ1) and selective `.rpt` sort-key fixes (PQ2).

Changes from v0.25: WP14 built: T-CB-04 (`SimpleReports.Compare.Tests`), T-CLI-01 for `sr diff`, the PNG goldens of T-PDF-03 and T-FONT-06 (restated) run in `build.ps1` (§4.4, §4.6, §4.11, §4.12 as built). "Content" (no missing text, no extra text) is a verdict of `sr diff` of its own (§5).

Changes from v0.24: WP19 built: the sample application's tests T-BK-01…10 ([sample_bakery_app.md](sample_bakery_app.md) §11) are `tests/Bakery.Tests` and run in `build.ps1`: T-BK-10 in the SQL step, the reprint of an archived invoice in the print step; T-BK-09 also as `sr validate` in `SampleTests`. Besides: the view models without windows, every page in both themes (no binding errors, an automation id on every control), the preview with a printer name (T-GDI-03/T-API-05 tests). Manual: M-BK-01 (owner).

Changes from v0.23: WP20 built: the in-memory and CSV providers' unit tests (`SimpleReports.Data.InMemory.Tests`) and their parity with SQL Server (`InMemoryParityTests`, SQL step) run in `build.ps1` (§4.5 as built). T-BK-10 follows with WP19.

Changes from v0.22: WP13 built: T-CB-03 runs in `build.ps1`; T-CB-01 and T-CB-02 passed on the corpus (§4.12 as built); `CrystalBridge eval-formulas` replaces the K8 harness for new conformance cases.

Changes from v0.21: WP12 built: T-CLI-01 for `sr render`, T-CLI-03 and T-CLI-04 run in `build.ps1`, `sr render --database` in the SQL step; the element frames of the overlay leave every golden Page Model unchanged (§4.11 as built).

Changes from v0.20: WP16 built: the feature samples (`samples/features`) validate, render and cover the XSD; `doc/reference.md` is checked against `sr reference`; T-CLI-05 has its procedure and first task in `tests/agent-loop/`; T-DET-01…03 and T-API-03 include the feature samples (§4.8, §4.11 as built).

Changes from v0.19: WP10 built: T-GDI-01…07, T-FONT-04 and the print and preview cases of T-API-05 run in `build.ps1`; the tests that print through "Microsoft Print to PDF" (Category `Print`) in a step of their own (§4.4, §4.6, §4.7 as built). M-01…M-03 use the dev tool `sr-printcheck` (§6).

Changes from v0.18: WP9 built: T-PDF-01…05 (T-PDF-03 without the PNG goldens, which need WP14's rasterizer), T-DET-01 across processes, T-DET-03 and T-DET-04 run in `build.ps1`; the Page Model reader's tests; T-CLI-01 for `dump-layout` (§4.6, §4.8, §4.11 as built).

Changes from v0.17: WP6 built: T-FONT-01…03 and -05 run in `build.ps1` (`SimpleReports.Core.Tests/Fonts`, `SimpleReports.Pdf.Tests`), and the six WP6 Crystal text cases line by line (`TextCaseTests`, part of T-FONT-02; §4.4 as built). Golden Page Models moved to contract 1.2.

Changes from v0.16: WP11 built: T-API-01…05 (print and preview cases of T-API-05 with WP10), T-HOST-01 widened, T-HOST-02, T-DET-01/02 over all samples and T-DET-03 in part run in `build.ps1` (§4.7, §4.8 as built).

Changes from v0.15: WP8 built: T-LAY-03…13, -15 and -16 run in `build.ps1` (`SimpleReports.Core.Tests/Layout`): the Crystal cases of WP8 and K4 line by line against Crystal's printout, golden Page Models in `tests/layout/golden/`, and the layout rules with the Liberation fonts; RK20/RK22 measured (§4.4 as built). T-LAY-14 dropped with `justify` (spec Q33). T-PDF-03 in part: rectangles, images and text decorations reach the PDF.

Changes from v0.14: WP7 built: T-FX-PN, T-DATA-05 and T-LAY-01/02 (Page Model level) run in `build.ps1` (`SimpleReports.Core.Tests/Engine`), with the subreport instance tests; T-SQL-06 gains the band processor's shared fetch against SQL Server.

Changes from v0.13: WP5 built: T-SQL-01…08 run in `build.ps1` as their own step (`SimpleReports.Data.SqlServer.Tests`, trait `Category=Sql`, §4.5 as built); T-SQL-03 against K10's Crystal row sets with one known difference; T-SQL-07 permission denied not automated on the dev PC; §11.1 updated.

Changes from v0.12: WP4 built: T-DATA-01…09 run in `build.ps1` (`SimpleReports.Core.Tests/Data`); T-DATA-09 restated for AD33 (Crystal's pushdown plus the in-memory re-check replaced the null-safety rule).

Changes from v0.11: WP3 built: the conformance suite runs from `tests/conformance/` (611 cases, §4.2); T-FX unit tests, T-FX-RT, T-SEC-02 and `sr functions` (T-CLI-01) run in `build.ps1`.

Changes from v0.10: the modern-.NET test target is net10.0 instead of net8.0 (.NET 8 support ended).

Changes from v0.9: WP1/WP2 built: the T-DEF tests, T-SEC-01, T-CLI-01/02 (validate, schema) and the architecture tests run in `build.ps1`; `canShrink` dropped (spec v1.9).

Changes from v0.8: capture mode dropped (spec Q40); parity data from the local test copy or synthetic data (§5, new §5.1); T-HOST-04 replaced by T-SYN-01…03; sign-off procedure on the test system (new §7.1).

This plan defines what is tested, how, with which data, where it runs, and when a phase or a converted report counts as done. Test IDs (**T-…**) are referenced from the traceability matrix in §9.

---

## 1. Objectives

1. Prove that the engine renders reports **functionally equivalent to Crystal** within the Q14 thresholds, first for the 46 host reports (Q21, K15), then for the corpus (phase 2).
2. Keep output **deterministic** (G5): the same input gives a byte-identical PDF.
3. Keep the **Claude loop** working (G2, §7): validate, render, dump and diff work without a human, with machine-readable diagnostics.
4. Prove the **host integration** (§15, §17): x86 .NET Framework 4.8, SQL Server through `ReportConnection`, printing and preview.
5. Keep the **open-source rules** (§10): no corpus content in the repository or in any public build.

## 2. Scope

**In scope:** Core (definition, formulas, data, engine, layout, fonts, Page Model), Pdf, WinForms, Data.SqlServer, facade API, CLI, CrystalBridge (extract, render, eval-formulas), Compare.

**Out of scope:** Crystal itself, the host applications' own logic (only the helper module and its call mapping are tested), features the spec drops (charts, cross-tabs, variables, …), pixel-perfect equality (the pixel diff is informational only).

---

## 3. Test levels and suites

| Suite | Project | Runs where | Data | Gate |
|---|---|---|---|---|
| Unit, facade & CLI | `tests/SimpleReports.Core.Tests`, `….Pdf.Tests`, `….ZugFerd.Tests` (WP29), `….Data.SqlServer.Tests` (unit part), `….Data.InMemory.Tests`, `….Tests`, `….Cli.Tests`, `….CrystalBridge.Tests`, `….Compare.Tests`, `Bakery.Tests` | `build.ps1`, before every code/test/`samples`/`reference.md` commit (prose-only doc commits run `check-corpus.ps1` only, AD22) | inline, `/samples` | must pass |
| Formula conformance | `tests/SimpleReports.Core.Tests` (`Expressions/ConformanceTests`) | `build.ps1` | `tests/conformance/*.cases.json` + Crystal results | must pass |
| Golden layout | `tests/SimpleReports.Core.Tests` (`Layout/GoldenTests`) | `build.ps1` | `/samples`, `tests/layout/golden` | must pass |
| SQL integration | `tests/SimpleReports.Data.SqlServer.Tests`, `….Cli.Tests`, `Bakery.Tests` (`Category=Sql`) | `build.ps1` (needs SQL Server Express) | `tests/sql/sqltests.sql` | must pass |
| Renderer & print | `tests/SimpleReports.WinForms.Tests`, `….Tests`, `Bakery.Tests` (`Category=Print`) | `build.ps1` | golden Page Models | must pass |
| E-Invoice validators | `tests/SimpleReports.Pdf.Tests`, `….ZugFerd.Tests`, `Bakery.Tests` (`Category=EInvoice`, WP28/WP29) | `build.ps1` (dev-only optional veraPDF + Mustang/KoSIT; enforced via `-RequireEInvoice`, §11.2) | synthetic PDF/A-3b & CII invoices | must pass when tools present or `-RequireEInvoice` |
| Host smoke (x86) | `tests/HostSmoke.VB` (VB.NET, net48, x86) | `build.ps1` | SQL Server Express | must pass |
| Architecture | `tests/SimpleReports.Architecture.Tests` | `build.ps1` | – | must pass |
| Performance & memory | `tests/SimpleReports.Benchmarks` (BenchmarkDotNet, WP17) | `build.ps1 -Full`, on demand and before each release | generated | thresholds, §4.9 |
| Security & robustness | in unit suites + `tests/SimpleReports.Fuzz` (WP17, PQ4) | `build.ps1` (5 s), `build.ps1 -Full` (10 min; 24 h in WP22) | generated | must pass |
| **Crystal parity** | `CrystalBridge` + `sr diff` batch | **local only** (dev PC with Crystal runtime) | corpus, `local/` | Q14 thresholds |
| Manual | checklists, §6 | dev PC, host test systems | host reports | sign-off |

Frameworks: **xUnit** for all automated suites; golden files with a small in-house helper (`Approve` mode via `SR_UPDATE_GOLDEN=1`); **BenchmarkDotNet** for performance. All are test-only dependencies and are not shipped.

**Target frameworks under test.** Core, Pdf and ZugFerd tests run on **net48** (consumes the netstandard2.0 build) and **net10.0**, so both builds are covered. CLI and architecture tests run on net10.0.

---

## 4. Test areas

### 4.1 Definition and validation (T-DEF)

| ID | Test |
|---|---|
| T-DEF-01 | Every sample report validates against the XSD; every XSD element and attribute is read by the reader and vice versa (sync test). |
| T-DEF-02 | Units: `12mm`, `0.5in`, `72pt`, `1440tw`, no suffix = pt; rounding to 0.01 pt. |
| T-DEF-03 | Styles: `basedOn` chains resolve; cycles give SR1xxx. |
| T-DEF-04 | Semantic validation (C3), one negative case per rule: unknown field (with suggestion), wrong type, element outside section, overlap warning, missing font warning, invalid summary scope, disallowed conditional property, untranslated formula = error. |
| T-DEF-05 | Diagnostics carry correct file, line and column; formula errors point to the column inside the XML. |
| T-DEF-06 | Braces in `Text` render literally (no embedded fields, spec Q33); `{alias.field}` in formulas and `Field` elements resolves to the column (Q22). |
| T-DEF-07 | Subreports embedded in the parent file load with their own `<Data>` and link mapping (Q24). |
| T-DEF-08 | `doc/report_authoring.md`: every XML sample validates against the XSD; every element, attribute, enumeration value and formula function its prose names exists; the element table and the conditional lists name only properties of the element (`AuthoringGuideTests`). |

### 4.2 Formulas (T-FX)

- **Unit tests** for lexer, parser (precedence, `Select Case`, `If` chains, `;` sequences, comments), binder (type inference, cycle detection, reference resolution) and each library function.
- **Formula conformance suite (Q26), T-FX-CONF.** The reference is Crystal itself:
  - Case files `tests/conformance/*.cases.json`: formula text, input field values and types, culture, expected text. The cases are **synthetic** (no corpus content), so they and their results are committed.
  - `CrystalBridge eval-formulas` generates a one-line Crystal report per case, evaluates it with Crystal and writes the expected text. It runs on the dev PC; the automated suite only compares against the committed results.
  - Minimum coverage before the end of phase 0: every function in §4 of the spec; `Round` half-away-from-zero incl. negative values and `.5` edges; double vs. currency arithmetic; null propagation with and without "convert null to default"; string comparison case behaviour; integer division and `Remainder`; `+` with mixed number and string; `ToText` defaults (decimals, thousands separator, dates) for `de-DE` and `en-US`; display of non-exact doubles (1.005, 2.675, 1.115 with two decimals), exact ties (0.5, 2.5, 0.125), small negatives that round to zero, NaN/∞ (K9, AD29); grouping and sorting of `ß`/`ss` and precomposed vs. combining accents (K9); the report options `convertOtherNullsToDefault` and `caseInsensitiveStrings` and Date fields over `datetime` columns (spec Q31); Crystal's default formats for Number, Currency and Date fields (spec Q32); date arithmetic and `Date(…)` constructors; `In`, `To`, `Like`, `StartsWith`.
  - **K8 (2026-11-18):** the first 337 cases and their Crystal results are in `spikes/K8_semantics/` (cases and a results table per report option). Harness rules from K8: report options are set on a clone (`ReportOptions.Clone` + `ModifyReportOptions`); locale-dependent cases read a field, because constant formulas are evaluated when the report is saved.
  - **As built (WP3, 2026-11-23):** `tests/conformance/` holds `record.json` (the one record of table `T` and the runs `base`, `ci0`, `nd1`, `ond1`, `enus` with their report options) and 15 `*.cases.json` files: the 337 K8 cases and 274 cases from the WP3 probes (K8 addendum), each with the text Crystal showed per run. `ConformanceTests` evaluates every case as a named formula on that record, as the harness did, and compares the default display; an expected `#ERROR …` must be an error. Cases are skipped per run with a reason: field-free formulas in `enus` (K8 lesson 3), `Chr` (not in the library), and the two accepted differences (K8 addendum). A second test checks that every function of the library has a case. New cases run through `CrystalBridge eval-formulas` (WP13).
  - Growth rule: every formula bug found later adds a case.
- T-FX-RT: runtime errors (division by zero, bad conversion) produce SR2501 with formula name, position and record number; `TryRenderPdf` returns them without throwing.
- T-FX-PN: `Previous`/`Next`/`PreviousIsNull`/`NextIsNull` at first and last row, across group boundaries, and inside subreport instances (isolation, §3.7 of the spec). **As built (WP7):** `Engine/BandProcessorTests` (main report, incl. `OnFirstRecord`/`OnLastRecord`, `RecordNumber`, group headers seeing the previous group) and `Engine/SubreportTests` (per instance: `Previous`/`Next`, `RecordNumber`, `OnFirstRecord`).

### 4.3 Data phase (T-DATA)

| ID | Test |
|---|---|
| T-DATA-01 | Adapters: `DataTable`, `IDataReader`, `IEnumerable<T>`, JSON, CSV give identical `RowSet`s for the same data; netstandard2.0 JSON reader vs. `System.Text.Json`. |
| T-DATA-02 | Sorting: group keys before record sort, multiple keys, stable order, nulls position, culture-aware string order as Crystal (conformance cases). |
| T-DATA-03 | Grouping "on any change", up to 5 nested levels, empty groups, single-row groups. |
| T-DATA-04 | Group summaries (`sum`, `count`, `avg`, `min`, `max`) shown in group headers equal those in footers. Implicit summaries from formula calls such as `Sum({inv.Amount}, {cust.Name})` (AD20) equal declared ones; a summary over a layout-time formula is a validation error. |
| T-DATA-05 | Running totals: evaluate and reset conditions, `sum`/`count`/`max`/`avg`, restart per subreport instance (with subreports, WP7). **As built (WP7):** all five functions, evaluate on change, group and formula, reset on change, group and formula, the value in group headers and footers, and the restart per instance (`Engine/BandProcessorTests`, `Engine/SubreportTests`). |
| T-DATA-06 | Record selection: built-in, host override (`RecordSelection`), empty override; residual conjuncts evaluated in memory. |
| T-DATA-07 | Row limit: exceeding it stops reading and raises SR3010; `RowCount` reports the count without rendering (H8). |
| T-DATA-08 | Parameters by name and by position (H5; by position is the facade's, run by T-HOST-01); missing required parameter, unknown parameter and a value of the wrong type are errors. |
| T-DATA-09 | Filter model (AD13, AD33): which conjuncts Core offers as filters: field-vs-constant comparisons, lists, ranges, `startswith`/`like`, `IsNull`, boolean fields, `and`/`or`/`not`; constants folded (parameters, `Date(…)`, `CurrentDate`); Date comparisons as day ranges and DateTime as one-second ranges (K10). Functions or arithmetic on the field, formulas, `If`, field against field and null constants are not offered; `Previous`, summaries and page numbers in the selection are SR2104. A provider that applies the filters and one that applies none give the same final rows; a provider with the database's case-insensitive semantics shows Crystal's database effect (K10 §2). |
| T-DATA-10 | A running total over zero evaluated records shows what Crystal shows (`null` or `0`), per function, in the report and in subreport instances (WP26.2). |

### 4.4 Layout (T-LAY)

Golden tests on the Page Model JSON of synthetic sample reports, one or more per feature. Claude reviews each golden file with the PNG overlay when it is written; the owner approves intended layout changes per feature (§12).

| ID | Feature |
|---|---|
| T-LAY-01 | Section order and repetition: report/page header and footer, group headers/footers, details; page header suppressed on first page. |
| T-LAY-02 | Multiple subsections with individual conditional suppression. |

**As built (WP7), at Page Model level without golden files** (`Engine/BandProcessorTests`): T-LAY-01 checks the texts per page and the stacking for report header, page header suppressed on page 1, group headers and footers, details, report footer and page footer; T-LAY-02 checks four details subsections with section and element suppression and `suppressBlank`. Also covered: the stream order with nested groups and subsections, page-independent section properties resolved by the band processor and page-dependent ones on their page, conditional color, bold and italic (an invalid color is SR2501, a formula of the wrong type SR2101). Subreports (`Engine/SubreportTests`): one shared request with the partition and without the link conjunct, `perInstance`, instances cached by link values, a null link value, case-insensitive link values, providers per subreport, unlinked parameters, the in-place layout with the subreport's page header and footer once, blank instances, SR1027. The golden files of T-LAY come with WP8.
| T-LAY-03 | `canGrow` text wrapping, `maxLines`, `suppressBlank`. |
| T-LAY-04 | `keepTogether` (element, section, area and group, AD31), `printAtBottomOfPage` (AD31), `newPageBefore/After` incl. conditional, sections taller than a page. Area keepTogether, group keepTogether and print at bottom of page are compared with Crystal-generated reference cases. Section `keepTogether` is evaluated on the **design height** (a grown section is still split); element `keepTogether` moves the section when the element would split (AD19 rule 6, K4). |
| T-LAY-05 | Repeat group header on new page. |
| T-LAY-06 | Underlay sections; page number reset; `PageNofM` per segment. |
| T-LAY-07 | `PageNofM`/`TotalPageCount` placeholder patching; second pass when `TotalPageCount` affects suppression; non-converging case gives SR4020 after the third pass. |
| T-LAY-08 | Lines and boxes spanning sections, within a page and across page breaks (Q11). |
| T-LAY-09 | Subreports: in-place layout, growth across pages, only allowed section types print, blank-instance suppression, 500-instance report. |
| T-LAY-10 | Alignment (left, center, right), `vAlign`, rotation 0/90/270, padding, borders. |
| T-LAY-11 | Paper sizes: A4 portrait and landscape, custom size, fanfold. |
| T-LAY-12 | Images: fit modes, relative paths, image outside the base folder rejected (SR4010). |
| T-LAY-13 | Per-element fragmentation (AD19, K4 cases d1, d2, d5, d10): each growing element keeps as many whole lines as fit and continues at the top of the next page; growing fields side by side split independently; a subreport splits like a growing field; the line counts on page 1 and the first baselines on page 2 equal the K4 Crystal values. |
| T-LAY-15 | Fixed content and no pushing (AD19 rules 3 and 5, K4 cases d6, d7, d9): a section taller than a page is cut at the body bottom and continues with its offset from the cut; with `keepTogether` it starts on a new page first; fixed elements below a growing element keep their design position. |
| T-LAY-16 | Open details of AD19, each with a Crystal-generated reference case (K4 P5): fixed element straddling the cut, next section after a split section, `keepTogether` element taller than a page (SR4030), report-header pages without page header/footer, subreport continuation offset, subreport page header/footer printed once. |
| T-LAY-17 | Numbers too wide for their field (Q42, WP26.2): `#` as in Crystal for Number, Currency and Integer fields, with the sign, at several widths; the clipping attribute clips instead. Crystal cases `clip_base` and `clip_on`. |
| T-LAY-18 | Named paper sizes have Crystal's size in whole twips, both dimensions, both orientations; a row that ends exactly at the page end fits as in Crystal (WP13 finding 15). |
| T-LAY-19 | WP6's page splits t01 and t06 S18 and repeated group headers in a subreport over several pages, line by line against Crystal. |
| T-LAY-20 | "Arial (W1)" (Q35): the converter maps it to the font Crystal draws (Microsoft Sans Serif), and the host report that uses it passes its parity run. |
| T-LAY-21 | Multi-page `keepTogether` subreport pagination (WP27, finding WP18-1): 12 Crystal cases (`tests/layout/crystal/wp27_crystal.tsv`, `Wp27CaseTests`) covering mid-page, below-text, top-of-page (with/without `ReportHeader`), fitting-on-Page-2, and 3+-page continuation, line by line within 0.5 pt. |
| T-LAY-22 | Subreport border spacing and stroke rendering (WP27.1, follow-up `WP27-1`): 57 Crystal cases (`tests/layout/crystal/wp27_1_crystal.tsv`, `Wp271CaseTests`) across borderless (`none`), single-side (`top`, `bottom`, `left`), `solid`, `dash`, `dot`, and `double` subreport borders, checking both text baselines within 0.5 pt and drawn border strokes within 0.6 pt. |
| T-LAY-23 | Ends of spanning lines and boxes (WP32): 18 Crystal cases (`tests/layout/crystal/wp32_crystal.tsv`, `SpanEndCaseTests`) whose end section prints, is blank or is suppressed, in normal flow, at the bottom of the page, across page breaks and in the page footer; text, lines and boxes within 0.5 pt (box edges 1 pt). |
| T-LAY-24 | Blank sections and reports without records (WP32): 15 Crystal cases (`bl_*`, `em_*` in `tests/layout/crystal/wp32_crystal.tsv`, `BlankAndEmptyCaseTests`): 21 kinds of section content with "suppress blank section", in normal flow and at the bottom of the page; main reports and subreports without records, with 0 to 2 groups, page breaks, null options and record functions; texts within 0.5 pt, lines and boxes within 1 pt. |
| T-LAY-25 | A page break waits and the next section does not print (WP33): 60 Crystal cases (`pb_*`, `pc_*`, `pd_*` in `tests/layout/crystal/wp33_crystal.tsv`, `LayoutRuleTests.WaitingBreak*` and the four tests after them): suppressed by a field, in the design, by the page number or page count, or blank; report footers, group footers and headers, details, break after the report header; texts of every page, page numbers and counts, ends of lines and boxes. |
| ~~T-LAY-14~~ | Dropped: `justify` is not supported (spec Q33, one corpus report). |

**As built (WP8)** in `SimpleReports.Core.Tests/Layout`:
- **Against Crystal** (`CrystalCaseTests`, T-LAY-04…09, -13, -15, -16): the 18 WP8 cases and K4's d1–d4 and d6–d10 are rebuilt as SimpleReports reports; every text line of Crystal's printout (`tests/layout/crystal/wp8_crystal.tsv`, extracted from "Microsoft Print to PDF") must be on the same page within 0.5 pt (K4 d3: 1.1 pt, RK22), no extra text, the same page count; the spanning line and box of w11 match Crystal's drawings within 0.5 pt (1 pt for the box edges). These tests need Arial and Times New Roman and are skipped where the Windows fonts folder lacks them ([checks/WP8_layout.md](checks/WP8_layout.md)).
- **Golden Page Models** (`GoldenTests`, T-LAY-03, -08, -09, -10, -11, -12): `tests/layout/golden/*.report.xml` with their data render to `*.pagemodel.json`, with the Liberation fonts, without warnings, identical on net48 and net10.0. Reviewed by Claude from PNG renderings at approval (2026-11-24); `SR_UPDATE_GOLDEN=1` rewrites them.
- **Rules with the Liberation fonts** (`LayoutRuleTests`), so they also run without the Windows fonts: formula over design value, report-header pages, keep group together, area keepTogether, underlay, line-by-line split versus keepTogether, duplicates restarting on a continuation page, SR1901 for rotated text, SR4011 for a missing image, and T-LAY-09's 500 subreport instances (under 10 s).
- **RK20/RK22** (`ParagraphMeasurementTests`, w12): 120 growing paragraphs: identical breaks 75 % (Arial 10) and 84 % (Times 12), another line count in 5.8 % and 5 %, 19 pages against Crystal's 18.
- Not covered: rotated text (SR1901, not in the corpus); T-LAY-07's multi-line placeholder re-breaking is intentionally omitted unless a report needs it (PQ4: fields with `TotalPageCount` are single-line page-number fields across the corpus and print one line).

Text measurement (T-FONT):

| ID | Test |
|---|---|
| T-FONT-01 | TrueType reader: advance widths for Liberation Sans/Serif match reference values (from FreeType/fontTools, committed as data). TTC files load. |
| T-FONT-02 | Line breaking: spaces, hyphens, long words, empty strings, trailing spaces, non-Latin-1 characters with fallback warning. |
| T-FONT-03 | Font resolution order (configured folder, Windows, Liberation) and the SR4001 fallback warning. |
| T-FONT-05 | Line height (AD25): for Arial, Arial Bold, Times New Roman and Microsoft Sans Serif at 7–14 pt, the computed height equals GDI's `tmHeight + tmExternalLeading` at 600 dpi (reference values generated once on Windows and committed as numbers; the Microsoft fonts themselves are not committed, so the test is skipped where they are missing). |
| T-FONT-06 | Widths (K2): for the same fonts and sizes, the line start of centered and right-aligned text equals Crystal's within 0.5 pt, and within 0.35 pt for all but six of the 222 lines (reference values from the K2 measurements; K2's 0.35 pt is the width difference, a line start also has Crystal's inset of 0.12–0.24 pt). |
| T-FONT-04 | **Same line breaks in PDF and GDI+** (Q27): for every golden report, text lines extracted from the PDF (PdfPig) and from the GDI+ capture (§4.6) equal the Page Model lines. |

**As built (WP6):**
- **T-FONT-01** (`FontTests`): the reader against fontTools for all eight Liberation files: units per em, `hhea`, `OS/2` win metrics, names and style bits, advance and mapping of 333 code points each (`tests/fonts/liberation_metrics.tsv`, written by `tests/fonts/make_reference.py`). Collections: a TTC built in the test from two Liberation files loads every face with the single files' metrics, a face extracts as a single font, and the resolver, the Page Model (`index`) and the PDF use the right face; `cambria.ttc` where Windows has it.
- **T-FONT-02** (`FontTests`, `TextCaseTests`): breaks at spaces, the break spaces counted for alignment, several spaces, no break after a hyphen, long words broken between characters (at least one per line, surrogate pairs whole), empty texts and paragraphs, trailing spaces kept for text objects and dropped for fields, SR4003 once per element for a character the font lacks. Against Crystal: the six WP6 cases (`tests/layout/crystal/wp6_crystal.tsv`) line by line within 0.5 pt, the line count of 66 fixed boxes (t06); the AD26 break differences are listed per case. These need Arial and Times New Roman and are skipped where the Windows fonts folder lacks them.
- **T-FONT-03** (`FontTests`): the first folder with the face wins, a face missing there comes from the next folder, missing folders and broken files are skipped; Arial and Times New Roman fall back to Liberation with SR4001 naming both; an unknown font and Courier New without Liberation Mono are SR4002; a face is loaded once. The order configured folders → Windows folder is the facade's (`ReportEngineOptions`, T-API).
- **T-FONT-05** (`FontTests`): line height and ascent equal GDI's at 600 dpi for the 28 font and size combinations measured in K2 (`tests/fonts/gdi_metrics_600dpi.tsv`); skipped without the Microsoft fonts.
- **T-FONT-06 (WP14)** (`FontTests.LinesStartWhereCrystalStartsThem`): 222 single lines of Arial, Arial Bold, Times New Roman and Microsoft Sans Serif, 7–14 pt, left-aligned, centred and right-aligned, against `tests/fonts/k2_line_starts.tsv` (written by `make_k2_starts.py` from K2's measurements): all within 0.5 pt, 216 within 0.35 pt; skipped without the Microsoft fonts.
- **T-FONT-04 (WP10):** the GDI renderer never breaks lines; T-GDI-01 finds every golden Page Model line, with its text, in the printed PDF, and T-GDI-07 finds each line's ink in the preview where the printer draws it; T-PDF-01 does the same for our PDF.
- A PDF test renders two files with the same face name in one process (AD49).

### 4.5 SQL Server (T-SQL)

Runs against **SQL Server Express** (a named instance, default `.\SQLEXPRESS`; see §11.1 for this dependency) on Windows with a synthetic schema (`tests/sql/schema.sql`, `data.sql`): ~15 tables with names and shapes that mimic the corpus patterns (joins up to 9 tables, aliases used twice, nullable columns, all mapped types).

| ID | Test |
|---|---|
| T-SQL-01 | Generated SQL for inner and left outer joins, aliases, used columns only; unenforced unused tables dropped. Snapshot of SQL text + execution. |
| T-SQL-02 | Type mapping per Q23 for every supported SQL type, incl. nulls. |
| T-SQL-03 | **Selection parity (AD33, K10)**: for each selection case (comparisons, `and`/`or`/`not`, `in`, ranges, `StartsWith`/`like`, `IsNull`, dates, parameters, nullable columns) and each option set (case-insensitive on/off, convert null to default) the engine's rows equal Crystal's record selection on the same SQL Server data. The reference row sets come from CrystalBridge (K10's 63 cases × 4 option sets are the first ones). |
| T-SQL-04 | `ReplaceTable` (H6) and `WithDatabase` (H3) on main report and all subreports. |
| T-SQL-05 | Injection resistance: hostile parameter values, hostile `ReplaceTable` names (SR3101), hostile field names in XML; only `SELECT` statements reach the server (verified with a server-side trace or a login without write rights). |
| T-SQL-06 | Subreport fetch: one query for all instances (`IN` list ≤ 2,000 values and the no-predicate case above that), `perInstance` fallback; instance slices correct. |
| T-SQL-07 | Errors: unreachable server, missing table, permission denied → SR3001 with useful message; timeout honoured. |
| T-SQL-08 | Both providers: `System.Data.SqlClient` (net48) and `Microsoft.Data.SqlClient` (net10.0) give identical row sets. |

T-SQL-01..07 are written against the shared `Data.Sql` layer and run once per dialect (architecture AD11). A new provider (backlog B3) is accepted only when its run of T-SQL-03 (pushdown equivalence) passes against its own test database.

**As built (WP5).** `tests/SimpleReports.Data.SqlServer.Tests`, trait `Category=Sql`, on net48 and net10.0. A fixture creates `SimpleReportsSqlTests_<framework>` (collation `Latin1_General_CI_AS`, as the host database) from `tests/sql/sqltests.sql` plus a small `…_alt` database for `WithDatabase`, and drops both at the end. The schema is synthetic: K10's table, invoices/customers/positions (2,600 invoices for the `IN`-list limit), notes and discounts for joins, copies in `dbo` and `archive` for `ReplaceTable`, a table with every SQL type, a canary table. Instead of the planned ~15-table schema, the join cases are built per test from these tables.

| ID | As built |
|---|---|
| T-SQL-01 | `JoinTests`: SQL text snapshots and counts against independent queries for inner/left outer joins, used columns only, a join over two field pairs from two tables, enforced (default) vs. `enforced="false"` tables (AD41), names with blanks and `]`, the row limit (SR3010), a report without used fields. |
| T-SQL-02 | `TypeMappingTests`: every (SQL type, field type) pair of the mapping table (the test checks that none is missing), rows with values, all nulls and edge values (trailing blanks, bigint beyond 2^53, money limits, fractional seconds, year 1 and 9999); unmapped types and mismatches are SR3023, all at once. |
| T-SQL-03 | `SelectionParityTests`: K10's 63 cases × 4 option sets (`K10/selection.tsv`, Crystal's record selection through ODBC on the same data). 251 equal Crystal; `nd1 d07` (`IsNull` on a date with convert null to default) is the known difference of `k8-nulls` and is pinned. The `todate` set runs with the `ci1` options (K10: the option has no effect at run time). |
| T-SQL-04 | `RedirectTests`: `ReplaceTable` with schema-qualified and plain targets (names ignore case), on a main report and on a subreport request; `WithDatabase` on both, immutability, both together. Subreports go through the same request path; the band processor (WP7) passes the replacements on. |
| T-SQL-05 | `InjectionTests`: hostile values in `=`, `startswith`, `like`, `in`; nine hostile `ReplaceTable` names and a hostile table name in the XML (SR3101 before connecting); hostile column names and aliases (quoted; SR3001). An **Extended Events** session records every statement of the test's connection: all 28 are one parameterized `SELECT`; the canary table is unchanged. |
| T-SQL-06 | `SubreportFetchTests`: `IN` over 50 and 2,000 values, no predicate at 2,001; filters and the `IN` list share the 2,000 parameters; two link fields; null link values; string links sliced with the report's case option; every slice equals the per-instance (`perInstance`) fetch. |
| T-SQL-07 | `ErrorTests`: unreachable server, missing database, table and column, each SR3001 with server, database and reason; a 1 s command timeout against a table lock; cancellation of a blocked query. **Permission denied is not automated:** the dev PC's instance has Windows authentication only and the test login is sysadmin; its message comes from the same mapping (SQL errors 229/230/262/300). |
| WP20 (Q41) | `InMemoryParityTests`: the test database written to a folder of CSV files; the T-SQL-01, -04 and -06 cases give the same row sets from `CsvDataProvider` as from SQL Server: inner and outer joins and their chains, enforced and unenforced links, joins over two field pairs, `ReplaceTable`, another folder for another database, subreport partitions (shared and `perInstance`), every mapped type read and joined with itself, mixed numeric and date types, K10's strings under the case option; the same from registered `DataTable`s; customers and payment terms of the bakery sample. Pinned difference: without `caseInsensitiveStrings` the in-memory join is case-sensitive. |
| T-SQL-08 | `ProviderParityTests`: a canonical dump (kinds, literals, the bits of every double) of 36 row sets is compared with `tests/sql/golden/rowsets.txt` on both runtimes, so both providers give the same rows. |

### 4.6 Rendering (T-PDF, T-GDI)

| ID | Test |
|---|---|
| T-PDF-01 | Every golden Page Model renders to PDF; PdfPig extracts every text line with position within 0.1 pt of the Page Model. |
| T-PDF-02 | Fonts are embedded and subset; no Microsoft fonts in test output (tests use `/fonts` with Liberation only). |
| T-PDF-03 | **In part (WP8, `PrimitivePdfTests`):** rectangles with stroke, fill and radius, images (stretched and clipped), underline and strike-through reach the PDF, deterministically. Lines, boxes (radius, fill), images, colors, rotation drawn as specified (PdfPig path/graphics checks plus PNG golden for a few pages). |
| T-PDF-05 | **Retired (WP31.10), replaced by T-PDF-08.** Post-save layer (AD23): subset tags, XMP UUIDs and trailer comment are replaced with deterministic values of the same length; the xref stays valid (PdfPig opens the file, offsets checked); the test fails if PDFsharp's output format changes. With own XMP: veraPDF PDF/A-3b passes (dev PC, when B1 is implemented). |
| T-PDF-04 | Font cache (AD49): two engines with different font folders render in parallel in one process with the correct fonts. |
| T-PDF-06 | Visual equality of the own writer and PDFsharp: every golden Page Model, every sample and one page per PW-S scenario, rasterised with PDFium; at 300 dpi, every pixel must fit the 3 x 3 pixels around it in the other image, within 64 of 255 per colour channel, in both directions (`WP31-Q6`). |
| T-PDF-07 | Content equality: PdfPig reads the same letters (within 0.4 pt), lines, boxes and clips (within 0.002 pt) and colours from both files. |
| T-PDF-08 | Structure: xref entries, stream lengths, exactly one xref section, no PDFsharp traces. Replaces T-PDF-05. |
| T-PDF-09 | Font subsets: composite glyphs, TTC faces, same-named fonts, missing glyphs, characters outside the BMP. |
| T-PDF-10 | Image matrix of [pdf_writer_spec.md](pdf_writer_spec.md) §3.4; unsupported and damaged files give the diagnostic. |
| T-GDI-01 | Printing through "Microsoft Print to PDF" (600 dpi GDI printer path): every glyph of every text line within 0.5 pt of the Page Model (K3 measured 0.17 pt), extracted with PdfPig; fonts from the Page Model's files (AD16, G2), also when they are not installed. |
| T-GDI-05 | Text reaches the printer as **real text**: the printed PDF contains fonts and text operators and no images for text lines (K3 finding 1); file size stays in the range of the PDF renderer's output. |
| T-GDI-06 | Font identity: a font with the same face name but a different file than the Page Model's (simulated by a renamed font) gives SR5030; a face that was registered twice is not duplicated. |
| T-GDI-07 | Preview: the same Page Model rendered through `PreviewPrintController` into an image matches the printed positions (AD16 G3); text is in the preview metafile as glyph outlines, without text records that would need the font installed (M-02). |
| T-GDI-02 | Hard-margin compensation: with simulated `HardMarginX/Y`, objects land at report positions. |
| T-GDI-03 | `Print` with an invalid printer name gives SR5001; copies/collate/duplex set on `PrinterSettings`. |
| T-GDI-04 | Preview "Save as PDF" writes the same bytes as `RenderPdf` for the same request. |

**As built (WP9):** `tests/SimpleReports.Pdf.Tests` on net48 and net10.0, with the Liberation fonts only.
- T-PDF-01 (`GoldenPdfTests`): every golden Page Model of `tests/layout/golden/` is read back with `PageModelJsonReader` and drawn; PdfPig finds every non-blank text line within 0.1 pt of its x and baseline, the page count and page sizes match. The spike report keeps its own case (`SpikePdfTests`).
- T-PDF-02: every embedded font is a `SRxxxx+` subset of a Liberation file, one `FontFile2` per font used, each font program smaller than half of the smallest source file.
- T-PDF-03 (`GraphicsPdfTests`): PdfPig reads back each line's position, length, width, color and dash pattern (solid, dash, dot), each rectangle's box, stroke, fill and dash, a rounded box as curves, and a stretched image's box. Rotation is not a Page Model feature (SR1901); the PNG goldens (WP14, `SimpleReports.Compare.Tests`, net10.0): page 1 of `lay08`, `lay10` and `lay12` rasterized by PDFium at 72 dpi equals `tests/layout/golden/<name>-1.png` (no pixel more than 16 of 255 off).
- T-PDF-04 (`FontResolverPdfTests`): two `ReportProcessor`s whose folders hold two different fonts under one family name ("Probe Sans", made from Liberation Sans and Serif with `tests/Shared/FontRenamer.cs`) render 40 times in parallel; each PDF's glyph advances add up to its own Page Model's line widths, and every render equals the first. 
- T-PDF-08 (before WP31: T-PDF-05): on every golden file, every in-use xref entry points at its object and startxref at the table; no random subset tags and no runtime comment remain.
- **Own writer (WP31).** "Both renderers" below held until WP31.10; since then the public renderer is the own writer, and each test runs once. **WP31.3:** T-PDF-01, -02, -05 and T-DET-01 of `GoldenPdfTests` run with both renderers. `PdfWriterTests` checks each letter's position (0.02 pt), structure (T-PDF-08) and the document ID; `FontProgramTests` (Core) checks the font subsets. **WP31.4:** T-PDF-04 and the font collection tests run with both renderers; `PdfWriterFontTests` is T-PDF-09. **WP31.5:** `GraphicsPdfTests` (T-PDF-03) runs lines and boxes with both renderers; `tests/SimpleReports.PdfVisual.Tests` (net10.0) holds T-PDF-06, with the rule decided in `WP31-Q6`, and T-PDF-07. **WP31.6:** `ImagePdfTests` is T-PDF-10 with the files of `tests/Shared/ImageCases.cs`; `ImagesShowTheirPixels` checks the same files in PDFium. **WP31.7:** T-EI-01, -02, -03 and -05 run with both renderers; `PdfWriterPdfATests` checks attachments, metadata and the document ID; `EverythingTheOwnWriterDrawsPassesVeraPdf3b` sends all fonts and image types through veraPDF. No expected gaps are left.
- The Page Model reader (`SimpleReports.Core.Tests/PageModel`): every golden file reads back to the same text on both runtimes (System.Text.Json on net10.0, the own reader on net48), its files resolve by name and hash; SR5010, SR5011 with the place, SR5012 for a missing and for a changed file; a later minor version skips unknown fields and primitives.

**As built (WP10):** `tests/SimpleReports.WinForms.Tests` on net48 and net10.0-windows, with the Liberation fonts, which are not installed in Windows. The tests marked Category `Print` print through "Microsoft Print to PDF" (`PrintToFile`) and run in their own `build.ps1` step, skipped with a warning where that printer is missing.
- T-GDI-01 (`PrintTests`): every golden Page Model printed through the product path; PdfPig finds every non-blank line and every visible glyph within 0.5 pt of the line start plus the advances before it (measured: at most 0.108 pt horizontally, 0.06 pt vertically). Spaces are not compared (the driver misplaces them, K14). A paper the printer has (A4, A4 landscape, A5) is the printed page size.
- T-GDI-02 (`RendererTests`): the page drawn into a 150 dpi bitmap with a simulated printable-area offset is the page without it, moved by exactly that offset, pixel for pixel (text, lines, boxes, images); a box and a text line at their device pixels at 300 dpi. With a real printer, the offset is `PHYSICALOFFSETX/Y`; a preview page has none (checked on the dev PC with a printer with 4 mm hard margins: the preview is not shifted).
- T-GDI-03: an unknown or empty printer name is SR5001; copies, collation, duplex (long edge) or simplex on `PrinterSettings`; `StandardPrintController`; paper size and orientation from the page (a printer paper within 1 mm, else a custom size).
- T-GDI-04: the preview's "Save as PDF" writes the bytes of `PdfRenderer` for the Page Model, and through the facade the bytes of `RenderPdf` for the same request (`PrintPreviewApiTests`).
- T-GDI-05: the printed PDF embeds a TrueType program for every font used, has no Type 3 fonts, as many letters as the Page Model has glyphs, images only for image items, and stays below 4 × our PDF + 200 kB.
- T-GDI-06: two files with the face name "Probe Gdi" (Liberation Sans and Serif renamed, `tests/Shared/FontRenamer.cs`) loaded in one process: GDI selects one of them, so exactly one of the two Page Models gives SR5030 with a suggestion; a file registered twice, or the same bytes under another path, is loaded once; every golden Page Model's fonts verify.
- T-GDI-07: the pages `PreviewPrintController` records (as `PrintPreviewDialog` does) hold no text records (neither GDI `EMR_EXTTEXTOUTW` nor GDI+ `DrawString`): text is glyph outlines. Rasterized at 300 dpi, every unclipped line's ink starts and ends within 0.5 pt of where the printer's GDI path draws it. Before M-02 the preview replayed the printer's GDI text records, which looked jagged and unevenly spaced on screen. The preview's metafile maps its reference printer's integer millimetre size, so a printer whose resolution does not divide evenly shows the preview up to 0.25 % wider or narrower on screen (text and graphics alike); the printout is not affected.
- G1: the per-glyph advances of every golden line end within half a device pixel of x + width at 96, 300 and 600 dpi.

### 4.7 API and host integration (T-API, T-HOST)

| ID | Test |
|---|---|
| T-API-01 | VB.NET usage compiles and runs exactly as in spec §15.1 (the HostSmoke project is that code). |
| T-API-02 | `ReportException` carries all diagnostics; `TryRenderPdf` never throws for report errors; the engine never shows UI. |
| T-API-03 | Thread safety: one `ReportEngine`, 8 threads × 50 renders of different reports; results identical to sequential renders; no static state (architecture test bans static mutable fields). |
| T-API-04 | Definition cache: a changed file on disk is reloaded; unchanged file is not re-parsed. |
| T-API-05 | `Report.Diagnostics` (AD21) holds the warnings and errors of the last call for `RowCount`, `RenderPdf`, `Print` and `ShowPreview`. |
| T-API-06 | AD45 (WP26.1): `Parameters`, `HasTable`; `SetParameterFromText` for every row of the table in architecture §10, in de-DE and en-US, with the PC's regional settings changed, with the culture set after the text; SR1105 without an exception in `TryRenderPdf`; empty text leaves the default. Also from VB (HostSmoke). |
| T-API-07 | AD46 (WP26.3): a report without pages: `Print`, `Print()`, `ShowPreview`, `RenderPdf` (SR5003), `TryRenderPdf` with path and stream; an older file at the path is gone afterwards, SR5002 when it is locked; without the option one page as before. |
| T-HOST-01 | **x86 smoke**: the VB.NET net48 x86 test app loads the facade, reads SQL Server Express through `ReportConnection`, renders PDF, uses `WithDatabase`, `RecordSelection`, `ReplaceTable`, `SetParameter(index)`, `RowCount`. |
| T-HOST-02 | AnyCPU check: no native binaries in any shipped package (package content scan), and no dependencies other than our own packages and the listed third-party ones (since WP31.10). |
| ~~T-HOST-04~~ | Capture mode: dropped (spec Q40). Replaced by T-SYN-01…03 (§5.1). |
| T-HOST-03 | Host helper module (one per host, tested in the host repo): `<name>.report.xml` present → SimpleReports, absent → Crystal; `"-"` → empty selection; `"*+,x,old,new"` → `ReplaceTable`. |

**As built (WP11):** T-API-02…05 in `tests/SimpleReports.Tests` (net48 and net10.0-windows, through the facade): every error kind reaches `TryRenderPdf`'s result (SR2501, SR3004, SR3010, SR3020, SR5002); T-API-03 renders all samples 8 × 50 times on one engine; T-API-04 on `ReportProcessor` (same instance for an unchanged file, reload on a changed time or length, least-recently-used eviction); T-API-05 for `RowCount` and the renders; **WP10:** for `Print` (the printer is checked before the data is read: only SR5001; a printed job keeps the layout's SR4001) and `ShowPreview` (report errors before any window; the preview keeps the layout's warnings). T-API-01 and T-HOST-01 are `tests/HostSmoke.VB` (x86, against SQL Server Express): the spec §15.1 code, `TryRenderPdf`, `FromConnectionString`, and `SetData` with the host's own `DataTable`, which gives the same Page Model as `ReportConnection`. T-HOST-02: an architecture test checks the built product assemblies (IL only, AnyCPU), and `build.ps1 -Pack` scans every package (`tools/check-packages.ps1`).

### 4.8 Determinism (T-DET)

| ID | Test |
|---|---|
| T-DET-01 | Render every sample twice in one process and in two processes: byte-identical PDF and Page Model JSON. |
| T-DET-02 | Identical output for all samples rendered with the net48 and the net10.0 builds, compared **after decompressing all PDF streams** (.NET's Deflate output differs between the runtimes, architecture AD24); the Page Model JSON must be byte-identical; the net8+ test processes use NLS culture data (AD18). |
| T-DET-03 | Output does not depend on the machine's current culture or clock when `Culture` and `Now` are set (run under `de-DE`, `en-US`, `tr-TR`, different time zones). |
| T-DET-04 | Banned-API analyzer: no `DateTime.Now`, `CultureInfo.CurrentCulture`, `Guid.NewGuid`, `Random`, unordered `Dictionary` iteration, `double.ToString`/`float.ToString` (AD29) and `char.GetUnicodeCategory`/`char.IsLetter`/`IsPunctuation`/`IsSymbol`/`IsSeparator` (AD30) in output paths. |
| T-DET-05 | Culture regression (from K9): the formatting, parsing, casing, comparison and search calls Core uses, run over K9's synthetic values in `de-DE` and `en-US` on net48 x86 and net8.0 (NLS); results must be identical. |

**As built (WP9):** T-DET-01 also across processes: `tests/SimpleReports.DetRunner` (net48 and net10.0-windows) renders every sample in a process of its own under `tr-TR` and prints the hashes of the Page Model JSON and the PDF bytes, which must equal the test process's. T-DET-03: every sample under the thread cultures `tr-TR`, `en-US` and `de-DE` (culture and UI culture) gives the same bytes. The time zone cannot be changed per process on Windows; instead the banned-API list forbids `TimeZoneInfo.Local`, `ToLocalTime`, `ToUniversalTime` and the conversions below the facade, and the PDF dates are written as text from `RenderRequest.Now` (AD23). T-DET-04: the analyzer list (`src/BannedSymbols.txt`) with the architecture test on its key entries. "Unordered `Dictionary` iteration" cannot be expressed in the analyzer; an iteration order that reached the output would show in T-DET-01/02 (same bytes across processes and runtimes), which is the check for it.

**As built (WP11):** `tests/SimpleReports.Tests/DeterminismTests` renders every sample (the spike report, the feature samples in `samples/features` since WP16, and all golden layout reports) through the facade. T-DET-01: two engines in one process give the same bytes. T-DET-02: both runtimes must match one approved file, `tests/det/samples.sha256`, with the hash of the Page Model JSON and the hash of the PDF with every Flate stream decompressed and the size-dependent parts (stream lengths, xref, startxref, the padding of the fixed trailer comment, AD23) left out; each run writes its normalized PDFs to `TestResults/det/<runtime>/` for diffing. `SR_UPDATE_GOLDEN=1` writes the file anew. T-DET-03 in part: the thread culture does not change the output.

### 4.9 Performance and memory (T-PERF)

| ID | Requirement | Threshold |
|---|---|---|
| T-PERF-01 | Typical report, ≤ 50 pages, CLI cold start (C7) | < 1 s |
| T-PERF-02 | 1,000 pages (§9) | < 10 s |
| T-PERF-03 | Formula evaluation: 100k rows × 30 formulas, on net48 x86 and net10.0 (K13 prototype: 0.32 s on net48 x86, 0.15 s on net8.0) | < 2 s |
| T-PERF-04 | Peak memory, synthetic report shaped like the largest host report (23k rows × 30 columns, joins, subreport) in an **x86 net48** process | < 400 MB (estimate 100–250 MB, Q25) |
| T-PERF-05 | Row limit hit at 500,000 rows fails in < 5 s without exceeding 1 GB in x86 | pass/fail |
| T-PERF-06 | *(WP31, on demand while the frozen PDFsharp copy exists)* Own PDF writer against PDFsharp, scenarios PW-S01…19 ([pdf_writer_spec.md](pdf_writer_spec.md) §5), both runtimes, side by side | ≤ 50 % of PDFsharp's time in each scenario |
| T-PERF-07 | Own PDF writer against its stored baseline, scenarios PW-S01…19, both runtimes | ≤ 120 % |
| T-PERF-08 | *(WP31, on demand, with T-PERF-06)* Peak memory and file size per scenario | PW-P06, PW-P07 |

Results are tracked over time; a regression > 20 % against the last release fails the `-Full` run.

**As built (WP17):** `tests/SimpleReports.Benchmarks` (multi-targeted `net48` x86 with `<PlatformTarget>x86</PlatformTarget>` and `net10.0` x64; `IsPackable=false`) runs `--check all --baseline tests/perf/baseline.json` in `build.ps1 -Full` (invoking both compiled executables directly so `net48` always asserts `IntPtr.Size == 4`) and `--bench` via `BenchmarkDotNet` (`0.15.8`, MIT, test-only) for `[MemoryDiagnoser]` profiling. `T-PERF-04` and `T-PERF-05` execute in fresh isolated `net48` x86 child processes asserting OS `PeakWorkingSet64`; `T-PERF-05` uses a streaming fake `DbConnection`/`DbDataReader` into `SqlDataProvider` plus a `HashJoin` fan-out check; `T-PERF-01` spawns the compiled `sr.exe` directly. `tests/perf/baseline.json` enforces ≤ 1.20 × baseline (with a 50 ms / 10 MB noise floor), overridable via `SR_SKIP_PERF_BASELINE=1` or updated via `SR_UPDATE_PERF_BASELINE=1`. Results: [checks/WP17.1_perf.md](checks/WP17.1_perf.md), [checks/WP17.2_perf_fuzz.md](checks/WP17.2_perf_fuzz.md).

**As built (WP31.1):** `SimpleReports.Benchmarks --pdf [ids|all] [--candidate name] [--limit 0.5]` compares two PDF renderers side by side (T-PERF-06, T-PERF-08) over PW-S01…19; `tests/SimpleReports.PdfSharpBaseline` holds the frozen PDFsharp renderer of 0.4.0. PDFsharp against itself gives 0.97–1.04. Results: [checks/WP31.1_baseline.md](checks/WP31.1_baseline.md). From WP31.8 to WP31.9 it was part of `build.ps1 -Full`.

**As built (WP31.10):** `SimpleReports.Benchmarks --pdf-check all --baseline tests/perf/baseline.json` is T-PERF-07 and runs in `build.ps1 -Full` on both runtimes. A scenario that is more than 20 % slower than its stored time (and by more than 0.1 ms, or 10 ms for the cold start) is measured up to three times and fails only when it is too slow each time. PW-S03 and PW-S14 also check peak memory. `SR_UPDATE_PERF_BASELINE=1` stores new times. T-PERF-06 and T-PERF-08 run on demand, for example after a change of the writer: `SimpleReports.Benchmarks.exe --pdf all --candidate product --limit 0.5`, on both runtimes.

### 4.10 Security and robustness (T-SEC)

| ID | Test |
|---|---|
| T-SEC-01 | XML with DTD, external entities, billion-laughs → rejected. Oversized input → SR1xxx, no crash. |
| T-SEC-02 | Formula language has no I/O; fuzzed formulas never throw anything but diagnostics (no `NullReferenceException`, no stack overflow on deep nesting: depth limit). |
| T-SEC-03 | Image path traversal (`..\..\`, absolute paths, UNC) rejected. |
| T-SEC-04 | Fuzzing (random generation from the XSD and grammar) of the XML reader, formula parser, Page Model JSON, parameter text, Factur-X, and ZUGFeRD (`tests/SimpleReports.Fuzz`, PQ4): ~6 s in every `build.ps1` run, 10 min in every `-Full` run (WP17), and 3 CPU-hours (6 targets × 0.5 h, reduced from 24 h per owner decision 2026-12-17) in Phase 2 hardening (WP22); unhandled exception or crash = bug. |
| T-SEC-05 | SQL: see T-SQL-05. |

**As built (WP17, extended pre-WP22):** `tests/SimpleReports.Fuzz` (`net10.0`, `IsPackable=false`) implements `T-SEC-04` with deterministic `SplitMix64` structure-aware + mutational fuzzers across six targets: formula lexer/parser/compiler/evaluator (`FormulaFuzzer`), XML reader/validator (`XmlFuzzer`), Page Model JSON reader (`PageModelJsonFuzzer`), culture-aware parameter text binding (`ParameterTextFuzzer`, AD45), Factur-X / PDF/A-3b options & XML inspection (`FacturXFuzzer`, WP28), and ZUGFeRD validator/CII writer (`ZugFerdFuzzer`, WP29), writing any crash input and seed to `TestResults/fuzz/`. `FuzzSmokeTests` runs ~6 s (1 s per target) in every normal `build.ps1`; `FuzzExtendedTests` (`Category=Full`) runs 10 min (100 s per target) in `build.ps1 -Full`, overridable via `SR_FUZZ_SECONDS` and `SR_FUZZ_SEED` for WP22's iterative sharded soak ([WP22_plan.md](WP22_plan.md)). Five unhandled exceptions discovered by fuzzing (`ReportReader.DetectEncoding`, `Units.TryParseLength`, `Json.Parse` unpaired UTF-16 surrogates, `ZugFerdValidator` decimal overflow, and `ZugFerdWriter` illegal XML 1.0 control characters) were fixed and pinned in unit tests.

**As built (WP31.8):** two more targets, `PdfImageFuzzer` (PNG, BMP, JPEG) and `PdfFontFuzzer`, for the own PDF writer. They also fail on excessive time or memory. The smoke run takes ~8 s, and the 10 minutes of `-Full` are 75 s per target. One crash was found and pinned in `ImagePdfTests` ([checks/WP31.8_hardening.md](checks/WP31.8_hardening.md)).

### 4.11 CLI and Claude loop (T-CLI)

| ID | Test |
|---|---|
| T-CLI-01 | Every command (`validate`, `render`, `dump-layout`, `schema`, `functions`, `diff`) with valid and invalid input; exit codes 0/1/2/3. |
| T-CLI-02 | `--format json` diagnostics validate against a published JSON schema; contain code, severity, file, line, column, message, suggestion (C2). |
| T-CLI-03 | `sr render report.xml` works with `<SampleData>` and with `*.data.json` next to it (C8). |
| T-CLI-04 | `--png` and `--overlay` produce images with element bounds and names (C9). |
| T-CLI-05 | **Agent loop scenario**: from an empty folder, Claude writes a report from a written description using only `sr schema`, `sr functions` and diagnostics, and reaches a valid render. Run manually per phase; findings feed C5 documentation fixes. |
| T-CLI-06 | AD46 (WP26.3): `sr render` of a report without pages writes nothing, deletes the PDF and images of an earlier run and exits with 0; the 0-page Page Model of `dump-layout` reads back; `sr diff` of it. |

**As built (WP9):** `sr dump-layout` in `tests/SimpleReports.Cli.Tests/DumpLayoutTests`: every golden report, with its data files found next to it, writes exactly its golden Page Model; CSV data, `--param`, `--out` (diagnostics summary on standard output), `--data` over the file next to the report, SR3004 with a hint when there is no data, a broken data file as a report error in `--format json`, identical output for identical input with `--now`, and usage errors (exit 2) for missing or bad options and an unknown subreport.

**As built (WP16):** `tests/SimpleReports.Cli.Tests/SampleTests`: every report in `samples/features` validates without errors and without warnings other than SR4001 (the repository has only the Liberation fonts), renders through `sr dump-layout` with the data files next to it, starts with a comment that says what it shows, and is listed in the folder's README. `ReferenceTests`: `doc/reference.md` equals `sr reference` (`SR_UPDATE_GOLDEN=1` writes it), names every XSD element, attribute and value type, every function and every diagnostic code, and has no link without an anchor. `tests/SimpleReports.Core.Tests/Definition/SampleCoverageTests`: the feature samples together use every element and attribute of the XSD, except `Formula/@status` (untranslated fails validation), `rotation` (SR1901) and `Subreport/@suppress` (shown on the other elements). T-CLI-05: procedure, rules, pass criteria and run record in `tests/agent-loop/README.md`, task 01 (sales by region), `start.ps1` prepares a run folder outside the repository. First run 2026-11-27: passed after 2 runs, 12 findings, 10 fixed ([checks/T-CLI-05_2026-11-27.md](checks/T-CLI-05_2026-11-27.md)); `ReferenceTests` also checks that `sr reference` points into no project document (spec §, AD, Q).

**As built (WP12):** `tests/SimpleReports.Cli.Tests/RenderTests`: T-CLI-01 for `sr render`: the PDF next to the report with the pages and records in the summary, byte-identical PDFs for identical input with `--now`, a report with errors writes nothing (exit 1), SR3004 with a hint at `<SampleData>`, SR5002 for an output that cannot be written, `--format json` with `outputs` against the published schema (T-CLI-02), usage errors (exit 2) for bad `--dpi`, `--pages`, `--pages` without images, `--database` without a server. T-CLI-03: the feature sample `09_sample_data` (JSON `<SampleData>` in the report, CSV in its subreport, no data file) renders; a data file next to the report wins over `<SampleData>`, for the main report and for the subreport separately; `--data` wins too. T-CLI-04: `--png` writes one image per page at the requested resolution; `--overlay` draws each element's box on exactly the pixel rows and columns of its edges (white in the plain image) and its name in the element color at its top left; `--pages` selects images and images of pages a new render no longer has are deleted. `tests/SimpleReports.Core.Tests/Layout/FrameTests`: the frames are the design boxes where the sections printed, one per page for a growing element split across pages, subreport sections inside the subreport's box; `GoldenTests.ElementFramesLeaveTheLayoutAsItIs`: every golden report gives the same Page Model with frames recorded, and every page has its section frames. `DefinitionTests`: `<SampleData>` as JSON and indented CSV, and its checks on load (SR3022, SR3021, SR1028). `RenderSqlTests` (Category `Sql`, in `build.ps1`'s SQL step): `--server`/`--database` give the same Page Model as the same rows in a file; a missing database is SR3001. 

**As built (WP14):** `tests/SimpleReports.Cli.Tests/DiffTests`: T-CLI-01 for `sr diff`: a Page Model, a report with render options and a PDF with its Page Model as ours; both report files next to ours or in `--out`; exit 1 for a difference, SR5040 for a reference that is no PDF, SR5011 and report errors for ours; the note when font or image files are missing, and `--images`; `--batch` with nested folders, one side missing, a broken reference, and the summary; `--format json` with `comparisons` against the published schema (T-CLI-02); usage errors (exit 2).

### 4.12 Crystal tooling (T-CB)

| ID | Test |
|---|---|
| T-CB-01 | `inventory` on the corpus reproduces the spec §12 figures (± changes in the corpus). Local only. |
| T-CB-02 | `extract` on every corpus report finishes without exceptions; every output validates or reports only SR2201 untranslated formulas and listed approximations in `conversion.json`. Local only. |
| T-CB-03 | Extractor unit tests on synthetic `.rpt`-free inputs: twips → pt, condition-formula slots read by index, link and join type mapping. |
| T-CB-04 | `sr diff` self-test (K14): runs built from a reference PDF score 100 % against it; injected errors (1.5 pt shift passes, 3 pt shift and a move by 1.5 lines fail, a changed letter is missing) are detected exactly; page-count mismatch fails level 1; a line drawn too long, left out or moved by 5 pt fails the lines only, moved by 1.5 pt it passes (WP32); runs are lines of text objects, compared by the start of the first glyph and by content without whitespace (spec §8.3, AD35). |
| T-CB-05 | WP26.1: Crystal's SQL for linked subreports and from the redirected database (dev PC); the 6 host subreport reports list no subreport without SQL. |
| T-CB-06 | WP26.3: `crystal.empty.json` against a 0-page Page Model passes; 0 pages on one side only fails level 1, in both directions; a folder with both `crystal.pdf` and `crystal.empty.json` is an error. |

**As built (WP26, 2026-12-02, [checks/WP26_layout.md](checks/WP26_layout.md)):**
- **WP26.1.** T-API-06: `tests/SimpleReports.Tests/ParameterTests` (every row of the table in architecture §10 in de-DE and en-US, the culture set after the text, a changed copy of de-DE as thread and report culture, SR1105 through `TryRenderPdf`, empty texts, the last setter wins) and `HostSmoke.VB` (`Parameters`, `SetParameterFromText`, SR1105, `HasTable`). T-SYN-03 and T-CLI-01 (`--select`, `--replace`, `--coverage`, `samples`): `tests/SimpleReports.Cli.Tests/CoverageTests` (counts of a report with a section, element, color and page-number condition and a subreport with its own selection; the same Page Model with and without `--coverage`; the last layout pass only) and `RenderSqlTests.CoverageCountsPushedConjuncts` (conjuncts SQL Server applied, counted on all 150 rows). T-CB-05: the six host subreport reports extracted with `--database`, on the dev PC: no "unenforced links not checked" (records in `local/wp26`); synthetic: `ConverterTests.TablesMissingInCrystalsQueryAreNotEnforced`.
- **WP26.2.** T-LAY-17, T-LAY-19: `tests/SimpleReports.Core.Tests/Layout/Wp26CaseTests` rebuilds 79 Crystal cases (`tests/layout/crystal/wp26_crystal.tsv`) and compares every text line within 0.5 pt (0.6 pt for the Courier New column of n2); `AllowClippingCutsTheNumberInstead`. T-LAY-18: `PaperSizeTests` (sizes and the exactly filled body, every named size and orientation). T-LAY-20: `ConverterTests.ArialW1BecomesMicrosoftSansSerif` and the S3 parity run of R5. T-DATA-10: `DataPhaseTests.RunningTotalsOverNoEvaluatedRecord`. T-DEF-01 and the sample coverage include `allowClipping`. T-DET-02: golden Page Models, PNGs and `tests/det/samples.sha256` re-approved once (written on net10.0, net48 equal). The five S3 host reports: R1, R3, R4 pass; R2 differs by one number at the `#` threshold, R5 by its tied sort keys (Q38).
- **WP26.3.** T-API-07: `tests/SimpleReports.Tests/EmptyReportTests` (`RenderPdf` SR5003 with the older file deleted, a stream without bytes, `TryRenderPdf` with path and stream, SR5002 for a locked older file, `Print()` without a dialog, SR5001, the preview's notice with print and save disabled; without the option one page). The spooled-nothing check of `Print(printer)` is covered by the early return before the print document is made. T-CLI-06 and T-CB-06: `tests/SimpleReports.Cli.Tests/EmptyRunTests`. Converter: `ConverterTests.AnEmptyRunWithoutPrintoutSetsSuppressIfNoRecords`.

**As built (WP13, 2026-11-29, [checks/WP13_crystalbridge.md](checks/WP13_crystalbridge.md)):** T-CB-03 in `tests/SimpleReports.CrystalBridge.Tests` (net48, net10.0; 83 tests on synthetic RAS XML: units, colors, data model and links, unenforced links, groups, sorts, running totals, conditional slots by name, area page breaks (one case rendered), formats, pictures, subreports, sort keys, formula repair, snapshots, the notation of the conformance files, inventory). T-CB-01: `CrystalBridge inventory` over 551 reports gives the figures of spec §12 ± the added reports. T-CB-02: `CrystalBridge extract --no-sql` over 551 reports: 548 valid, 3 with only SR2201, no exception. `CrystalBridge eval-formulas tests/conformance` reproduces the whole suite. `build.ps1` builds CrystalBridge where the runtime is installed.

**As built (WP14, 2026-12-01, [checks/WP14_diff.md](checks/WP14_diff.md)):** T-CB-04 in `tests/SimpleReports.Compare.Tests` (net10.0): every golden Page Model against its own PDF passes all levels with 100 %; injected errors are detected exactly, on synthetic pages and, on the dev PC, on eight Crystal printouts of K2 and K4; the rules of levels 1 and 2 one by one (tolerances, whitespace, leading blanks, other page, wrong numbers, order of matching, overflowing fields, clipped text, line breaks, section sequences, ties); page-count mismatch, wrong value and shift each fail their own verdict only; the JSON, HTML and summary files; the pixel comparison.

### 4.13 Electronic Invoices (T-EI, spec Q44, AD47, AD48)

Planned in **WP28** (B1) and **WP29** (B2), matching [einvoice_spec.md](einvoice_spec.md) §5 and [einvoice_plan.md](einvoice_plan.md):

| ID | Scope | Test / pass criterion |
|---|---|---|
| T-EI-01 | B1 PDF/A-3b conformance (`Category=EInvoice`, WP28) | Generated PDFs (minimal, multi-page, RGBA PNG + RGB PNG + JPEG + BMP images, single `factur-x.xml`, multi-attachment) pass **veraPDF** flavour `3b` with 0 failed rules. |
| T-EI-02 | B1 determinism (WP28) | Repeated renders produce byte-identical PDF/A-3b output on `net48` and `net10.0`; cross-runtime comparison after stream decompression is byte-identical (AD24, G5); zero random UUIDs or wall-clock dates; changing attachment bytes changes `/ID` and `DocumentID`/`InstanceID`; `PreviewOptions.PdfOptions` produces byte-identical PDF/A-3b output via `SaveAsPdf` (`T-GDI-04`). Existing golden PDFs (`tests/det/samples.sha256`) stay unchanged. |
| T-EI-03 | B1 error handling (WP28) | Every `SR5050`–`SR5055` code (invalid attachment name/content/MIME, malformed Factur-X XML or DTD, profile mismatch, conflicting `PdfOptions`) exercised via `RenderPdf` (throws `ReportException`, no partial file) and `TryRenderPdf` (`Succeeded == false`, `Diagnostics` populated, no file created); `AD46` 0-page behaviour unchanged with `PdfOptions`; CLI `sr render --pdfa3` / `--facturx` / `--attach` error handling verified. |
| T-EI-04 | B2 CII XSD + EN 16931 / XRechnung 3.0 Schematron (WP29) | Generated XML for 7 test cases (standard German B2B `EN 16931` invoice, credit note `381` with `BG-3` preceding invoice, multi-VAT-rate incl. 0 % `E`/`O` with BT-120/BT-121, SEPA direct debit `59`, document & line allowances/charges, `BASIC` & `BASIC WL`, standalone `XRechnung 3.0`) passes pure-C# UN/CEFACT CII D16B XSD validation, `SR6001`–`SR6089` validator error tests (incl. `expectedGrandTotal` off by `0.01`), and `net48`/`net10.0` determinism in default `build.ps1`, **and** passes **Mustang / KoSIT** EN 16931 + XRechnung 3.0 Schematron validation with 0 errors under `Category=EInvoice`. |
| T-EI-05 | B2 end-to-end hybrid PDF (`Category=EInvoice`, WP29) | `report.RenderPdf(path, ZugFerdWriter.ToPdfOptions(invoice))` and `samples/Bakery` ZUGFeRD export pass both **veraPDF** `3b` **and** **Mustang / KoSIT** hybrid ZUGFeRD validation with 0 errors. |
| T-EI-06 | Packaging & VB.NET x86 smoke (WP28 & WP29) | `tools/check-packages.ps1` (`T-HOST-02`, pure managed `AnyCPU`, zero native binaries for `SimpleReports.Pdf` and `SimpleReports.ZugFerd`) and `HostSmoke.VB` (32-bit `net48` x86) exercise both B1 (`PdfOptions.ForFacturX(...)`) and B2 (`ZugFerdInvoice` → `ZugFerdWriter.ToPdfOptions(...)` → `RenderPdf`). |

---

## 5. Crystal parity testing (Q14)

Runs **locally only** on the dev PC with the Crystal runtime. Nothing from it is committed (§10 of the spec); the summary figures may be quoted in docs.

1. **Data** (spec Q40, architecture AD36). Each report runs against one of two databases on the dev PC:
   - the **local test copy**, when it holds enough data for the report (≥ 10 rows) **and** exercises the report's conditional and selection branches (`sr render --coverage`, IMP-6; S3 used it for five reports);
   - the **synthetic parity database** (§5.1) otherwise: always for reports with subreports, for reports that read staging tables, for reports with fewer than 10 rows in the test copy, and whenever the test copy leaves reachable conditional or selection branches unexercised.

   Each host report gets at least **three** parameter sets: a typical one, an **empty result** (always, Q43) and one edge case (many pages, many subreport instances, extreme values). A report that cannot be empty is noted in the parity report. For the 33 host reports whose sort keys are not unique (WP13 finding 11, spec Q38, **PQ2**), the `.rpt` is edited only where ties visibly alter headers, group breaks, running totals or page splits on real data (such as R5); the rest run parity on unique-key synthetic data (§5.1) or an `export-data` snapshot.
2. **Reference.** `CrystalBridge render` runs the `.rpt` live against that database, with its tables (and those of its subreports) redirected to it, and prints through Crystal's print path to "Microsoft Print to PDF" (fixed 600 dpi printer, architecture AD27). When Crystal prints zero pages ("Suppress Printing If No Records", spec Q43, AD46), it writes `crystal.empty.json` instead of `crystal.pdf`.
3. **Candidate.** `sr render` / `sr dump-layout` renders the converted `report.xml` from the same database (`--database`), with the same parameters (`--param`), runtime record selection (`--select`), table replacements (`--replace`) and culture, plus `--coverage` (WP26). `--now` is the date of the Crystal run, because Crystal's `Today` and print date come from the clock.
4. **Diff.** `sr diff` in batch mode:
   - Layout of the folder: one subfolder per report and parameter set with `crystal.pdf` (or `crystal.empty.json` on a 0-page empty run, AD46) and `ours.pagemodel.json` (`sr dump-layout --out`); the batch writes the reports next to them and `summary.html`/`summary.tsv`. A 0-page reference against a 0-page Page Model is PASS; if only one side has 0 pages, Level 1 fails (identifying converted reports that need `<Options suppressIfNoRecords="true"/>`).
   - Level 1 structural: page count and section sequence **must match exactly**.
   - Level 2 text with positions: **≥ 90 % of text runs within 2 pt horizontally and 1 line vertically**, and 100 % of text runs present with equal content. A text run is one line of a text object; the start of its first glyph is compared, for every alignment (spec §8.3, K14).
   - Content (a verdict of its own): no text of ours missing in the reference, and no text of the reference missing in ours.
   - Line breaks of growing text that differ from Crystal (architecture AD26) are listed separately in the report, so they can be told apart from real errors.
   - Lines and boxes (a verdict of its own, WP32): both draw the same horizontal and vertical lines, box edges and borders, within 3 pt.
   - Level 3 pixel: informational.
5. **Report.** HTML summary per report with a pass/fail list, stored in `local/parity/<date>/`.

Additional check beyond Q14: **content equality** of all text runs (numbers, dates, totals) regardless of position is required at 100 %. A position tolerance must never hide a wrong value.

### 5.1 Synthetic parity data (spec Q40)

The host reports with subreports have only 4–13 rows in the local test copy, and the staging tables hold whatever the last run left. Capture on the test systems is not possible. Their parity data is therefore generated (architecture §13.4).

**Cases every report with subreports must produce** (checked per report and listed in its parity report):

| # | Case | Exercises |
|---|---|---|
| SC1 | An instance without child rows; one with a null or unmatched link value | suppress blank subreport, left outer links |
| SC2 | An instance with exactly one row | edges of `Previous`/`Next`, first and last record |
| SC3 | Several short instances on one page | instance stacking, section heights |
| SC4 | An instance that starts near the bottom of a page and continues on the next | AD19 rule 1 for subreports, continuation offset (K4: about 2 pt) |
| SC5 | An instance longer than a whole page | multi-page continuation, the parent's page header and footer |
| SC6 | A subreport next to a growing field in the same section, both crossing the break | per-element fragmentation (K4) |
| SC7 | Groups, summaries and running totals inside the subreport across several instances | instance isolation, resets (spec §3.7) |
| SC8 | All field pairs of a multi-field link varied independently | link matching (up to 5 pairs) |
| SC9 | The subreport's own page header and footer, when it has them | printed once (K4) |
| SC10 | Strings at and beyond the field width; multi-line text in growing fields | clipping and wrapping (S3), RK20/RK22 |

**Coverage.** Every conditional formula (suppress, page breaks, font) and every selection conjunct of the main report and its subreports must be both true and false at least once (`sr render --coverage`), unless the report makes that impossible; such exceptions are listed in the parity report.

**Ties.** Sort keys are unique in synthetic data, so tie order (spec Q38) never shows up as a difference.

**Tests:**

| ID | Test |
|---|---|
| T-SYN-01 | `sr-synth fill` is deterministic: the same profile and seed give identical rows. |
| T-SYN-02 | Generated rows respect the schema (types, lengths, nullability, primary keys, unique indexes) and the links: every child matches its parent on all link pairs, except the rows a case asks to be unmatched. |
| T-SYN-03 | `sr render --coverage` reports the true, false and null counts of each conditional formula correctly on a synthetic report with known data. |
| T-SYN-04 | `sr-synth fill` and `schema` refuse a database without their mark and change nothing in it; the test copy is only read. |

**As built (WP18):** `tests/SimpleReports.Synth.Tests` (`DataGeneratorTests` unit tests + `SynthSqlIntegrationTests` with `Category=Sql`, wired into `build.ps1`) covers T-SYN-01 (in-memory and SQL Server determinism), T-SYN-02 (types, lengths, precision/scale, nullability, PKs, unique indexes, `midnightAndTime`, 5-pair multi-field links, SC1–SC5), and T-SYN-04 (guard refuses unmarked DB with sentinel row untouched on both `schema` and `fill`, creates & marks new DB idempotently). T-SYN-03 stays in `SimpleReports.Cli.Tests` (`CoverageTests`, `RenderSqlTests.CoverageCountsPushedConjuncts`). First two host reports verified end to end in [checks/WP18_synth.md](checks/WP18_synth.md).

**Limits.** Synthetic data checks the engine's rules, not the real data's surprises: unexpected value combinations, very long texts, special characters. These are left to the human sign-off on the host's test system (§7, step 4), which looks at the converted report with real data. Every difference found there becomes a new profile case (risk RK26).

---

## 6. Manual tests

| ID | Checklist |
|---|---|
| M-01 | Print the calibration page (`sr-printcheck calibrate "<printer>"` through the product path since WP10; `K3.Print calibrate` in K3; rulers, crosshairs and a box at known positions) on **the hosts' laser printer** (the only printer the hosts use; name in local configuration); measure crosshairs and box (≤ 0.5 mm), check that right-aligned text ends at its line and that 7 pt text is real text. Form: `local/m01.md`. |
| M-02 | Preview: zoom, page navigation, print button (opens the print dialog), "Save as PDF", modal behaviour like the host viewer today, `ShowPreview(False)` without the print button (`sr-printcheck preview calibrate`, or `HostSmoke.VB.exe <root> <out> -preview` in the x86 VB host). |
| M-03 | Duplex, copies and paper source on a real printer (`sr-printcheck print <file.pagemodel.json> "<printer>" --copies 2 --collate --duplex`). |
| M-04 | Per converted report: functional sign-off (§7). |

---

## 7. Acceptance of a converted report (spec §17)

A host report goes live only when all of these hold:

1. `sr validate` has no errors and no SR2201 (untranslated formulas).
2. Crystal parity (§5) passes for every parameter set of the report.
3. Host helper scenario T-HOST-03 runs on the host's test system with this report (render, print, preview as the host uses it).
4. A person signs off content, printout and preview **with real data on the test system**, comparing them with Crystal's output for the same call there (procedure in §7.1), recorded in a sign-off list in `local/` (report name, date, version of the engine, parity result).
5. T-PERF-02 and T-PERF-04 have passed once (WP17.1); this is checked before the first production switch only.
6. Only then is `<name>.report.xml` deployed next to `<name>.rpt`.

Rollback: delete the `.report.xml`; Crystal takes over again.

### 7.1 Sign-off procedure on the test system

The sign-off uses only the helper module's per-report switch (spec §17). No data is captured or written; the only outputs are the printouts, previews or PDFs the host produces anyway.

1. **Crystal run.** With no `<name>.report.xml` in the test system's report folder, print the report from the host as a user would: the usual menu, parameters and selection. Keep the output (printout, or the PDF if the host exports).
2. **SimpleReports run.** Copy `<name>.report.xml` next to `<name>.rpt` and repeat **the same call** right away, with the same parameters and selection. Open the preview as well, if the host uses one for this report.
3. **Compare** the two outputs: page count, every value and total, page breaks, page headers and footers, and the subreports. Layout differences within the Q14 tolerances are accepted.
   - **Tightly sized `.rpt` fields (risk RK21):** because Crystal's PDF export and screen viewer draw fonts ~10–14 % smaller than nominal size while SimpleReports draws true 100 % nominal size in all outputs, a non-growing single-line string field whose `.rpt` box was sized tightly for Crystal's shrunk view may clip its last characters in SimpleReports. When this appears on real data, widen `w` on that `<Field>` in the converted `.report.xml` where adjacent whitespace allows (the converter keeps `.rpt` widths 1:1 so it never causes unintended column overlaps).
4. **Record** the result in the sign-off list. If they differ, note the page and the content, and delete the `.report.xml` again until the difference is resolved. Each difference becomes a profile case for the synthetic data (§5.1, risk RK26).

**Same data in both runs.** The two runs must see the same data:

- reports on permanent tables: nobody may change the data between the two runs;
- reports on staging tables: the host refills them on each print, so the same inputs normally give the same rows. If the staging data depends on something that changes between the runs (the time, current stock, a running number), a difference may have nothing to do with the engine. The person signing off judges this, and repeats both runs if in doubt.

If the two-run comparison turns out to be unreliable for some reports, a "print both" mode in the helper module (Crystal and SimpleReports back to back from one call) is the fallback. It is host code and is not planned.

---

## 8. Entry and exit criteria per phase

| Phase | Exit criteria |
|---|---|
| **0 – Spike** (go/no-go) | Q19 PDFsharp checks pass (T-PDF-01/02, T-DET-01/02); T-FONT-04 identical line breaks PDF/GDI+ on the spike reports; first ≥ 150 conformance cases pass; T-HOST-01 x86 smoke with `ReportConnection` passes; parity diff end to end on 5 extracted reports with level 2 ≥ 80 % (indicating a reachable 90 %); T-PERF-03 meets threshold. |
| **1 – MVP** | All automated suites green on all target frameworks; conformance cover every function in spec §4; golden tests for every T-LAY item; T-SQL complete; T-PERF-01/02/04 and T-SEC-04 (10 min) meet thresholds; **all 44 Phase 1 host reports accepted per §7** (the 2 faulty reports of WP25 move to Phase 2); no open defect of severity 1 or 2. |
| **2 – Corpus** | Batch parity over all 537 reports run; each failure classified (engine bug, converter gap, accepted deviation) and the share of reports passing Q14 reported; public samples and `doc/reference.md` complete; T-SEC-04 fuzzing 24 h without crash. |

### Defect severity

| Sev | Meaning | Example |
|---|---|---|
| 1 | Wrong data or totals, crash, data written to DB | wrong group sum, unhandled exception |
| 2 | Parity threshold missed, wrong page breaks, wrong printout | header on wrong page |
| 3 | Cosmetic within tolerance, diagnostic text unclear | 1.5 pt offset |
| 4 | Documentation, tooling convenience | |

---

## 9. Traceability (requirements → tests)

| Requirement | Tests |
|---|---|
| G1, C3, C6 (XML, validation) | T-DEF-* |
| G2, C1, C2, C5, C8, C9 (Claude loop) | T-CLI-*, T-DEF-05 |
| G3, §12 (corpus scope) | T-CB-01/02, §5 batch (phase 2) |
| G5, C4 (determinism) | T-DET-* |
| G6 (converter and diff) | T-CB-*, §5 |
| G7, Q16, H9 (net48, x86) | T-HOST-01/02, net48 test runs |
| Q14 (parity thresholds) | §5, §7 |
| Q19 (superseded), Q45 (own PDF writer) | T-PDF-*, T-DET-01/02 |
| Q20 (print, preview) | T-GDI-*, M-01..03 |
| Q22 (field naming) | T-DEF-06, T-FX |
| Q23 (structured data, no raw SQL) | T-SQL-01/02/05 |
| Q24 (subreports) | T-DEF-07, T-LAY-09, T-SQL-06, T-FX-PN, T-DATA-05 |
| Q25 (processing model, memory) | T-LAY-07, T-DATA-07, T-PERF-04/05 |
| Q26 (semantics, culture) | T-FX-CONF, T-DET-03, T-DET-05 |
| Q35, Q42 (Arial (W1), numbers too wide) | T-LAY-20, T-LAY-17 |
| Q43, AD46 (reports without records) | T-API-07, T-CLI-06, T-CB-06, §5 empty runs |
| Q44, AD47, AD48 (electronic invoices B1 & B2) | T-EI-01…06, T-GDI-04 |
| H5, AD45 (positional text parameters) | T-API-06, T-DATA-08 |
| Q40, Q38 (synthetic data, ties) | T-SYN-*, §5 |
| Q27 (text measurement, Page Model) | T-FONT-*, T-PDF-01, T-GDI-01, T-GDI-05…07 |
| Q28 (errors, threading) | T-API-02/03, T-FX-RT |
| Q29 (migration) | T-HOST-03, §7 |
| H3, H4, H5, H6, H8 (host features) | T-SQL-04, T-SQL-03, T-DATA-08, T-SQL-04, T-DATA-07 |
| §9 security | T-SEC-*, T-SQL-05 |
| §9 performance | T-PERF-* |
| §10 open source | §10 below |
| Architecture AD13–AD21 | T-DATA-09, T-DATA-04, T-LAY-13, T-PDF-04, T-GDI-01, T-DET-02, T-API-05 |
| Architecture AD18, AD29, AD30 (culture, number formatting, character classes) | T-DET-02, T-DET-04, T-DET-05 |

---

## 10. Test data and confidentiality

- **Public (committed):** synthetic sample reports in `/samples`, golden files in `/tests/golden`, conformance cases and their Crystal results, synthetic SQL schema and data, Liberation fonts. Synthetic reports reproduce corpus *patterns* (from the aggregated inventory), never corpus names, tables, fields or values.
- **Local only (`/local`, git-ignored):** corpus paths, extracted XML, synthetic data profiles, data snapshots, Crystal reference PDFs, parity reports, sign-off list.
- A check in `build.ps1` and a pre-commit hook fail if a committed file has the `.rpt` or `.conversion.json` extension, or matches a deny-list of corpus and host identifiers kept in `local/` (the list itself is private and stays in `local/`). A commit-msg hook checks the commit message against the same list.

## 11. Environments

| Environment | Used for |
|---|---|
| Dev PC (Windows, Crystal 13.0.39 SP39 with 64-bit and 32-bit runtime, SQL Server Express) | `build.ps1`: all automated suites on net48 and net10.0 incl. x86 smoke; CrystalBridge, conformance expected results, Crystal parity; manual print tests; local package feed (architecture AD22) |
| Host test systems | §7 acceptance, M-01..03 |

### 11.1 Dependency: SQL Server Express

The SQL integration suite (T-SQL), the x86 host smoke test (T-HOST-01) and T-PERF-04 need a **SQL Server Express** instance. This is an **external dependency** of the test environment:

- It is **not part of Windows** and is **not installed with Visual Studio**. Unlike LocalDB, which comes with the Visual Studio data workloads and is preinstalled on hosted CI Windows images, it is not there on a fresh PC. It must be installed on the dev PC, and later on any build machine.
- It runs as a **Windows service** with a named instance. The tests expect `.\SQLEXPRESS` with Windows authentication; the connection can be overridden through the `SR_TEST_SQLSERVER` environment variable (server or full connection string).
- **After the public release:** hosted Windows runners would have to install it on every run, which adds a few minutes (architecture AD22).
- **Missing instance:** `build.ps1` **skips** the host smoke test and the T-SQL step with a warning naming this dependency (the host smoke test probes the server). With `build.ps1 -RequireSql` (used before releases) a missing instance fails the run. Run directly (`dotnet test`), the T-SQL tests fail with a message naming the dependency; `--filter Category!=Sql` leaves them out.
- The schema and data scripts (`tests/sql/`) create a dedicated test database and drop it at the end; they never touch other databases on the instance.
- Version: SQL Server 2019 Express or newer, matching the T-SQL features the generator emits.

### 11.2 Dependency: E-Invoice Validators (`Category=EInvoice`, optional dev-only)

The external PDF/A-3b and EN 16931 / XRechnung 3.0 Schematron conformance tests (`T-EI-01`, `T-EI-04` Schematron part, `T-EI-05`, trait `Category=EInvoice`) use **veraPDF** (flavour `3b`) and **Mustangproject** / **KoSIT Validator** running on Java (e.g. a portable Java 21 runtime on the dev PC). This is an **optional, dev-only external dependency** (never shipped in NuGet packages, `EI-Q6`):

- **Configuration (`EI-P5`):** Local validator paths live in git-ignored `local/einvoice.json` (mirroring `local/crystalbridge.json`), with environment-variable overrides (`SR_VERAPDF`, `SR_MUSTANG_JAR`, `SR_JAVA_HOME`) so no global `PATH` changes are required.
- **Missing tools:** Default `build.ps1` runs all pure-C# unit, UN/CEFACT CII D16B XSD, and determinism tests (`T-EI-02`, `T-EI-03`, `T-EI-04` XSD/unit part, `T-EI-06`) everywhere without Java, and runs `Category=EInvoice` in a dedicated step that **skips with a warning** when the validators are absent. Passing `build.ps1 -RequireEInvoice` (used on the dev PC and before releases, mirroring `-RequireSql`) fails the run if the validators are missing.
- Running `dotnet test` directly can exclude them with `--filter Category!=EInvoice`.

## 12. Roles

- **Claude**: writes and maintains automated tests, reviews the golden files it writes, generates synthetic samples and conformance cases, runs parity batches and triages diffs.
- **Developer/owner**: decides open questions, approves intended layout changes per feature, runs local Crystal tooling, performs manual tests and report sign-off.
