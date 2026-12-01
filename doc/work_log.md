# SimpleReports – Work Log

History of [implementation_plan.md](implementation_plan.md), which holds the current plan and the next steps. Nothing here is normative. Section numbers (§) without a document are those of the implementation plan at the time of writing.

## Work packages as built

### WP1 Build and repo

**Done 2026-11-21:** `global.json` (SDK 10.0.404; since 2026-11-30 10.0.115, for Visual Studio 2022); `build.ps1` with `-Full`, `-Pack`, `-Publish -Version` (into `SR_LOCAL_FEED`, existing versions never overwritten); package metadata, five packable libraries; banned-API list (`src/BannedSymbols.txt`, BannedApiAnalyzers 3.3.4) on Core, Pdf, Data.Sql, Data.SqlServer, WinForms; `tests/SimpleReports.Architecture.Tests` (assembly graph, Core module graph, no static mutable state, banned-API wiring); manual-trigger `ci.yml`; `tools/setup-devpc.ps1`. Planned: Full `build.ps1` (`-Full`, `-RequireSql`, pack to `SR_LOCAL_FEED`), banned-API analyzer, architecture tests, manual-trigger workflow files (AD22), `setup-devpc.ps1` (SQL Server Express, schema, fonts)

### WP2 Definition

**Done 2026-11-21:** XSD v1 with documentation on every element and attribute; object model for the whole MVP (boxes, images, subreports, summaries, borders, …); reader with English messages from the XSD's facts and the XSD as backstop (AD38), exact formula positions; `ReportValidator` (bounds, overlaps, spanning elements, image paths); validation-only compile of every formula; diagnostics catalogue with suggestions; capability guard SR1901/SR1902 (AD37); declared summaries `{#name}` and `nullText` rendered; `sr validate`, `sr schema` (net10.0). The five S3 host reports keep their parity scores. Planned: XML reader, object model, units, styles, XSD v1 with documentation, semantic validation, diagnostics and codes; `sr validate`, `sr schema`

### WP3 Expressions

**Done 2026-11-23:** lexer, parser (precedence as Crystal, `Select`, ranges, sequences, depth limits), binder and closure compiler in one pass with static types (AD40), formula-level null (AD39), `CrystalSemantics` with the report options, function library as a table (37 functions and 5 aliases, including the special forms `IsNull`, `IIf`, `Previous`/`Next` and the summaries), Crystal's number and date pictures and default display (`Formatting/CrystalText`), AD20 checks (SR2103), SR2501 with formula name, position and record; `sr functions`; conformance suite `tests/conformance/` with the 337 K8 cases and 274 new Crystal cases from WP3 probes (K8 addendum), all passing on net48 and net10.0 except two accepted differences. The S3 host reports render the same Page Model as before. Planned: lexer, parser, binder, closure evaluator, `CrystalSemantics`, function library (~30 functions), implicit summaries detection (AD20); `sr functions`; conformance suite

### WP4 Data

**Done 2026-11-23:** `RowSource` adapters for `DataTable` (read per render), `IDataReader`, objects, JSON (System.Text.Json on net10.0, own reader on netstandard2.0, AD5) and CSV (RFC 4180), converting to the declared field types on read (trailing blanks dropped, seconds kept, Date fields without time), plain column names when the source is named like the alias (AD34); SR3020–SR3022; `InMemoryDataProvider` on `RowSource` with the row limit (SR3010). Filter model with `Like` and a readable form; pushability analysis as Crystal pushes (K10): constants folded, Date comparisons as day ranges, DateTime as one-second ranges; `Data.Sql` writes ranges and `like`. Data phase in `Engine/DataPhase` (null to default, in-memory selection, stable sort, groups, declared and implicit summaries); SR2104 for selection, group and sort formulas with later values. T-DATA-01…09 pass on net48 and net10.0; the S3 host reports render the same Page Model as before. Left for WP7: running totals per subreport instance. Planned: `RowSet`, adapters (DataTable, IDataReader, IEnumerable, JSON, CSV), filter model and pushability analysis (AD13), in-memory provider, data phase (selection, sort, groups, summaries incl. implicit)

### WP5 SQL providers

**Done 2026-11-24:** `Data.Sql` split into dialect, query builder, filter writer and provider; join tree with unenforced tables left out (`<Link enforced="false">`, AD41; default enforced, because RAS does not expose the flag); table names validated with `\A…\z`, at most `schema.name`; type mapping per dialect, checked before reading (SR3023); subreport partition in `DataRequest`/`FetchResult` (`IN` over ≤ 2,000 values sharing the parameter budget with the filters, multi-field links, null link values), instance slices with Crystal's equality (`Engine/InstanceSlices`); `ReportConnection` with `Server`, `Database`, `WithCommandTimeout`, cancellation and SR3001 messages by kind of error. T-SQL-01…08 run in `build.ps1` against SQL Server Express on net48 and net10.0: K10's 252 Crystal row sets (251 equal, one known K8 difference pinned), an Extended Events trace for T-SQL-05, a golden dump for T-SQL-08. Not automated: permission denied (Windows authentication only on the dev PC). Left for WP7: building subreport requests from the parent's rows. Planned: `Data.Sql` (join tree, SQL builder, filter → WHERE, execution, row limit), `Data.SqlServer` (T-SQL dialect, `ReportConnection`, `WithDatabase`), subreport fetch

### WP6 Fonts and text

**Done 2026-11-24:** six Crystal-generated cases first (`spikes/WP6_text`, [report](checks/WP6_text.md)), then the text rules: a fixed box shows line k from (k − 1) · 1.2 line heights and clips at the box, also vertically; a one-line left-aligned text object and a field lower than 1.5 lines print the first line unwrapped (**AD43**, K14's open detail); a word wider than the box breaks between characters; centred and right-aligned lines count the spaces that end them; a growing element ends its section at its last line (w12 now 18 pages like Crystal). Font collections (TTC) in the reader, the resolver, the Page Model (`index`, contract 1.2) and the PDF; PDFsharp gets one font per face name (a second file with the same name used to crash it); **SR4003** for a missing glyph; Latin advances in an array. Tests: T-FONT-01 against fontTools (`tests/fonts/`), -02, -03, -05 (GDI's line height for the corpus fonts, numbers from K2); `TextCaseTests` reproduces the six cases line by line apart from the listed AD26 breaks and one-line right-aligned text objects. T-FONT-06 stays with WP14's diff; T-FONT-04 with WP10

### WP7 Band processor

**Done 2026-11-24:** `ReportRun` split into `CompiledReport` (compile per render), `ReportRun` (fetch, data phase, subreports) and `BandProcessor` (section instance stream, running totals, conditional section properties); the data phase is a plan plus a result per row set; `Records` holds one row set's state, so `Previous`/`Next`, record numbers and running totals see only their instance. Conditional section properties resolved unless they depend on the page; conditional color, bold, italic of text and color of lines. Subreports on the WP5 contract (AD42): link parameters as instance parameters, one shared request per subreport with `PartitionBy`/`PartitionValues` from the parent's rows (or one per instance with `perInstance`), slices, instances cached by exact link values, providers per subreport (`RenderRequest.SubreportProviders`); laid out in place, growing their section, without splitting (SR1902 until WP8); a subreport in a subreport is SR1027. T-FX-PN, T-DATA-05, T-LAY-01/02 (Page Model level) and a T-SQL-06 band-processor case pass on net48 and net10.0; the five S3 host reports render byte-identical Page Models. Planned: first restructure the S3 code in `Engine/ReportRun.cs` along architecture §8.1; then section instance stream, `EvalContext`, running totals, `Previous`/`Next`, conditional properties, subreport instances and isolation (incl. the subreport requests from the parent's link values and the render's table replacements, on the WP5 contract: `PartitionBy`/`PartitionValues`, `InstanceSlices`)

### WP8 Layout

**Done 2026-11-24:** 18 Crystal-generated cases first (`spikes/WP8_layout`, [report](checks/WP8_layout.md)), then the S3 paginator restructured into blocks (`Layout/Blocks`, `BlockBuilder`, `Splitter`, `Paginator`, `LayoutPhase`): per-element fragmentation (AD19) with the open details settled (next section after a split growing element, keepTogether element taller than a page moves then splits with SR4030, report-header pages without page header/footer, subreport continuation 2.16 pt lower), section keepTogether on the design height, area and group keepTogether and print at bottom of page (AD31; keep group together also for groups taller than a page), repeated group headers, underlay, page number reset, page-count passes with SR4020, spanning lines and boxes (boxes closed per page), subreports split across pages; a formula **replaces** the design value of a section or element property, a comment-only formula counts as none; boxes, images (SR4011), borders, padding, `vAlign`, backgrounds, underline and strike-through in the Page Model (contract 1.1) and the PDF renderer. Rotated text stays SR1901 (not in the corpus, K7). Tests: every text line of the WP8 cases and K4's d1–d4, d6–d10 within 0.5 pt of Crystal; golden Page Models for T-LAY-03, -08…-12; RK20/RK22 measured on w12 (75/84 % identical breaks, 19 pages against Crystal's 18). The five S3 host reports render the same Page Models (apart from the version). Built on the S2/S3 text code; WP6's own tests (T-FONT) are still open. Planned: first restructure the S3 code in `Layout/Paginator.cs` into blocks, keeping `ParityRuleTests` green; then block model and paginator (AD19), canGrow/canShrink/suppressBlank, keepTogether incl. area and group level and print at bottom of page (AD31), repeat group headers, underlay, page number reset, page-count phase, spanning lines and boxes, subreport layout (splitting across pages; WP7 lays them out in place); a Crystal case for a section property set in the design and by a formula (architecture §8.1); measure RK20/RK22 on a Crystal-generated report with growing paragraphs

### WP9 Page Model and PDF

**Done 2026-11-25:** `PageModelJsonReader` (reads every golden file back to the same text; files resolved by name and content hash, **SR5011** for a broken document with its place, **SR5012** for a missing or changed file, SR5010 for another major version, a later minor version's unknown parts skipped); `PageModelDocument.Version` as read; `sr dump-layout` with file data next to the report or `--data`/`--subreport-data`, `--param`, `--now`, `--culture`, `--out`, `--format json`. Font resolver (AD15) fixed: PDFsharp tells fonts apart by full name, and a second font with a full name in use is registered under a name of its own, so two engines whose folders hold different fonts of one name each draw their own glyphs (before WP9 the second engine drew the first one's); SR5020 checked on every render. Time-zone APIs banned (T-DET-03). Tests: T-PDF-01, -02 and -05 on every golden Page Model read back from JSON, T-PDF-03 path checks (lines, dashes, colors, widths, fills, rounded boxes, image placement; the PNG goldens with WP14's rasterizer), T-PDF-04 (two engines, 40 parallel renders; foreign resolver), T-DET-01 in a second process (`tests/SimpleReports.DetRunner`) under tr-TR, T-DET-03 under three thread cultures over all samples, T-DET-04 key entries; T-CLI-01 for `dump-layout` (every golden report gives its golden file). The PDF output of every sample is unchanged (`tests/det/samples.sha256`). Planned: Page Model types, JSON writer/reader, `sr dump-layout`, PDF renderer, content-addressed font resolver (AD15), determinism

### WP10 WinForms

**Done 2026-11-25:** new package `SimpleReports.WinForms` (net48, net10.0-windows): `GdiPageRenderer` draws a Page Model page with GDI `ExtTextOutW` (one advance per glyph from the font file in device pixels, rounded cumulatively; `TA_BASELINE` on the Page Model baseline; underline, strike-through and clips by GDI) in fonts loaded process-privately and content-addressed (`AddFontResourceEx`, `FR_PRIVATE`), and lines, boxes (rounded, dashed, filled) and images with GDI+; both compensate the printer's hard margins with the exact `PHYSICALOFFSETX/Y`, the preview with none (its pages start at the paper corner). Before anything is spooled or shown, every font is checked: GDI must select the Page Model's file (whole-file hash from `GetFontData`), else **SR5030**. `PageModelPrintDocument` (paper size and orientation per page: a printer paper within 1 mm, else a custom size; page range of the print dialog); `PageModelPrinter.Print` (silent, `StandardPrintController`, copies, collate, duplex long edge or simplex, **SR5001** for an invalid printer or a refused job), `PrintWithDialog`, `ShowPreview` (`PageModelPreviewDialog`: the built-in print button, which would print to the default printer without asking, replaced by one that opens the print dialog; "Save as PDF" with `PdfRenderer`; German or English toolbar texts by the report culture; runs on an STA thread of its own when called from MTA). Core: `FontMetrics` (per-character advances, as layout measures). Facade: `Print(printerName)`, `Print(printerName, copies, collate, duplex)`, `Print()`, `ShowPreview()`, `ShowPreview(allowPrint)`, `ShowPreview(owner)`, `ShowPreview(owner, allowPrint)`, all with `Diagnostics` (AD21); the printer is checked before the data is read. Tests: `tests/SimpleReports.WinForms.Tests` (net48, net10.0-windows) T-GDI-01 (every glyph of every golden Page Model printed through "Microsoft Print to PDF" within 0.11 pt), -02 (the page drawn with simulated hard margins is the page moved by exactly the margins, pixel for pixel), -03, -04, -05, -06 (renamed font), -07 (the preview metafile holds one `ExtTextOutW` record per line with the printer's exact positions and advances), T-FONT-04; T-API-05 for print and preview in `tests/SimpleReports.Tests`; HostSmoke prints to a missing printer (SR5001), `-preview` opens the preview (M-02). `build.ps1` runs the print tests in a step of their own when the PDF printer is installed. Dev tool `tools/SimpleReports.PrintCheck` (`sr-printcheck`, net48 x86) prints the M-01 calibration page and any Page Model through the product path, and opens the preview. **Manual checks 2026-11-25** on the hosts' laser printer (a new 600 dpi printer with 4 mm hard margins, which replaces the one of K3's M-01 run): M-01 passed with the product code, every value as in K3's run; M-03 works; M-02: zoom, print button and "Save as PDF" work, but **text on screen is aliased with uneven letter spacing** (GDI's hinted glyphs at the screen's pixel size, positions rounded to screen pixels), fixed the same day with AD16's G3 fallback: the preview draws text as anti-aliased glyph outlines. Open: page navigation and `ShowPreview(False)` in M-02. Planned: Print/preview renderer (AD16: GDI text with per-glyph advances, process-private fonts, GDI+ for lines, boxes and images), `Print`, `ShowPreview` with "Save as PDF"; **from WP11:** `Print(printerName)`, `Print()`, `ShowPreview()`, `ShowPreview(allowPrint)` on the facade `Report`, on the shared `PreparedReport`, with `Diagnostics` (T-API-05)

### WP11 Processing and host API

**Done 2026-11-24:** definition cache in `ReportProcessor` (AD9: per full path, last-write time and length, least recently used beyond `DefinitionCacheSize`; the compile stays per render, because parameters, selection and table replacements are bound as constants, AD40/AD42); `PreparedReport`: the data phase of one request, shared by `RowCount` and every render until the request changes; facade `ReportEngine` (with a provider, or without one: `SetData` only, SR3004) with `Validate`; `Report` with `SetData`/`SetSubreportData` (DataTable or `RowSource`; AD34 plain columns), `TryRenderPdf` (file or stream; never throws for report errors, SR5002 for an output file that cannot be written) returning `PdfResult`, `Diagnostics` of the last call (AD21) starting with the load warnings; runtime errors of formulas evaluated during layout reach the render's diagnostics. Tests: `tests/SimpleReports.Tests` (net48, net10.0-windows) for T-API-02…05, T-DET-01, T-DET-02 over all samples (one approved file `tests/det/samples.sha256` for both runtimes: Page Model hash and the hash of the PDF with all streams decompressed), T-DET-03 in part; T-HOST-02 as an architecture test on the built assemblies and a package scan in `build.ps1 -Pack` (`tools/check-packages.ps1`); HostSmoke widened to the spec §15.1 usage (T-API-01, T-HOST-01). Moved to WP10: `Print`, `Print()`, `ShowPreview`, `ShowPreview(allowPrint)` on the facade and their T-API-05 cases. Planned: `ReportProcessor` (AD14), definition cache, facade `ReportEngine`/`Report`, `RowCount`, `Diagnostics` (AD21), `TryRenderPdf`; HostSmoke VB app

### WP12 CLI

**Done 2026-11-27** (without `diff`, which comes with WP14): `sr render` writes the PDF and, with `--png`/`--overlay`, one PNG per page rasterized from the PDF by PDFium (PDFtoImage, a dev-tooling package of the CLI only), `--dpi`, `--pages`; stale page images are deleted. The overlay draws the box and name of every element and section from frames the layout records on request (`RenderRequest.ElementFrames`, `Page.Frames`; not serialized, the Page Model is the same with or without them). `<SampleData>` (C8) in the XSD for reports and subreports, JSON or CSV, checked on load (SR3022, SR3021, new SR1028); the CLI uses it after `--data` and the data files; hosts never do. `render` and `dump-layout` share their options, now with `--server`/`--database` (`SR_SERVER`/`SR_DATABASE`). `--format json` lists the files written. New feature sample `09_sample_data`. Tests: T-CLI-01 (render), -02, -03, -04, frame tests on every golden report, `sr render --database` in the SQL step. Planned: `render`, `dump-layout`, `diff`, `--png`/`--overlay`, sample data, options, exit codes

### WP13 CrystalBridge

**Done 2026-11-29** ([report](checks/WP13_crystalbridge.md)): `tools/SimpleReports.CrystalBridge.Extraction` (the converter, without the Crystal runtime, in the solution) and `tools/SimpleReports.CrystalBridge` (`CrystalBridge.exe`, net48 x64, built by `build.ps1` where the runtime is installed) with `inventory`, `extract`, `render`, `export-data` and `eval-formulas`. All **46 host reports convert into valid definitions** without unsupported or untranslated items, with all 41 pictures; corpus: 548 of 551 valid, 3 with only SR2201. The conversion log warns about sort keys that are not unique (33 host reports, 12 with a table without a unique key to judge by) and about unenforced links (7 host reports, `enforced="false"`, AD41). Crystal rules found with generated reports: page breaks of areas (27 host reports, missing until now), area keep-together, binding by alias. Engine: summaries per instance of a group on a formula (5 host reports); untranslated formulas are not compiled. `sr.exe` reaches SQL Server again (broken since WP12). S3's reports: level 1 passes on all five with the new converter. Open: Q42 (decided 2026-11-29), page height 841.9 pt, reports without records. Planned: Productise the K5/K6/K15/S3 prototypes: `inventory`, `extract` with conversion log (incl. the warning for non-unique sort keys, spec Q38), `render` live against a named database with table redirection (AD36, as in S3), `export-data`, `eval-formulas`; JSON snapshots with `SetDataSource` for golden tests

### WP14 Compare

**Done 2026-12-01** ([report](checks/WP14_diff.md)): `sr diff <reference.pdf> <ours>` and `sr diff --batch <folder>`; `tools/SimpleReports.Compare` is now the library behind it (`sr-compare` is gone) and holds the PDFium rasterizer. Level 1 with the section sequence of each page read from the matched text (ties do not fail it); level 2 with K14's matcher in steps, moved text anywhere on the page, clipped text, AD26 line breaks listed separately, the anchor after leading blanks, the reference's text in place of a missing run; content (nothing missing, nothing extra) as a verdict of its own; level 3 pixel score and image; JSON and self-contained HTML report, batch summary; SR5040; exit code 1 on a difference. Four of the five S3 reports pass everything; R5 fails through tied sort keys (Q38) and `#` numbers (Q42). Tests: T-CB-04, T-CLI-01 (diff), T-FONT-06 (restated: 0.5 pt), T-PDF-03's PNG goldens. Planned: `sr diff` levels 1–3, HTML/JSON report, batch mode (from K14)

### WP16 Documentation and samples

**Done 2026-11-26**, T-CLI-05 passed 2026-11-27: eight feature samples in `samples/features` with synthetic data next to them (`<name>.data.json`, `<name>.<Subreport>.json`) and two drawn images, one topic each (minimal report, list with groups and summaries, running totals and record functions, invoice with subreport, page layout, text and graphics, formats and formulas in en-US, custom paper), described in a README; together they use every element and attribute of the XSD except `Formula/@status`, `rotation` and `Subreport/@suppress` (`SampleCoverageTests`); each validates, renders through `sr dump-layout` (`SampleTests`) and is in T-DET-01…03 and T-API-03 (`tests/det/samples.sha256`). `sr reference [--out]` generates `doc/reference.md` from the code: usage, the XSD element by element with attributes, types and documentation, value types, formula language, diagnostic codes; `ReferenceTests` keeps the committed file equal to it and checks that it names everything. XSD documentation: every element and attribute was documented already (WP2 test); corrected where the samples showed it wrong or silent: the special fields listed `FileAuthor`, which the engine does not have; link fields must be declared (SR1024); the field formats for numbers, times and booleans. A boolean `format` (`Yes;No`) was documented but ignored; the formatter now applies it. T-CLI-05: procedure, rules, pass criteria and run record in `tests/agent-loop/README.md`, task 01 and `start.ps1`, which prepares a run folder outside the repository. **First run 2026-11-27** ([report](checks/T-CLI-05_2026-11-27.md)): a fresh Claude session reached a valid render of task 01 after 2 runs, all acceptance points met; of its 12 findings 10 were fixed in the documentation (data file notation, default display per type, number and currency, ToText pictures, counting some records, blanks around Conditional, internal document references removed from everything `sr` prints, with a test), a readable view of the layout waits for WP12. Planned: synthetic samples per feature, `doc/reference.md` generated, XSD documentation complete; agent-loop scenario

### WP19 Sample application

**Done 2026-11-30** (M-BK-01 open, owner): `samples/Bakery` (Bakery.Core, Bakery.App, reports, data) and `tests/Bakery.Tests`, in the solution and in `build.ps1`; T-BK-10 gives SQL Server's rows and byte-identical PDFs for every invoice and day. Engine: `Report.ShowPreview(owner, printerName)`. Differences from the specification: [sample_bakery_app.md](sample_bakery_app.md) §14. Planned: „Krümel & Kringel“, order processing on CSV files with invoice and daily revenue ([sample_bakery_app.md](sample_bakery_app.md), steps SA1–SA5)

### WP20 In-memory and CSV providers

**Done 2026-11-30** (T-BK-10 with WP19): package `SimpleReports.Data.InMemory` (netstandard2.0, net10.0, Core only) with `TableDataProvider` and `CsvDataProvider`; shared with `Data.Sql` through Core: `JoinPlan`, `ValueEquality`, `RowSource.ReadTable`, and the link fields' types and the report's equality in `DataRequest`; SR3024, SR3025. The T-SQL-01, -04 and -06 cases give SQL Server's row sets from CSV files and `DataTable`s on net48 and net10.0 (`InMemoryParityTests`); details and the differences that remain (case option, row limit before the selection, sub-second times) in architecture §6.4. Planned: backlog [B3](backlog.md#b3--additional-data-providers-postgresql-odbc-in-memory-data), its in-memory and CSV parts (PostgreSQL and ODBC stay open). `TableDataProvider`: tables registered by name, mapped through the table replacements and joined along `<Link>` with a hash join (inner and left outer, the same join tree as `Data.Sql` with AD41) and SQL Server's equality (a null never matches, Crystal's string equality); for a subreport it keeps only the rows whose `PartitionBy` fields match one of `PartitionValues`. `CsvDataProvider(folder)` on top: each table is `<table>.csv` with the field names as header, converted to the field types declared in `<Data>`; a file is cached by path, last-write time and length and read again when it changes. So a report runs unchanged against SQL Server or a folder of CSV files. New package `SimpleReports.Data.InMemory` (spec Q41, architecture §6.4, AD44). First consumer: the sample application WP19

## Changes of the plan up to v0.2

Pre-WP15 review (2026-12-01, §8): IMP-1…IMP-7 and PQ1…PQ6 decided and folded in: `CLAUDE.md` and `AGENTS.md` added (PQ5); new **WP26** for pre-migration layout, CLI, facade and CrystalBridge follow-ups (spec Q42, Q43, architecture AD45, AD46); **M1** and `sr render --coverage` decoupled from WP18; **WP25** report B's table now in the local test copy and in production (PQ6); `T-SEC-04` fuzzer added to WP17 (PQ4); §6 risk list reviewed (RK7, RK9, RK25, RK26); next steps (§7).

Changes after WP14: WP14 done ([checks/WP14_diff.md](checks/WP14_diff.md)); a finding on two values of R4 goes to WP15; next steps (§7).

Changes after WP19: WP19 done (M-BK-01 with the owner); a finding on running totals goes to the WP8 follow-up; next steps (§7).

Changes after WP20: WP20 done; T-BK-10 needs the sample application's reports and goes to WP19; next steps (§7).

Changes of 2026-11-30: new **WP25** for the two faulty host reports; **WP15** split into three batches (WP15.1–WP15.3, §4.1, §4.2); next steps (§7).

Changes after WP13: WP13 done ([checks/WP13_crystalbridge.md](checks/WP13_crystalbridge.md)); RK5 and RK24 mitigation extended; the WP8 follow-up gets two more details (page height, numbers too wide for their field, Q42); next steps (§7).

Changes after WP12: WP12 done without `sr diff`, which moves to WP14; T-CLI-05 finding 10 closed; the WP8 follow-up also checks repeated group headers inside subreports; next steps (§7).

Changes after WP16: WP16 done, T-CLI-05 passed on 2026-11-27 ([checks/T-CLI-05_2026-11-27.md](checks/T-CLI-05_2026-11-27.md)); gaps go to next steps (§7).

Changes after WP10: WP10 done, including the facade's `Print`/`ShowPreview` from WP11; RK11 and RK14 mitigation extended; next steps (§7).

Changes after WP9: WP9 done; RK6 and RK19 mitigation extended (T-PDF-04, -05 in the build); next steps (§7).

Changes for the sample application ([sample_bakery_app.md](sample_bakery_app.md), BK-Q14): new **WP19** sample application and **WP20** in-memory and CSV providers (backlog B3), beside the critical path (§4.1). The phase 2 corpus batch, which also had the number WP20, is now **WP24** (§5).

Changes after WP6: WP6 done ([checks/WP6_text.md](checks/WP6_text.md)); a growing element no longer adds the design space below it to its section, which gives w12 Crystal's page count (RK20 mitigated); two page-split details found on the way go to a WP8 follow-up (RK2); next steps (§7).

Changes after WP11: WP11 done without its WinForms part: `Print` and `ShowPreview` on the facade, with their T-API-05 cases, move to WP10, which was not built yet; next steps (§7).

Changes after WP8: WP8 done ([checks/WP8_layout.md](checks/WP8_layout.md)); RK2 and RK4 lowered, RK20 raised for reports with dense growing text, RK22 measured, RK24 mitigation extended; next steps (§7).

Changes after WP7: WP7 done; WP8 takes over subreport splitting and the open question of design value vs. formula for section properties; RK24 mitigation extended; next steps (§7).

Changes after WP5: WP5 done; WP7 takes over the subreport wiring; RK10 lowered to Very low; next steps (§7).

Changes after WP4: WP4 done; RK10 mitigation extended; next steps (§7).

Changes after WP3: WP3 done; RK3 lowered to Low.

Changes after WP2: modern-.NET targets moved from net8.0 to net10.0 (.NET 8 support ended 2026-11-10).

Changes after S4: capture mode dropped (spec Q40); new **WP18** synthetic parity data; RK24 mitigation changed, new RK26.

Changes from v0.1: phase 0 done, **M0 reached with a go** ([checks/S4_gonogo.md](checks/S4_gonogo.md), spec Q39); phase 1 re-estimated (§4.1); risk list reviewed (§6); next steps (§7).

## Pre-WP15 review (2026-12-01): improvements and open questions

**Status: resolved (2026-12-01).** All seven improvements (**IMP-1…IMP-7**) and all six open questions (**PQ1…PQ6**) are decided and folded into §4.1 (**WP26**, **WP15**, **WP17**, **WP18**, **WP25**), §4.2 (**M1**, **M2**), §6, §7, `CLAUDE.md`, `AGENTS.md`, `.gitignore`, [feature_description.md](feature_description.md) v1.16, [architecture.md](architecture.md) v1.24 and [test_plan.md](test_plan.md) v0.27. The review record is kept below.

### Meaningful improvements before continuing implementation

| ID | Area | Improvement | Why it matters before WP15 |
|---|---|---|---|
| **IMP-1** | Agent instructions (`CLAUDE.md`) | Create a repository `CLAUDE.md` (currently missing; `.claude/` is empty). Codify the non-negotiable project rules in one short document: (1) corpus confidentiality (`local/` boundary, never place corpus/host identifiers, `.rpt` or `.conversion.json` in tracked files or commit messages, `tools/check-corpus.ps1`, RK12); (2) run `.\build.ps1` before every commit (AD22); (3) Crystal-generated case first before changing layout or formula semantics; (4) determinism and banned APIs (`src/BannedSymbols.txt`); (5) the update checklist whenever XSD v1 or diagnostics change (`AllFeatures.report.xml`, `samples/features` for `SampleCoverageTests`, `sr reference --out doc/reference.md`, `tests/det/samples.sha256` via `SR_UPDATE_GOLDEN=1` with review, plus spec/architecture/test plan). | WP15 works directly with 46 proprietary host reports in `local/`. Every fresh agent session needs explicit guardrails up front instead of inferring them from ~450 KB of docs (see **PQ5**). |
| **IMP-2** | CLI parity flags (`SimpleReports.Cli`) | Add `--select <formula>` (with `--select ""` clearing a built-in selection, matching host `"-"`) and repeatable `--replace <old>=<new>` to `RenderInputs` (`sr render`, `sr dump-layout`, `sr diff`), regenerate `doc/reference.md`, and add `T-CLI-01` tests. (Optionally also `--csv-folder <dir>` to expose WP20's `CsvDataProvider` on the CLI.) | `test_plan.md` §5 step 3 requires passing the host's runtime record selection (H4: 28 call sites; one report in WP13 finding 17 prints the whole table without it) and table swaps (H6: 13 call sites) to `sr`. `CrystalBridge render` already has `--select` and `--replace`, whereas `RenderInputs.cs` currently has neither—blocking CLI-driven WP15 parity runs. |
| **IMP-3** | Explicit work package **WP26** ("WP8 follow-up", ~2–4 days) | Promote the seven engine/converter parity items scattered across §7 (items 2, 5, 7, 8) and WP13 findings 14–16, 19 into an explicit work package **WP26** in §4.1/§4.2 gating **M2** and **WP15.1**: (1) spec Q42 (`#` overflow for numbers + clipping attribute in XSD v1, `samples/features` coverage and `doc/reference.md`); (2) check *all* named paper sizes (`A4`, `A5`, `Letter`, `Legal`, German fanfold, width and height) against Crystal's twip dimensions in one pass (WP13 finding 15: A4 height `841.9 pt` vs `841.89 pt` shifted 13 pages on a 59-page invoice) and re-approve golden Page Models and `tests/det/samples.sha256` once; (3) WP6 pagination edge cases `t01` and `t06 S18` (RK2); (4) `repeatOnNewPage` group headers inside multi-page subreports (§7 item 2); (5) running totals over zero evaluated records (`null` vs `0`, §7 item 8); (6) `"Arial (W1)"` print check pulled from Phase 2 (spec Q35 expected 0 host reports, WP13 finding 19 found 2); (7) empty-report ("0 rows") handling across CrystalBridge, engine and `sr diff --batch` (**PQ1**). | Starting WP15 before paper-size twip rounding and Q42 `#` overflow are settled would invalidate golden hashes and batch parity results mid-migration and repeat known R5/invoice failures. |
| **IMP-4** | Host API & VB helper ergonomics (`SimpleReports`) | Close two host-wrapper gaps in `Report` (`ReportEngine.cs`) before writing the three VB.NET host helpers in WP15.1: (1) expose parameter metadata (`Parameters`: name, declared `FieldType`, `HasDefault`) and/or culture-aware string binding (`H5`, **PQ3**): Hosts A and B pass up to 8 positional strings and currently guess `Date` → `Integer` → `String`; guessing `Integer` (`"01067"`) or `Date` (`"24.11.2026"`) on a `string` parameter drops leading zeros or formats US dates via `InvariantCulture` in `Value.FromObject`, while passing raw German strings (`"24.11.2026"`, `"12,50"`) fails `InvariantCulture` parsing; (2) add `HasTable(string)` (or `TryReplaceTable`): `Report.ReplaceTable` throws `ArgumentException` when a table is absent, whereas Crystal's table-loop (`K12`) is a no-op. | Prevents subtle parameter-formatting bugs and runtime exceptions across the 76 wrapper calls in Hosts A and B (`K12`, `T-HOST-03`). |
| **IMP-5** | Subreport & redirected SQL in `CrystalBridge extract` | Update `CrystalDump.WriteSql` (`tools/SimpleReports.CrystalBridge/CrystalDump.cs`) to (1) apply `CrystalReport.Redirect` when `--server`/`--database` are configured (instead of relying on the machine's default ODBC DSN), and (2) supply dummy values for subreport parameters (`Pm-…`, or inspect exported subreports) so `RowsetController.GetSQLStatement` succeeds on linked subreports. | In WP13 (finding 10), Crystal returned no SQL for any linked subreport (all 20 subreports across the 6 host subreport reports), leaving `enforced="false"` (`AD41`) undetected inside subreports—a hidden parity risk for WP15.2, WP15.3 and WP25. |
| **IMP-6** | Early **M1** & `sr render --coverage` before **WP18** | (1) Decouple **M1** (1 clean report from the 3 WP15.1 reports that already have test-copy data + VB helper in one x86 host + `sr diff`) from `WP18`, running M1 right after IMP-2/WP26 in parallel with WP18 and WP25; (2) pull `sr render --coverage` (§7 item 7, T-CLI-05 finding 12) ahead of `WP18` and run it on the 14 host reports that have ≥ 10 rows in the local test copy as well—requiring a `sr-synth` profile whenever key `<Conditional>` or selection branches remain unexercised on test-copy rows. | Validates real x86 host behaviour (`RK11`) early, and closes a gap in `RK26` where "≥ 10 rows in the test copy" could pass parity while leaving conditional branches untested. |
| **IMP-7** | Milestone gates, risk review (§6) & doc sync | (1) Add WP26 to M2's exit criteria (§4.2) and settle the Phase 1 scope of `T-SEC-04` fuzzing and `T-LAY-07` placeholder re-breaking (**PQ4**); (2) conduct the overdue §6 risk review (last reviewed at M0 on 2026-11-21: lower `RK7` from Medium to Low after WP13, update `RK9` from 54 to 46 reports, update `RK25` for the 33 reports with non-unique sort keys per **PQ2**); (3) fix stale cross-references in `test_plan.md` (§1, §8 still say ~54 host reports; §3 lists planned project names `SimpleReports.Conformance.Tests` / `Golden.Tests` / `IntegrationTests` instead of the actual projects) and `feature_description.md` (§12/Q35 `Arial (W1)` host count 0 → 2; §14 pre-Phase-0 next steps; §15.1 `net8.0` → `net10.0`). | Keeps exit criteria, risk tracking and normative docs accurate before the migration batches begin. |

---

### Open questions (with options and recommendations)

#### PQ1 – Empty reports ("0 rows"): how should "Suppress Printing If No Records" work across the engine, host API and `sr diff --batch`?

`test_plan.md` §5 requires an empty-result run for every host report. WP13 finding 16 showed that Crystal prints **0 pages** (and `CrystalBridge render` writes **no** `crystal.pdf` file) when a report has "Suppress Printing If No Records" set—a flag RAS XML does not expose. Meanwhile SimpleReports prints 1 page (headers/footers with the null row), PDF 1.7 / PDFsharp cannot write a 0-page PDF, and `sr diff --batch` fails with an error when `ours.pagemodel.json` has no companion `crystal.pdf`.

- **(a) Add `<Options suppressIfNoRecords="true"/>` (default `false`) + 0-page `PageModel` + empty-run marker in `CrystalBridge`/`sr diff`:**
  - When `suppressIfNoRecords="true"` and the main report has 0 rows after selection, layout returns a `PageModel` with 0 pages: `Print` spools nothing, `ShowPreview` shows an empty-report notice without printable pages, and `TryRenderPdf` succeeds with `RowCount = 0, PageCount = 0` without writing a broken PDF (`RenderPdf` either writes nothing or raises a diagnostic unless `RowCount` was checked).
  - `CrystalBridge render` writes a small marker (`crystal.empty.json`) when Crystal prints 0 pages, and `sr diff --batch` compares 0 pages vs 0 pages as **PASS** (or flags a mismatch when one side printed 1 page, revealing which host reports have the hidden Crystal flag so the converter/report can set `suppressIfNoRecords="true"`).
- **(b) Keep engine layout at ≥ 1 page; handle 0-row suppression only in the VB host helper (`If report.RowCount = 0`) and teach `sr diff` to skip missing `crystal.pdf` on 0-row runs:**
  - No XSD or PageModel change, but hosts cannot tell from the `.report.xml` alone whether an empty report is meant to be suppressed or meant to print a "Keine Daten" page (like Bakery's `daily_revenue.report.xml` and WP8b cases `e01–e02`).
- **(c) Always suppress output when a report with `<Data>` has 0 rows:**
  - Breaks reports designed to print an empty-state message in the report header/footer (T-BK-07, `WP8b_empty`).

**Recommendation: (a).** Keeping `default="false"` preserves intentional empty-state reports (`daily_revenue`), setting `suppressIfNoRecords="true"` per report (detected automatically by the empty-result parity run!) reproduces Crystal without wasting paper on silent `Print`, and `crystal.empty.json` makes `sr diff --batch` work cleanly on all 46 empty-result test cases.

**Decision:** As recommended

---

#### PQ2 – Non-unique sort keys in 33 of 46 host reports (`RK25`, spec Q38, WP13 finding 11): edit all 33 `.rpt` files or fix selectively?

Spec Q38 planned for the owner to add a final tie-breaker sort key to Crystal `.rpt` files where the converter warns. WP13 finding 11 found that **33 of 46 host reports** warn on non-unique sort keys—and **12 of those read tables with no unique key at all** in the test copy.

- **(a) Edit and re-release all 33 `.rpt` files** in Crystal Designer before running parity on them (adding multi-column sort keys where no primary key exists).
- **(b) Selective `.rpt` edits + deterministic tie-breakers in `.report.xml` after synthetic/snapshot parity:**
  - Edit the `.rpt` only where ties visibly alter headers, group breaks, running totals or page splits on real data (such as S3's R5, where ties change 9 page headers).
  - For the remaining reports (where `WP18` synthetic data already generates unique sort keys, or where an `export-data` snapshot fixes row order for parity), verify parity without touching the legacy `.rpt`, optionally append a deterministic tie-breaker `<Sort>` in `.report.xml` so SimpleReports stays deterministic (G5), and accept harmless adjacent-row tie swaps during test-system sign-off.
- **(c) Never edit `.rpt` files and relax `sr diff` Level 2 to allow row permutations within a group:**
  - Risky: relaxing Level 2 line matching could hide genuine sorting regressions.

**Recommendation: (b).** Editing and redeploying 33 legacy `.rpt` files (12 without a unique key) creates a heavy owner bottleneck (`RK9`) on files about to be retired, whereas fixing `.rpt` sort keys only where ties affect headers/totals/breaks keeps `sr diff` strict and saves substantial owner effort.

**Decision:** As recommended

---

#### PQ3 – Positional string parameters in the VB.NET hosts (`H5`, `K12`, IMP-4): where should type-directed parsing live?

In Hosts A and B (76 call sites), report wrappers receive up to 8 positional **strings** and currently guess `Date` → `Integer` → `String`. `Report` currently hides parameter count/types and `SetParameter` converts strings with `InvariantCulture`.

- **(a) Expose `Report.Parameters` metadata (`Name`, `Type`, `HasDefault`) and `Report.HasTable(name)` on the facade; parse strings in the VB host helper:**
  - Keeps `SetParameter(index, object)` strict and culture-invariant in C#, while giving the VB helper exact parameter count and declared `FieldType` so it never guesses `Integer`/`Date` on a `string` parameter.
- **(b) Expose `Report.Parameters` and `Report.HasTable(name)` *plus* `Report.SetParameterFromText(int index, string text)` (parsing in `Report.Culture` according to the declared `<Parameter type="…"/>`):**
  - Centralises the German/culture-aware string-to-parameter conversion once in `SimpleReports` with unit tests, instead of duplicating parsing logic across three VB host repositories.
- **(c) Leave the facade unchanged and keep today's blind `Date`/`Integer`/`String` guessing in the VB wrappers.**

**Recommendation: (b).** All three hosts are VB.NET applications sharing the same `H5` convention; testing type-directed, culture-aware text binding once in `SimpleReports.Tests` is cleaner and safer than maintaining three copies in VB host helpers.

**Decision:** As recommended

---

#### PQ4 – Phase 1 / `M2` scope for Fuzzing (`T-SEC-04`) and `TotalPageCount` multi-line placeholder re-breaking (`T-LAY-07`)

`test_plan.md` §3 and §4.10 list `tests/SimpleReports.Fuzz` (short run in `build.ps1`, 10 min in `build.ps1 -Full`), whereas this plan only schedules fuzzing in Phase 2 (`WP22`, 24 h). Likewise, `test_plan.md` §4.4 notes that multi-line re-breaking of `TotalPageCount` placeholders (`T-LAY-07`) is not implemented (fields with `TotalPageCount` print one line).

- **(a) Defer `SimpleReports.Fuzz` to Phase 2 (`WP22`) and mark single-line `TotalPageCount` placeholders as intentional in `test_plan.md`:**
  - Aligns `test_plan.md` with the current Phase 1 plan; host reports in Phase 1 are trusted files, and no corpus report uses `TotalPageCount` inside a multi-line paragraph.
- **(b) Add a lightweight XML/formula random fuzzer (`T-SEC-04`: 5 s in `build.ps1`, 10 min in `-Full`) to `WP17` in Phase 1; keep single-line `TotalPageCount` placeholders as documented unless a report needs multi-line:**
  - Catches parser/reader unhandled-exception edges (`SR9000` / crashes) before production host rollout at ~1 day of effort, while avoiding unnecessary layout code for `TotalPageCount` paragraphs.
- **(c) Implement both `SimpleReports.Fuzz` and multi-line `TotalPageCount` placeholder re-breaking in `WP26` before `M2`.**

**Recommendation: (b).** A small property-based fuzzer in `WP17` gives high robustness value before shipping to the hosts and makes `build.ps1 -Full` match `test_plan.md` §3; multi-line `TotalPageCount` re-breaking has zero corpus demand.

**Decision:** As recommended

---

#### PQ5 – Location and tracking of `CLAUDE.md` (and `AGENTS.md`)

- **(a) Commit a public-safe `CLAUDE.md` at the repository root** (containing only public architecture, confidentiality, build/test and parity rules), add `CLAUDE.local.md` to `.gitignore` for optional machine-specific notes, and add a short `AGENTS.md` pointing to `CLAUDE.md` so non-Claude coding agents load the same rules automatically.
- **(b) Commit `CLAUDE.md` only** (plus `CLAUDE.local.md` in `.gitignore`), without `AGENTS.md`.
- **(c) Keep `CLAUDE.md` untracked (git-ignored) only**, on the dev PC.

**Recommendation: (a).** Tracking the public-safe instructions ensures every clone, worktree and coding agent immediately enforces the `local/` confidentiality boundary (`RK12`) and `build.ps1` gate, while `CLAUDE.local.md` keeps local paths out of Git.

**Decision:** As recommended

---

#### PQ6 – Missing table of the second faulty host report (`WP25` Report B)

WP25 is currently blocked on Report B ([WP13 report](checks/WP13_crystalbridge.md), finding 18): its table does not exist in the local test copy.

- **(a) The table exists in production** (e.g. created by another tool or module): export its `CREATE TABLE` definition (columns, types, keys, no customer rows) into the dev PC's test copy and `sr-synth` schema so WP25 can extract Crystal's SQL and run parity.
- **(b) The table name in Report B is outdated** (like Report A's): confirm the replacement table name so WP25 updates a copy of the `.rpt` in `local/` and diagnoses any join/selection differences.
- **(c) Report B is obsolete after all:** remove it from the live host call site and drop it from the 46 host reports (reducing WP15 to 45 reports).

**Recommendation: (a) or (b) per the owner's check of the production schema**—resolving this early lets WP25 run alongside WP18 instead of blocking WP15.3.

**Decision:** The table is now part of the local test copy, derived from the former Access table, and has also been created in production.
