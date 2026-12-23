# SimpleReports – Software Architecture

Status: **Draft v1.35** (2026-12-23) · Based on: [feature_description.md](feature_description.md) v1.24

Changes from v1.34 (2026-12-23, WP32, [checks/WP32_span_ends.md](checks/WP32_span_ends.md)): what "suppress blank section" counts as blank (§8.3); a row set without records prints every section once, with nulls (§8.1); spans that start in a hidden blank section (§8.5).

Changes from v1.33 (2026-12-23, WP32, [checks/WP32_span_ends.md](checks/WP32_span_ends.md)): a spanning line or box whose end section does not print ends directly below the last printed section (§8.5); "print at bottom of page" sections that print nothing do not end the page; `sr diff` compares lines and boxes (AD35).

Changes from v1.32 (2026-12-22, own PDF writer B8, spec Q45, [pdf_writer_spec.md](pdf_writer_spec.md)):
- **AD49 (WP31, planned):** own PDF writer inside `SimpleReports.Pdf`; it will replace AD15 (font resolver) and AD23 (pinned PDFsharp and post-save layer). Both stay in force until the switch in WP31.9.
- **As built (WP31.3):** Core has the public class `Fonts/FontProgram` (glyph numbers, widths, kerning, font values and subsets for file writers). `SimpleReports.Pdf/Writer` holds the writer as internal classes: `PdfBuffer` (bytes and numbers), `PdfFileWriter` (objects, streams, cross-reference table), `PageContent`, `PdfFont`, `PdfImage` with `PngImage`, `BmpImage` and `JpegHeader` (WP31.6; SR5013 for an unusable image), `DocumentExtras` (attachments, colour profile, XMP metadata, WP31.7), `ContentHash` (document ID), `FontCache` (WP31.4: parsed fonts by hash and face index, process-wide; replaces the AD15 registry with WP31.10; SR5012 for a missing or changed file; a test project of its own, `SimpleReports.PdfVisual.Tests`, compares the writer with the frozen PDFsharp renderer, WP31.5) and `PageModelPdfWriter` (entry point). Only tests and benchmarks call it.

Changes from v1.31 (2026-12-16, electronic invoices B1 & B2, spec Q44, [einvoice_spec.md](einvoice_spec.md), [einvoice_plan.md](einvoice_plan.md)):
- **AD47 (B1, WP28, built 2026-12-16, [checks/WP28_pdfa3.md](checks/WP28_pdfa3.md)):** `SimpleReports.Pdf` adds PDF/A-3b conformance (`PdfConformance`, `PdfAttachment`, `FacturXMetadata`, `PdfOptions.UtcOffset`, `PdfOptions.ForFacturX`), bundled CC0 sRGB ICC profile (`sRGB-v2-micro.icc`), `image.Interpolate = false` + page `/Group` transparency, `/AF` embedded files, and post-save XMP incremental update over pinned PDFsharp 6.2.4 (§2, §9.1, §15); `PreviewOptions.PdfOptions` in `SimpleReports.WinForms` (§9.2); four `PdfOptions` overloads on `Report` with `_preparedNow` fallback when `CreationDate == default` (§10); `SR5050`–`SR5055` registered (`SR5056`–`SR5059` reserved) in `DiagnosticCodes.cs` (§11); `sr render` `--pdfa3` / `--attach` / `--facturx` / `--facturx-profile` flags (§13.1).
- **AD48 (B2, WP29):** new optional zero-dependency NuGet package `SimpleReports.ZugFerd` (`netstandard2.0;net10.0`, references `Core` and `Pdf` only) for EN 16931 / XRechnung 3.0 CII D16B XML generation and validation (§2, §14, §15); `SR6001`–`SR6099` reserved in `DiagnosticCodes.cs` (§11); `THIRD-PARTY-NOTICES.md` and `build.ps1 -RequireEInvoice` (`Category=EInvoice`) (§14).

Changes from v1.30 (WP25 Report B, [work_log.md](work_log.md#wp25-two-faulty-host-reports), [checks/WP25_report_b.md](checks/WP25_report_b.md)):
- **WP25 Report B (`TextLayout` / `BlockBuilder`, §8.2):** literal tab characters (`\t`, `U+0009`) expand to Crystal's 18 pt (0.25 in) tab stops from the line's left edge and emit separate positioned `TextItem` runs without `\t`, eliminating `.notdef` missing-glyph boxes in PDF and GDI renderers.

Changes from v1.29 (WP25 Report A, [work_log.md](work_log.md#wp25-two-faulty-host-reports), [checks/WP25_report_a.md](checks/WP25_report_a.md)):
- **WP25 Report A (`JoinPlan`, §7.2):** `JoinPlan.Create` roots the join tree at the first table that can reach every table without reversing any `leftOuter` link (preferring tables that are used or have an enforced link, so unused unenforced tables remain prunable leaves under AD41). Shared by `Data.Sql` and `Data.InMemory`.
- **WP25 Report A (`Converter.AreaBreaks`):** area-level `ResetPageNumberAfter` on body areas (`GroupHeader`, `Details`, `GroupFooter`) is emitted on every section of the area so split multi-section areas reset page numbering on the earlier page as Crystal does.

Changes from v1.28 (WP27.1 built, [work_log.md](work_log.md#wp271-subreport-border-and-spacing), [checks/WP27.1_subreport_border.md](checks/WP27.1_subreport_border.md)):
- **WP27.1:** `<Subreport border="…" borderColor="…">` (default `none`) in the XSD, `SubreportElement`, `ReportReader` and `CrystalBridge` converter; `SubreportSpacing(TopGap, BottomGap)` replaces the fixed 2 pt gap / 1.5 pt slack constants from 57 Crystal cases (`Wp271CaseTests`: 0 pt for `none`, 2 pt for `solid`/`dash`/`dot`, 4 pt for `double`, independent per top/bottom side, while `Flow.IsSubreport` preserves the design-height start rule), and `BlockBuilder.SubreportBorder` draws per-fragment border lines with section-top clipping (§8.3, §13.2).

Changes from v1.27 (WP27 built, [work_log.md](work_log.md#wp27-multi-page-subreport-pagination-fix), [checks/WP27_subreport_pagination.md](checks/WP27_subreport_pagination.md)):
- **WP27:** AD19 rule 7–8 refined from 12 Crystal cases (`Wp27CaseTests`): a `keepTogether="true"` subreport flow never moves off a clean page (`atTop == true`), including at its post-move gap (`f.Top <= f.Gap`) or below another element in the same section, fixing the infinite pagination loop (WP18-1); Page 1 after a non-empty `ReportHeader` is not treated as a clean page (`atTop = false`) so a `keepTogether` flow moves to Page 2.

Changes from v1.26 (WP18 built, [work_log.md](work_log.md#wp18-synthetic-parity-data), [checks/WP18_synth.md](checks/WP18_synth.md)):
- **WP18:** `tools/SimpleReports.Synth` (`sr-synth`, net10.0) built (§13.4 as built): `schema` (`--reports`, `--tables`, `--all`, `local/synth.json` + `local/crystalbridge.json`, read-only source, `SimpleReports.Synth` extended-property guard, `IDENTITY` omitted and computed/`timestamp` materialized) and `fill` (SplitMix64 PRNG, `explicitRows`, multi-field links with SC1–SC5 distributions, `SqlBulkCopy`).

Changes from v1.25 (WP26 built, [work_log.md](work_log.md#wp26-pre-migration-follow-ups), [checks/WP26_layout.md](checks/WP26_layout.md)):
- **WP26.1:** `sr` `--select`, `--replace`, `--coverage` (counts in `RenderResult.Coverage`, conjuncts counted on a second read without the pushed filters), `sr samples`; AD45 built (`ReportParameter`, `HasTable`, `SetParameterFromText` through `RenderRequest.ParameterTexts`); CrystalBridge's SQL from the redirected database, linked subreports through a temporary unlink with the parameters written into their selection (§13.1, §13.2, §10);
- **WP26.2:** AD19 rules 3, 4 and 6 revised from 79 Crystal cases (fixed texts split between lines, the highest moving element, the rest of a section continues in full); numbers too wide print `#` (§8.2), `allowClipping`; a subreport ends its section 2 pt below its last row and repeats group headers on continuation pages; A3, A4, A5 in whole twips; running totals over no evaluated record (§8.3, §6);
- **WP26.3:** AD46 built: 0-page Page Models, SR5003, `crystal.empty.json`, the empty run in `CrystalBridge extract` (§10, §13.1–§13.3).

Changes from v1.24 (pre-WP26 review, planned in WP26 and WP18):
- **AD45:** `Report.Parameters` is an array (§10: no generics in public types); the rules of `SetParameterFromText` (§10);
- **AD46:** an existing output file is deleted when nothing is printed; 0-page Page Models in JSON, PDF, print, preview and the CLI (§10, §13.1);
- `sr-synth` writes only into databases it created and marked (§13.4); commit messages are checked as well (§14).

Changes from v1.23 (pre-WP15 review, [work_log.md](work_log.md), planned in WP26):
- **AD45 (PQ3):** facade additions on `Report` for the VB.NET host wrappers: `Parameters` (`Name`, `Type`, `HasDefault`), `HasTable(string)` and `SetParameterFromText(int, string)` parsing in `Report.Culture` (§10, §15);
- **AD46 (spec Q43, PQ1):** `<Options suppressIfNoRecords="true"/>` produces a 0-page `PageModel` on zero rows (`Print` spools nothing, `ShowPreview` shows an empty-report notice, `TryRenderPdf` returns `PageCount = 0` without writing a file, `RenderPdf` raises **SR5003**); `CrystalBridge render` writes `crystal.empty.json` and `sr diff --batch` compares 0-page empty runs (§10, §11, §13.2, §13.3, §15);
- **CLI & CrystalBridge additions (WP26):** `--select` and `--replace` on `sr render`, `sr dump-layout` and `sr diff` (IMP-2); `sr render --coverage` (IMP-6) and `sr samples` (§13.1); `CrystalDump.WriteSql` database redirection and dummy subreport parameters for `AD41` on linked subreports (IMP-5, §13.2).

Changes from v1.22:
- WP14 built (§2, §11, §13.1, §13.3, [checks/WP14_diff.md](checks/WP14_diff.md)): `sr diff` with three levels, JSON and HTML reports and batch mode; `SimpleReports.Compare` is a library that the CLI uses (the program `sr-compare` is gone) and holds the PDFium rasterizer, also for the images of `sr render`; new code **SR5040**.

Changes from v1.21:
- WP19 built (§9.2, §10): the sample application `samples/Bakery`; `ShowPreview(owner, printerName)`, whose print button prints without a dialog.

Changes from v1.20:
- WP20 built (§6.2, §6.4, §7.2, §11, §14): package `SimpleReports.Data.InMemory`. Core gains three public pieces that both kinds of provider share: `JoinPlan` (moved from `Data.Sql`), `ValueEquality` (Crystal's equality, moved out of `CrystalSemantics` and `InstanceSlices`) and `RowSource.ReadTable`; `DataRequest` carries the link fields' types and the report's equality. New codes SR3024 and SR3025.

Changes from v1.19:
- WP13 built (§2, §13.2, §14): CrystalBridge as two projects, the converter without the Crystal runtime (`SimpleReports.CrystalBridge.Extraction`, in the solution, with tests) and the net48 program around it (built by `build.ps1` when the runtime is installed); AD41 written by the converter from Crystal's SQL; summaries per instance of a group on a formula; an untranslated formula is not compiled.

Changes from v1.18:
- WP12 built (§13.1, Appendix A): `sr render` writes the PDF and, with `--png`/`--overlay`, PNG images rasterized from it by PDFium (PDFtoImage, dev tooling in the CLI, not in Compare); the overlay draws element and section frames the layout records on request (`RenderRequest.ElementFrames`, `Page.Frames`, not serialized); `<SampleData>` in the XSD (C8); `--server`/`--database` for render and dump-layout. `sr diff` stays with WP14.

Changes from v1.17:
- WP16 built (§13.1, §14): `sr reference` writes `doc/reference.md` from the code; the feature samples in `samples/features`; a boolean field `format` is the text for true and for false (`Yes;No`), as the XSD documents it.

Changes from v1.16:
- M-02 found the preview's GDI text jagged and unevenly spaced on screen; the preview now uses G3's fallback in a form that suits metafiles: **text as GDI+ glyph outlines** from a `PrivateFontCollection` per font file, each glyph at its Page Model position (§9.2). Printing keeps GDI text (G1).
- WP10 built (§2, §9.2, §10, §12, §13.5):
  - package **`SimpleReports.WinForms`** as planned (AD16 G1–G3); the facade references it and passes the Windows Forms reference on to the hosts;
  - G2 as built: a font file is loaded once per process, keyed by its hash; **SR5030** is checked for every font of a Page Model before anything is spooled or shown, by comparing the file GDI selects (`GetFontData`, the whole collection for a TTC face) with the Page Model's hash;
  - the preview has no hard-margin compensation: `PreviewPrintController`'s pages start at the paper corner, a printer's device context at its printable area;
  - the preview's built-in print button is replaced by one that opens the print dialog (the built-in one prints to the default printer without asking);
  - Core: `Fonts/FontMetrics`, the per-character advances the renderer places glyphs with;
  - facade: `Print(printerName, copies, collate, duplex)`, `ShowPreview(owner)` and `ShowPreview(owner, allowPrint)` besides the planned overloads; `Print` checks the printer before the data is read;
  - dev tool `sr-printcheck` for the manual print checks (§13.5).

Changes from v1.15:
- WP9 built (§3, §9, §11, §12, §13.1, Appendix A):
  - **Page Model reader** `PageModelJsonReader` (§9.3): reads what the writer writes, byte for byte back; resolves font and image files by file name and hash in given folders; another major version is SR5010, a broken document **SR5011** (naming the place, e.g. `pages[2].items[5].x`), a missing or changed file **SR5012**; a later minor version's unknown fields and primitives are skipped (A.4). PageModel may now use Data's JSON reader (AD5, §3). `PageModelDocument.Version` is the version read, so the PDF writer's SR5010 check now applies to read documents;
  - AD15 revised: PDFsharp tells fonts apart by **full name** (name ID 4), not by family; a second font with a full name already in use is registered under that name plus eight digits of its hash, so every file is drawn with its own glyphs (§9.1). Before, it was drawn with the first file's glyphs;
  - SR5020 is checked on every render (a resolver set later is found too) and names the foreign resolver's type;
  - `sr dump-layout` (§13.1): a report with file data → Page Model JSON;
  - banned APIs: the machine's time zone (`TimeZoneInfo.Local`, `ToLocalTime`, `ToUniversalTime`, T-DET-03, §12).

Changes from v1.14:
- Spec Q41 (backlog B3, in-memory and CSV part): new package **`SimpleReports.Data.InMemory`** (§2, §6.4, **AD44**): a provider that joins tables registered by name with a hash join in SQL Server's semantics, and `CsvDataProvider`; Core and its module graph unchanged.

Changes from v1.13:
- WP6 built (§8.2, [checks/WP6_text.md](checks/WP6_text.md)): six Crystal-generated cases settle K14's open detail and the line-breaking rules:
  - **AD43:** a fixed box shows line k from (k − 1) · 1.2 line heights and clips at the box, also vertically; a one-line left-aligned text object and a field lower than 1.5 lines print the first line unwrapped;
  - a word wider than the box breaks between characters (S3's "stays whole" was AD43's unwrapped line); centred and right-aligned lines count the spaces that end them, a centred line starts at the box edge at the latest;
  - a growing element ends its section at its last line: the design space below it is not kept (§8.3, AD19); w12 now has Crystal's 18 pages;
  - font collections (TTC): the resolver indexes every face, the Page Model names the face (`index`, contract **1.2**, Appendix A), the PDF writer embeds it as a single font; PDFsharp gets one font per face name (§9.1);
  - **SR4003** for a character the font has no glyph for (§11).

Changes from v1.12:
- WP11 built (§3.1, §10, §11):
  - AD9 as built: `ReportProcessor.Load` caches the validated **definition** per full path, last-write time and length; the compile stays per render, because parameters, the selection and the table replacements are bound into the closures as constants (AD40, AD42);
  - `PreparedReport`: the data phase of one request, shared by `RowCount` and every render of a `Report` until the request changes; runtime errors of the layout phase reach the render's diagnostics;
  - the facade as built: `ReportEngine(options)` without a provider, `SetData`/`SetSubreportData` also from a `RowSource`, `TryRenderPdf` returns `PdfResult`; **SR3004** (no data source), **SR5002** (output file not writable); `Print`/`ShowPreview` come with WP10.

Changes from v1.11:
- WP8 built (§8.3–§8.5, [checks/WP8_layout.md](checks/WP8_layout.md)): 18 Crystal-generated cases settle the open details of AD19 and AD31:
  - the paginator works on **blocks** (`Layout/Blocks`, `BlockBuilder`, `Splitter`, `Paginator`): fixed pieces and growing flows (text lines, subreport sections), split by the AD19 rules;
  - AD19: after a split growing element the next section follows its tallest continuation; a keepTogether element taller than a page moves, then splits (SR4030); report-header pages have no page header and footer; a subreport continuation starts 2.16 pt lower;
  - AD31: keep group together moves a group that does not fit, also one taller than a page;
  - a formula **replaces** the design value of a section or element property; an empty or comment-only formula counts as none (§8.1);
  - underlay, spanning lines and boxes (closed per page), page-count passes with SR4020 (§8.4, §8.5);
  - boxes, images, borders, padding, `vAlign`, backgrounds, underline and strike-through in the Page Model, contract **1.1** (Appendix A); rotated text stays SR1901 (not used in the corpus, K7); **SR4011** for an unreadable image (§11).

Changes from v1.10:
- WP7 built (§3.1, §8.1):
  - the S3 `ReportRun` split into `CompiledReport` (compile, per render), `ReportRun` (fetch, data phase, subreports) and `BandProcessor` (section instance stream, running totals, conditional section properties); the data phase is a plan plus a result per row set (§6.3);
  - running totals, `Previous`/`Next` and record numbers per row set, so each subreport instance is a fresh run (§8.1);
  - conditional section properties resolved by the band processor unless they depend on the page; conditional color, bold and italic of text and color of lines (§8.1);
  - subreport instances on the WP5 contract: link parameters as instance parameters, one shared fetch partitioned by the parent's distinct link values, slices, instances cached by their exact link values (**AD42**, §7.4); laid out in place without splitting until WP8 (§8.3); a subreport inside a subreport is **SR1027** (§11).

Changes from v1.9:
- WP5 built (§7):
  - `ReportConnection` as built: `Server`, `Database`, `WithCommandTimeout`, cancellation, SR3001 with the server, the database and the kind of error (§7.1);
  - join tree: tables joined only by unenforced links and without used fields are left out (**AD41**, `enforced` on `<Link>`); table names at most `schema.name` (§7.2);
  - the type mapping as a table per dialect, checked before the first row is read: **SR3023** (§7.2, §11);
  - subreport partition as built: `DataRequest.PartitionBy`/`PartitionValues`, the `IN` list shares the dialect's parameter budget with the filters, instance slices keyed with Crystal's equality in `Engine/InstanceSlices` (§7.4).

Changes from v1.8:
- WP4 built (§6):
  - `RowSource` adapters for host data with conversion to the declared field types on read (§6.1);
  - the filter model gains `Like`, and each filter has a readable form (§6.2, AD13);
  - the pushability analysis as built: constants folded, Date and DateTime comparisons as ranges (§6.3, K10);
  - the data phase runs in `Engine/DataPhase`; SR2104 for data-phase formulas that use later values; SR3020–SR3022 for host data (§11).

Changes from v1.7:
- WP3 built (§5, [checks/K8_semantics.md](checks/K8_semantics.md) addendum):
  - binder and closure compiler are one pass with static types (**AD40**); declared formula types checked by kind;
  - formula-level null as a per-evaluation flag (**AD39**);
  - Crystal's number and date pictures and default display in `Formatting/CrystalText`;
  - function library as a table with overloads, exposed as `FormulaLanguage` and printed by `sr functions` (§13.1);
  - SR2103 for summaries over print-time values (AD20); SR2501 with formula name, position and record number;
  - two known differences from Crystal (§5.2).

Changes from v1.6:
- .NET 8 support ended on 10 November 2026: every `net8.0` target moved to `net10.0` (LTS until November 2028); `netstandard2.0` and `net48`, which the hosts use, are unchanged. T-DET-02 compares net48 with net10.0 (AD24).

Changes from v1.5:
- WP1 and WP2 built (implementation plan §4):
  - Core module graph as built, enforced by the architecture tests (§3);
  - reader, XSD, validation, diagnostics catalogue (§4, §11; **AD37**, **AD38**);
  - `sr validate` and `sr schema` (§13.1); build, packaging, banned APIs, SDK pin (§14).

Changes from v1.4:
- Spec Q40: capture mode dropped. **AD36** replaces AD28: parity data from the local test copy or a synthetic parity database filled by `sr-synth` from a per-report data profile; Crystal and SimpleReports read it live (§13.2, §13.4).

Changes from v1.3:
- Results of spike step S3 ([checks/S3_parity.md](checks/S3_parity.md)) and the go/no-go review S4 ([checks/S4_gonogo.md](checks/S4_gonogo.md)):
  - line breaking and field clipping as in Crystal; numbers keep the place of their minus sign (§8.2);
  - AD19: a fixed element straddling the cut moves the whole section; where the next section starts after a cut (§8.3);
  - no orphan control for group headers; a repeated group header is not repeated after a cut header (§8.3);
  - AD31: group `keepTogether` is checked at the group's start, also when the header is suppressed;
  - AD23: the XMP UUIDs derive from the Page Model hash, so the net48 and net8 builds agree (T-DET-02);
  - `sr diff` anchors a run after its leading whitespace (§13.3); the converter warns on non-unique sort keys (§13.2, spec Q38).

Changes from v1.2:
- Results of check K14 ([checks/K14_diff.md](checks/K14_diff.md)): `sr diff` reads our runs from the Page Model and matches the reference PDF glyph by glyph; level 2 compares the start of each line and its content without whitespace (**AD35**, §13.3).

Changes from v1.1:
- Results of check K12 ([checks/K12_hosts.md](checks/K12_hosts.md)): no PDF library in the hosts (AD15 confirmed); three API additions for the host call sites (**AD34**, §10).

Changes from v1.0:
- Results of check K10 ([checks/K10_pushdown.md](checks/K10_pushdown.md)): **AD33** – the selection is pushed as Crystal pushes it, in the database's own semantics, and always re-evaluated in memory; this replaces AD7 and the "applied in one place" rule of AD12 (§6.3, §7.3). Strings lose trailing blanks on read; DateTime has second resolution. AD32 revised: Date-Time to Date is a per-field type.

Changes from v0.9:
- Results of check K8 ([checks/K8_semantics.md](checks/K8_semantics.md)): the rules of `CrystalSemantics` (§5.2) are measured; AD29 rounding confirmed by Crystal; `ToText` number pictures need an own formatter.

Changes from v0.8:
- Spec Q30–Q35 decided:
  - paginator rules for `printAtBottomOfPage`, area and group `keepTogether` (§8.3, AD31);
  - report options in the binder and `CrystalSemantics` (§5, AD32);
  - the column cursor is removed; AD17 (justify) is kept in the Page Model contract but has no MVP use.

Changes from v0.7:
- Results of check K7 ([checks/K7_inventory.md](checks/K7_inventory.md)): corpus defaults of `keepTogether` (§8.3); spec questions Q30–Q35 may add `printAtBottomOfPage`, area- and group-level `keepTogether`, and three report options, and may remove the column cursor (Q33).
- Results of check K9 ([checks/K9_culture.md](checks/K9_culture.md)): AD18 (`UseNls`) confirmed for culture data and string order. `double` formatting differs between net48 and net8+ independently of culture data, so Core formats doubles through `decimal` (AD29) and uses explicit character sets instead of the runtime's Unicode categories (AD30).

Changes from v0.6:
- Results of checks K5 and K6 ([checks/K5_formulas.md](checks/K5_formulas.md), [checks/K6_rebind.md](checks/K6_rebind.md)): the `eval-formulas` mechanism; snapshots captured in the hosts (AD28).
- M-01 follow-up: lines, boxes and images use the exact GDI device offset for hard-margin compensation.

Changes from v0.5:
- Results of check K3 ([checks/K3_gdiplus.md](checks/K3_gdiplus.md)): AD16 revised. Printer and preview draw text with **GDI `ExtTextOutW` and per-glyph advances**, using fonts loaded process-privately from the Page Model's files. GDI+ is kept for lines, boxes and images. New diagnostic SR5030.

Changes from v0.4:
- Results of check K4 ([checks/K4_pagination.md](checks/K4_pagination.md)): AD19 revised to **per-element fragmentation** as in Crystal; keepTogether semantics; no pushing; subreport page header/footer; open details for WP8.

Changes from v0.3:
- Results of check K2 ([checks/K2_textmetrics.md](checks/K2_textmetrics.md)): unhinted widths confirmed; line height like GDI at 600 dpi (AD25); line-break deviation accepted (AD26); Crystal reference through the print path (AD27).

Changes from v0.2:
- Results of checks K1 and K1b ([checks/K1_pdfsharp.md](checks/K1_pdfsharp.md), [checks/K1b_pdfa3.md](checks/K1b_pdfa3.md)): PDFsharp pinned to 6.2.4, the last MIT version, with a post-save layer (AD23); the net48/net8 comparison works on decompressed content (AD24).

Changes from v0.1:
- AD10–AD12: data sources other than SQL Server (provider interface, shared SQL layer, `FetchResult`).
- Implementation-readiness review (§17): AQ1–AQ9 decided as recommended and folded in as AD13–AD21; AQ10 (hosting, build and test execution) decided with follow-ups and folded in as AD22. The architecture is ready for the implementation plan.
- Editorial fixes E1–E6 applied.

This document turns the feature description (the "spec") into a buildable structure: assemblies, modules, interfaces, data flow and the decisions the spec left to the architecture. References like §3.5 or Q25 point to the spec. Decisions made here are numbered **AD1, AD2, …** and collected in §15.

---

## 1. Constraints that shape the design

| Source | Constraint | Architectural consequence |
|---|---|---|
| Q16, G7, H9 | Hosts are VB.NET on .NET Framework 4.8, two of them x86 | Core and Pdf target `netstandard2.0`; everything shipped is pure managed and AnyCPU; no `Span`-only APIs in public surface |
| G4, §9 | Lean: Core ≤ ~10k LOC, no dependencies besides the BCL | Hand-written parser, own TrueType reader, no DI container, no logging framework |
| G5, C4 | Deterministic output | No clock, randomness or hash-order iteration anywhere in the pipeline; time and culture are inputs |
| Q27 | One text measurement for PDF, print and preview | Line breaking happens once, in Core; renderers only draw |
| Q26 | Formatting and string order as in Crystal and the net48 hosts | The net8+ executables we own use the same Windows culture data (NLS) as net48 (AD18) |
| Q23, §9 | No raw SQL, read-only by construction | SQL is generated from a typed model; all values are parameters created by the dialect (AD11); identifiers are validated and quoted |
| Q25 | Materialized row sets, three processing phases | The engine is a pipeline of pure stages over immutable inputs |
| Q28 | No static state, thread-safe engine, synchronous API | Immutable compiled definitions shared between threads; per-render state lives in a `RenderContext`. One documented exception: PDFsharp's process-wide font resolver (AD15) |
| §10 | Open source, proprietary corpus | Corpus paths come from local configuration; tests use synthetic data |

---

## 2. Assemblies and packages

```
                ┌─────────────────────────────┐
                │ SimpleReports  (facade, AD1)│  net48 + net10.0-windows
                │  ReportEngine, Report       │  ← the one package hosts reference
                └──┬─────────┬─────────┬──────┘
                   │         │         │
   ┌───────────────▼──┐  ┌───▼──────┐  ┌▼───────────────────────┐
   │ .WinForms        │  │ .Pdf     │  │ .Data.SqlServer        │
   │ GDI+ print,      │─▶│ PDFsharp │  │ ReportConnection,      │
   │ preview          │  │ 6        │  │ T-SQL dialect (AD11)   │
   └────────┬─────────┘  └───┬──────┘  └──────────┬─────────────┘
            │                │         ┌──────────▼─────────────┐
            │                │         │ .Data.Sql (AD11)       │
            │                │         │ join tree, SQL builder,│
            │                │         │ WHERE translator       │
            │                │         └──────────┬─────────────┘
            └────────┬───────┴────────────────────┘
                     ▼
             ┌─────────────────────┐
             │ SimpleReports.Core  │  netstandard2.0 + net10.0, BCL only
             └─────────────────────┘

   Further providers (backlog B3) plug in beside .Data.SqlServer: a dialect over .Data.Sql,
   or a direct IDataProvider implementation over Core, like .Data.InMemory (AD44): in-memory
   joins of registered tables and CsvDataProvider; referenced by the host, not by the facade.

   SimpleReports.ZugFerd (netstandard2.0, net10.0, optional, AD48) → Core, Pdf (never WinForms
   or Data.SqlServer; zero third-party deps; referenced by hosts that generate ZUGFeRD / XRechnung)

   SimpleReports.Cli (net10.0) → Core, Pdf, Data.SqlServer, Compare
   SimpleReports.Compare (net10.0, dev) → Core, PdfPig, PDFtoImage
   SimpleReports.CrystalBridge.Extraction (netstandard2.0, net10.0, dev) → Core
   SimpleReports.CrystalBridge (net48 x64, dev, Windows) → Extraction, Core, Data.SqlServer, PdfPig, Crystal SDK
```

| Assembly | TFMs | Depends on | Ships as NuGet |
|---|---|---|---|
| `SimpleReports.Core` | netstandard2.0, net10.0 | BCL (+ `System.Memory`, `System.Collections.Immutable` polyfills on netstandard2.0 if needed) | yes |
| `SimpleReports.Pdf` | netstandard2.0, net10.0 | Core, PDFsharp **6.2.4, pinned** (last MIT version, AD23); `System.Security.Cryptography.Pkcs` 8.0.2 over PDFsharp's vulnerable 8.0.1; bundled CC0 sRGB ICC profile, PDF/A-3b conformance, `/AF` embedded files, `PdfOptions`/`PdfAttachment`/`FacturXMetadata` (AD47) | yes |
| `SimpleReports.ZugFerd` | netstandard2.0, net10.0 | Core, Pdf only; zero third-party dependencies; never references WinForms or Data.SqlServer (AD48) | yes (optional; not a dependency of the facade) |
| `SimpleReports.Data.Sql` | netstandard2.0, net10.0 | Core; `System.Data.Common` only (AD11) | yes |
| `SimpleReports.Data.SqlServer` | net48, net10.0 | Core, Data.Sql; `System.Data.SqlClient` (in-box, net48) / `Microsoft.Data.SqlClient` (net10.0) | yes |
| `SimpleReports.Data.InMemory` | netstandard2.0, net10.0 | Core only (AD44) | yes (optional; not a dependency of the facade) |
| `SimpleReports.WinForms` | net48, net10.0-windows | Core, Pdf (for "Save as PDF") | yes |
| `SimpleReports` (facade) | net48, net10.0-windows | all four above | yes |
| `SimpleReports.Cli` (`sr`) | net10.0 | Core, Pdf, Data.SqlServer, Compare | dotnet tool, later |
| `SimpleReports.Compare` | net10.0 | Core, PdfPig, PDFtoImage | no (dev) |
| `SimpleReports.CrystalBridge.Extraction` | netstandard2.0, net10.0 | Core | no (dev) |
| `SimpleReports.CrystalBridge` | net48 x64 | Extraction, Core, Data.SqlServer, PdfPig, Crystal SDK 13.0.4000.0 (GAC) | no (dev, needs SAP runtime) |

**AD1 – Facade package.** Core cannot reference Pdf, WinForms or Data.SqlServer, yet the host API in §5.1/§15.1 puts `RenderPdf`, `Print`, `ShowPreview` and the connection on one `Report` object. A thin facade assembly `SimpleReports` owns the host-facing `ReportEngine` and `Report`. They wrap Core's `ReportProcessor` (AD14) and add the outputs: PDF, print and preview. Hosts reference only this package. The facade references Data.SqlServer only for convenience (the hosts need it); its API is typed against `IDataProvider`, not against SQL Server (AD10). The CLI uses `ReportProcessor` and the Pdf package directly. This adds one package to the list in spec §17.

**AD2 – Dependency direction.** Lower layers never reference upper ones. Core defines the extension points (`IDataProvider`, `IFontSource`, `IImageSource`, `IClock`); the outer packages implement them. No reflection-based plug-in discovery.

---

## 3. Core: module structure

```
SimpleReports.Core
├─ Definition      XML reader, XSD, object model, validation (C3)
├─ Expressions     lexer, parser, AST, binder/type checker, evaluator, function library
├─ Data            RowSet, data-source adapters, IDataProvider, filter model (AD13), sort, grouping, summaries
├─ Engine          ReportCompiler, band processor, running totals, Previous/Next, subreport instances
├─ Fonts           TrueType reader, font resolver, metrics cache
├─ Layout          text breaking, section measurement, pagination, KeepTogether, spanning objects
├─ PageModel       primitives, PageModel document, JSON writer/reader (Appendix A)
├─ Processing      ReportProcessor: load, compile, cache, run the three phases → Page Model (AD14)
├─ Diagnostics     Diagnostic, codes, DiagnosticBag, ReportException
└─ Formatting      value → text (number/date formats, Crystal defaults, null text, culture)
```

Module dependencies (inside Core, enforced by an architecture test, §12):

```
Diagnostics ← everything
Data (values, RowSet, data model, IDataProvider, filters) → nothing but Diagnostics
Formatting → Data
Expressions → Data, Formatting (ToText)
Definition → Data, Expressions (name suggestions)
Fonts → nothing but Diagnostics
PageModel → Data (only the JSON reader of AD5, for the Page Model reader, WP9)
Engine → Definition, Expressions, Data, Formatting
Layout → Engine output (SectionInstance stream), Definition, Expressions, Data, Formatting, Fonts, PageModel
Processing → all of the above (top of Core; nothing depends on it inside Core)
```

The graph is as built in WP1 and checked by `tests/SimpleReports.Architecture.Tests`. It differs from the first draft in one point: the value types and the data model (`Value`, `FieldType`, `FieldRef`, `DataModel`) live in Data at the bottom, because Definition, Expressions and Engine all need them; the data phase itself runs in Engine.

### 3.1 Pipeline

```
 report.xml ──► Definition.Load ──► ReportDefinition (immutable, validated)
                                         │
                                         ▼
                               ReportCompiler.Compile ──► CompiledReport (immutable, cached, thread-safe)
                                                              │  bound formulas, sort/group plan,
                                                              │  data request, layout-dependency flags
 parameters, selection override, ──► RenderRequest            │
 table replacements, culture, now                             ▼
                                   ┌─────────────── RenderContext (per render, single thread) ───────────┐
                                   │ 1 Data phase     IDataProvider → RowSet per (sub)report             │
                                   │                  filter (residual selection), sort, group tree,    │
                                   │                  group summaries                                   │
                                   │ 2 Layout phase   BandProcessor → SectionInstance stream            │
                                   │                  Paginator → PageModel (placeholders for N of M)   │
                                   │ 3 Page-count     patch placeholders, or re-run 2 with known total   │
                                   └──────────────────────────────────────┬──────────────────────────────┘
                                                                          ▼
                                                                     PageModel ──► PdfRenderer / GdiRenderer / JSON dump
```

`ReportProcessor` (AD14) runs this pipeline; the facade, the CLI and the tests all call it. **As built (WP7, WP11):** `Engine/CompiledReport` is the `ReportCompiler` step, once per render: parameters, the record selection and the table replacements are bound as constants (AD40, AD42), so a compiled report cannot serve another request. What AD9 caches is the loaded and validated `ReportDefinition` (WP11; compiling is cheap next to reading and validating the file, K13). `ReportProcessor.Prepare` runs phase 1 into a `PreparedReport`; `Render(PreparedReport)` runs phases 2 and 3 on it, as often as needed, each with its own diagnostics; `Engine/ReportRun` fetches and runs the data phase per (sub)report row set; `Engine/BandProcessor` produces the section instance stream that `Layout/Paginator` consumes. Every arrow is a function from immutable input to new output. `ReportDefinition` is cached by `ReportProcessor` per full path, last-write time and length (AD9). Nothing in phases 1–3 touches files, network or the clock except through the request and the providers.

---

## 4. Definition

- **Reader.** The file is read with a size limit (16 MB, SR1004), `DtdProcessing.Prohibit` and `XmlResolver = null` (no XXE; a DTD is SR1003), then into immutable classes (`ReportDefinition` and the element classes; `IReadOnlyList`, no package dependency).
- **AD38 – Structure messages from the schema's facts; the XSD as backstop.** The .NET schema validator's messages are not actionable and come in the runtime's UI language. The reader therefore takes the facts it needs from the compiled XSD (allowed children and attributes per element, required attributes, enumerations; `ReportSchema`) and reports problems itself, in English and with a suggestion, e.g. "Unknown attribute 'vlaue' on <Field>. Did you mean 'value'?". When the reader found nothing, the document is also validated against the XSD itself, so nothing the reader misses gets through (SR1001 either way).
- **XSD.** One embedded resource `simplereports-v1.xsd`, used for validation and printed by `sr schema`. It carries `xs:documentation` for every element and attribute (C5, checked by a test). The sync test (T-DEF-01) loads a report that uses every element and checks that the reader asks for every declared attribute and for no other.
- **Source positions.** Every node keeps file, line and column (`IXmlLineInfo`). A formula's location carries a map back into the raw file text, so a position inside the formula follows line breaks, entities such as `&gt;` and CDATA, and formula diagnostics point at the exact column (T-DEF-05).
- **Units.** Lengths are parsed to `double` pt at load time; the model never sees suffixes.
- **Styles.** `basedOn` is resolved at load time into flat effective styles; cycles are an error.
- **Validation (C3)** runs in stages, all in `ReportProcessor.Validate` (`sr validate`), which reports everything it finds in one run:
  1. the reader: structure (AD38) and the checks that need one element or one list: duplicate names, unknown groups and styles, link fields declared, subreport parameters declared, parameter defaults of the right type, untranslated formulas;
  2. `ReportValidator`: elements fit their section (SR1201) and the printable width (SR1203, a warning), overlapping text (SR1202, a warning; conditionally suppressed elements are alternatives and do not count), spanning lines and boxes end in a following section (SR1023), image paths stay in the report's folder (SR4010);
  3. the compiler without data: every formula of the report and its subreports, referenced or not, is bound against all declared fields; parameters without a value are null;
  4. fonts (SR4001, SR4002) and the engine's capabilities (AD37).

  When stage 1 finds only reference errors, not structure errors, the remaining stages still run on the partial definition, so one run lists everything. A definition with errors is never rendered.
- **AD37 – Capability guard.** The definition holds the whole MVP feature set from WP2 on; the engine grows into it work package by work package. `Engine/Capabilities` lists what the engine cannot render yet (after WP8: rotated text, and spanning lines and boxes inside subreports) and reports each feature once per report: SR1901, a warning in validation and an **error when rendering**, so nothing is silently dropped; SR1902 (a warning) for features that are ignored with a small effect (element `keepTogether` on growing elements). Each work package that implements a feature removes it from the list.

### 4.1 Field naming and row shape (Q22)

A (sub)report has exactly one flat row set. Its columns are named `alias.field` from `<Data>`. Formula references `{alias.field}` bind to a column index at compile time; there are no name lookups at run time.

**AD3 – `SetData` with host rows.** After Q22 there is no `main` data source (the spec's sketch was corrected in v0.6). The API is `SetData(table)` for the main report and `SetSubreportData(name, table)`. Columns match by `alias.field`; a `DataTable` produced by a JOIN query with plain column names can be mapped with an optional `columnMap`. No fuzzy matching (C6).

---

## 5. Expressions

### 5.1 Front end

- **Lexer** (`Expressions/Lexer.cs`): hand-written, case-insensitive keywords, both string quote styles, `#…#` date-time literals, `//` comments, `{…}` references (`{alias.field}`, `{@f}`, `{?p}`, `{#rt}`). Numbers have no exponent (K8: `1e15` is a syntax error). Formulas longer than 64 KB are rejected.
- **Parser** (`Expressions/Parser.cs`): recursive descent; produces an AST with offsets into the formula text. Precedence, loosest first: `;` sequence · `if`/`select` · `or` · `and` · `not` · comparison (`= <> < <= > >= like startswith in`) · `&` · `+ -` · `mod` · `\` · `* / %` · unary `- +` · `^` (K8: `-2 ^ 2` = −4). Statement sequences evaluate all statements and return the last value. `If/Then/Else`, `Select/Case/Default` with lists and ranges, `IIf`, `In` with lists, ranges and substrings, `To`/`_to`/`to_`/`_to_`, `Like`, `StartsWith`, array literals for `Minimum`/`Maximum`. **T-SEC-02:** trees deeper than 200 levels and parser nesting deeper than 100 are syntax errors, so no formula can overflow the stack; formula references nest at most 64 deep (SR2102).
- **Binder** — **as built (AD40), binder and closure compiler are one pass** (`Expressions/FormulaCompiler.cs`): each node is bound to its evaluator, its static type and its dependency flags at once; there is no separate bound tree. It resolves references to column indices, formulas, parameters, summaries, running totals and special fields; infers and checks types (number = `double`, currency = `decimal`, string, date, time, datetime, boolean); number and currency unify to currency, date and date-time to date-time (WP3 probe: `if c then 1 else CCur(2)` is currency). Type errors are SR2101 with an actionable message (`"a" + 1`: "use &"); wrong argument counts and non-field arguments of `IsNull`, `Previous` and summaries are SR2003; unknown functions SR2002 with a suggestion. A `datetime` column whose field is stored as Date in `<Data>` (spec Q31) is bound as date (**AD32**). Formula-to-formula references are compiled on first use; cycles are SR2102.
- **Declared formula types.** `<Formula type="…">` must be of the same kind as the inferred type (numbers with currency, dates with date-times); otherwise SR2101 with the fix as suggestion. The value keeps its inferred type, as in Crystal (WP3 probe: a formula declared as date that returns `#2026-01-31#` still shows a date-time).
- **Dependency flags** per bound formula (`FormulaFlags`): `PageNumber`, `TotalPageCount`, `PreviousNext`, `RunningTotal`, `Summary`, `Record`; they follow formula references. They drive where a formula may be evaluated (data phase vs. layout phase) and whether a second layout pass is needed (§8.4); the engine uses `TotalPageCount` for the page-count placeholders.
- **Implicit summaries (AD20)**: the compiler finds every summary call in the formulas (`Sum`, `Count`, `Average`, `Minimum`, `Maximum` with a field and optionally a group, e.g. `Sum({inv.Amount}, {cust.Name})`) and registers it as an implicit summary. It is computed in the data phase together with the declared `<Summaries>`; identical calls share one summary. A summary over a value with the flags `PageNumber`, `TotalPageCount`, `PreviousNext`, `RunningTotal` or `Summary` is SR2103, as in Crystal; this also holds for declared summaries.

### 5.2 Evaluation

**AD4 – Closure compilation, no IL emit.** The bound AST is compiled once into a tree of delegates (`Func<EvalContext, Value>`). This is fast enough (≈ 10–50 ns per node; **K13:** ≈ 106 ns per formula evaluation on net48 x86 for host-like formulas, 100k rows × 30 formulas in 0.32 s; WP3 build: 90–220 ns for 15 heavier formulas with text formatting), works on netstandard2.0 without `System.Reflection.Emit`, and keeps report XML free of any code-generation path (§9 security).

- **`Value`** is a readonly struct with a type tag and inline storage for `double`, `decimal`, `long` ticks and `bool`, and an object slot for strings. No boxing on the hot path. Null is a flag, not a separate type.
- **AD39 – Formula-level null as a flag.** Crystal makes a formula null as a whole when it reads a null database field outside `IsNull`, even where the value is not needed (`{nn} > 0 or true`, `{n1}; {nn}; 5`, an unused `IIf` branch; K8, WP3 probe). A read of a null field, formula field, summary, running total, or of `Previous`/`Next` beyond the records sets `EvalContext.NullRead`; the formula's entry point returns null when it is set. `and`/`or` short-circuit left to right, which is how a guard such as `not IsNull({f}) and {f} = "x"` works. A null that comes from an expression (e.g. `if` without `else` on a date) does not set the flag. A named formula that ends null sets the flag of the formula that reads it.
- **Semantics (Q26)** live in `CrystalSemantics` (comparison, collation, `like`, `startswith`, `in`, the report options) and in the compiler's operators (arithmetic, dates, null). Every rule is pinned by the formula conformance suite (test plan §4.2). **Measured in K8 and the WP3 probes** ([checks/K8_semantics.md](checks/K8_semantics.md) and its addendum):
  - **nulls:** AD39; `IsNull` takes a field or a formula field; "convert null to default" replaces null field values (0, "", false) in the data phase; "convert other nulls to default" replaces a null result of a **named formula** by its type's default; `if` without `else` and `Select` without `Default` give the type's default (dates: null); summaries skip nulls and are null over no values (`Count`: 0);
  - **strings:** equality uses the culture collation (NLS, so `ß` = `ss`) with trailing blanks ignored, ignoring case when `caseInsensitiveStrings` is set (also for `startswith`, `like`, `in`); ordering always uses the culture collation; `like` knows `*` and `?` only; `&` converts both sides with the default display, `+` needs two strings;
  - **numbers:** `Round` and all display rounding are AD29 (15 significant digits, half away from zero); `\` rounds its operands, then truncates; `Remainder`/`mod` take the dividend's sign; `%` is percent; non-finite results are "Numeric overflow"; no negative zero; decimals arguments are whole numbers up to 10; currency / currency is a number, otherwise currency stays currency;
  - **dates:** Date − Date in days; Date + fraction is an error; DateTime ± fractional days; DateTime compared with Date compares the date part; `#…#` is a date-time literal;
  - **text (`Formatting/CrystalText.cs`):** the default display of every type (Q32: `#,##0.00`, `1.234,50 €`, `31.01.2026  13:05:09`, `Wahr`/`Falsch`); Crystal's own **number pictures** (round to the decimals argument, default 2, then fill `0 # , .` position by position and truncate) and **date pictures** (`d`, `h`, `m`, `s` padded with a blank, `M` not; time letters literal on dates), not .NET's. Field elements with an explicit `format` keep .NET custom syntax (spec §3.6).
  - **known differences** (marked in the case files): with "convert null to default" Crystal gives null dates an empty non-null default, the engine keeps them null; in en-US Crystal takes the currency symbol from the Windows region, the engine from the culture.
- **Function library** (`Expressions/FunctionLibrary.cs`): a table of functions with overloads (parameter type sets, return type, builder), one entry per function; aliases (`CStr`, `CDbl`, `Length`, `UCase`, `LCase`) are table entries. Special forms that need the syntax tree or the record context (`IsNull`, `IIf`, `Previous`, `Next`, `PreviousIsNull`, `NextIsNull`, the summaries) are table entries without overloads and built by the compiler. The public `FormulaLanguage` exposes the table with signatures, descriptions and examples; `sr functions` prints it. Adding a function means one table entry plus conformance cases.
- **Runtime errors** (division by zero, conversion failure, invalid dates, picture errors, overflow) raise `FormulaRuntimeException` with Crystal's English message and the offset in the formula; the innermost named formula attaches its name and location, and .NET exceptions from inside an evaluation are mapped to it. The engine reports SR2501 "Formula {@name}: message (record n)" at the exact line and column in the XML (T-FX-RT).

---

## 6. Data

### 6.1 RowSet

- `RowSet` = schema (`ImmutableArray<FieldInfo>`) + rows as `Value[]`. Rows are materialized once (Q25) and never mutated after the data phase.
- Row limit (default 500,000, `ReportEngineOptions.RowLimit`) is checked while reading; exceeding it stops reading and raises diagnostic `SR3010`.
- **Adapters in Core** (`Data/RowSource`, as built in WP4): `DataTable` (read each time the data phase runs), `IDataReader` (read once, at once, with the row limit), objects (`FromObjects<T>`: public readable properties, columns `alias.Property`), JSON (an array of flat objects with `alias.field` properties; `System.Text.Json` on net10.0 and an own reader on netstandard2.0, AD5) and CSV (RFC 4180 with a header line; an empty unquoted field is null, `""` is the empty string; separator selectable).
  - Columns match `alias.field` ignoring case. A source with a default alias (a `DataTable` named like the alias) also matches plain column names, as Crystal's `SetDataSource` does (AD34).
  - Values are converted to the type each field declares in `<Data>` when the data phase reads them, so every adapter gives the same `RowSet` for the same data (T-DATA-01). Text is parsed with the invariant culture (numbers with a point, ISO 8601 dates, `HH:mm:ss` times, `true`/`false` or `1`/`0`); JSON numbers keep their text, so they convert exactly to `double` or `decimal`.
  - As in Crystal, strings lose their trailing blanks on read, date-times keep second resolution, and a Date field drops the time (AD32).
  - Errors are diagnostics: SR3020 (no column for a field, with the column list), SR3021 (a value that does not convert, with row and column), SR3022 (malformed JSON or CSV, with line and column), SR3010 (row limit).

**AD5 – JSON on netstandard2.0.** To keep Core free of package dependencies on netstandard2.0, a minimal JSON reader (~300 LOC) handles the sample-data and Page-Model-reading cases. On net10.0 `System.Text.Json` is used. Both reject the same inputs (comments, trailing commas, duplicate property names, nesting deeper than 64); the tests run both readers over the same valid and invalid documents.

### 6.2 IDataProvider

```csharp
public interface IDataProvider
{
    // Called once per (sub)report definition per render, not per subreport instance.
    FetchResult Fetch(DataRequest request, CancellationToken ct);
}

public sealed class DataRequest
{
    public DataModel Model { get; }                       // tables, links, used fields (Q23)
    public IReadOnlyDictionary<string,string> TableReplacements { get; }   // H6
    public IReadOnlyList<FilterNode> Filters { get; }     // pushdown candidates (AD13), may be empty
    public IReadOnlyList<SortKey> Sort { get; }
    public IReadOnlyList<FieldRef> PartitionBy { get; }   // subreport link fields (§7.4)
    public IReadOnlyList<Value[]> PartitionValues { get; } // distinct parent link values (§7.4)
    public int RowLimit { get; }
    public IReadOnlyList<RowField> LinkFields { get; }    // types of all link fields, used or not (AD44, WP20)
    public ValueEquality Equality { get; }                // the report's culture and case option (AD44, WP20)
}

public sealed class FetchResult                           // AD12
{
    public RowSet Rows { get; }
    public IReadOnlyList<int> AppliedFilters { get; }     // indices into Filters
    public bool PartitionFilterApplied { get; }           // true if PartitionValues were used as a filter
}
```

**AD12 – The provider reports what it applied.** `Fetch` returns a `FetchResult`, not just rows. The engine evaluates in memory every selection conjunct that was not offered as a filter, and every filter that is **not** in `AppliedFilters`. A provider may therefore push all, some or none of the selection without filtering twice or not at all. A provider that pushes nothing (a generic ODBC source, in-memory data) returns an empty list and is still correct. Sorting needs no such report because the engine always sorts in memory (AD6).

**AD13 – Filter model.** Providers never see Core's internal formula tree. Core offers them a small, public filter model:

```csharp
public abstract class FilterNode { }   // immutable; the subclasses are:
// And(FilterNode[])   Or(FilterNode[])   Not(FilterNode)
// Compare(FieldRef, CompareOp, Value)            CompareOp: = <> < <= > >=
// In(FieldRef, Value[])
// Range(FieldRef, Value low, Value high, bool lowInclusive, bool highInclusive)
// StartsWith(FieldRef, string)   Like(FieldRef, string pattern)   IsNull(FieldRef)
```

- Only data fields and constant values appear. Parameters are already replaced by their values, so the request carries no parameter list.
- Core decides which selection conjuncts can be expressed: the predicates Crystal pushes (AD33, §6.3). Everything else (functions or arithmetic on a field, `If`, formulas, field against field, `Previous`, page numbers) is not offered and is evaluated in memory.
- `Like` carries Crystal's pattern (`*`, `?`, every other character literal); the provider translates and escapes it. Each filter prints in formula syntax (`ToString`) for diagnostics and tests.
- The filter model is part of Core's public API and versioned with it. The formula engine behind it stays internal and can change freely.

Providers: `ReportConnection` (Data.SqlServer), `InMemoryDataProvider` (host `SetData`, sample data, tests; one table already joined), `TableDataProvider` and `CsvDataProvider` (Data.InMemory, §6.4). If the host calls `SetData`, the flat in-memory provider wins for that (sub)report. PostgreSQL and ODBC stay in backlog B3.

### 6.3 Data phase

1. **Push and re-check the selection (AD33, K10).** Core translates the selection (built-in or the host's `RecordSelection` override, H4) into the filter model **the way Crystal pushes it**: field-vs-value comparisons, ranges, lists, `startswith`/`like`, `IsNull`, booleans, `And`/`Or`/`Not`, Date comparisons on DateTime columns as day ranges, DateTime values with second resolution. Function calls and arithmetic are not pushed. The provider writes the filters **in the database's own semantics** (its collation, SQL `NULL`, no `ISNULL`, values as parameters). After the fetch, the engine **always evaluates the whole selection in memory** with `CrystalSemantics`. The result is the intersection of both, which is exactly what Crystal prints, including its database-dependent effects (K10: a case-sensitive report on a case-insensitive database loses rows under `<>`; with "convert null to default", rows with nulls are dropped by the pushed WHERE). Providers that push nothing return the formula's rows. `FetchResult.AppliedFilters` (AD12) is kept for diagnostics only.
   - **On read**, string values lose their trailing blanks and DateTime values are kept at second resolution, as in Crystal (K8, K10).
   - **As built (WP4, `Expressions/SelectionTranslator`):** a top-level conjunct is offered when it consists only of a field compared with a constant (either side), `in` with a list or range of constants, `startswith`/`like` with a constant string, `IsNull(field)`, a boolean field on its own (`= true`), and `and`/`or`/`not` over these. A **constant** is any expression without record data, evaluated once: literals, parameters, `Date(2026, 1, 31)`, `CurrentDate`, constant arithmetic. A comparison is **by day** when the field is a Date or the value is a Date (`= d` → `[d, d+1)`, `<= d` → `< d+1`, `> d` → `>= d+1`, `<>` → two ranges), otherwise by second for DateTime fields (K10). Null constants are not offered.
   - Formulas of the data phase (selection, group and sort keys) cannot use summaries, running totals, `Previous`/`Next` or page numbers: **SR2104**, at compile time.
2. **Sort**: group keys first, then record sort (§3.5). The keys are offered to the provider (`DataRequest.Sort`; SQL providers push them as `ORDER BY` when all keys are plain fields). The engine **always** sorts in memory afterwards, with a stable sort using `CrystalSemantics` comparison (AD6).
3. **Group tree**: one pass builds group boundaries ("on any change") for all levels.
4. **Group summaries** (`sum`, `count`, `avg`, `min`, `max`) are computed in the same pass so group headers can show them. This includes the implicit summaries from formulas (AD20).

As built (WP4), steps 1–4 plus "convert null to default" run in `Engine/DataPhase` on the fetched `RowSet`; the result is the selected rows in print order, the group boundaries per level and each summary's value per row. Running totals stay with the band processor (§8.1, WP7).

**AD6 – Sort trust.** SQL Server collation and Crystal's comparison can disagree on strings. The engine therefore always performs a stable in-memory sort over the materialized rows (cost: milliseconds for the sizes in Q25). `ORDER BY` is still pushed, so the in-memory sort is nearly a no-op on presorted input. This removes a whole class of parity bugs.

### 6.4 In-memory and CSV providers (Data.InMemory, spec Q41)

**AD44 – Joins of in-memory data in a provider package, in SQL Server's semantics.** Core does no joins (spec Q3), so the provider that joins tables the host holds lives in its own package `SimpleReports.Data.InMemory`, beside `Data.Sql`. It depends only on Core and reuses Core's public pieces: `RowSource` (adapters and value conversion, WP4), the RFC 4180 reader, `DataModel` and the value comparison of `Engine/InstanceSlices` (made public or moved to `Data` if needed). The facade does not reference it; a host that wants it references the package.

- **`TableDataProvider`**: `Register(tableName, RowSource)` (overloads for `DataTable`, `IDataReader`, objects, JSON, CSV text). `Fetch`:
  1. resolves each `<Table>` of the request through `TableReplacements` to a registered name (SR3020 when there is none);
  2. builds the join tree from `DataModel` as `Data.Sql` does: the same root, the same link order, unenforced tables without used fields left out (AD41);
  3. joins with a **hash join** per link: a hash table on the link fields of the joined table, probed with the rows so far; inner drops unmatched rows, left outer keeps them with nulls; multi-field links hash the tuple;
  4. **equality as SQL Server compares for Crystal:** a null never matches (also null = null); strings with Crystal's equality (`caseInsensitiveStrings`, trailing blanks ignored, AD32); numbers by value across integer and decimal; Date against DateTime by the stored type of the field; different kinds (string against number) are SR3023 before reading;
  5. for a subreport, keeps only rows whose `PartitionBy` fields match one of `PartitionValues` (same equality) and reports `PartitionFilterApplied = true`;
  6. projects to the requested fields in request order and applies `RowLimit` (SR3010).

  No filter is pushed (`AppliedFilters` empty, AD12); the engine sorts anyway (AD6). Row order before the sort: the root table's order, then the joined tables' order (ties as spec Q38).
- **`CsvDataProvider(folder)`** is a `TableDataProvider` whose tables are files: `<folder>\<name>.csv`, header with plain field names, invariant values, UTF-8 with or without BOM, converted to the declared field types (WP4 conversion). Files are read on first use and cached per path, last-write time and length (as AD9); a changed file is read again. Missing file or column: new SR30xx codes with table, file and field (§11).
- **Thread safety:** registration before the first render; `Fetch` reads only immutable snapshots, so one provider serves the engine's threads.
- **As built (WP20):**
  - *Shared with Data.Sql:* the join tree is Core's `JoinPlan` (§7.2), so both kinds of provider join alike. The request's model holds only the fields the report uses, so `DataRequest.LinkFields` brings the declared types of all link fields, and `DataRequest.Equality` the report's culture and case option.
  - *Join:* tables are read completely, without a row limit (a large table joined to few rows is fine); then the first table's rows are extended step by step, so only the result is held, and the row limit counts the result. No filter is pushed, so it counts rows **before** the record selection, unlike SQL.
  - *Dates:* link and partition values compare with their stored time, also for a field declared `date`, because SQL Server does not know the declared type; a parent's date as partition value is midnight. Below a second values compare equal (K10: second resolution), where the database distinguishes them.
  - *Case:* the in-memory join follows the report option `caseInsensitiveStrings` (default false), the database its collation. A report without the option joins `a1` to `A1` in a case-insensitive database but not in memory; `InMemoryParityTests` pins this. Reports that must give the same rows from both set the option.
  - *Names:* ignore case; `dbo` is the default schema (`dbo.invoice` = `invoice`); a column matches as `field`, `alias.field` or `table.field`. Overloads: `Register` (RowSource, `DataTable`, `IDataReader`), `RegisterObjects`, `RegisterJson`, `RegisterCsv`. A registered `DataTable` is copied. Registering again replaces a table for later fetches, at any time.
  - *CSV:* a table name must be a plain file name (no path parts, streams, wildcards or device names; SR3101), in the report and as a replacement, so it cannot leave the folder; a schema is part of the file name (`archive.invoice.csv`). A missing or locked file is **SR3024**, a missing column **SR3025** (SR3020 for a registered table); all missing tables and columns of a request are reported at once; SR3021 and SR3022 name table and file. A file that changes while it is read is read again.
  - *`fetch="perInstance"`* works but reads and joins the tables for every instance; `shared` (the default) is the right choice in memory.
- **Tests (WP20):** the T-SQL-01 (joins) and T-SQL-04 (replacements, subreports) cases run on the same data as CSV files and must give the same row sets as SQL Server; unit tests for the equality rules; the sample application's T-BK-10.

---

## 7. SQL providers: Data.Sql and Data.SqlServer

**AD11 – Shared SQL layer plus dialects.** Most of the SQL logic does not depend on the database. It lives in `SimpleReports.Data.Sql`, which references only `System.Data.Common`:

| Shared in Data.Sql | Per dialect (`ISqlDialect`) |
|---|---|
| join tree from `<Data>` links, dropping unused unenforced tables | identifier quoting (`[x]` / `"x"`) and identifier validation |
| building the `SELECT … FROM … JOIN … WHERE … ORDER BY` structure | parameter markers (`@p1`, `$1`, `?`) and parameter creation (`DbParameter` subtype, DB type) |
| translating the filter model (AD13) into a `WHERE` clause | `LIKE` escaping, string concatenation operator |
| table replacements (H6), subreport partition filter (§7.4) | maximum parameter count (SQL Server: 2,100) |
| executing through `DbConnection`/`DbCommand`, reading into a `RowSet`, row limit | type mapping from database types to formula types |

`SimpleReports.Data.SqlServer` is then the T-SQL dialect plus `ReportConnection` (connection string, `WithDatabase`). A further database adds one dialect class (estimate 200–300 LOC) and a connection class in its own package. Sections 7.2–7.4 describe the shared logic, with SQL Server as the example.

### 7.1 ReportConnection

Immutable. Factories `ReportConnection.SqlServer(server, database)` and `FromConnectionString(cs)`; `WithDatabase(db)` returns a copy (H3). Windows authentication by default. Implements `IDataProvider`. Opens one connection per `Fetch` (pooling makes this cheap); command timeout configurable.

As built (WP5):
- `Server`, `Database` and `CommandTimeout` (default 60 s) are read-only; `WithCommandTimeout(seconds)` returns a copy. Every fetch, for the main report and for every subreport, connects to `Database`, so `WithDatabase` redirects all of them.
- The cancellation token cancels the running command; the fetch then throws `OperationCanceledException`.
- Database errors become **SR3001** with the server, the database, the kind of error and the driver's message: the server cannot be reached, the database cannot be opened, a table or view or a column does not exist, permission denied, the login failed, or the query timed out after *n* s.
- `Data.Sql`'s `SqlDataProvider` holds the fetch loop (row limit SR3010, column check SR3023, conversion); `ReportConnection` adds the connection, the dialect and the error texts.

### 7.2 SQL generation (Q23)

- **Input**: `DataModel` with tables, aliases, links (`inner`, `leftOuter`), used fields with types.
- **Join tree** (Core's `JoinPlan`, shared with Data.InMemory since WP20): links form a tree rooted at the first table that can reach every table without reversing a `leftOuter` link (preferring a table that is used or has an enforced link, WP25), joined in link order (Crystal's link order); all links that bring in the same table form one `JOIN … ON a AND b`, also when they come from two different tables. A table is **left out** when the request uses none of its fields, all links that join it have `enforced="false"`, and no other table is joined through it (repeated until nothing changes), as Crystal leaves out tables of "Not Enforced" links (**AD41**).
- **Identifiers**: table names (and `ReplaceTable` targets) are validated by the dialect: `\A[A-Za-z_][A-Za-z0-9_ $#@.]*\z`, at most `schema.name` (no database part, so the connection's database applies, H3); then quoted (SQL Server: brackets, `]` doubled). Column names and aliases come from the report and may contain anything but NUL; quoting alone makes them safe (§9 security, T-SQL-05).
- **Values**: always parameters created by the dialect (SQL Server: `SqlParameter` with explicit `SqlDbType`: `nvarchar(4000)`, or `nvarchar(max)` for longer strings, `float`, `decimal`, `bit`, `datetime2`, `time`); never concatenated.
- **Output**: `SELECT <used columns AS [alias.field]> FROM … JOIN … WHERE <pushed> ORDER BY <pushed>`; the database override is applied with the connection's `Initial Catalog`, so table names stay unqualified.
- **Type mapping** (Q23) is one table per dialect (`ISqlDialect.ColumnTypes`). Report files contain only formula types, so they do not change with the database. The provider checks every column's database type against its field's declared type when the reader opens, before the first row, and reports all mismatches at once as **SR3023**. The SQL Server table (`TSqlDialect.TypeMapping`, T-SQL-02):

  | Field type | SQL Server column types |
  |---|---|
  | `string` | `char`, `nchar`, `varchar`, `nvarchar`, `text`, `ntext` |
  | `number` | `tinyint`, `smallint`, `int`, `bigint`, `real`, `float`, `decimal`, `numeric`, `money`, `smallmoney` |
  | `currency` | `money`, `smallmoney`, `decimal`, `numeric`, `tinyint`, `smallint`, `int`, `bigint` |
  | `boolean` | `bit` |
  | `date` | `date`, `datetime`, `datetime2`, `smalldatetime` (the time is dropped) |
  | `datetime` | `datetime`, `datetime2`, `smalldatetime`, `date` (fractions of a second are cut) |
  | `time` | `time` |

  Not mapped: `uniqueidentifier`, binary types, `datetimeoffset`, `xml`, `sql_variant`, spatial types. As with host data (§6.1), strings lose their trailing blanks on read.

**AD41 – Unenforced links.** `<Link enforced="false">` reproduces Crystal's "Not Enforced" link: the table is left out of the query when the report uses none of its fields, so a join that only filters or repeats rows does not change the output. The default is `true` (always joined), because Crystal's RAS model does not expose the setting (K7 dump): the converter cannot read it, and joining every declared table is what the S3 parity runs measured. Where a report needs the other behaviour, the converter or the owner sets `enforced="false"`, for example after comparing with the SQL Crystal generates (WP13).

### 7.3 Filter model → WHERE translator (H4)

Core decides which selection conjuncts become filters (AD13). The translator in Data.Sql only maps the filter model to SQL: `Compare` → comparison, `In` → `IN (…)`, `Range` → a pair of comparisons with the range's bounds, `StartsWith` → `LIKE @p + '%'` and `Like` → `LIKE` with `*`/`?` as `%`/`_` and the other characters escaped (syntax from the dialect), `IsNull` → `IS NULL`, and `And`/`Or`/`Not` as such. A provider may decline any filter by leaving it out of `AppliedFilters`.

**Null semantics (revised by AD33, K10).** Crystal pushes `Not` (as the negated comparison) and every comparison in plain SQL semantics, and then re-checks the formula in memory. The engine does the same, so null handling needs no special rule in the translator: rows dropped by SQL's three-valued logic are dropped in Crystal too, and rows the formula rejects are removed by the re-check. AD7 is superseded. The translation is tested against Crystal's own record selection on the same SQL Server data (test plan T-SQL-03).

### 7.4 Subreport data (Q24)

For a subreport the request carries `PartitionBy` = the subreport-side link fields. The parent's data phase runs first, so its distinct link values are known. The provider runs **one** query for all instances: with `WHERE link IN (…)` over those values when there are ≤ 2,000 of them (SQL Server allows 2,100 parameters; the limit comes from the dialect), otherwise without a link predicate. `FetchResult.PartitionFilterApplied` tells the engine which case happened. The engine partitions the result into per-instance slices keyed by the link value tuple. One-query-per-instance is selected per subreport with `fetch="perInstance"` in the XML for very large tables.

As built (WP5):
- `DataRequest` carries `PartitionBy` (fields of the request's model) and `PartitionValues` (one value per field in each tuple); `FetchResult.PartitionFilterApplied` reports what the provider did. `perInstance` is the same request with a single tuple.
- `Data.Sql` writes the filters first and then the partition with the parameters that are left of the dialect's budget (SQL Server: 2,000): `link IN (…)` for one link field, `(a = … AND b = …) OR …` for several. Tuples with a null are left out, because a null link value matches no row; when only such tuples remain, the condition is `1 = 0`.
- `Engine/InstanceSlices` splits the fetched rows by the link fields, with `CrystalSemantics` equality and a matching hash (strings by the collation's sort key under the case option, numbers and currency by value, dates by the day), into one list per instance; `DistinctKeys` gives the parent's distinct link tuples for the request. Because the database's `IN` may return more rows than Crystal's equality accepts (case, K10), the slices follow the report's own option.
- **As built (WP7, AD42):** the engine builds each subreport's request from the parent's rows: the subreport's own request (its used fields, filters, sort and the render's table replacements, H6) plus `PartitionBy` = the fields of the links that name one and `PartitionValues` = the distinct link tuples of all parent rows (`InstanceSlices.DistinctKeys`). It is sent once, for the first instance; the rows get "convert null to default" before they are sliced. Each instance then runs the subreport's data phase on its slice with its own parameter values, and has its own running totals. `fetch="perInstance"` sends the same request with the instance's single tuple. A subreport without a `field` on any link reads all rows once and filters per instance in memory. Hosts give a subreport its own rows with `RenderRequest.SubreportProviders` (the facade's `SetSubreportData`, WP11).

---

## 8. Engine and layout

### 8.1 Band processor

Turns the sorted, grouped `RowSet` into a stream of **section instances** in print order: report header, page-independent group headers, details, group footers, report footer. Page headers and footers are *not* in the stream; the paginator adds them.

For each record it maintains the `EvalContext`:

- current row index, `Previous`/`Next` rows (one look-behind and look-ahead in the materialized list; null at the edges of the current row set or subreport slice),
- running totals (evaluate and reset conditions, evaluated in print order),
- `RecordNumber`, group numbers,
- the current group summaries (precomputed in the data phase).

Conditional section properties (`suppress`, `newPageBefore/After`, `resetPageNumberAfter`, …) that do not depend on page numbers are evaluated here. Those that do are marked *deferred* and evaluated by the paginator.

**As built (WP7)** in `Engine/BandProcessor`, `Engine/ReportRun` and `Engine/CompiledReport`:
- **Row sets.** `Records` is the evaluated state of one row set: the data phase's rows, group starts and summaries, the running totals, and the instance parameters. A main report has one; every subreport instance has its own. An `EvalContext` is always made from one `Records`, so `Previous`/`Next`, `PreviousIsNull`/`NextIsNull`, `OnFirstRecord`/`OnLastRecord`, `RecordNumber` and running totals never see another instance's rows (spec §3.7). **Without records every section prints once with row -1** (WP32, cases `em_*`): report header, group headers, details, group footers, report footer, in main reports and subreports. All fields are then null, also with "convert null to default"; `RecordNumber` is 1, `OnFirstRecord` and `OnLastRecord` are true.
- **Stream.** Report header; then per record the group headers of every level that starts there (outer first) and the details subsections; at the end of a group instance its footers (inner first); report footer last. Subsections of one kind come in file order. The first header subsection of a group instance records the index of its last footer (keep group together, AD31). Each instance carries its `Records` and row: group headers the group's first row, footers its last row, the report header the first and the report footer the last row.
- **A subreport's own page header and footer** are in its stream once, after its report header and at the very end (K4 finding 5); a main report's are added by the paginator on every page.
- **Running totals** are computed for each row set in one forward pass in print order: per record the reset condition first, then the evaluate condition; the value on a row includes that row. A group header therefore shows the value after its first record and a footer the value after its last one, as in the S3 reports.
- **Section properties** `suppress`, `suppressBlank`, `keepTogether`, `newPageBefore`, `newPageAfter`, `resetPageNumberAfter`, `printAtBottomOfPage`, `underlay`: the design value, or with a formula **the formula's value**; the formula replaces the design value, also when the design value is set (**WP8 case w09**: suppress ticked with the formula `id mod 2 = 0` prints the odd records). A formula that is empty or only a comment counts as no formula and is not compiled. A formula with the flag `PageNumber` or `TotalPageCount` is left to the paginator. (WP7 matched the S3 reports with "design or formula"; none of their sections had both, so they render the same.)
- **Element properties** are evaluated by the block builder when it prepares the element: `suppress`; `color`, `bold`, `italic`, `underline`, `strike`, `backColor` of text and fields; `color` of lines; `color` and `backColor` of boxes; the section's `backColor`. As for sections, a formula replaces the design value (w09: an object with suppress ticked prints when its formula is false). A color formula gives `#RRGGBB`; null or `""` keeps the design color, any other text is SR2501. The formula's type is checked at compile time (SR2101: booleans for flags, strings for colors).
- **Subreport instances** are created for every emitted section that is not suppressed by a page-independent formula, one per subreport element (AD42).

### 8.2 Text measurement (Q27)

- **Font resolution** (`Fonts/FontResolver`): family + bold/italic → font face, from the configured folders in order, then `%WINDIR%\Fonts` (the facade appends it unless the host switches it off), first match wins (§6 of the spec). Every `.ttf` and every face of a `.ttc` is indexed by its family name (name ID 1, and 16 where present) and its OS/2 bold and italic bits. Test runs configure `/fonts` as the only font folder, so results do not depend on the fonts installed on the machine. A missing corpus font falls back to its metric-compatible Liberation font with warning `SR4001`; no font at all is `SR4002`. The result carries the file, the face index in a collection and the file's SHA-256.
- **TrueType reader** (`Fonts/TrueTypeFont`): reads `head`, `hhea`, `hmtx`, `cmap` (format 4 and 12), `OS/2`, `VDMX`, `kern` (version 0, horizontal format 0 kerning pairs) and `name` from a TTF or one face of a TTC. Advance widths plus TrueType pair kerning, no complex shaping (Latin text); the advances and glyph indices of U+0000–U+04FF sit in arrays. A loaded face is immutable and shared by all threads; the resolver loads each face once (the metrics cache). A character the font has no glyph for prints as glyph 0 with warning `SR4003`, once per element.
- **Line breaking (S3, settled by WP6; tabs WP25):** a paragraph (line break in the text) starts a new line; lines break at spaces and tabs only, **never after a hyphen**; the spaces at a break end the line they follow, the next line starts at the next word. Literal tab characters (`\t`) expand to Crystal's 18 pt (0.25 in) tab stops from the line's left edge and emit separate positioned runs without `\t` (WP25 Report B). A **word wider than the box** starts a new line and is **broken between characters**: as many as fit, at least one; the rest continues with the following words (WP6 t03). `maxLines` truncates.
- **Alignment (WP6):** centred and right-aligned lines are placed by their width **including the spaces that end them**: the spaces of a break, and a text object's trailing spaces at the end of a paragraph (a field's value is trimmed, S3). A right-aligned line wider than the box starts left of it; a centred one starts at the box edge.
- **AD43 – Fixed boxes as Crystal draws them (WP6, K14's open detail).** An element without `canGrow` shows **line k when its box is at least (k − 1) · 1.201 line heights high** (Crystal's factor lies between 1.2002 and 1.2018 for Arial 10, Arial 14 and Times 12, t06), so at least one line, and clips every line at the box, sideways and at the bottom. Where that is one line, a **left-aligned text object prints its first paragraph unwrapped**, cut at the box edge (t01, t05: what S3 took for "a long word stays whole"); a centred or right-aligned one prints its first wrapped line. A **field lower than 1.5 line heights** prints the first line of its value unwrapped, whatever its alignment (S3, t02); a taller field wraps like a text object. A growing element shows all its lines.
- **Box properties (WP8):** `padding` narrows the text area inside the element's box; `vAlign` moves the lines of a fixed element inside it (a growing element always starts at the top); `backColor` fills the box and the border lines (1 pt, a double border as two lines 2 pt apart) follow its edges, around each fragment when a growing element splits. Crystal's border widths are not measured yet (its subreport frame printed 1.08 pt). Underline and strike-through are flags of the text item; the renderers draw them from the font's metrics.
- **Clipping (S3, WP6):** a line that leaves the text area sideways or the box at the bottom carries a clip rectangle at the element's box. Crystal draws the whole string under the clip; the printer driver keeps the glyphs that are partly visible.
- **Number alignment (S3):** a non-negative number keeps the place of its minus sign. Left-aligned, it starts one width of "-" to the right of the box edge (3.17 pt for Arial 10 pt); centred, it moves by half of that; a negative number starts at the edge. Right-aligned numbers are not shifted. Positions are computed in font units and converted to pt with `double`, then rounded to 0.01 pt in the Page Model. Justified lines are emitted as one item per word at its final x (AD17); the last line of a paragraph is not justified.
- **Numbers too wide for their field (spec Q42, WP26.2 n1–n3):** a number or currency value prints as `#` when its text, plus the width of "-" when it does not start with one, is wider than the field; both compared in whole twips, rounded down. Then as many `#` print as fit (field width ÷ the width of "#", both whole twips rounded down), from the field's left edge, on one line, whatever the alignment, height or `canGrow`. With `allowClipping="true"` (Crystal's "Allow Field Clipping") the number is cut off at the field's edge instead (the `clip_on` template). Texts and dates are always cut off. Not reproduced: a number that is too wide by less than about 0.3 pt where Crystal's hinted widths still fit (one field of S3 R2).
- **Widths (confirmed by K2):** Crystal's layout widths equal the unhinted TrueType widths within ±0.35 pt for all corpus fonts and sizes, so no correction factor is needed.
- **AD25 – Line height like GDI at 600 dpi.** The distance between the lines of a text element is GDI's `tmHeight + tmExternalLeading` at 600 dpi, which matches Crystal's line pitch within about 0.05 pt (K2). Core computes it from the font file:
  - pixel size `ppem = round(size · 600 / 72)`;
  - ascent and descent from the `VDMX` record for that ppem, otherwise `ceil(winAscent · ppem / upem)` and `ceil(winDescent · ppem / upem)`;
  - external leading `max(0, round((hhea.ascender − hhea.descender + hhea.lineGap − (winAscent + winDescent)) · ppem / upem))`;
  - line height = (ascent + descent + external leading) · 72 / 600 pt.

  K2 reproduced GDI's values for 28 of 28 font and size combinations. The first baseline sits at the ascent below the element's top.
- **AD26 – Line breaks: accepted deviation.** Crystal decides line breaks with printer-hinted widths, which cannot be computed from the font file and change with the printer (K2). Core breaks with the unhinted widths, one measurement for every output (Q27). Against Crystal at 600 dpi, about 80 % of growing paragraphs break identically, and about 1 in 20 has a different line count. The effect on the host reports is measured in S3. Fallback if it matters: break decisions with GDI widths at runtime on Windows, while positions stay unhinted.

### 8.3 Paginator

Consumes section instances and produces pages.

**AD19 – Fragmentable blocks with per-element fragmentation (revised after K4).** Each section instance is measured once into a **block**: its design height, its fixed elements, and its growing elements (`canGrow` text with its broken lines; subreports with their own blocks, computed recursively). K4 showed how Crystal splits a block that does not fit into the rest of the page; the paginator does the same:

1. **Each growing element is split on its own.** It keeps as many **whole lines** (or, for a subreport, whole lines of its own inner blocks) on the current page as fit: a line fits if the bottom of its line box (element top + n · line height, AD25) is at or above the body bottom. There is **no common break line** across the elements of a section.
2. **Its rest continues at the top of the next page's body** (plus its own ascent). Vertical offsets between elements are not kept on the continuation page.
3. **Fixed content at the cut (revised in WP26.2,** [checks/WP26_layout.md](checks/WP26_layout.md), cases m1–m4, k1–k6**):**
   - a **fixed text** is split between its lines like a growing one: the lines whose line box ends above the cut print, the others continue at the top of the next body in what the lines before left of the element's box (a line counts up to the box's bottom). It **moves** when not even its first line fits, and also when it has **"keep object together"** (the designer's default) and its box crosses the cut;
   - the **highest element that moves** sets the point from which the section continues: everything that starts at or below it moves with it and keeps its distance to it, also an element that would have fit; an element that reaches below that point without a line above it moves as well (the search repeats). Without a moving element the section continues from the cut. Elements above stay. When nothing is left above, the **whole section** moves, shifted so that the moving element starts at the top of the body (this is S3's rule (c): the host reports' one-line objects have "keep object together");
   - **lines and boxes** are cut at the cut and continue at the top of the next body; a box is closed on both pages (k4, k5); images move.
   - **Not reproduced (owner, 2026-12-02):** Crystal prints the lines of a fixed text again on the next page when all of them fit but its box crosses the cut by more than a line, and prints a field's rest unwrapped in a remaining box below 1.5 lines (WP26.2 m4); the engine prints each line once.
4. **The continuation of the section** on the next page is as tall as **the rest of the section below the point it continues from, or what its elements need**, whichever is more: after a split growing element the next section starts directly below its last line (**w01**, because the grown section ends there, WP6); otherwise the rest of the section **continues in full, also when it is empty** (WP26.2 s1, s5, e, u1): it takes its space on the next page, a page of its own at the end of the report, before a page break or for a section taller than a page. S3's rule "(a) only empty space would continue, so the next section starts on the next page" came from rests below 0.5 pt: Crystal places sections on printer pixels, so a section that ends a fraction of a point below the body in our layout ends inside it there. **A rest below 0.5 pt does not continue** (S3 R4), and a group header that ends that way counts as cut (not repeated).
5. **No pushing.** A growing element never moves other elements; elements below it keep their design position and may overlap it (K4 finding 3).
6. **Keep Together:**
   - section `keepTogether` is checked against the section's **design height**, not its grown height. A section whose design height does not fit the rest of the page moves to the next page. If it is taller than a page, it starts on a new page and is then cut by rules 1–3;
   - element `keepTogether` (Crystal's "Keep Object Together") moves the element, and with it what lies below it (rule 3), when its box crosses the cut; when it is the highest element, that is the whole section (K4 d3, k2).

   Both flags are in the XSD with Crystal's defaults. RAS creates sections and text objects with both switched on. **K7:** element `keepTogether` is on for every object in the corpus, so the XSD default is `true`; section `keepTogether` varies per report (details: on in 324, off in 373 corpus reports). The converter writes both flags from each report.
7. An element with `keepTogether` that does not fit even on an empty page **still moves** its section to a new page and is then split there by rule 1, with warning SR4030 (**w03**; **WP27:** also for subreports, including off Page 1 when a non-empty `ReportHeader` reduced Page 1's body height, `kt1`–`kt2`).
8. **At the top of a page nothing moves:** what does not fit is split, and a single line or piece taller than the body overflows it. **WP27:** for a subreport flow at the top of a clean page (`atTop`), `keepTogether` never moves it (even at its post-move gap `f.Top <= f.Gap` or below another element in the same section, `kt1`–`kt4`), preventing an infinite move loop on multi-page `keepTogether="true"` subreports.

**Section height (WP6, WP26.2):** a section is as high as its design height, or as the bottom of its tallest grown element where that lies lower: the design space below a growing element is **not** added to its growth (WP6 t02, t03; all 102 comparable sections of w12). The same holds for a subreport taller than its box, with **2 pt** below its last row (WP26.2 v1–v6; until WP26 the subreport's growth was added to the design height).

**Open details settled in WP8** ([checks/WP8_layout.md](checks/WP8_layout.md)): the next section after a split growing element (rule 4, w01); a `keepTogether` element taller than a page (rule 7, w03); report-header pages (below, w04); the subreport continuation (below, w05).

**As built (WP8)** in `Layout/`:
- `BlockBuilder` measures a section instance into a `Block`: **pieces** (fixed elements: text, fields, lines, boxes, images, placeholders, each with its extent) and **flows** (a `canGrow` text with one row per line; a subreport with one row per printed section, each row a block of its own). Prims are positioned relative to the section and carry their element order.
- `Splitter` applies rules 1–8 to a block and a cut and returns *fits*, *move* (with the shift of rule 3) or *split* (head and tail). A subreport's section that does not fit is split by the same rules, recursively. **WP26.2:** a fixed text is a piece of kind `Lines` (its lines with their extents), lines and boxes are of kind `Strokes`, images `Solid`.
- `Paginator` places blocks. A continuation is **built again on its new page** and cut the same way, so page-dependent values and "suppress if duplicated" restart there, as S3 found. Items are emitted per placed block in layers: fills and images, text, strokes, placeholders.
- The five S3 host reports render byte-identical Page Models; `ParityRuleTests` stay green.

Further rules:

- A **page cursor** tracks the remaining body height between page header and page footer. Page header and footer heights are evaluated per page (they can grow and have conditional suppression).
- **Section placement**: measure the section (elements with `canGrow` grow, `suppressBlank` removes blank sections), then place it or break the page. **Blank (WP32, cases `bl_*`):** the section has fields, texts, images or subreports, and none of them counts as content. A field counts when it shows something; a text, an image or a subreport counts whenever it is not suppressed. Lines and boxes never count, so a section with nothing else, or with no elements, is not blank.
- **KeepTogether**: section and element level as in AD19 rule 6. **No orphan control (S3):** Crystal does not move a group header to the next page when its first details line does not fit after it; a group header can be the last thing on a page. The paginator does the same.
- **AD31 – Area keepTogether, group keepTogether, print at bottom of page (spec Q30, K7).** Each rule is pinned by a Crystal case (WP8):
  - **Area `keepTogether`:** the subsections of one instance (e.g. Details a/b/c of a record) are measured as one unit on their design heights; when they do not fit the rest of the page, they start on a new page together (**w06**). Without it the subsections split between pages.
  - **Group `keepTogether`:** at the start of the group, before its header is placed, the paginator measures the whole group instance (header, all details, footer). If it does not fit the rest of the page, the group starts on a new page, **also when it is taller than a page** (**w07**; the first draft's "if it fits an empty page" was wrong). **S3:** the check runs at the group's start also when the group header is suppressed.
  - **`printAtBottomOfPage`:** the section is placed so that its bottom touches the page-body bottom; the next section starts on a new page, the report footer included (**w08**).
- **Repeat group headers** (`repeatOnNewPage`) are re-emitted after each page break while the group is open, **except** when the header itself was cut at the bottom of the previous page: the cut header counts as continuing on the new page (S3, WP26.2 e3). **In a subreport** (WP26.2 g1) a continuation starts with the repeated headers of the groups its first section lies in, outer first, also on further pages and for nested groups.
- **Report-header pages (w04, K4 finding 6):** while the report header prints, a page has **no page header and no page footer**; the footer's space stays reserved. The page header prints directly after the report header ends, on the same page. The page footer prints on exactly the pages that have a page header.
- **Underlay sections** are placed at the current cursor without advancing it; the following sections print over them (**w10**).
- **Page number reset** (`resetPageNumberAfter`) keeps a per-page logical page number and a per-segment page count for `PageNofM` (**w13**).
- **Subreports**: a subreport element runs its own band processor on its slice and is laid out as a nested flow (`Flow.IsSubreport`) inside its parent section's box. The instance's sections are stacked from the top of the box, each with its own properties; a blank instance with `suppressBlank` prints nothing. **WP8, WP26.2, WP27, WP27.1:** it splits like a growing element (AD19 rule 1), section by section, a section that does not fit being split itself. Crystal reserves border spacing per side (`SubreportSpacing`: `0 pt` for `none`, `2 pt` for `solid`/`dash`/`dot`, `4 pt` for `double`): `TopGap` above a moved subreport and above continuation fragments, and `BottomGap` below every fragment's rows and at the end of a growing section (the apparent `1.5 pt` slack in WP26.2 `v7` was `BottomGap = 2 pt` leaving `11.5 pt` for Arial 10's line and carrying `0.5 pt` empty section rest to Page 2). A subreport starts on a page only where its design height plus `BottomGap` fits (`v4`, `nb_v4`), never moves off a clean page (`atTop == true`, WP27 `kt1–kt4`), and draws its enabled border sides 1.5 pt (and 3.5 pt for `double`) outside each printed fragment's content box, clipping a top line that lies above the parent section (`WP27.1`). Borderless subreports (the default, and all 594 corpus subreports) have `0 pt` top and bottom gap. The subreport's own **page header and page footer print once**, as ordinary sections before and after its body (K4 finding 5, spec §3.7).
- **Multi-column details** are dropped (spec Q10, Q33): no corpus report uses them, so there is no column cursor.

### 8.4 Page-count phase

Placeholders: `PageNofM`, `TotalPageCount` and formulas that use them in *displayed* fields only are emitted as `PlaceholderText` items with a reserved box. After pagination they are filled in; text is re-broken inside its own box only (no reflow of the section).

If any **layout-affecting** formula (section/element suppression, page breaks, `canGrow` content) depends on `TotalPageCount` (dependency flags, §5.1), the paginator runs again with the total from the first pass. If the second pass gives a different page count, it runs once more; after the third pass the engine accepts the result and emits warning `SR4020` (Crystal has the same fixed-point issue).

**As built (WP8)** in `Layout/LayoutPhase`: when a condition of the report or a subreport uses `TotalPageCount`, each pass is a fresh paginator; the first evaluates `TotalPageCount` as 0, each further one with the totals per page of the pass before. The layout has settled when a pass gives the totals it was run with; the diagnostics of the last pass are kept. Crystal reaches the same fixed point in **w14** (a section suppressed when `TotalPageCount > 1`: two pages, the section never printed).

### 8.5 Spanning lines and boxes (Q11)

Elements with `toSection` are recorded with their start position during pagination. When the target section is placed, the element is emitted with the final coordinates; if a page break lies in between, it is drawn to the bottom of the body on the first page and from the top of the body on the following pages, as in Crystal.

**As built (WP8):** a span starts when its section is placed and ends at the next instance of the target section on the same row set. **When that instance does not print (blank or suppressed), the span ends directly below the last printed section, without the end offset; with a page break waiting, it ends at the bottom of the body (WP32, cases `sp_*`).** A span that starts in a hidden blank section is drawn from that section's place, without the start offset (`bl_details2`). A box is **closed on every page** it covers (**w11**, Crystal's "close at page break"); a line is one segment per page. Spans from the page header end at the page footer of the same page. The segments are drawn under the body's content. A spanning line or box inside a subreport is SR1901 (not in the host reports); a span whose target never prints ends at the bottom of the body.

---

## 9. Page Model and renderers

The Page Model is the contract between layout and all outputs. It is specified in **Appendix A** and versioned independently (`pageModelVersion`).

### 9.1 PDF (SimpleReports.Pdf)

- `PdfRenderer.Render(PageModel, Stream, PdfOptions)`. Draws each primitive at its position; unkerned text lines are written as one show-text operation at the exact x from the Page Model, and lines with non-zero TrueType `kern` pairs are split only at those kern boundaries using `Fonts/FontMetrics` (Core) so every kerned glyph lands at its exact Page Model x. No line breaking or wrapping in this package.
- Fonts (**AD15**): PDFsharp 6 reads its font resolver from the static `GlobalFontSettings.FontResolver`, which can be set only once per process.
  - The Pdf package sets one **content-addressed** resolver on first use, thread-safely. It holds no configuration: it is a registry of font files keyed by their content hash (the hash in the Page Model's font table).
  - Each render registers the files its Page Model references; registering a file twice is harmless. Engines with different font folders therefore coexist.
  - **WP6:** a face of a font collection (Page Model `index`) is registered as a single font extracted from the collection.
  - **WP9:** PDFsharp keeps one font per **full name** (name ID 4) in a process and fails on a second font with the same full name but other bytes: another version of a font in another engine's folder, or a TTC face also installed as a TTF (found in WP6; WP9 showed that only name ID 4 counts). The resolver registers such a font as a copy whose full name carries the first eight hex digits of its key (`Liberation Sans 1a2b3c4d`), so each file is drawn with its own glyphs (T-PDF-04). Only the second and later fonts of a name are renamed, so the usual case, one font folder per process, keeps the fonts' own names. Which of two same-named fonts keeps its name depends on which one a process registered first; glyphs and positions do not.
  - This is the one documented exception to "no static mutable state" (Q28). Hosts must not set their own PDFsharp resolver; if a foreign one is set, rendering fails with SR5020. The check runs on every render, so a resolver another component sets later is found too.
  - Fonts are subset-embedded.
- **AD23 – PDFsharp 6.2.4, pinned, plus a post-save layer.** PDFsharp 6.5.0 and later are AGPL-3.0-only; 6.2.4 is the last MIT version and stays pinned (`Directory.Packages.props`; no updates). If a fix is ever needed, the 6.2.4 source is vendored (MIT allows it). Checks K1 and K1b showed what PDFsharp cannot do through its API; a small **post-save layer** (`PdfPostProcessor`) in `SimpleReports.Pdf` does it on the saved bytes:
  - **Determinism (G5):** random font subset tags become `SRAAAA`, `SRAAAB`, … in order of appearance; the random XMP UUIDs become UUIDs derived from a hash of the file; the trailer comment naming the runtime becomes a fixed comment. All are same-length replacements in uncompressed parts, so the xref stays valid. The UUIDs derive from the Page Model hash, not from the file: the compressed bytes differ between the net48 and net8 builds (AD24), and a file hash would carry that difference into the XMP (found in S4). Dates are written as strings from `RenderRequest.Now` (PdfDate would add the machine's UTC offset), and the document `/ID` comes from a hash of the Page Model.
  - **PDF/A-3b & Own XMP (AD47, WP28):** PDFsharp always replaces `/Metadata` with its own template during `Save`. When `Conformance == PdfConformance.PdfA3b` (or attachments are present), the post-save layer runs `MakeDeterministic(bytes, contentHash)` with `contentHash` seeded from the Page Model JSON **plus** ordered attachments and `FacturXMetadata`, and appends a standard **PDF incremental update** (`PdfPostProcessor.AppendXmpUpdate`) containing an uncompressed UTF-8 XMP stream (`pdfaid:part = 3`, `pdfaid:conformance = B`, `dc:title`, optional `dc:creator`, `xmp:CreatorTool`, `xmp:CreateDate`, `xmp:ModifyDate`, `pdf:Producer` matching `/Info`, deterministic `xmpMM:DocumentID`/`InstanceID`, and the Factur-X 1.0 `pdfaExtension:schemas` + `fx:*` properties when `FacturX != null`) and a new catalog revision pointing `/Metadata` to it. K1b showed that this passes veraPDF PDF/A-3b with an embedded `factur-x.xml`. `PdfConformance.Standard` without attachments keeps the existing byte-identical code path untouched.
  - Both steps depend on PDFsharp 6.2.4's exact output. Tests fail if that output changes (T-PDF-05). Fallbacks, in this order: vendored 6.2.4 with the needed changes; an own PDF writer (risk RK6).
- **PDF/A-3b container & options (AD47, WP28, [einvoice_spec.md](einvoice_spec.md)):**
  - Public VB.NET-friendly types in `SimpleReports.Pdf`: `PdfConformance` (`Standard`, `PdfA3b`), `PdfAttachmentRelationship` (`Alternative`, `Data`, `Source`, `Supplement`, `Unspecified`), `PdfAttachment` (`FileName`, `Content`, `MimeType`, `Relationship`, `Description`), `FacturXMetadata` (`FileName`, `ConformanceLevel`, `Version`), and extended `PdfOptions` (existing `PdfOptions(DateTime creationDate)` plus parameterless `PdfOptions()`, `TimeSpan? UtcOffset`, `Author`, `Conformance`, `Attachments`, `FacturX`, and static factories `ForFacturX([DateTime creationDate,] string xmlPath | byte[] xmlBytes, string? conformanceLevel = null)`).
  - **Timestamps (EI-Q12):** In PDF/A-3b mode, `CreationDate` is formatted deterministically as UTC (`Z`: `D:yyyyMMddHHmmssZ` in `/Info` & `/Params /ModDate`, `yyyy-MM-ddTHH:mm:ssZ` in XMP) by default, or with an explicit caller-supplied `UtcOffset` (`±14h`); never reads `TimeZoneInfo.Local`.
  - **`ForFacturX` inspection (EI-Q12):** Parses the XML with `DtdProcessing.Prohibit` / `XmlResolver = null`, verifies the `CrossIndustryInvoice` root in `urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100` (`SR5053`), and maps `ram:GuidelineSpecifiedDocumentContextParameter/ram:ID` to auto-detect `conformanceLevel` when `null` or cross-check an explicit level (`SR5054`). All `PdfOptions` fields are validated upfront (`SR5050`–`SR5055`) before writing any bytes.
  - **sRGB OutputIntent (EI-Q1):** Bundles the CC0 1.0 / public-domain sRGB v2 ICC profile `sRGB-v2-micro.icc` (456 bytes, `saucecontrol/Compact-ICC-Profiles`, attribution in `THIRD-PARTY-NOTICES.md`) as an embedded resource and writes `/OutputIntents` with `/S /GTS_PDFA1`, `/OutputConditionIdentifier (sRGB)`, `/Info (sRGB)` and `/N 3`.
  - **PNG alpha & image handling (EI-Q11, [checks/WP28_pdfa3.md](checks/WP28_pdfa3.md)):** In PDF/A-3b mode, emits `/Group << /Type /Group /S /Transparency /CS /DeviceRGB >>` on every page and sets `image.Interpolate = false` on all images (ISO 19005-3 clause `6.2.8-3`), verified against veraPDF `3b` for RGBA PNG, RGB PNG, JPEG, and BMP.
  - **Embedded files & `/AF`:** Each `PdfAttachment` is written as an `/EmbeddedFile` stream (`/Subtype` MIME name, `/Params << /Size N /ModDate (...) >>`) and `/Filespec` (`/F`, `/UF`, `/Desc`, `/EF`, `/AFRelationship`), registered in both `/Names /EmbeddedFiles` (sorted by filename per PDF spec §7.9.6) and the catalog `/AF` array (caller order).
- **AD24 – Comparing the net48 and net10 builds.** PDFsharp's Deflate output differs between the two builds (K1); everything else is identical. Byte identity is required **within** each runtime (T-DET-01). Between the runtimes, PDFs are compared after decompressing all streams (T-DET-02).
- Checked in phase 0 (K1): fonts embedded and subset, PdfPig reads every text line at its exact position, PNG/JPEG/BMP images, the content-addressed resolver with two font folders in parallel, byte-identical output across runs, processes and parallel renders.

### 9.2 GDI+ (SimpleReports.WinForms)

- `PageModelPrintDocument : PrintDocument` draws one Page Model page per `PrintPage` event. Coordinates are converted from pt to 1/100 inch (`PageUnit = Point` where possible); `HardMarginX/Y` are subtracted (§6 of the spec).
- Text (**AD16, revised after K3**):
  - **G1 – drawing:** text is drawn with **GDI `ExtTextOutW`** on the device context of the print or preview `Graphics` (`GetHdc`/`ReleaseHdc` around each text batch):
    - each glyph gets its advance from the Page Model (`lpDx` in device pixels, rounded cumulatively so the error never exceeds half a pixel);
    - `TA_BASELINE` places the text exactly on the Page Model baseline, and `PHYSICALOFFSETX/Y` compensates the printer's hard margins;
    - K3 measured every glyph within 0.17 pt at 600 dpi, as real text (150/150 lines).
  - **G2 – fonts:** the Page Model's font files are loaded **process-privately** with `AddFontResourceEx(FR_PRIVATE)` and selected with `CreateFontW` (face name, weight, italic). The printer driver embeds them, so nothing needs to be installed.
    - Loading is process-wide and content-addressed like the PDFsharp resolver (AD15): each file is added once, keyed by its hash, and never removed while the process runs. This is the second documented exception to "no static mutable state".
    - After selecting a font, the renderer checks that the selected face is the Page Model's file (size and checksum from `GetFontData`); a mismatch is error SR5030.
  - **G3 – preview:** `ShowPreview()` uses the same drawing code through `PrintPreviewDialog`/`PreviewPrintController`, so preview and printout are one code path (K3 rendered the GDI text path through the preview metafile correctly). Fallback if WP10 finds problems: GDI+ `DrawString` with `AntiAlias`, `GenericTypographic` and **one `PrivateFontCollection` per font file**, which is exact on screen (K3 finding 4).
    - **As built after M-02:** the fallback is used. GDI text replayed from the 600 dpi preview metafile at screen size was hinted per glyph and snapped to screen pixels: jagged letters and uneven gaps ("Rech nung"). The preview now draws each line as **glyph outlines** (`GraphicsPath.AddString` per glyph, `GenericTypographic`, filled anti-aliased) from a `PrivateFontCollection` of the font's own file. Outlines rather than `DrawString`, because a metafile stores a GDI+ text record with the family name only, and replaying it would need the font installed. Every other item is drawn by the same code for both outputs.
  - **G4 – never:**
    - GDI+ `DrawString` with a `PrivateFontCollection` on a printer: GDI+ sends such text as bitmaps (K3 finding 1);
    - one `PrivateFontCollection` for several files: GDI+ picks the wrong face (K3 finding 4);
    - GDI+ `DrawString` with installed fonts for printing: the driver repositions the glyphs, and line ends drift by up to 3.1 pt (K3 finding 2).
  - Justified lines arrive as one item per word (AD17). Text is never wrapped or re-measured by the renderer.
- Lines, boxes and images are drawn with GDI+ (vector output). For hard-margin compensation they use the **exact device offset** (`GetDeviceCaps(PHYSICALOFFSETX/Y)` in device pixels), the same value as the text path, **not** `PageSettings.HardMarginX/Y`. GDI+ rounds the latter to 1/100 inch; on the hosts' printer it gives 5.84/4.06 mm instead of 6.01/4.23 mm, so lines would be 0.17 mm off relative to the text (found in M-01).
- `Print(printerName, copies, collate, duplex)`: checks `PrinterSettings.IsValid`, uses `StandardPrintController` (no progress dialog).
- `ShowPreview(owner)`: `PrintPreviewDialog` with an added "Save as PDF" toolbar button that calls `PdfRenderer` on the same Page Model.

**As built (WP10).** `SimpleReports.WinForms` (net48, net10.0-windows; references Core and Pdf; banned-API list applied):
- `GdiPageRenderer` (internal) draws one page in item order, text as GDI text (`TextDrawing.Gdi`, printers), direct ClearType GDI (`TextDrawing.ClearType`, screen preview bitmap, B7), or glyph outlines (`TextDrawing.Outlines`, metafile preview, G3 as built). For 600 dpi printer GDI text, each run of consecutive text items is one `GetHdc`/`ReleaseHdc` batch (`SaveDC`/`RestoreDC`, `TA_BASELINE`, transparent background) with per-glyph `lpDx` advances from `Fonts/FontMetrics` (Core, including kerning) so a line ends within half a pixel of x + width; for low-DPI screen `TextDrawing.ClearType` preview, `lpDx` is omitted (`null`) so GDI uses natural hinted spacing without 1–2 px quantization gaps. Everything else is drawn with GDI+ in pt (`PageUnit = Point`), moved by the same device offset. Underline and strike-through are the GDI font's own; a clip is `ETO_CLIPPED`. The GDI font's em height is the size in device pixels, rounded.
- `DeviceSpace`: resolution and origin offset in device pixels. A printer page uses `LOGPIXELSX/Y` and `PHYSICALOFFSETX/Y` of its device context. A preview page (`PrintController.IsPreview`) has offset 0: `PreviewPrintController` records each page into a metafile whose origin is the paper corner, while a printer's origin is its printable area.
- `GdiFonts` (G2): `AddFontResourceEx(FR_PRIVATE)` once per file hash, never removed; a file Windows cannot load is SR5030. `Verify` selects every font of the Page Model (face name, weight 400 or 700, italic, `OUT_TT_ONLY_PRECIS`) into a memory DC and compares the SHA-256 of the data GDI returns (`GetFontData` with `'ttcf'` for a collection, else the whole font) with the Page Model's hash.
- `PageModelPrintDocument : PrintDocument` (public): fonts verified in `OnBeginPrint`, before the device context exists; paper per page in `OnQueryPageSettings` (a paper of the printer within 1 mm of the page's portrait size, else a custom size; landscape when the page is wider than high; no margins); a page range from the print dialog is honoured.
- `PageModelPrinter` (public): `Print(model, printer, copies, collate, duplex)` (duplex long edge, else simplex; SR5001 for an invalid printer and for `InvalidPrinterException` or `Win32Exception` during the job), `CheckPrinter`, `PrintWithDialog` (`PrintDialog` with page range, `UseEXDialog`), `ShowPreview(model, pdfOptions, allowPrint, owner, culture)`, and (WP19) `ShowPreview(model, pdfOptions, printerName, owner, culture)`. Dialogs run on the calling thread when it is STA (every WinForms host), otherwise on an STA thread of their own. Without an owner they belong to the thread's active window (a host's form); without one (a console program, a worker thread) to an invisible topmost window in the middle of the screen, so they open in front (found in M-02: the print dialog opened behind the console).
- `PageModelPreviewDialog : PrintPreviewDialog` (public): anti-aliased; the built-in print button is hidden and, with `allowPrint`, replaced by one that opens the print dialog, or with a printer name by one that prints one copy there without a dialog (its text then has no "…"; the printer is checked when it is used); "Save as PDF…" writes `PdfRenderer`'s bytes for the `PdfOptions` the facade passes (the request's print time, or `PreviewOptions.PdfOptions` when set, AD47 / EI-Q10), so the file equals `RenderPdf`'s byte for byte including PDF/A-3b and embedded attachments (`T-GDI-04`). `PreviewOptions` exposes an optional `PdfOptions? PdfOptions { get; set; }` (copied by `Clone()`). The added toolbar texts are German for a German report culture, else English; the dialog's own texts follow the .NET language pack.
- Outline text (preview): each glyph is added at x plus the advances before it, its em box's top at the baseline minus the cell ascent; underline and strike-through are rectangles at the corpus fonts' positions (0.106 and −0.259 em, 0.073 and 0.049 em thick); clips are GDI+ clips.
- Preview on screen: the preview control scales each page's metafile by its reference printer's size in millimetres, which GDI reports as whole millimetres. On a printer whose resolution does not divide evenly into that size, the preview is up to 0.25 % wider or narrower (text and graphics together). The printout is not affected.

### 9.3 JSON dump

`sr dump-layout` writes the Page Model as JSON (Appendix A). Golden tests compare it textually. It is a dev and test artifact, not a supported product output.

**Reader (WP9).** `PageModelJsonReader.Read(json[, folders])` and `ReadFile(path, folders)` read the JSON back into a `PageModelDocument`; `Write(Read(json))` gives the same text, so the PDF and GDI renderers can draw a dumped or golden layout without the report or its data (T-PDF-01 draws every golden file this way).
- Font and image files are named by bare file name and content hash. With folders (for `ReadFile`, the JSON file's own folder first), each is looked up in order and must have the listed hash; otherwise **SR5012**, for all files at once. Without folders, the entries keep the bare names (inspection, comparison).
- Another major version is SR5010. Any other problem is **SR5011** with the place in the document (`pages[2].items[5].x must be a number`): invalid JSON (AD5), missing or wrong-typed properties, an unknown font or image id, a color that is not `#RRGGBB[AA]`, a style or fit value outside the contract, a file name with a path, rotated text.
- Unknown properties and primitives are errors in a document of this or an earlier minor version (typos are found) and are skipped in a document of a later minor version (A.4).

---

## 10. Host API (facade)

```csharp
public sealed class ReportEngine                     // thread-safe, one per application
{
    public ReportEngine(IDataProvider dataProvider);             // VB: New ReportEngine(connection), AD10
    public ReportEngine(IDataProvider dataProvider, ReportEngineOptions options);
    public ReportEngine(ReportEngineOptions options);             // no database: SetData only
    public Report Load(string path);
    public ValidationResult Validate(string path);
}

public sealed class Report                           // one thread at a time
{   // as built in WP11, WP10 and WP26
    public ReportParameter[] Parameters { get; }                 // AD45 (WP26.1): Name, Type, HasDefault
    public void SetParameter(string name, object value);
    public void SetParameter(int index, object value);           // H5
    public void SetParameterFromText(int index, string text);    // AD45 (WP26.1): per declared Type, rules below
    public string RecordSelection { get; set; }                  // H4; "" = none; null = report's own
    public bool HasTable(string name);                           // AD45 (WP26.1): main report or any subreport
    public void ReplaceTable(string oldName, string newName);    // H6
    public void SetData(DataTable table);                        // AD3; AD34: also TableName = alias with plain column names
    public void SetSubreportData(string subreport, DataTable table);
    public void SetData(RowSource rows);                         // WP11: objects, JSON, CSV, a data reader
    public void SetSubreportData(string subreport, RowSource rows);
    public CultureInfo Culture { get; set; }                     // default: CurrentCulture (Q26)
    public DateTime? Now { get; set; }                           // PrintDate override (C4)
    public int RowCount { get; }                                 // runs the data phase once, cached (H8)
    public void RenderPdf(string path);                          // AD46 (WP26.3): SR5003 when suppressIfNoRecords yields 0 pages
    public void RenderPdf(Stream stream);
    public void RenderPdf(string path, PdfOptions options);      // AD47 (WP28): PDF/A-3b, /AF attachments; CreationDate == default → _preparedNow
    public void RenderPdf(Stream stream, PdfOptions options);
    public PdfResult TryRenderPdf(string path);                  // Q28, never throws for report errors; + Stream overload
    public PdfResult TryRenderPdf(string path, PdfOptions options);   // AD47 (WP28); + Stream overload
    public PdfResult TryRenderPdf(Stream stream, PdfOptions options);
    public void Print(string printerName);                       // one copy, one side, no dialog; SR5001 for an invalid printer
    public void Print(string printerName, int copies, bool collate, bool duplex);
    public void Print();                                         // AD34: Windows print dialog, like the Crystal viewer's print button
    public void ShowPreview();                                   // modal; print button opens the print dialog; "Save as PDF"
    public void ShowPreview(bool allowPrint);                    // AD34: print button shown or hidden
    public void ShowPreview(IWin32Window owner);
    public void ShowPreview(IWin32Window owner, bool allowPrint);
    public void ShowPreview(IWin32Window owner, string printerName); // WP19: the print button prints there without a dialog
    public Diagnostic[] Diagnostics { get; }                     // diagnostics of the last call (AD21)
}
```

- `ReportEngine` and `Report` are thin wrappers over Core's `ReportProcessor` (AD14). Everything except the outputs and the VB-friendly overloads lives in Core.
- `Print` and `ShowPreview` lay out the current request (the shared `PreparedReport`) and hand the Page Model to `SimpleReports.WinForms`. `Print(printerName…)` checks the printer first, so a wrong name is SR5001 without reading data. The facade's package carries the Windows Forms reference (`frameworkAssemblies` on net48, the WindowsDesktop framework on net10.0-windows), because callers of `ShowPreview` resolve the `IWin32Window` overload.
- **`PdfOptions` overloads and `CreationDate` resolution (AD47, WP28, EI-P3):** `RenderPdf` and `TryRenderPdf` accept `SimpleReports.Pdf.PdfOptions` (for PDF/A-3b conformance, `/AF` attachments, and Factur-X metadata). When `options.CreationDate == default` (e.g. from parameterless `new PdfOptions()`, no-`DateTime` `PdfOptions.ForFacturX(...)`, or `ZugFerdWriter.ToPdfOptions(invoice)`), `Report` clones the options with `_preparedNow` automatically; `PdfRenderer.Render` itself still never reads `DateTime.Now`. `ShowPreview(owner, PreviewOptions)` resolves `options.PdfOptions` the same way so "Save as PDF…" matches `RenderPdf` byte for byte (`T-GDI-04`). Invalid `PdfOptions` fail fast with `SR5050`–`SR5055` before touching the output file or stream. `AD46` 0-page behavior applies unchanged with `PdfOptions`.
- **No pages (AD46, WP26.3).** `<Options suppressIfNoRecords="true"/>` and no rows in the main report give a Page Model with 0 pages, also when a subreport would have rows; the subreport part is not measured (no host report has the case, [checks/WP26_templates.md](checks/WP26_templates.md)).
  - `Print` spools nothing and, with a printer name, still checks the printer (SR5001). `Print()` shows no dialog.
  - `ShowPreview` shows the notice "no records" in the report culture; the print button and "Save as PDF" are disabled.
  - `TryRenderPdf` succeeds with `RowCount = 0`, `PageCount = 0`; `RenderPdf` and `PdfRenderer` raise **SR5003**. With a path, both **delete an existing file there**, so that no older PDF is taken for this result (SR5002 when it cannot be deleted); a stream gets no bytes.
  - The Page Model JSON holds an empty page list and is read back; `sr` see §13.1.
- **`SetParameterFromText` (AD45, WP26.1)** replaces the hosts' guessing (`Date`, then `Integer`, then `String`). An index outside the parameters is an `ArgumentOutOfRangeException` at once. The text is kept and converted by the next call, with the `Report.Culture` of that call; a text that does not convert is **SR1105** there, so `TryRenderPdf` does not throw. Only the culture's name is used (`new CultureInfo(name, false)`), never the user's settings on the PC. Blanks around the text are ignored except for `String`.

  | Declared type | Accepted text |
  |---|---|
  | any | `Nothing`, empty or only blanks: **no value is set**, and a value set before stays; the default applies, or SR1108. The hosts skip empty texts today |
  | String | the text unchanged: leading zeros and blanks stay, dates and numbers are not recognised |
  | Number, Currency | sign, digits, the culture's decimal separator; its group separator only between full groups of three (`1.234,5` in de-DE; `12.50` is an error, not 1250) |
  | Date, DateTime | the culture's order of day, month and year with its separator, one- or two-digit day and month, or `yyyy-MM-dd`; optionally followed by a time. Date drops the time. A two-digit year is 2000–2049 for `00`–`49`, else 1950–1999, whatever Windows is set to |
  | Time | `H:mm` or `H:mm:ss` |
  | Boolean | `True`, `False`, `Wahr`, `Falsch`, `1`, `0`, `-1` (VB's True), in any case |

  Differences from the hosts' guessing: a number is no longer rounded to an integer, a String parameter keeps `01067` as it is, and a text like `12.5` is never a date for a Number parameter.
- `Report.Diagnostics` (**AD21**) holds all warnings and errors of the last `RowCount`, render, print or preview call, so hosts can log them; right after `Load` it holds the load's warnings. `TryRenderPdf` returns the same list in its `PdfResult` (`Succeeded`, `RowCount`, `PageCount`, `Diagnostics`, `ErrorMessage`); an output file that cannot be written is SR5002 there instead of an exception.
- `ReportEngineOptions` (immutable, as built): font folders, whether the Windows fonts folder follows them, row limit, definition cache size. Images resolve against the report's folder (SR4010); the command timeout is on the connection (`ReportConnection.WithCommandTimeout`).
- `RowCount` and the render methods share the materialized data of one `Report` instance (a `PreparedReport`, §3.1): the data is read once, and a render after `RowCount` reuses it, including the print time taken when it was read. Changing parameters, selection, table replacements, host data, `Culture` or `Now` invalidates it.
- Data sources: `SetData` replaces the engine's provider for the main report only; a subreport reads its `SetSubreportData` rows, else the engine's provider, never the main report's host rows. An engine created without a provider (`ReportEngine(options)`) needs host rows for every report and subreport that reads fields; otherwise the render fails with **SR3004**, naming the subreport.
- `Load` throws `ReportException` for an invalid file; `ReportEngine.Validate(path)` returns everything `sr validate` reports, without throwing. Setters throw `ArgumentException` for a parameter, table or subreport the report does not have (programming errors, not report errors).
- The host's `"-"` convention for clearing the selection is mapped in the host helper module, not in the API (spec §17).
- All public types avoid generics, `ref struct`s, optional-parameter-only overloads and extension methods, so VB callers need nothing special (§5.1).

---

## 11. Diagnostics

- `Diagnostic` = code, severity (error, warning, info), location (file, line, column), message, optional suggestion (the name the author probably meant, e.g. `{inv.Amount}`). JSON output via `sr … --format json` (C2), described by a JSON schema that `sr schema diagnostics` prints.
- All codes, with a one-line description each, are in `Diagnostics/DiagnosticCodes`; a test fails when the engine emits a code that is not listed.
- `ReportException` carries `ImmutableArray<Diagnostic>`; the message is the first error.
- Code ranges (stable, never reused):

| Range | Area | Examples |
|---|---|---|
| SR1xxx | Definition, XSD, references, layout rules, capabilities | SR1001 schema violation, SR1003 DTD, SR1004 file too large, SR1020 duplicate name, SR1027 subreport inside a subreport, SR1101 unknown field (with suggestion), SR1201 element outside its section, SR1202 overlap, SR1901 not supported by this engine version yet |
| SR2xxx | Formulas | SR2001 syntax error, SR2101 type mismatch, SR2104 data-phase formula uses a later value, SR2201 untranslated formula, SR2501 runtime error |
| SR3xxx | Data | SR3001 database error (server, database, kind of error), SR3004 no data source (engine without provider, no host rows), SR3010 row limit exceeded, SR3020 host data without a column, SR3021 value does not convert, SR3022 malformed JSON/CSV, SR3023 column type does not fit the field type, SR3024 CSV file missing or unreadable, SR3025 CSV file without a column, SR3101 invalid identifier |
| SR4xxx | Layout, fonts, images | SR4001 font fallback, SR4002 font not found, SR4003 character not in the font, SR4010 image outside base folder, SR4011 image missing or not BMP/JPEG/PNG, SR4020 page count not stable, SR4030 keepTogether element taller than the page body |
| SR5xxx | Output, printing | SR5001 printer not valid, SR5002 output file cannot be written, SR5003 no pages to write (`suppressIfNoRecords` on zero rows, AD46), SR5010 unknown Page Model major version, SR5011 invalid Page Model JSON, SR5012 font or image file of a Page Model JSON not found or changed, SR5013 image damaged or not supported in a PDF (own PDF writer, WP31), SR5020 foreign PDFsharp font resolver set, SR5030 printer font does not match the Page Model's font file, SR5040 reference PDF of `sr diff` not readable; **SR5050–SR5059** reserved for PDF/A-3b & attachment errors (`SimpleReports.Pdf`, AD47: invalid attachment name/content/MIME, malformed Factur-X XML, profile mismatch, conflicting `PdfOptions`) |
| SR6xxx | Electronic invoices (`SimpleReports.ZugFerd`) | **SR6001–SR6099** reserved in `SimpleReports.Core/Diagnostics/DiagnosticCodes.cs` (AD48, EI-P1, automatically documented in `doc/reference.md`) for ZUGFeRD / EN 16931 / XRechnung 3.0 validation errors (mandatory header/party/line fields, XRechnung CIUS rules, VAT exemption reasons, payment means, arithmetic `BR-CO-10`…`BR-CO-16`, visual vs. XML total mismatch) |
| SR9xxx | Internal errors | SR9000 unexpected exception (bug) |

Suggestions for unknown names use Damerau–Levenshtein over the names in scope.

---

## 12. Cross-cutting

- **Threading (Q28).** `ReportEngine` holds only immutable state plus a `ConcurrentDictionary` cache of `ReportDefinition` keyed by full path, last-write time and length (AD9); definitions are immutable and shared by every `Report` and thread. T-API-03 renders all samples on 8 threads through one engine. `Report` holds mutable request state and is documented as single-threaded. Font metrics and image caches are immutable after insertion. The only process-wide state is content-addressed font registration: PDFsharp's font resolver (AD15) and the process-private GDI fonts for printing (AD16, G2).
- **Cancellation.** Internally every phase takes a `CancellationToken`; the public synchronous API passes `None`. An async API can be added later without restructuring.
- **Culture and time.** `RenderRequest` carries `CultureInfo` and `Now`. No code reads `CultureInfo.CurrentCulture` or `DateTime.Now` below the facade; an analyzer rule (banned API list) enforces this. All net8+ executables we own (CLI, Compare, test projects) run with `System.Globalization.UseNls=true` (**AD18**). They then use the same Windows culture data (NLS) as the net48 hosts and as Crystal, so number and date formats and string order are identical (confirmed by K9 for net8 and net10). The documentation advises future net8 hosts to do the same.
- **AD29 – Doubles are formatted through `decimal` (K9).** `double.ToString` gives different text on net48 and net8+ (15 significant digits and half away from zero vs. the exact binary value and half to even; `-0`; shortest round-trip for `G`). Formatting never calls it: a `double` is converted with `(decimal)d` (15 significant digits on every runtime) and formatted as `decimal`, which is identical on all runtimes and equals net48's `double` output. NaN, ±∞ and values outside the `decimal` range get a fixed text (Crystal's behaviour from K8). The banned-API list includes `double.ToString`/`float.ToString` and interpolation of floating-point values in Core.
- **AD30 – No runtime Unicode tables in output paths (K9).** `char.GetUnicodeCategory` differs for about 500 BMP characters between net48 and net8+ (e.g. U+00AD soft hyphen). Line breaking and string functions use explicit character sets, not `char.GetUnicodeCategory` or the `char.Is…` methods derived from it; `char.IsWhiteSpace` and invariant casing are identical and allowed. String functions handle empty source and search strings before calling `CompareInfo`.
- **Security (§9).** XML without DTD/XXE; formulas have no I/O functions; image paths are resolved with `Path.GetFullPath` and must lie under the image base folder; SQL identifiers validated and quoted; values only as parameters; size limits for XML input and images.
- **Architecture tests.** A test asserts the assembly reference graph (§2) and the Core module dependencies (§3) through namespace checks, plus the banned-API list.

---

## 13. Dev tooling

### 13.1 CLI (`sr`)

`validate`, `render` (`--png`, `--overlay`, dev only), `dump-layout`, `schema`, `functions`, `diff`. **Built in WP2:** `validate <files> [--format text|json] [--culture] [--fonts]` (defaults: the report's culture, else de-DE; the Windows fonts folder) and `schema [report|diagnostics]`; the assembly is `sr` on net10.0. **Built in WP3:** `functions [<name>…] [--format text|json]` prints the function library with signatures, descriptions and examples, the special fields, operators and syntax (C5). **Built in WP9:** `dump-layout <report.xml> [--data file.json|csv] [--subreport-data name=file]… [--param name=value]… [--culture] [--now] [--fonts]… [--out file] [--format text|json]`: renders with file data (default: `<name>.data.json|csv` and `<name>.<subreport>.json|csv` next to `<name>.report.xml`) and writes the Page Model JSON to `--out` or standard output; diagnostics go to standard output with `--out`, else to standard error; a report that reads data without a data file is SR3004. **Built in WP16:** `reference [--out file]` prints `doc/reference.md` (C5), generated from the code: the usage text, every element and attribute of the XSD in document order with its documentation (element kinds of one XSD type, the sections, under one heading), the value types, the formula language from `FormulaLanguage` and the diagnostic codes from `DiagnosticCodes.Descriptions`; a test keeps the committed file equal to it. **Built in WP12:** `render <report.xml> [--out file.pdf] [--png] [--overlay] [--dpi n] [--pages 1-3,7]` with the data and render options of `dump-layout`: the PDF through `PdfRenderer` (default `<name>.pdf` next to the report); `--png` writes `<pdf name>-<page>.png`, `--overlay` `<pdf name>-<page>.overlay.png`, both rasterized from the PDF by PDFium (package PDFtoImage with SkiaSharp, referenced by the CLI only, so the product never depends on them, spec §8.3); images of pages a new render no longer has are deleted. The overlay draws the box and name of every element (magenta, name at its top left) and section (dashed blue, name in the margin) from `Page.Frames`: with `RenderRequest.ElementFrames` the block builder adds a frame prim to each element's piece or flow decoration and the paginator one per placed section fragment, so a split element or section has a frame per page; frames never become page items, so the Page Model and the PDF are the same with or without them (a test over the golden reports). Data of the main report, first match wins: `--data`; the database (`--server`/`--database`, Windows authentication, `SR_SERVER`/`SR_DATABASE` fill the one not given); `<name>.data.json|csv`; the report's `<SampleData>` (C8: JSON or CSV text in the report or a subreport, checked on load: SR3022 malformed, SR3021 a value that does not convert, SR1028 a column that is no declared field; host applications never read it); a subreport likewise with `--subreport-data` and `<name>.<subreport>.json|csv`. `--format json` adds `outputs` (the files written). **Built in WP14:** `diff <reference.pdf> <ours> [--out folder]` and `diff --batch <folder>`, with `--dpi`, `--no-pixels`, `--fonts`, `--images` (§13.3); `<ours>` is a Page Model (`.json`), a report (`.xml`, with the data and render options of `render`) or a PDF of ours with `<name>.pagemodel.json` next to it. It exits with 1 when a comparison fails; an unreadable reference is SR5040; `--format json` adds `comparisons` (name, result, summary). **Built in WP26.1:** `--select <formula>` (`""` clears a built-in selection, matching host `"-"`), repeatable `--replace <old>=<new>` (H6, a table the report does not read is a usage error) and `--coverage` on `render`, `dump-layout` and `diff`: every conditional formula and every conjunct of the record selections (split at the top-level `and`) with how often it was true, false and null, as text or `coverage` in `--format json`. A condition counts once per row set and record (once per page as well when it uses page numbers; the last layout pass only), a color formula counts as true when it gives a color, and the conjuncts are counted on every fetched row; a conjunct the provider applied is counted on a second read without the filters (a note when that read fails, e.g. at the row limit). `sr samples [--out folder]` writes the feature samples embedded in `sr`, keeping files that are there with other content (exit 1). **Built in WP26.3 (AD46):** for a report without pages `render` writes no PDF and no images, deletes those of an earlier run, says so and exits with 0 (`--format json`: empty `outputs`); `dump-layout` writes the 0-page Page Model; `diff` compares it with `crystal.empty.json` (level 1 passes with 0 against 0 pages, no pixel level), and 0 pages against a PDF fail level 1. **Planned in WP28 (AD47):** `sr render` adds `--pdfa3` (PDF/A-3b conformance), repeatable `--attach <file>` (infers MIME type for `.xml`/`.csv`/`.txt`/`.json`, else `application/octet-stream`), `--facturx <xmlFile>` (enables PDF/A-3b and configures `PdfOptions.ForFacturX`), and `--facturx-profile <level>`. Common options: `--data file.json|csv`, `--param name=value`, `--select formula`, `--replace old=new`, `--culture`, `--now`, `--server`/`--database` (or `SR_SERVER`/`SR_DATABASE`), `--format text|json`. Exit codes: 0 ok, 1 report errors, 2 usage error, 3 internal error. The CLI runs reports through Core's `ReportProcessor` (AD14) and uses NLS culture data (AD18).

### 13.2 CrystalBridge

A .NET Framework 4.8 console app (built x64; x86 build for the 32-bit runtime if needed). Commands: `inventory` (from the prototype in `tools/inventory/`), `extract`, `render` (**AD27**: Crystal's print path, `PrintToPrinter`, to the fixed 600 dpi printer "Microsoft Print to PDF" with `PrintToFile`; not `ExportToDisk`, which draws fonts too small, K2), `export-data`, `eval-formulas` (for the conformance suite: generates a one-line report per formula through RAS and exports the result text).

- **Extractor** maps `ReportDefinition` sections and objects (twips → pt), `DataDefinition` (formulas, groups, sorts, parameters, summaries, running totals, selection), RAS condition formulas **by index**, and tables/links/fields into `<Data>`. It validates the result through Core directly and writes `report.conversion.json`.
- **`eval-formulas` (K5):**
  1. load SAP's blank item template;
  2. `DatabaseController.AddDataSource(DataSetConverter.Convert(dataSet))` with the case inputs;
  3. one formula field (`FormulaFieldController.Add`) and one field object per case in the Details section;
  4. set the report options and the culture each case declares;
  5. export with `CharacterSeparatedValues`, which gives one column per case, formatted as Crystal displays it.

  `ReportClientDocument.New()` needs a RAS server and is not used. A DataSet `DateTime` column is a Crystal DateTime; cases needing a Date build it in the formula.
- **AD36 – Parity data read live (spec Q40, replaces AD28).** `render` runs the report live against a named database: the local test copy, or the synthetic parity database (§13.4). The tables of the main report and of every subreport are redirected to that database the way the hosts redirect them on their test systems (S3 did the same against the test copy). SimpleReports reads the same database through `ReportConnection.WithDatabase`. Binding JSON snapshots with `SetDataSource` (main report and every subreport, DataTables named like the table aliases, K6) stays for synthetic golden tests, but is not the parity path: it ignores "Convert Date-Time to Date" (K8) and skips the SQL path. There is no capture mode in the hosts.
- **Non-unique sort keys (spec Q38):** the extractor writes a warning to the conversion log when the group fields and record sort of a report do not identify a record uniquely, judged from the table's primary key and unique indexes over the sorted fields.
- Corpus and output paths come from `local/` configuration; never from the repository.

**Built in WP13** ([checks/WP13_crystalbridge.md](checks/WP13_crystalbridge.md)):
- **Two projects.** `SimpleReports.CrystalBridge.Extraction` (in the solution) holds everything that needs no Crystal runtime: reading the RAS XML dump (`ReportDump`), `Converter`, `ConversionCheck`, `FormatMapping`, `FormulaText`, `SortKeys`, `PictureMatcher`, `Inventory`, `TableSnapshot`, `ConformanceFile`; T-CB-03 tests it with synthetic RAS XML. `SimpleReports.CrystalBridge` is the net48 x64 program (`CrystalBridge.exe`), outside the solution; `build.ps1` builds it when the runtime is in the GAC.
- **`inventory [<folder>]`** dumps every report through Crystal's XML serializer and counts the features (`inventory.tsv`: feature, reports, occurrences).
- **`extract <report | folder> --out <folder>`** writes the dump, the pictures, `<name>.report.xml`, `<name>.conversion.json` and, for a folder, `summary.tsv`. `--server`/`--database` add the sort key warning (Q38): a table's row is identified when the known columns contain one of its unique keys; known are the group and sort fields, a subreport's link fields, everything linked to them (outer links only in their direction) and all columns of identified tables. Crystal's SQL (`GetSQLStatement`, ODBC sources only, 60 s limit) tells which tables Crystal leaves out (AD41); `--no-sql` skips it. **WP26.1 (IMP-5):** with `--database` the tables are redirected to it (the DSN stays the server); every parameter gets a made-up value; a linked subreport, whose link parameters take no value, is unlinked in the temporary copy after its selection was rewritten with values in place of those parameters, so that its query keeps their conditions. 15 of the 20 subreports of the six host subreport reports give their SQL; the other 5 (one subreport used by five reports) do not ("invalid field name", also without links, selection, sort or objects), but all their linked tables print fields, and Crystal never leaves out such a table, so the conversion log does not warn about them. **WP26.3 (AD46):** with `--database`, `extract` also prints each report without records (selection `1 = 2`) and writes `<Options suppressIfNoRecords="true"/>` when Crystal prints nothing.
- **`ConversionCheck`** validates the written file with the engine and repairs until nothing changes: a formula's type from the SR2101 suggestion; an unused formula that does not compile is left out; a used one is marked untranslated; a conditional formula, selection or formula attribute that does not compile moves into a named untranslated formula. Every step but the type is logged.
- **Pictures** come from a Crystal PDF export on one made-up row per table, without links and with only the sections that hold pictures; `PictureMatcher` assigns them by size and place in print order.
- **`render`** takes `--database` (tables redirected as the hosts do, checked with a connection test) or `--data` (a snapshot bound table by table), `--select`, `--param`, `--replace`, `--culture`. **WP26.3 (AD46, spec Q43, built):** when Crystal prints zero pages ("Suppress Printing If No Records"), `render` writes `<out without .pdf>.empty.json` (`{ "pages": 0 }`, so `crystal.empty.json`) in place of the PDF, and deletes that file when a later run prints.
- **`export-data`** writes every table of the report as `<name>.tables.json` for `render --data` and, with the converted report, the joined rows for `sr render` (`<name>.data.json`, `<name>.<subreport>.json`).
- **`eval-formulas <file | folder> [--write]`** runs each run of a case file in a process of its own (Crystal takes the process culture), compares with or writes the expected texts; a case may refer to other cases of its file.
- Defaults (`corpus`, `out`, `template`, `server`, `database`) come from `local/crystalbridge.json`. Exit codes: 0 ok, 1 errors or differences, 2 usage.

### 13.3 Compare

**AD35 – `sr diff <reference.pdf> <ours>` compares a Crystal PDF with our Page Model (K14).** Our runs come from the Page Model (the companion JSON of our PDF, or `sr` renders it), because a PDF alone cannot separate text objects that share a baseline (one host report has 42 such gaps). A **text run is one line of a text object**. For each run, longest first, the matcher searches the reference PDF's glyphs (PdfPig, sorted by x per baseline) within 1 line of the expected baseline for an unused glyph sequence with the same content, **whitespace removed** (the "Microsoft Print to PDF" output misplaces spaces). It reports PASS, MOVED, OTHER PAGE (found only on a neighbouring page, which separates page-break differences from content differences, S3) or MISSING, plus left-over glyphs as extra text. Each baseline is also searched in content-stream order, because an overflowing field interleaves with its neighbour when sorted by x (S3). A run with leading blanks is anchored at its first non-blank glyph (S3). Level 2 compares the **start of the first glyph** with the run's start x for every alignment: Crystal places the line start with unhinted widths, while the printed centre and right edge drift with the printer's hinting (K2, K14). Output: JSON and a self-contained HTML report. Batch mode over a folder writes a summary table.

**Built in WP14** ([checks/WP14_diff.md](checks/WP14_diff.md)): the library `tools/SimpleReports.Compare`, used by the CLI's `DiffCommand`.
- **Level 2 (`TextMatcher`)** goes over all runs in steps, longest runs first in each, so that no run takes glyphs that belong to another run in its own place:
  1. in place (2 pt, half a line), then within the tolerance (2 pt, 1 line): PASS;
  2. **line breaks (AD26):** neighbouring lines of one element that were not found are joined and followed over the reference's lines, also onto the next page. Every piece must end between words of ours and be all there is of its text on the line, so that a text is not put together from the beginnings of several records. LINE BREAK counts as present, but not as passed;
  3. runs wider than their clip: the part the clip shows is enough (the driver leaves out glyphs outside it, WP6);
  4. within 1.5 lines, then anywhere on the page: MOVED; on a page up to two away: OTHER PAGE. From here on a run must be whole words of the reference, so that a wrong number is not found inside another one;
  5. else MISSING, with the unmatched text the reference shows in its place.

  The anchor after leading blanks is measured with the run's font file (0.278 em per blank when the Page Model was read without its fonts).
- **Content** is a verdict of its own (test plan §5): no missing run and no extra glyph.
- **Level 1 (`SectionSequence`).** A PDF has no sections, so the reference's sequence per page is our section fragments where level 2 found their text. A fragment is the consecutive texts of one section until an element comes a second time; it is where most of its text was found. Which record it shows does not count, so ties (Q38) do not fail level 1. A fragment whose text is replaced by other text counts as present; a reference line without any of our text counts as a section of its own; shifts up to 3 pt do not reorder. Sections without text cannot be seen.
- **Level 3 (`PixelDiff`):** both PDFs rasterized by PDFium (`PdfRaster`, 100 dpi); ours is drawn from the Page Model. The score is the share of printed pixels with a similar pixel (64 of 255 per channel) at most one pixel away in the other image; the image shows both gray, the reference alone red, ours alone blue. A Page Model whose font or image files are not found is compared without level 3, with a note.
- **Output:** `<name>.diff.json` and `<name>.diff.html` (images of the first page and of the pages that differ, at most 50). **Batch:** every folder below the given one, at any depth, with `crystal.pdf` (or `crystal.empty.json` for a 0-page Crystal run, **AD46**, WP26.3; both is an error) and `ours.pagemodel.json` (or `ours.json`); one of the two alone is an error; `summary.html` and `summary.tsv`.
- **Verdict:** PASS when level 1, level 2 (≥ 90 %) and the content pass.


### 13.4 Synthetic parity data (`sr-synth`, spec Q40)

A dev tool (`tools/SimpleReports.Synth`, net10.0) that fills the synthetic parity database for one report. Test plan §5.1 defines the cases.

- **Schema.** `sr-synth schema` creates the database (name from `local/` configuration) and copies the definitions of the tables the host reports use from the local test copy: columns, SQL types, nullability, primary keys and unique indexes. No rows are copied.
- **Data profile** (`local/synth/<report>.profile.json`, written by Claude from the converted `report.xml`): rows per table; for each subreport link, the distribution of child rows per parent (0, 1, a few, more than a page); value domains per field (literals and `in` lists taken from the selection and the conditional formulas, string lengths up to the field width, nulls where the column allows them); parameter sets; the cases from test plan §5.1 it must produce.
- **Generation.** `sr-synth fill <profile>` writes the rows deterministically from a fixed seed. Link fields match across main report and subreports, left outer links get parents without children, sort keys are unique unless the profile asks for ties (spec Q38), and Date fields over `datetime` columns get midnight and non-midnight values. Each table is truncated first, so one database serves one report at a time.
- **Coverage.** `sr render --coverage` lists every conditional formula and selection conjunct with how often it was true, false and null. The profile is extended until each one has been both true and false, where the report allows it. The list goes into the parity report.
- **Guard.** `sr-synth schema` creates the database and marks it with the extended property `SimpleReports.Synth`; it refuses an existing database without the mark. `sr-synth fill` checks the mark before it truncates anything and refuses any other database, so a wrong name in the configuration cannot empty the test copy. The test copy is only read (T-SYN-04).
- Profiles and the database contain no customer data, but table and field names come from the corpus, so both stay in `local/` (spec §10).

**Built in WP18** ([checks/WP18_synth.md](checks/WP18_synth.md)):
- `tools/SimpleReports.Synth` (`sr-synth`, net10.0) in `SimpleReports.sln`, using `Microsoft.Data.SqlClient`. Defaults come from `local/synth.json` (`sourceServer`, `sourceDatabase`, `synthServer`, `synthDatabase`, `tables`, `reports`) with fallback to `local/crystalbridge.json` (`server`, `database`); CLI flags (`--source-server`, `--source-database`, `--server`, `--database`, `--config`) override.
- `sr-synth schema` discovers tables from `--reports <file-or-dir>` (parsing `<Table name="...">` across main and subreports), `--tables <file>` (JSON array or line-delimited), `--all`, or config; reads `sys.*` catalog views with `ApplicationIntent=ReadOnly`; creates `Latin1_General_CI_AS` and marks `SimpleReports.Synth = 1` (refusing an existing unmarked DB); omits `IDENTITY` so explicit deterministic link keys can be bulk-inserted, and materializes computed columns as nullable base types and `timestamp`/`rowversion` as `varbinary(8) NULL`.
- `sr-synth fill <profile.json> [--seed <int>]` verifies `SimpleReports.Synth` first, truncates all user tables in the synthetic database, generates rows deterministically via SplitMix64 (`DataGenerator`, topologically ordered by `links`, enforcing PKs, unique indexes, and `sortKeys`/`uniqueBy` unless `allowTies`, with `explicitRows`, `values`/`inList`/`weights`/`cycleValues`, `sequenceStart`, `nullRate`, `overflowWidth`, `multilineRate`, `dateMode` defaulting to `midnightAndTime`), and inserts via `SqlBulkCopy` in one transaction.

### 13.5 Print checks (`sr-printcheck`, WP10)

A dev tool (`tools/SimpleReports.PrintCheck`, net48 x86 like the hosts) for the manual checks M-01…M-03 (test plan §6), through the product's print path:
- `calibrate "<printer>" [--dry <out.pdf>]` prints the M-01 calibration page (crosshairs, rulers, a box, right-aligned lines, 7 pt text in a font that is not installed), built as a Page Model;
- `preview <pagemodel.json | calibrate>` opens the preview;
- `print <pagemodel.json> "<printer>" [--copies n] [--collate] [--duplex]` prints a dumped layout (`sr dump-layout`).

---

## 14. Repository layout and build

```
/doc                      feature_description.md, architecture.md, test_plan.md, reference.md (generated)
/THIRD-PARTY-NOTICES.md   attribution and license notices for bundled assets (e.g. CC0 sRGB ICC profile, WP28)
/src
  SimpleReports.Core/
  SimpleReports.Pdf/
  SimpleReports.ZugFerd/  optional EN 16931 / XRechnung 3.0 CII writer (WP29)
  SimpleReports.Data.Sql/
  SimpleReports.Data.SqlServer/
  SimpleReports.Data.InMemory/
  SimpleReports.WinForms/
  SimpleReports/          facade
  SimpleReports.Cli/
/tools
  SimpleReports.CrystalBridge/             dev PC only, not in the solution (§13.2)
  SimpleReports.CrystalBridge.Extraction/  the converter, without the Crystal runtime
  SimpleReports.Compare/     the comparison behind sr diff, and the PDFium rasterizer (§13.3)
  SimpleReports.PrintCheck/  sr-printcheck: manual print checks M-01…M-03 (§13.5)
  inventory/              existing PowerShell prototype
/tests                    see test_plan.md (incl. SimpleReports.ZugFerd.Tests in WP29)
/samples                  synthetic example reports + data (C5, C8); features/: one sample per topic, together every XSD element and attribute (WP16)
/fonts                    Liberation Sans/Serif (SIL OFL) for tests
/local                    git-ignored: corpus config, conversions, snapshots
```

- One `SimpleReports.sln`; `Directory.Build.props` sets `LangVersion=latest`, nullable enabled, warnings as errors, deterministic builds, `ContinuousIntegrationBuild` in release builds, and the package metadata (MIT; version `0.1.0-dev`, overridden by `build.ps1 -Version`). Only the eight product libraries are packable (Core, Pdf, ZugFerd, Data.Sql, Data.SqlServer, Data.InMemory, WinForms and the facade).
- `global.json` pins the .NET SDK (10.0.115, `latestPatch`), so a new SDK on the dev PC cannot change the build unnoticed. Band 10.0.1xx is the only .NET 10 band Visual Studio 2022 (17.14) can load; later bands need MSBuild 18 (Visual Studio 2026). Targeting net10.0 in 17.14 works but is not officially supported by Microsoft (NETSDK1233, silenced).
- `Directory.Build.targets` applies the banned-API list `src/BannedSymbols.txt` (Microsoft.CodeAnalysis.BannedApiAnalyzers, RS0030 as an error) to Core, Pdf, ZugFerd, Data.Sql, Data.SqlServer, Data.InMemory and WinForms (§12).
- `build.ps1`: the tests of category `Print` (T-GDI, through "Microsoft Print to PDF") run in a step of their own and are skipped with a warning where that printer is missing; `Category=EInvoice` (T-EI veraPDF + Mustang/KoSIT external validator suite, WP28/WP29) likewise runs in a dedicated step auto-detecting local validator paths from git-ignored `local/einvoice.json` (with `SR_VERAPDF`, `SR_MUSTANG_JAR`, `SR_JAVA_HOME` overrides, EI-P5) and skipping with a warning when tools are absent unless `-RequireEInvoice` is passed; `-RequireSql`, `-Full` (adds the tests of category `Full`), `-Pack` (into `artifacts/packages`), `-Publish -Version x.y.z` (into `SR_LOCAL_FEED`; an existing version is never overwritten). `tools/setup-devpc.ps1` checks and prepares the dev PC (SDK, runtimes, fonts, hooks, SQL Server Express, feed, Crystal runtime).
- `Directory.Packages.props` pins all package versions centrally.
- `Directory.Build.props` adds `<RuntimeHostConfigurationOption Include="System.Globalization.UseNls" Value="true" />` to all net8+ executables and test projects (AD18).
- CrystalBridge is not in the solution, so the solution builds without the SAP runtime; `build.ps1` builds it in a step of its own when the runtime is in the GAC.

**AD22 – Build, test and package execution (AQ10).**

- **Repository:** private until the first public release (phase 2), then public.
- **One build script**, `build.ps1`, is the single entry point: restore, build all target frameworks, run the automated test suites, pack the NuGet packages. Options select the scope, e.g. `-Full` for performance, long fuzzing and memory tests.
- **Where it runs:** manually on the **dev PC** (the Windows PC with Crystal 13.0.39, the corpus and SQL Server Express), before every commit that touches code, build files, tests, `samples/` or `doc/reference.md`. Pure prose/documentation commits (outside `doc/reference.md` and `samples/`) only require `tools/check-corpus.ps1` (also run by the `pre-commit` hook) and skip `build.ps1` and the test suites. The Crystal parity runs and `eval-formulas` also run on the dev PC. There is no hosted CI and no build server until the public release.
- **Git hooks** (`tools/git-hooks`, installed by `build.ps1`): `pre-commit` checks the staged files, `commit-msg` the commit message against the deny-list (RK12).
- **Workflow files** (`.github/workflows/ci.yml`) are written from the start, but they only call `build.ps1` and are triggered manually (`workflow_dispatch`), so nothing runs automatically on GitHub. At the public release they get push and pull-request triggers on hosted Windows runners; that switch is decided then.
- **Package feed:** a local folder on the dev PC (path from the environment variable `SR_LOCAL_FEED`, outside the repository). `build.ps1` packs into it; the host applications restore from it through their `nuget.config`. Each host references a fixed package version (spec §17).
- **No Linux job:** Linux is not a target. Determinism is checked between the net48 and net10.0 builds on Windows (T-DET-02).

---

## 15. Architecture decisions

| # | Decision | Reason |
|---|---|---|
| AD1 | Facade package `SimpleReports` owns `ReportEngine`/`Report` | One reference for hosts; Core stays free of renderer and database dependencies |
| AD2 | Extension points defined in Core, implemented outside; no plug-in discovery | Lean, explicit, testable |
| AD3 | `SetData(table)` / `SetSubreportData(name, table)` with `alias.field` columns | Q22 removed the `main` data source name |
| AD4 | Formulas compiled to closure trees, no IL emit | netstandard2.0, security, sufficient speed |
| AD5 | Minimal JSON reader on netstandard2.0 | Core has no package dependencies |
| AD6 | Always stable-sort in memory after SQL `ORDER BY` | Removes collation-related parity bugs at negligible cost |
| AD7 | ~~`Not` pushed to SQL only when null-safe~~ **Superseded by AD33** (K10) | Crystal pushes `Not` itself; the in-memory re-check gives Crystal's rows |
| AD8 | Third layout pass maximum, then warning | Page-count-dependent layouts may not converge |
| AD9 | Loaded definitions cached per path, last-write time and length (as built in WP11: the definition, not the compiled report, which binds the request's parameters and selection) | Hosts load the same reports repeatedly; reports change on disk during migration |
| AD10 | `ReportEngine` takes `IDataProvider`; `ReportConnection` implements it | Other data sources need no change to the public API; VB host code stays `New ReportEngine(connection)` |
| AD11 | Shared SQL layer `Data.Sql` plus one dialect per database | Join tree, selection translation and null-safety are written and tested once |
| AD12 | `Fetch` returns `FetchResult` with the applied filters; **since AD33 for diagnostics only**, because the whole selection is re-evaluated in memory | Providers may push all, some or none of the selection without wrong results |
| AD13 | Public filter model for providers; formula tree stays internal; parameters resolved before fetch (AQ1) | Formula engine free to change; null semantics decided once in Core |
| AD14 | Orchestration in Core (`ReportProcessor`); facade only adds outputs and the VB API (AQ2) | One implementation for hosts, CLI and tests |
| AD15 | One process-wide, content-addressed PDFsharp font resolver (AQ3) | PDFsharp 6 only offers a static resolver; engines with different font folders must coexist |
| AD16 | Print and preview draw text with GDI `ExtTextOutW`, per-glyph advances from the Page Model and process-private fonts from the Page Model's files; GDI+ for lines, boxes and images (AQ4, revised after K3) | The only tested method with exact positions **and** real text on the printer; GDI+ with private fonts rasterises, and GDI+ with installed fonts drifts |
| AD17 | Justified lines as one text item per word; no `wordSpacing` (AQ5). `justify` is dropped from the MVP (spec Q33); the Page Model rule stays for later use | Neither PDFsharp's encoding nor GDI+ supports word spacing |
| AD18 | net8+ executables we own use NLS culture data (AQ6) | Same formats and string order as the net48 hosts and Crystal |
| AD19 | Layout with fragmentable blocks (AQ7), **per-element fragmentation** as in Crystal; keepTogether on design height; no pushing (revised after K4; open details settled by the WP8 Crystal cases) | Reproduces Crystal's page splits exactly in K4 and WP8; the common-break-line model would not |
| AD20 | Summary calls in formulas become implicit summaries (AQ8) | Formulas stay 1:1 with Crystal; summaries computed in the data phase |
| AD21 | `Report.Diagnostics` holds the diagnostics of the last call (AQ9) | Warnings are not lost; simple from VB |
| AD22 | Private repository; `build.ps1` run manually on the dev PC; workflow files manual-trigger only; local folder feed; no Linux job (AQ10) | No build infrastructure needed before the public release; one script for local runs and later CI |
| AD23 | PDFsharp pinned to 6.2.4 (last MIT version) plus a post-save layer for determinism and own XMP (K1, K1b) | 6.5+ is AGPL; PDFsharp has no API for deterministic subset tags or own XMP |
| AD24 | net48 vs. net10 PDFs compared after decompression; byte identity within each runtime (K1) | PDFsharp's Deflate output differs between the two builds |
| AD25 | Line height computed like GDI at 600 dpi from `VDMX`/`OS/2`/`hhea` (K2) | Matches Crystal's line pitch within 0.05 pt; unhinted metrics would be off by up to 0.6 pt per line |
| AD26 | Line breaks with unhinted widths; deviation from Crystal accepted, measured in S3 (K2) | Crystal's breaks depend on printer hinting; one measurement for all outputs (Q27) |
| AD28 | ~~Crystal reference data from snapshots captured by the host helper module when the host prints~~ **Superseded by AD36** (spec Q40) | Capture mode was ruled out by the owner |
| AD37 | Capability guard: features the definition holds but the engine cannot render yet are SR1901 (warning in validation, error in rendering) or SR1902 (ignored, warning), once per report and feature | The XSD is complete from WP2 on while the engine grows; nothing is silently dropped |
| AD38 | The reader reports structure problems from the compiled XSD's facts, in English with suggestions; the XSD validator runs as a backstop | Runtime schema messages are not actionable and depend on the UI language; the XSD stays normative |
| AD36 | Parity data read live by both engines from the local test copy or a synthetic parity database filled by `sr-synth` from a per-report profile with coverage feedback (spec Q40) | Subreport and staging-table reports have no usable data on the dev PC; live reads test the SQL path and keep Date-Time to Date |
| AD27 | Crystal reference rendered through the print path to a fixed 600 dpi PDF printer (K2) | Crystal's PDF export draws fonts 10–14 % too small; a fixed printer fixes Crystal's printer-dependent layout |
| AD29 | Core formats `double` values by converting them to `decimal` first; no `double.ToString` (K9) | .NET's `double` formatting differs between net48 and net8+; `decimal` formatting is identical and equals net48's output |
| AD30 | No `char.GetUnicodeCategory`-based classification in output paths; explicit character sets (K9) | The runtimes' Unicode tables differ (soft hyphen, §, ª, …) |
| AD31 | Area and group `keepTogether`, `printAtBottomOfPage` in the paginator, each pinned by a Crystal case (spec Q30; WP8 cases w06–w08) | Used by 27, 4 and 10 host reports (K7) |
| AD32 | Report options `convertOtherNullsToDefault` and `caseInsensitiveStrings` in `CrystalSemantics`; Date-Time to Date as the stored type of each field in `<Data>` (spec Q31, revised after K10) | Change null handling and string comparison in 16 and 18 host reports; 42 host reports store Date fields over `datetime` columns (K7, K10) |
| AD33 | Selection pushed as Crystal pushes it, in the database's semantics, and always re-evaluated in memory; replaces AD7 (K10) | Reproduces Crystal's rows in all 63 × 4 K10 runs, including the effects of a case-sensitive report on a case-insensitive database and of "convert null to default" |
| AD34 | Host API additions from K12: `SetData` also accepts a DataTable named like a table alias with plain column names (as Crystal's `SetDataSource`); `Print()` without a printer shows the print dialog; `ShowPreview(allowPrint)` | Every Crystal call site in the three hosts maps to the API; these three were the only gaps |
| AD35 | `sr diff` takes our runs from the Page Model and matches the reference PDF glyph by glyph; level 2 compares line starts and content without whitespace (K14) | Runs cannot be recovered from a PDF; printed line ends drift, line starts do not |
| AD39 | Formula-level null as a flag in the evaluation context: a null read outside `IsNull` makes the formula null at its entry point (WP3) | Reproduces Crystal exactly (K8, WP3 probe), including reads whose value is not needed, without exceptions on the hot path |
| AD40 | Binder and closure compiler in one pass: each node becomes evaluator, static type and dependency flags at once (WP3) | The closure tree is the only consumer of a bound tree; one pass keeps the checks and the code in one place |
| AD41 | `<Link enforced="false">` leaves a table without used fields out of the query, as Crystal's "Not Enforced" link; default `true` (WP5) | Crystal's RAS model does not expose the flag, so the safe default joins every declared table, as the S3 parity runs did |
| AD43 | Fixed boxes: line k from (k − 1) · 1.201 line heights, clipped at the box; one-line left-aligned text objects and fields lower than 1.5 lines unwrapped (WP6) | Reproduces Crystal's line counts in all 66 t06 boxes and its one-line boxes at 8–14 pt; S3's "long word stays whole" is the unwrapped line |
| AD42 | Subreport link parameters are **instance parameters**: compiled once, read from the evaluation context per instance; the selection conjuncts that use them are not pushed, the partition (`PartitionBy`/`PartitionValues`) stands for them; instances are cached by their exact link values (WP7) | One compile and one fetch per subreport and render; "ABC" and "abc" share a slice in a case-insensitive report, but each instance prints its own parameter value |
| AD44 | In-memory joins and `CsvDataProvider` in the package `Data.InMemory`, hash join in SQL Server's semantics (spec Q41) | Core stays free of joins (Q3); a report gives the same rows from memory or CSV files as from SQL Server |
| AD45 | Facade additions on `Report` (PQ3, WP26.1): `Parameters` (array of `Name`, `Type`, `HasDefault`), `HasTable(string)` and `SetParameterFromText(int, string)` by declared type and culture, without the PC's settings (§10) | Removes blind `Date`/`Integer`/`String` guessing and missing-table exceptions in the three VB.NET host wrappers (`H5`, `H6`, `K12`) with one tested implementation |
| AD46 | `<Options suppressIfNoRecords="true"/>` (spec Q43, PQ1, WP26.3): 0-page `PageModel` on zero rows (`Print` spools nothing, `ShowPreview` shows an empty-report notice, `TryRenderPdf` returns `PageCount = 0`, `RenderPdf` raises SR5003; an older output file is deleted, §10); `CrystalBridge render` writes `crystal.empty.json` and `sr diff --batch` compares 0-page runs | Reproduces Crystal's "Suppress Printing If No Records" without blank sheets on printers, keeps intentional empty-state pages (`default="false"`), and allows batch parity on all 46 empty-result cases |
| AD47 | B1 PDF/A-3b container in `SimpleReports.Pdf` (spec Q44, `EI-Q1`/`EI-Q3`/`EI-Q9`–`EI-Q12`, `EI-P3`, WP28): extends `PdfOptions` with `PdfConformance`, `PdfAttachment`, `FacturXMetadata`, `UtcOffset`, and `ForFacturX(...)` profile detection/cross-check; bundles CC0 sRGB ICC profile (`sRGB-v2-micro.icc`) for `/GTS_PDFA1` `OutputIntent`; sets `image.Interpolate = false` and page `/Group` transparency; appends deterministic XMP incremental update over pinned PDFsharp 6.2.4; wired into `Report.RenderPdf`/`TryRenderPdf` (`CreationDate == default` → `_preparedNow`), `PreviewOptions.PdfOptions`, CLI, and `SR5050`–`SR5055` | Replaces Host A's virtual e-invoice printer cleanly without forking PDFsharp or duplicating DTOs; preserves byte-identical standard PDF output, `T-GDI-04` preview parity, and G5 determinism |
| AD48 | B2 optional `SimpleReports.ZugFerd` package (`netstandard2.0;net10.0`, spec Q44, `EI-Q4`/`EI-Q5`/`EI-Q7`/`EI-Q13`/`EI-Q14`, `EI-P1`, WP29): references only `Core` and `Pdf` (zero third-party dependencies, never `WinForms`/`Data.SqlServer`); VB.NET-friendly EN 16931 (+ `BASIC`/`BASIC WL`) & XRechnung 3.0 invoice model (incl. 0 %-VAT exemption reasons, `BG-3` preceding invoice, line allowances/charges), in-house deterministic CII D16B `XmlWriter`, `Diagnostic[]` validator + `SR6001`–`SR6099` in `DiagnosticCodes.cs`, throwing & `Try*` entry points | Keeps Core and B1-only hosts lean and dependency-free while delivering full German B2B/B2G e-invoice generation with VB.NET ergonomics, MIT licensing, and unified `doc/reference.md` diagnostics |
| AD49 | Own PDF writer in `SimpleReports.Pdf` (spec Q45, `PW-Q1`–`PW-Q10`, WP31, **planned**): internal code next to the PDFsharp renderer until the switch; document ID hashed from the uncompressed content while writing; `Optimal` compression for pages, faster levels for fonts and converted images; PNG and JPEG data passed through; one read-only cache of parsed fonts, keyed by the Page Model's font hash, replaces the registry of AD15; `FontMetrics` in Core exposes glyph numbers and table data. AD24 stays. | Removes a dependency frozen by its licence and the post-save patches; at most half of PDFsharp's time per scenario, proven side by side before PDFsharp is removed |

## 16. Risks and spike checks (phase 0)

| Risk | Check in phase 0 |
|---|---|
| Text widths differ from Crystal's GDI measurement beyond 2 pt | **Done (K2):** layout widths within ±0.35 pt; line height AD25; line breaks AD26 |
| PDFsharp 6 subsetting or determinism issues | **Done (K1, K1b):** passed with the post-save layer (AD23) |
| Closure evaluator too slow for 1,000 pages < 10 s | **Done (K13):** 100k rows × 30 formulas in 0.32 s on net48 x86 |
| WHERE pushdown changes results | **Done (K10):** AD33 reproduces Crystal's rows |
| GDI+ print positions shift by printer hard margins | **Done:** K3 on the 600 dpi PDF printer (max 0.17 pt); M-01 on the hosts' laser printer passed (all within 0.5 mm) |
| Production row counts larger than the test copy (Q25) | **Done (K11):** largest host report ≈ 126 MB |
| CrystalBridge cannot generate the one-line formula reports for `eval-formulas` through in-process RAS with CR for VS | **Done (K5):** generated through RAS from SAP's template |
| The corpus uses link types or link operators beyond inner/left outer with `=` | **Done (K7, K15):** "Advance" links, phase 2 (spec Q34) |
| Justified text is more common than expected (AD17) | **Done (K7):** 0 host reports, 1 corpus report; `justify` dropped (spec Q33) |
| The fragmentable-block layout (AD19) splits differently from Crystal | **Done (K4, WP8):** rule found and reproduced (line counts exact, continuation within 0.1 pt); the open details settled by 18 Crystal cases in WP8 |
| Another component in a host process sets its own PDFsharp font resolver (AD15) | **Done (K12):** no PDF library in any host |
| The whole chain fails on real host reports | **Done (S3, S4):** level 1 passes on five host reports, level 2 88.8–100 %; go for phase 1 |

---

## 17. Implementation-readiness review (2026-11-18)

**Status (v0.2): resolved.** AQ1–AQ9 are decided as recommended and folded in as AD13–AD21. AQ10 is decided with follow-up answers and folded in as AD22. The editorial fixes E1–E6 are applied. **The architecture is ready for the implementation plan.**

**Original verdict (v0.1): not yet ready for an implementation plan.** The package structure, the pipeline, the data contract and the Page Model hold up, and the spec's requirements are all placed. But ten points are still open (AQ1–AQ10). Six of them shape public interfaces or the hardest component, so the plan would have to guess them (AQ1–AQ5, AQ7). The other four can be decided quickly. With the recommendations below accepted, the architecture is ready for planning.

### Open questions

**AQ1 – What does a data provider see of the selection formula?** *(blocking: public contract)*

`DataRequest.SelectionConjuncts` is typed as `BoundExpression`, the internal formula tree of Core. A provider in another assembly (Data.Sql, the B3 providers) has to read it.

- A: Make the bound formula tree public. It becomes a stable, versioned contract, and every internal change to the formula engine becomes a breaking change.
- B: Keep it internal and grant `InternalsVisibleTo` to Data.Sql. Third-party providers (B3) are then impossible.
- C: A small, public **filter model** in Core: `And`, `Or`, `Not`, `Compare`, `In`, `Range`, `StartsWith`, `IsNull` over field references and constant values. Core decides which conjuncts can be expressed in it, applying the null-safety rule (AD7), and resolves parameters to values before the fetch. Providers translate only this model.
- **Recommendation: C.** The formula engine stays free to change, the null semantics are decided once in Core, and `DataRequest.Parameters` is no longer needed.

**Decision:** as recommended → **AD13**.

**AQ2 – Where does the orchestration live?** *(blocking: package boundaries)*

AD1 puts `ReportEngine`/`Report` into the facade, which targets net48 and net8.0-windows (net10.0-windows since WP1). The CLI (net10.0) cannot reference it and would have to repeat the orchestration: loading, the definition cache, the data phase, layout and the page-count phase.

- A: Keep it in the facade and let the CLI duplicate it.
- B: Move the orchestration into Core (e.g. `ReportProcessor`: load, compile, cache, run → Page Model, plus `RowCount`). The facade's `ReportEngine`/`Report` then only add the outputs (PDF, print, preview) and the VB-friendly API.
- C: A separate orchestration assembly between Core and the facade.
- **Recommendation: B.** One implementation for the hosts, the CLI and the tests; no extra package.

**Decision:** as recommended → **AD14**.

**AQ3 – PDFsharp's global font resolver vs. "no static state"** *(blocking: Q28)*

PDFsharp 6 takes its font resolver from the static `GlobalFontSettings.FontResolver`, which can be set only once per process. That conflicts with Q28 (no static state) and with several `ReportEngine` instances with different font folders.

- A: Set one process-wide resolver once, idempotently. It is **content-addressed**: fonts are registered by file hash (the Page Model already carries it), so engines with different font folders can coexist. This is the one documented exception to "no static state".
- B: Have a resolver per engine. Not possible with PDFsharp 6's API.
- C: Write the PDF output without PDFsharp. That reverses Q19 and is far too costly.
- **Recommendation: A.** Also check that no host application sets its own PDFsharp resolver; the hosts use Crystal today, so a conflict is unlikely.

**Decision:** as recommended → **AD15**.

**AQ4 – GDI+ text fidelity** *(blocking: Q27 promise for print and preview)*

Three gaps in §9.2:

- `DrawString` takes a font by **family name**, i.e. the installed font, not the file Core measured with. In CI the Liberation fonts are not installed.
- `AntiAliasGridFit` uses **hinted** advance widths, so the drawn line is wider or narrower than the Page Model's width; right-aligned text and clipping drift.
- `DrawString` positions the top of the line box, the Page Model gives the **baseline**.

Options for the width drift:

- A: Draw each line with `GenericTypographic` and `TextRenderingHint.AntiAlias`, which uses unhinted design widths. Small residual drift at screen resolution.
- B: As A, plus one draw call per word at its Page Model position for justified lines (see AQ5).
- C: Per-glyph positioning (`DrawDriverString`). Deprecated and slow.

**Recommendation: B.** In addition:

- load fonts from the Page Model's font files through a `PrivateFontCollection`, so GDI+ draws with the same file;
- convert baseline to top with the ascent from Core's TrueType reader, not GDI+'s metrics;
- T-GDI-01 measures the residual drift.

**Decision:** as recommended → **AD16**.

**AQ5 – Justified text in the Page Model** *(blocking: Page Model contract)*

Appendix A pre-applies justification as `wordSpacing`. That cannot be drawn by either renderer:

- PDF's word spacing (`Tw`) works only for the single-byte space character, and PDFsharp writes embedded fonts with a two-byte encoding.
- GDI+ has no word spacing at all.

The options:

- A: The layout emits one `text` item per word for justified lines.
- B: An array of glyph positions per item.
- C: Drop `justify`. Its corpus usage has not been measured yet.
- **Recommendation: A.** Remove `wordSpacing` from Page Model 1.0. Renderers stay simple, and the overhead is small. Add `justify` to the phase 0 inventory.

**Decision:** as recommended → **AD17**.

**AQ6 – Culture data and string order: net48 vs. net8+**

The hosts run the engine on .NET Framework 4.8, which uses Windows' own culture data (NLS). The CLI, the golden tests and the Crystal parity runs use .NET 8/10, which use ICU by default even on Windows. Number and date formats and especially **string sort order** (AD6 sorts in memory) can differ. Tests could then pass on net8+ while the hosts behave differently.

- A: Set `System.Globalization.UseNls=true` in every net8+ executable we own (CLI, test projects, Compare). They then use the same culture data as net48 and as Crystal. Future net8 hosts get the same advice in the documentation.
- B: Own culture and collation tables in Core. Large and error-prone.
- C: Ordinal string comparison. Different from Crystal and the database.
- **Recommendation: A**, plus a test that renders all samples in net48 and net8.0 and compares the output byte for byte (extend T-DET-02).

**Decision:** as recommended → **AD18**.

**AQ7 – The layout model for splitting sections and subreports** *(blocking: hardest component)*

§8.3 lists the behaviours (`canGrow` across pages, sections taller than a page, subreports breaking across pages, `keepTogether`, repeated group headers) but not the algorithm that combines them. Several growing fields side by side in one section must break at a common y without cutting a line. A subreport can sit next to a growing field.

- A: Greedy placement section by section, with special-case splitting rules added per feature.
- B: **Fragmentable blocks.** Each section instance is measured once into a block that lists its possible break positions: the line boundaries of each growing element, and the breaks of nested subreport blocks, computed recursively. Fixed elements belong to the first fragment. The paginator picks the lowest break position that fits and that does not cut any element's line. The rest becomes a new block on the next page. `keepTogether` restricts the allowed break positions.
- C: Reverse-engineer Crystal's behaviour case by case.
- **Recommendation: B**, verified in phase 0 with one spike report that has a growing field and a subreport that both cross a page break. Crystal's exact split positions are then compared by the parity diff, so differences show up early.

**Decision:** as recommended → **AD19**.

**AQ8 – Summary functions inside formulas**

`Sum({field}, {group})` is the second most used function in the corpus, and Crystal allows it without a declared summary. §3.5 and §8.1 only cover summaries declared in `<Summaries>`.

- A: The compiler finds every summary call in the formulas (`Sum`, `Count`, `Average`, `Minimum`, `Maximum` with field and group) and registers an **implicit summary**. It is computed in the data phase with the explicit ones.
- B: The converter rewrites each call into an explicit `<Summary>` plus `{#name}`. That breaks the 1:1 formula passthrough (Q1, Q22) and host-built formulas.
- C: Compute on demand during layout by scanning the group's rows.
- **Recommendation: A.** A summary over a formula that can only be evaluated during layout (running totals, `Previous`, page numbers) is a validation error, as in Crystal.

**Decision:** as recommended → **AD20**.

**AQ9 – Warnings in the host API**

`RenderPdf`, `Print` and `ShowPreview` return nothing. Warnings (font fallback SR4001, unstable page count SR4020) are lost unless the host uses `TryRenderPdf`.

- A: `Report.Diagnostics` holds the diagnostics of the last call.
- B: An event or callback.
- C: Warnings only through `TryRenderPdf`.
- **Recommendation: A.** It is simple from VB, and the hosts can log it.

**Decision:** as recommended → **AD21**.

**AQ10 – Repository hosting, CI and package feed** *(blocking for the plan's first work package)*

No remote exists yet (spec §14). The test plan assumes hosted Windows CI runners.

- A: GitHub with GitHub Actions. The repository stays **private until the first public release** (phase 2) and then goes public. Private Windows minutes are limited: Windows minutes count double against the free quota. SQL Server Express is installed per run, or a self-hosted runner is used.
- B: Azure DevOps (Pipelines and Artifacts as the package feed).
- C: No CI until the first release; local builds only.
- **Recommendation: A.** Packages go to a local folder or network share as the feed until phase 2 (spec §17).

**Decision:** Ci Actions are created but only executred locally until a public release. The repository also stays private until the first public release. Builds and test shall be executed on the test machine.

**Follow-up answers (2026-11-18):**

- "Executed locally" means build and test scripts started by hand; the workflow files exist but do not run on GitHub.
- "The test machine" is the dev PC (with Crystal and the corpus).
- Package feed: a local folder on the dev PC.
- The Linux CI job is dropped, since Linux is not a target.

→ **AD22**.

### Editorial fixes (applied in v0.2)

| # | Where | Fix |
|---|---|---|
| E1 | §1, row Q23 | "all values are `SqlParameter`s" → "parameters created by the dialect" (AD11). |
| E2 | §6.3 step 2 | Contradicts AD6: sorting in memory always happens, not only when the keys cannot be pushed. |
| E3 | §9.2 | Replace `AntiAliasGridFit`, add `PrivateFontCollection` and the baseline rule (after AQ4). |
| E4 | Appendix A | Remove `wordSpacing` (after AQ5). |
| E5 | Spec | The spec is behind the architecture. §2 diagram: facade and Data.Sql are missing. §5: `IReportDataSource` is superseded by `IDataProvider`/`RowSet`. §5.1: `SetData("main", …)` (AD3). §17: package list (AD1, AD11). Bump the spec to v0.6, and state that the architecture is normative for structure. |
| E6 | §16 risks | Add three items. Can CrystalBridge generate the one-line reports for `eval-formulas` through in-process RAS with CR for VS? The link types and link operators have not been inventoried; only inner/left outer with `=` are modelled. The share of justified text is unknown (AQ5). All three are phase 0 checks. |

---

## Appendix A – Page Model contract, version 1.2

Version 1.1 (WP8) adds two optional fields: `strokeStyle` on `rect` and `clip` on `image`. The document's `images` list is written only when a page has an image. Version 1.2 (WP6) adds `index` on a font: the face of a font collection (TTC), written only when it is not 0.

### A.1 General

- **Units**: pt (1/72 inch), `double`, serialized rounded to 0.01.
- **Origin**: top-left corner of the physical page; y grows downward. Margins are already applied: all coordinates are absolute page coordinates.
- **Order**: items are drawn in list order (later items on top). Underlay sections and spanning boxes are emitted before the content they lie under.
- **Colors**: `#RRGGBB` or `#RRGGBBAA`.
- **Text**: Unicode strings; one item per pre-broken line, and one item per word for justified lines (AD17). Renderers must not wrap, justify or re-measure.

### A.2 Document

```json
{
  "pageModelVersion": "1.0",
  "report": "InvoiceList",
  "fonts": [
    { "id": "f1", "family": "Arial", "bold": false, "italic": false, "file": "arial.ttf", "hash": "sha256:…" },
    { "id": "f2", "family": "Cambria", "bold": false, "italic": false, "file": "cambria.ttc", "index": 0, "hash": "sha256:…" }
  ],
  "images": [
    { "id": "i1", "source": "logo.png", "hash": "sha256:…", "pixelWidth": 400, "pixelHeight": 120 }
  ],
  "pages": [ { "number": 1, "logicalNumber": 1, "width": 595.28, "height": 841.89, "orientation": "portrait", "items": [ … ] } ]
}
```

### A.3 Primitives

| `kind` | Fields | Notes |
|---|---|---|
| `text` | `x`, `baseline`, `font`, `size`, `color`, `text`, `width`, optional `underline`, `strike`, `rotation` (0/90/270), `clip` (`[x,y,w,h]`) | `x` is the start of the line (or word) after alignment; `width` is the measured advance; justified lines are split into one item per word (AD17) |
| `line` | `x1`, `y1`, `x2`, `y2`, `width`, `color`, `style` (`solid`, `dash`, `dot`) | |
| `rect` | `x`, `y`, `w`, `h`, optional `stroke`, `strokeWidth`, `strokeStyle` (`dash`, `dot`; default solid), `fill`, `radius` | Box element, section and element background |
| `image` | `x`, `y`, `w`, `h`, `image`, `fit` (`stretch`, `contain`, `none`), optional `clip` | Fit already resolved into `w`/`h`; `none` keeps the image's size at its stored resolution (96 dpi when it has none) and clips it at the element's box |

Each item may carry `src` (`"section:Details a/elem:InvoiceNo"`) for diagnostics; renderers ignore it. The frames `sr render --overlay` draws (`Page.Frames`, WP12) are recorded only on request and are not part of this contract: they are never serialized.

### A.4 Versioning rules

- `major.minor`. A new optional field or a new primitive that renderers may ignore is a minor change. Any change of meaning of an existing field, unit or origin is a major change.
- Renderers reject a major version they do not know (`SR5010`).
- Golden test files carry the version; a minor bump does not invalidate them, a major bump requires re-approval.
