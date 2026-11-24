# SimpleReports – Implementation Plan

Status: **Draft v0.2** (2026-11-23) · Based on: [feature_description.md](feature_description.md) v1.7 (the "spec"), [architecture.md](architecture.md) v1.4, [test_plan.md](test_plan.md) v0.2

Changes after WP7: WP7 done; WP8 takes over subreport splitting and the open question of design value vs. formula for section properties; RK24 mitigation extended; next steps (§7).

Changes after WP5: WP5 done; WP7 takes over the subreport wiring; RK10 lowered to Very low; next steps (§7).

Changes after WP4: WP4 done; RK10 mitigation extended; next steps (§7).

Changes after WP3: WP3 done; RK3 lowered to Low.

Changes after WP2: modern-.NET targets moved from net8.0 to net10.0 (.NET 8 support ended 2026-11-10).

Changes after S4: capture mode dropped (spec Q40); new **WP18** synthetic parity data; RK24 mitigation changed, new RK26.

Changes from v0.1: phase 0 done, **M0 reached with a go** ([checks/S4_gonogo.md](checks/S4_gonogo.md), spec Q39); phase 1 re-estimated (§4.1); risk list reviewed (§6); next steps (§7).

This plan orders the work from the spec's phases (§11) into checks and work packages. It is built on one rule: **close the unknowns first**. Nothing larger than a throw-away prototype is built until the checks in §2 that could change the design have a result.

---

## 1. Approach

- **Unknowns first.** Phase 0 starts with a set of checks (K1–K15). Each has a question, a method, a pass criterion and a fallback. Checks that can change the architecture come first. Prototype code from the checks is thrown away or rewritten; it does not become product code by accident. **Exception, decided at S4:** the S2/S3 slice was built in `src/` on purpose and is the base of phase 1; `spikes/` stays throw-away.
- **Go/no-go after phase 0.** The checks plus a minimal end-to-end spike decide whether the approach holds (spec §11, test plan §8).
- **Vertical slices in phase 1.** The first host report goes end to end (SQL Server → PDF, print, preview through the facade) as early as possible. Features are then added report by report, driven by the 46 host reports (K15).
- **Tests come with the code.** Every work package lists the test IDs from the test plan that must pass before it is done.
- **Who does what.** Claude writes code, tests, synthetic samples and diff triage. The owner reviews, approves golden files, runs the Crystal tooling on the dev PC where needed, and signs off reports (test plan §12).

### 1.1 Effort figures

Effort is given in **working days of focused implementation**, as ranges. They are rough planning figures, not commitments; the main uncertainty is in layout (WP8) and in the long tail of host-report parity (WP15). The phase 1 figures were re-estimated at the go/no-go review (S4) with the results of phase 0.

---

## 2. Phase 0a – Checks that close unknowns

Order: the checks in group A can change the design and run first. Group B confirms assumptions and can run in parallel. Group C needs outputs from A or B.

### Group A – could change the design

| ID | Question | Method | Pass criterion | Fallback if it fails | Effort |
|---|---|---|---|---|---|
| **K1** ✅ | Does PDFsharp 6 meet Q19 and AD15 on net48 x86 and net8? **Done 2026-11-18:** passed with PDFsharp 6.2.4 and a post-save layer; 6.5 is AGPL ([report](checks/K1_pdfsharp.md), follow-up K1b for PDF/A-3: [report](checks/K1b_pdfa3.md); architecture AD23, AD24). | Throw-away renderer: text in Liberation and Arial, lines, boxes, a BMP/JPEG/PNG image; content-addressed static font resolver; two runs, two processes | Fonts embedded and subset; PdfPig extracts every line within 0.1 pt; byte-identical output across runs and net48/net8; resolver works with two font folders in one process | Fix in our code; patch PDFsharp (MIT, vendored fork); last resort: another MIT PDF writer behind the same renderer interface | 1–2 |
| **K2** ✅ | Do Core's TrueType widths match Crystal's text positions within 2 pt? **Done 2026-11-18:** line starts within 0.35 pt, no correction needed; line height like GDI at 600 dpi; ~80 % identical line breaks (accepted); Crystal reference through the print path ([report]([checks/K2_textmetrics.md](checks/K2_textmetrics.md)); architecture AD25–AD27). | Prototype metrics reader; Crystal report with text in all three corpus fonts, sizes 7–14 pt, left/right/center; export PDF; compare positions | ≥ 90 % of text runs within 2 pt, or a single per-font correction factor achieves it | Emulate GDI rounding (integer advances at Crystal's reference resolution) in the metrics reader; raise as a spec issue if neither works | 2–3 |
| **K3** ✅ | Does GDI+ draw the Page Model faithfully (AD16)? **Done 2026-11-18:** GDI+ with private fonts prints text as images; GDI `ExtTextOutW` with per-glyph advances and process-private fonts is exact (≤ 0.17 pt) and real text; AD16 revised ([report]([checks/K3_gdiplus.md](checks/K3_gdiplus.md))). **M-01 passed** on the hosts' laser printer (all within 0.5 mm). | Prototype `PrintDocument` with `PrivateFontCollection`, `AntiAlias`, baseline from Core; capture with `PreviewPrintController`; print the calibration report on one host printer | Positions within 0.5 pt at 600 dpi; documented drift on screen; printed objects within 0.5 mm | Draw word by word for all text, not only justified lines; per-glyph positioning as last resort | 1–2 |
| **K4** ✅ | How does Crystal split sections and subreports across pages, and does the block model (AD19) reproduce it? **Done 2026-11-18:** Crystal splits each growing element independently; AD19 revised to per-element fragmentation, which reproduces the splits exactly; keepTogether on design height; no pushing; subreports print their own page header/footer once ([report]([checks/K4_pagination.md](checks/K4_pagination.md))). | Three Crystal reports: two growing fields side by side, a growing field next to a subreport, a section taller than a page; compare split positions with a prototype of the block model | Same page count and same split lines in all three | Adjust the break-position rules; worst case accept documented deviations and raise as a Q14 issue | 2–3 |
| **K5** ✅ | Can CrystalBridge generate one-line formula reports for `eval-formulas` through in-process RAS with CR for VS? **Done 2026-11-18:** template + DataSet + formula fields + CSV export; 14 formulas evaluated; first semantic facts for K8 ([report]([checks/K5_formulas.md](checks/K5_formulas.md))). | Generate one report with a formula field and a data source through `ReportClientDocument`; evaluate 10 formulas; export the text | Report generated, formula results exported | Template `.rpt` with one formula field whose text is replaced per case | 1 |
| **K6** ✅ | Does Crystal's `SetDataSource(DataSet)` rebinding work for reports with joined tables and subreports (Q7)? **Done 2026-11-18:** identical output for two host reports (joins, aliases, 4 subreports, parameters), control run confirmed; staging tables require snapshots captured in the hosts (AD28) ([report]([checks/K6_rebind.md](checks/K6_rebind.md))). | Rebind 3 host reports (joins, subreport) to a DataSet built from a JSON snapshot; export PDF | Same output as against the live database | Q7 fallback: run against the live database and export the snapshot from it | 1 |

### Group B – confirms assumptions

| ID | Question | Method | Pass criterion | Fallback if it fails | Effort |
|---|---|---|---|---|---|
| **K7** ✅ | What do the 54 host reports and the corpus use that the inventory has not measured? **Done 2026-11-18:** complete RAS XML dump of all 546 reports and the 55 host reports; host reports need 14 functions, no `Previous`/`Next`, no embedded fields, justify or multi-column; hidden sections → suppress; spec questions Q30–Q35 decided as recommended ([report](checks/K7_inventory.md)). | Extend the inventory prototype: link types and operators, `justify`, multi-column details, number and date format variety, repeat group header, text with embedded fields, subreport link kinds (field vs. formula), formula functions per report; **section `keepTogether` and object "Keep Object Together" settings** (K4); report headers taller than a page (K4) | Report table; every item mapped to a spec feature or a new decision | New items go to the spec as questions before WP2/WP3 start | 1–2 |
| **K8** ✅ | Can Crystal's semantics be pinned down (Q26)? **Done 2026-11-18:** 337 cases with stable Crystal results under the template defaults and with each report option; formula-level nulls, both null options, collation-based equality with trailing blanks ignored, AD29 rounding confirmed, default formats measured; "Date-Time to Date" only acts on database sources (K10, RK23) ([report](checks/K8_semantics.md)). | First 150 conformance cases through K5's tooling: `Round`, null propagation, `ToText` defaults in de-DE/en-US, string comparison, integer division, `+` coercion, dates; **from K5:** case sensitivity of string comparison (report option), localised boolean text, DateTime default format, null in concatenation; **from K9:** display of non-exact doubles (1.005, 2.675 with 2 decimals), exact ties, small negatives rounding to zero, NaN/∞, grouping and sorting of `ß`/`ss` and combining accents | Every case has a stable Crystal result; no contradictions | Document Crystal's behaviour per case; mark cases that depend on report options | 2 |
| **K9** ✅ | Does `UseNls` make net8 formatting and string order identical to net48 (AD18)? **Done 2026-11-18:** culture data, dates, `decimal`, parsing, casing and string order identical on net48 x86, net8 and net10 with NLS (ICU differs widely); `double` formatting differs by runtime, not by culture data → Core formats doubles through `decimal` (AD29); no runtime Unicode category tables in output paths (AD30) ([report](checks/K9_culture.md)). | Format and sort 1,000 synthetic values in de-DE and en-US on net48 and net8 with `UseNls` | Identical output | Own format tables for the affected cases | 0.5 |
| **K10** ✅ | Does WHERE pushdown give the same rows as in-memory filtering on SQL Server (AD7, AD13)? **Done 2026-11-19:** no in general, and Crystal itself does not do that either. Crystal pushes the selection in SQL Server's semantics and re-checks it in memory; the same rule (AD33, replaces AD7) reproduces Crystal's rows in all 63 cases × 4 option sets. "Date-Time to Date" is a stored field type (Q31 revised) ([report](checks/K10_pushdown.md)). | Synthetic schema on SQL Server Express; 30 selection cases incl. nulls, collation, `StartsWith`; compare pushed vs. in-memory | Identical rows in all cases | Offer fewer filter kinds; keep the affected ones residual | 1 |
| **K11** ✅ | Is the Q25 memory estimate right for production? **Done 2026-11-19:** the local database is as large as production (owner); largest host report estimated at 126 MB, no table near the row limit ([report](checks/K11_rowcounts.md)). | Row counts of the tables used by host reports in production (spec §14 item 1) | Largest host report ≤ 250 MB estimated | Lower the default row limit; typed column storage earlier | 0.5 (owner) |
| **K12** ✅ | Do the host applications reference PDFsharp, and can the helper module (spec §17) wrap all call sites? **Done 2026-11-19:** no PDF library in any host; all Crystal use goes through about ten wrapper functions; every call site maps to the API after three additions (AD34) ([report](checks/K12_hosts.md)). | Search the three hosts for PDFsharp and for the Crystal call sites from Q18 | No PDFsharp use; every call site maps to the API | Coordinate the font resolver with the host (AD15 exception); extend the API | 0.5 |

### Group C – needs results from A/B

| ID | Question | Method | Pass criterion | Fallback if it fails | Effort |
|---|---|---|---|---|---|
| **K13** ✅ | Is the closure evaluator fast enough (AD4)? **Done 2026-11-19:** prototype with K8 semantics: 100k rows × 30 formulas in 318 ms on net48 x86 (145 ms net8 x64); 120 formulas 1.27 s ([report](checks/K13_evaluator.md)). | Micro-benchmark after K8 prototypes: 100k rows × 30 formulas | < 2 s (T-PERF-03) | Cache constant sub-trees; compile hot formulas to expression trees on net8 only | 0.5 |
| **K14** ✅ | Can `sr diff` align Crystal's PDF text with ours? **Done 2026-11-19:** glyph-level matcher driven by our Page Model: self-tests 100 %, injected errors detected exactly, our renderer 100 % (≤ 0.14 pt), Crystal vs. model predictions all present runs within 0.94 pt by line start; anchor = line start, whitespace removed (AD35) ([report](checks/K14_diff.md)). | PdfPig on Crystal PDFs from K2/K4: how Crystal splits text into runs; alignment prototype | Runs align for the K2/K4 reports; level 2 score computed | Normalise into words before aligning | 1 |
| **K15** ✅ | Does the Crystal extraction cover the host reports? **Done 2026-11-19:** 46 reports are called from live code (not 55); all 46 convert into well-formed drafts, 24 without open items; open: `Today` (20 reports), `OnLastRecord` (2), pictures via PDF export (13); Q34 settled ([report](checks/K15_extract.md)). | Extraction prototype on all 55, built on K7's RAS XML dump: sections, objects, formulas, conditionals, `<Data>`; settles Q34 ("Advance" links) through Crystal's generated SQL | All load; list of unsupported items per report | Items feed WP13 and the K7 table | 2 |

**Total phase 0a:** about 17–22 days; groups A and B can overlap.

---

## 3. Phase 0b – Spike and go/no-go

| WP | Content | Done when | Effort |
|---|---|---|---|
| **S1** ✅ | Repository basics needed for the spike: solution skeleton, `build.ps1` (build + test only), `Directory.Build.props`, LICENSE (MIT), pre-commit deny-list hook. **Done 2026-11-19:** `SimpleReports.sln` with an empty Core (netstandard2.0, net8.0) and `SimpleReports.Core.Tests` (net48, net8.0; xUnit); `Directory.Build.props/.targets` (AD18 `UseNls` for net8+ executables and tests), `Directory.Packages.props` (PDFsharp 6.2.4 pinned); `tools/check-corpus.ps1` runs in `build.ps1` and as the pre-commit hook (`tools/git-hooks`, installed by `build.ps1`), deny-list in `local/denylist.txt`; `spikes/` opts out of the repository-wide build files. Open: no .NET 10 SDK on the dev PC yet (needed for the CLI from WP12) | `build.ps1` builds and runs an empty test project on all target frameworks | 1 |
| **S2** ✅ | Minimal vertical slice from an x86 VB.NET 4.8 test app: XML with text, fields, lines and one group → `ReportConnection` on SQL Server Express → Page Model → PDF; one runtime selection formula translated to `WHERE`. **Done 2026-11-19:** built in the product structure (`src/`) with spike scope; T-HOST-01 (reduced) passes in `build.ps1`, T-PDF-01 within 0.1 pt on net48 and net8.0, selection pushed conjunct by conjunct with the in-memory re-check (AD33); open details: `PageNofM` text, default font, date-range pushdown ([report](checks/S2_spike.md)) | T-HOST-01 (reduced), T-PDF-01 on the spike report | 4–6 |
| **S3** ✅ | Extract 5 representative host reports (from K15) and run the text-position diff end to end against Crystal. **Done 2026-11-19:** level 1 passes on all 5; level 2 100 / 100 / 100 / 99.9 / 88.8 %. Ten parity rules found and implemented (number alignment and minus-sign place, field clipping vs. text wrapping, suppress if duplicated, keep group together, AD19 straddling elements, repeated group headers, …). Open: Crystal always queries `SELECT DISTINCT`, and the order of records with equal sort keys differs (R5's remaining 11 %). `sr-compare` is the first cut of `sr diff` ([report](checks/S3_parity.md)) | Level 1 and 2 scores computed for all 5 | 2–3 |
| **S4** ✅ | Go/no-go review: check results, spike scores, updated estimates, risk list update. **Done 2026-11-21: Go** (spec Q39). All go criteria met. T-DET-02 needed one fix (XMP UUIDs from the Page Model hash). A probe of the K8 cases against the spike evaluator: 179 of 315 pass, and the rest is the WP3 work list. Phase 1 re-estimated at 79–124 days. S3 findings folded into spec v1.7 and architecture v1.4. New risks RK24 (subreports) and RK25 (tied sort keys) ([report](checks/S4_gonogo.md)) | Decision recorded in the spec | 0.5 |

**Go criteria** (test plan §8, phase 0): K1, K3 and K9 pass; K2 passes, or passes with its fallback; K4 shows a workable rule; ≥ 150 conformance cases (K8); x86 smoke passes (S2); level 2 ≥ 80 % on the 5 spike reports (S3); K13 meets its threshold.

**No-go options:** fix the failing area and repeat the affected check, or change the spec (for example looser Q14 thresholds for specific report kinds). Phase 1 starts only after a go.

---

## 4. Phase 1 – MVP (host parity)

### 4.1 Work packages

| WP | Content | Depends on | Tests that must pass | Effort |
|---|---|---|---|---|
| **WP1** ✅ Build and repo | **Done 2026-11-21:** `global.json` (SDK 10.0.404); `build.ps1` with `-Full`, `-Pack`, `-Publish -Version` (into `SR_LOCAL_FEED`, existing versions never overwritten); package metadata, five packable libraries; banned-API list (`src/BannedSymbols.txt`, BannedApiAnalyzers 3.3.4) on Core, Pdf, Data.Sql, Data.SqlServer, WinForms; `tests/SimpleReports.Architecture.Tests` (assembly graph, Core module graph, no static mutable state, banned-API wiring); manual-trigger `ci.yml`; `tools/setup-devpc.ps1`. Planned: Full `build.ps1` (`-Full`, `-RequireSql`, pack to `SR_LOCAL_FEED`), banned-API analyzer, architecture tests, manual-trigger workflow files (AD22), `setup-devpc.ps1` (SQL Server Express, schema, fonts) | S1 | Architecture tests | 2–3 |
| **WP2** ✅ Definition | **Done 2026-11-21:** XSD v1 with documentation on every element and attribute; object model for the whole MVP (boxes, images, subreports, summaries, borders, …); reader with English messages from the XSD's facts and the XSD as backstop (AD38), exact formula positions; `ReportValidator` (bounds, overlaps, spanning elements, image paths); validation-only compile of every formula; diagnostics catalogue with suggestions; capability guard SR1901/SR1902 (AD37); declared summaries `{#name}` and `nullText` rendered; `sr validate`, `sr schema` (net10.0). The five S3 host reports keep their parity scores. Planned: XML reader, object model, units, styles, XSD v1 with documentation, semantic validation, diagnostics and codes; `sr validate`, `sr schema` | WP1, K7 | T-DEF-01…07, T-SEC-01, T-CLI-01/02 (part) | 5–8 |
| **WP3** ✅ Expressions | **Done 2026-11-23:** lexer, parser (precedence as Crystal, `Select`, ranges, sequences, depth limits), binder and closure compiler in one pass with static types (AD40), formula-level null (AD39), `CrystalSemantics` with the report options, function library as a table (37 functions and 5 aliases, including the special forms `IsNull`, `IIf`, `Previous`/`Next` and the summaries), Crystal's number and date pictures and default display (`Formatting/CrystalText`), AD20 checks (SR2103), SR2501 with formula name, position and record; `sr functions`; conformance suite `tests/conformance/` with the 337 K8 cases and 274 new Crystal cases from WP3 probes (K8 addendum), all passing on net48 and net10.0 except two accepted differences. The S3 host reports render the same Page Model as before. Planned: lexer, parser, binder, closure evaluator, `CrystalSemantics`, function library (~30 functions), implicit summaries detection (AD20); `sr functions`; conformance suite | WP2, K8 | T-FX-*, T-FX-CONF (all functions), T-SEC-02 | 7–10 |
| **WP4** ✅ Data | **Done 2026-11-23:** `RowSource` adapters for `DataTable` (read per render), `IDataReader`, objects, JSON (System.Text.Json on net10.0, own reader on netstandard2.0, AD5) and CSV (RFC 4180), converting to the declared field types on read (trailing blanks dropped, seconds kept, Date fields without time), plain column names when the source is named like the alias (AD34); SR3020–SR3022; `InMemoryDataProvider` on `RowSource` with the row limit (SR3010). Filter model with `Like` and a readable form; pushability analysis as Crystal pushes (K10): constants folded, Date comparisons as day ranges, DateTime as one-second ranges; `Data.Sql` writes ranges and `like`. Data phase in `Engine/DataPhase` (null to default, in-memory selection, stable sort, groups, declared and implicit summaries); SR2104 for selection, group and sort formulas with later values. T-DATA-01…09 pass on net48 and net10.0; the S3 host reports render the same Page Model as before. Left for WP7: running totals per subreport instance. Planned: `RowSet`, adapters (DataTable, IDataReader, IEnumerable, JSON, CSV), filter model and pushability analysis (AD13), in-memory provider, data phase (selection, sort, groups, summaries incl. implicit) | WP3 | T-DATA-01…09 | 4–6 |
| **WP5** ✅ SQL providers | **Done 2026-11-24:** `Data.Sql` split into dialect, query builder, filter writer and provider; join tree with unenforced tables left out (`<Link enforced="false">`, AD41; default enforced, because RAS does not expose the flag); table names validated with `\A…\z`, at most `schema.name`; type mapping per dialect, checked before reading (SR3023); subreport partition in `DataRequest`/`FetchResult` (`IN` over ≤ 2,000 values sharing the parameter budget with the filters, multi-field links, null link values), instance slices with Crystal's equality (`Engine/InstanceSlices`); `ReportConnection` with `Server`, `Database`, `WithCommandTimeout`, cancellation and SR3001 messages by kind of error. T-SQL-01…08 run in `build.ps1` against SQL Server Express on net48 and net10.0: K10's 252 Crystal row sets (251 equal, one known K8 difference pinned), an Extended Events trace for T-SQL-05, a golden dump for T-SQL-08. Not automated: permission denied (Windows authentication only on the dev PC). Left for WP7: building subreport requests from the parent's rows. Planned: `Data.Sql` (join tree, SQL builder, filter → WHERE, execution, row limit), `Data.SqlServer` (T-SQL dialect, `ReportConnection`, `WithDatabase`), subreport fetch | WP4, K10 | T-SQL-01…08 | 4–6 |
| **WP6** Fonts and text | TrueType reader, font resolution, metrics cache, line breaking, calibration from K2 (no justify, spec Q33) | WP1, K2 | T-FONT-01…03 | 2–4 |
| **WP7** ✅ Band processor | **Done 2026-11-24:** `ReportRun` split into `CompiledReport` (compile per render), `ReportRun` (fetch, data phase, subreports) and `BandProcessor` (section instance stream, running totals, conditional section properties); the data phase is a plan plus a result per row set; `Records` holds one row set's state, so `Previous`/`Next`, record numbers and running totals see only their instance. Conditional section properties resolved unless they depend on the page; conditional color, bold, italic of text and color of lines. Subreports on the WP5 contract (AD42): link parameters as instance parameters, one shared request per subreport with `PartitionBy`/`PartitionValues` from the parent's rows (or one per instance with `perInstance`), slices, instances cached by exact link values, providers per subreport (`RenderRequest.SubreportProviders`); laid out in place, growing their section, without splitting (SR1902 until WP8); a subreport in a subreport is SR1027. T-FX-PN, T-DATA-05, T-LAY-01/02 (Page Model level) and a T-SQL-06 band-processor case pass on net48 and net10.0; the five S3 host reports render byte-identical Page Models. Planned: first restructure the S3 code in `Engine/ReportRun.cs` along architecture §8.1; then section instance stream, `EvalContext`, running totals, `Previous`/`Next`, conditional properties, subreport instances and isolation (incl. the subreport requests from the parent's link values and the render's table replacements, on the WP5 contract: `PartitionBy`/`PartitionValues`, `InstanceSlices`) | WP4 | T-FX-PN, T-DATA-05, T-LAY-01/02 (Page Model level) | 4–6 |
| **WP8** Layout | First restructure the S3 code in `Layout/Paginator.cs` into blocks, keeping `ParityRuleTests` green; then block model and paginator (AD19), canGrow/canShrink/suppressBlank, keepTogether incl. area and group level and print at bottom of page (AD31), repeat group headers, underlay, page number reset, page-count phase, spanning lines and boxes, subreport layout (splitting across pages; WP7 lays them out in place); a Crystal case for a section property set in the design and by a formula (architecture §8.1); measure RK20/RK22 on a Crystal-generated report with growing paragraphs | WP6, WP7, K4 | T-LAY-01…14 | 10–16 |
| **WP9** Page Model and PDF | Page Model types, JSON writer/reader, `sr dump-layout`, PDF renderer, content-addressed font resolver (AD15), determinism | WP6, K1 | T-PDF-01…04, T-DET-01/03/04 | 3–4 |
| **WP10** WinForms | Print/preview renderer (AD16: GDI text with per-glyph advances, process-private fonts, GDI+ for lines, boxes and images), `Print`, `ShowPreview` with "Save as PDF" | WP9, K3 | T-GDI-01…07, M-01/02 | 4–6 |
| **WP11** Processing and host API | `ReportProcessor` (AD14), definition cache, facade `ReportEngine`/`Report`, `RowCount`, `Diagnostics` (AD21), `TryRenderPdf`; HostSmoke VB app | WP5, WP8, WP9, WP10 | T-API-01…05, T-HOST-01/02, T-DET-02 | 3–5 |
| **WP12** CLI | `render`, `dump-layout`, `diff`, `--png`/`--overlay`, sample data, options, exit codes | WP11, WP14 | T-CLI-01…04 | 3–4 |
| **WP13** CrystalBridge | Productise the K5/K6/K15/S3 prototypes: `inventory`, `extract` with conversion log (incl. the warning for non-unique sort keys, spec Q38), `render` live against a named database with table redirection (AD36, as in S3), `export-data`, `eval-formulas`; JSON snapshots with `SetDataSource` for golden tests | WP2, K5, K6, K15 | T-CB-01…03 | 6–9 |
| **WP14** Compare | `sr diff` levels 1–3, HTML/JSON report, batch mode (from K14) | WP9, K14 | T-CB-04 | 2–3 |
| **WP15** Host report migration | Convert the 46 host reports (K15), fix untranslated formulas, parity runs (data profiles for the subreport and staging-table reports, WP18), host helper modules, acceptance and sign-off per report with real data on the test system (test plan §7) | WP11–WP14, WP18 | §5 parity, T-HOST-03, §7 per report | 15–25 |
| **WP16** Documentation and samples | Synthetic samples per feature, `doc/reference.md` generated, XSD documentation complete; agent-loop scenario | runs alongside | T-CLI-05 | 3–5 |
| **WP18** Synthetic parity data | `sr-synth` (architecture §13.4): schema copy from the local test copy, data profiles, deterministic generator with link and case handling, `sr render --coverage`; first profile on one host report with subreports, run end to end against Crystal | WP5, WP11, WP13 | T-SYN-01…03, test plan §5.1 | 4–6 |
| **WP17** Performance and memory | Benchmarks, x86 memory test, optimisations if thresholds are missed | WP11 | T-PERF-01…05 | 2–4 |

**Total phase 1:** about **83–130 days** of implementation (v0.1: 90–137; re-estimated at S4 with the code S2/S3 already built in `src/` to 79–124; WP18 adds 4–6 after Q40), plus the owner's review and sign-off time.

### 4.2 Order and milestones

```
WP1 ─► WP2 ─► WP3 ─► WP4 ─┬─► WP5 ───────────────┐
                          └─► WP7 ─┐              │
WP1 ─► WP6 ───────────────────────►├─► WP8 ──────►├─► WP11 ─► WP12 ─► WP15
                    WP6 ─► WP9 ────┼─► WP10 ─────►┘     ▲
WP2 ─► WP13 ───────────────────────┼────────────────────┤
              WP9 ─► WP14 ─────────┘                    │
                                               WP16, WP17 alongside
```

The critical path is WP2 → WP3 → WP4 → WP7 → **WP8** → WP11 → WP15. WP5, WP6, WP9, WP13 and WP14 run beside it.

| Milestone | Content | Exit |
|---|---|---|
| **M0** ✅ | Go/no-go after phase 0. **Reached 2026-11-21: Go** (spec Q39) | §3 go criteria |
| **M1** First host report end to end | The simplest host report (no subreport) renders from SQL Server through the facade to PDF, print and preview in an x86 host, and passes the Q14 diff | WP1–WP11 in a first cut |
| **M2** Feature complete | All MVP features of spec §11 implemented; all automated suites green | WP1–WP14, WP16 |
| **M3** Host parity | All 46 host reports (K15) accepted per test plan §7; the hosts switch report by report | WP15, WP17; test plan §8 phase 1 exit |

To reach M1 early, WP2–WP10 first implement only what the simplest host report needs, then widen. The order of host reports after M1 goes from simple to complex (by the K7/K15 tables): no groups → groups → running totals → subreports → page-count-dependent layouts.

---

## 5. Phase 2 – Corpus coverage and public release

| WP | Content | Effort |
|---|---|---|
| **WP20** Corpus batch | Extract and diff all 537 reports; classify failures (engine bug, converter gap, accepted deviation) | 10–20 |
| ~~WP21~~ | Multi-column details: dropped, no corpus use (spec Q10, Q33) | – |
| **WP22** Hardening | 24 h fuzzing, performance work, error message review | 3–5 |
| **WP23** Public release | Corpus-leak review of the full history, switch the repository to public, enable push/PR triggers on hosted runners (AD22 follow-up), publish to nuget.org | 2–3 |

Backlog items B1–B3 are not planned; they enter a phase only after a decision (backlog.md).

---

## 6. Risk list

Severity combines likelihood and impact:

- **High**: likely enough to happen and would block the go/no-go or host parity (M3).
- **Medium**: would cost significant rework or delay, but not stop the project.
- **Low**: limited impact or very unlikely.

| ID | Risk | Likelihood | Impact | Severity | Mitigation | Check / owner |
|---|---|---|---|---|---|---|
| RK1 | Text positions differ from Crystal's GDI measurement beyond the 2 pt tolerance, so level 2 of the diff fails | very low | high | **Low** | **K2 done:** line starts within 0.35 pt; runs defined as lines (spec §8.3); reference through the print path (AD27). **S3 confirmed on five host reports:** 99.5–100 % of passing runs within 1 pt, max 1.6 pt | K2 ✅, S3 ✅ |
| RK20 | Line breaks of growing text differ from Crystal (≈ 20 % of paragraphs, ≈ 5 % with a different line count), which can shift section heights and page breaks (level 1) | medium | medium | **Medium** | Not measurable in S3 (no multi-line growing text in the five reports); measure in WP6/WP8 on a Crystal-generated report and on the first host report with growing paragraphs; diff report lists break differences separately; human sign-off; fallback: GDI widths for break decisions at runtime (AD26) | WP6, WP8 |
| RK21 | Users notice that SimpleReports PDFs show larger text than today's Crystal PDFs (Crystal's export draws fonts 10–14 % too small) | high | low | **Low** | Announce with the migration: the PDF now looks like the printout; the layout and line breaks match the printout | WP15, owner |
| RK2 | Page splits differ from Crystal (AD19), so page counts differ (level 1 must match exactly) | low | high | **Medium** | **K4 done:** Crystal's rule found and reproduced; **S3:** level 1 matches on all five host reports, straddling elements settled; open details settled with Crystal-generated golden cases in WP8; host reports ordered from simple to complex | K4 ✅, S3 ✅, WP8 |
| RK22 | Line pitch differs from Crystal by up to ±0.05 pt per line (AD25); over a full page this can move a page break by one line | medium | medium | **Medium** | Not measurable in S3 (see RK20); measure in WP6/WP8; if page breaks move, refine the line-height rule with more Crystal data (e.g. GDI at the printer resolution with twip rounding) | WP6, WP8 |
| RK3 | Crystal formula semantics have more edge cases than the conformance suite covers (null handling, `ToText` defaults, report options) | low | medium | **Low** | **K8 done:** 337 cases incl. report options; **WP3 done:** 611 Crystal cases (K8 plus 274 probe cases for pictures, null through formula references, summaries, limits) pass on both runtimes, two differences accepted (K8 addendum); every parity difference caused by a formula adds a case; Crystal behaviour is normative (Q26) | K8 ✅, WP3 ✅ |
| RK4 | Layout (WP8) takes much longer than estimated | medium | high | **High** | Block model proven in K4; ten S3 rules already implemented and pinned by `ParityRuleTests`; the spike paginator is restructured into blocks before it is extended; M1 with a minimal layout first; WP8 split into increments with golden tests per feature | WP8 |
| RK5 | Converter gaps: host reports use features not in the inventory or formulas that cannot be translated | low | medium | **Low** | **K7, K15 done:** all 46 host reports convert, no unsupported feature; two keywords and image extraction added; S3 fixed the extraction gaps it found (finding 1, WP13 test list); untranslated formulas rewritten by Claude; new features decided before implementation | K7, K15, S3 ✅ |
| RK6 | PDFsharp 6 fails a Q19 condition (subsetting, determinism, static resolver) | low | high | **Medium** | **K1/K1b done:** all conditions met with 6.2.4 plus the post-save layer (AD23); fallbacks: vendored 6.2.4, own writer | K1 ✅ |
| RK19 | PDFsharp is frozen at 6.2.4 (6.5+ is AGPL): no upstream fixes, and the post-save layer depends on its exact output | medium | low | **Low** | Pinned version, so the output cannot change unnoticed; T-PDF-05; vendored source if a fix is needed; own writer as last resort | AD23 |
| RK7 | Crystal reference rendering fails: RAS cannot generate formula reports (K5) or rebinding fails (K6) | medium | medium | **Medium** | Template-report and live-database fallbacks (Q7) | K5, K6 |
| RK8 | Single dev PC carries everything (build, tests, Crystal, corpus, SQL Server Express, package feed): a failure stops all work, and setups drift | medium | medium | **Medium** | Regular push to the private remote; `setup-devpc.ps1` makes the setup reproducible; backup of `local/` and the package feed | WP1, owner |
| RK9 | Owner review and sign-off becomes the bottleneck (golden approvals, 54 report sign-offs) | high | medium | **Medium** | HTML diff reports; batch sign-off sessions per group of similar reports; golden files approved per feature, not per change | WP15, owner |
| RK10 | Pushed-down filters behave differently from in-memory evaluation (collation, nulls) | very low | medium | **Low** | **K10 done:** pushdown as Crystal does it plus a full in-memory re-check (AD33) reproduces Crystal's rows; **WP4:** the analysis offers exactly K10's predicates and the re-check always runs (T-DATA-09); **WP5:** T-SQL-03 gives Crystal's record selection in 251 of K10's 252 runs through `ReportConnection`, the remaining one is the known K8 difference (null dates with convert null to default) | K10 ✅, WP4 ✅, WP5 ✅ |
| RK11 | Host behaviour differs in details the diff cannot see (modal preview, printer defaults, duplex, silent printing) | medium | medium | **Medium** | First host report (M1) tested in the real host early; manual checks M-01…M-03 per host | WP10, WP15 |
| RK12 | Corpus material leaks into the repository before it goes public | low | high | **Medium** | Pre-commit deny-list hook from S1; check in `build.ps1`; full history review before WP23 | S1, WP23 |
| RK13 | Scope creep from backlog items (ZUGFeRD, providers) during phase 1 | medium | medium | **Medium** | Backlog gate: no item enters a phase without a decision; MVP scope fixed by spec §11 | owner |
| RK14 | Print positions drift on the hosts' printer (hard margins, driver) | low | medium | **Low** | **K3 done** on the PDF printer (≤ 0.17 pt, real text); **M-01 passed** on the hosts' only printer (all within 0.5 mm) | K3 ✅, M-01 ✅ |
| RK15 | Production data larger than the test copy; x86 memory limit hit | low | medium | **Low** | **K11 done:** local data equals production size; worst-case estimate 126 MB of 250 MB; row limit with a clear diagnostic | K11 ✅ |
| RK16 | Performance targets missed (1,000 pages < 10 s, formulas) | low | low | **Low** | **K13 done:** formulas 6× below the T-PERF-03 limit on net48 x86; WP17 benchmarks for the rest | K13 ✅, WP17 |
| RK17 | net10 and net48 builds format or sort differently | low | medium | **Low** | **K9 done:** AD18 (`UseNls`) confirmed for culture data and string order; `double` formatting through `decimal` (AD29); explicit character sets instead of Unicode categories (AD30); T-DET-02 | K9 ✅ |
| ~~RK23~~ | "Convert Date-Time to Date" (42 host reports): **K10** showed it is stored as each field's type, so converter and snapshots carry it per field. **Closed in S3:** the Date fields over `datetime` columns of a host report printed as in Crystal | – | – | closed | Converter copies stored field types | K10 ✅, S3 ✅ |
| RK24 | Subreport parity is not measured on host reports: the local test copy has only 4–13 rows for the host reports with subreports (S3) | medium | medium | **Medium** | Rules from K4 (Crystal-generated subreport splits, reproduced exactly); **WP7:** instances, isolation and the shared fetch tested on synthetic data and against SQL Server; the K15 drafts of the six host reports with subreports need the WP13 converter before they render; Crystal-generated golden cases in WP8; host-report parity on synthetic data covering the cases SC1–SC10 (test plan §5.1, spec Q40); subreport reports come late in the order (§4.2) | WP8, WP18, WP15 |
| RK26 | Synthetic parity data misses patterns of real data (value combinations, long texts, special characters, volumes), so a report passes parity but differs on real data | medium | medium | **Medium** | Value domains taken from the report's formulas and the test copy's schema; coverage of every conditional formula; human sign-off with real data on the test system (test plan §7); every difference found there becomes a profile case; per-report fallback to Crystal by deleting one file | WP18, WP15, owner |
| RK25 | Records with equal sort keys print in SQL Server's order for Crystal's query, which the engine cannot reproduce (spec Q38); two of the five S3 reports have such ties (R5 loses 11 % in level 2, some page headers show another record) | high | low | **Medium** | Converter warning on non-unique sort keys (WP13); the owner adds a final sort key to the Crystal report, which makes both orders deterministic; the diff lists tie-order differences as a known cause | WP13, WP15, owner |
| RK18 | SAP Crystal runtime on the dev PC becomes unavailable (update, reinstall, licence) | low | medium | **Low** | Installer and version (13.0.39) archived locally; CrystalBridge is dev-only | owner |

The risk list is reviewed at M0, M1, M2 and M3, and whenever a check fails. **Last review: M0, 2026-11-21** (S4).

---

## 7. Next steps

Phase 0 is done (M0: go, 2026-11-21). Next, on the M1 path (§4.2):

1. ~~WP1~~ and ~~WP2~~ done (2026-11-21); ~~WP3~~ and ~~WP4~~ done (2026-11-23); ~~WP5~~ and ~~WP7~~ done (2026-11-24).
2. **WP6** (fonts and text), then WP9 and **WP8** (layout, now including subreport splitting) on the M1 path.
3. **WP13:** where Crystal's generated SQL leaves out a table of a host report, the converter writes `enforced="false"` on its links (AD41).
4. **Owner:** add a final sort key to the host reports with tied sort keys when the converter warns (Q38, RK25); sign off each converted report with real data on the test system (test plan §7, RK26).
