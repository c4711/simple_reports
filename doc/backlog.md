# SimpleReports – Backlog

Items that are wanted but not yet part of the specification ([feature_description.md](feature_description.md)). An item moves into the spec once it is decided and scheduled into a phase. Until then it does not change the v1 scope.

Status values: **new** (filed, not analysed) · **analysed** (open questions answered) · **accepted** (in the spec, with a phase) · **done** (implemented and verified) · **rejected**.

| ID | Title | Status | Filed |
|---|---|---|---|
| B1 | Embed XML files into PDF documents for electronic invoices | **done** (2026-12-16, spec Q44, AD47, WP28; [einvoice_spec.md](einvoice_spec.md), [einvoice_plan.md](einvoice_plan.md)) | 2026-11-18 |
| B2 | Generate and embed a valid ZUGFeRD file through the API | **done** (2026-12-16, spec Q44, AD48, WP29; [einvoice_spec.md](einvoice_spec.md), [einvoice_plan.md](einvoice_plan.md)) | 2026-11-18 |
| B3 | Additional data providers (PostgreSQL, ODBC, in-memory data, CSV files) | **accepted** for in-memory and CSV (spec Q41, WP20); new for PostgreSQL and ODBC | 2026-11-18 |
| B4 | Named lengths (layout variables) for coordinates in the report XML | new | 2026-11-24 |
| B5 | Smaller deployments: replace dependencies with smaller alternatives or own code reduced to what is used | new | 2026-11-27 |
| B6 | Customizable or replaceable WinForms preview dialog layout | **done** (2026-12-15) | 2026-12-13 |
| B7 | Sharp text rendering in preview "Auto" zoom mode | **done** (2026-12-15) | 2026-12-13 |
| B8 | Replace PDFsharp 6.2.4 with an own minimal PDF/A-3b writer | **done** (2026-12-23, spec Q45, AD49, WP31; [pdf_writer_spec.md](pdf_writer_spec.md), [WP31_plan.md](WP31_plan.md)) | 2026-12-15 |
| B9 | Snap lines and box borders to a common grid, so that they meet and do not stick out | new | 2026-12-23 |

---

## B1 – Embed XML files into PDF documents for electronic invoices

**Status:** **done** (2026-12-16, WP28; [WP28 check report](checks/WP28_pdfa3.md)).

**Requirement:** The report engine shall enable the embedding of XML files into PDF documents for electronic invoices.

**Concrete consumer (K12, 2026-11-19):** one host application already produces Factur-X invoices: it writes `factur-x.xml` and prints the invoice to a virtual PDF printer that embeds the file. B1 could replace that printer with `RenderPdf` plus the attachment.

**Notes**

- Hybrid e-invoice formats (ZUGFeRD, Factur-X) require **PDF/A-3** with the XML as an embedded file associated with the document (`/AF` array, `AFRelationship`, typically `Alternative` or `Data`), plus XMP metadata declaring the embedded invoice.
- That makes PDF/A-3 conformance the real work, not the attachment itself: embedded fonts (already planned, spec §6), an output intent with an ICC profile, no transparency issues, XMP metadata, and no features PDF/A forbids.
- Affects `SimpleReports.Pdf` (attachment, PDF/A-3 mode) and the API (`RenderPdf` overload or options object that takes the XML file or stream).
- Must stay deterministic (G5): XMP dates and document ID from the render request, as for the PDF itself (architecture §9.1).

**Open questions (all resolved in [einvoice_spec.md](einvoice_spec.md) `EI-Q1`–`EI-Q14` & [einvoice_plan.md](einvoice_plan.md) `EI-P1`–`EI-P5`; completed in WP28)**

## B2 – Generate and embed a valid ZUGFeRD file through the API

**Status:** **done** (2026-12-16, WP29; [WP29 check report](checks/WP29_zugferd.md)).

**Requirement:** There shall be a possibility, via the API, to automatically generate a valid ZUGFeRD file that is embedded.

**Depends on:** B1.

**Notes**

- The engine knows layout, not invoice semantics. Generating ZUGFeRD needs a structured **invoice data model** (seller, buyer, tax IDs, lines, tax breakdown, totals, payment terms) that the host fills, or a mapping from report fields to that model. This is a new public API surface and possibly a separate package (e.g. `SimpleReports.ZugFerd`), keeping Core free of it (architecture AD2).
- Output: UN/CEFACT Cross Industry Invoice (CII) XML, embedded as `factur-x.xml` (ZUGFeRD 2.1 and later) with the matching XMP extension schema, in a PDF/A-3 document (B1).
- **"Valid"** has to be defined: XML schema valid **and** passing the EN 16931 business rules (Schematron) for the chosen profile. Only the profiles EN 16931 (COMFORT), EXTENDED and XRECHNUNG count as a full e-invoice under EN 16931; MINIMUM and BASIC WL do not.
- The printed invoice and the XML must state the same amounts; a consistency check between both is advisable.

**Open questions (all resolved in [einvoice_spec.md](einvoice_spec.md) `EI-Q1`–`EI-Q14` & [einvoice_plan.md](einvoice_plan.md) `EI-P1`–`EI-P5`; completed in WP29)**

## B3 – Additional data providers (PostgreSQL, ODBC, in-memory data)

**Requirement:** The engine shall support data sources other than SQL Server through additional providers. An additional provider shall also cover **data that is already available in memory**.

**Basis in the architecture:** `IDataProvider` with `FetchResult` (AD10, AD12) and the shared SQL layer `Data.Sql` with one dialect per database (AD11). Report files do not change, because `<Data>` contains only formula types.

**Candidates**

- **PostgreSQL** (`SimpleReports.Data.PostgreSql`): a dialect over `Data.Sql` (quoting `"x"`, parameters `$1`, type mapping) plus a connection class. Check that the chosen Npgsql version still supports .NET Framework 4.8.
- **ODBC** (`SimpleReports.Data.Odbc`): the database behind the DSN is unknown. Parameters as `?`, quote character from the driver; push down only a conservative standard-SQL subset, or nothing. Note: ODBC drivers are native, so x86 hosts need the 32-bit driver; this provider breaks the "pure managed" rule (spec §9) for its users, not for the engine.
- **In-memory data** (package `SimpleReports.Data.InMemory`; **built** in WP20, spec §5 and Q41, architecture §6.4, AD44): the host registers the data for each `<Data>` table under its table name (`DataTable`, `IDataReader`, `IEnumerable<T>`, JSON or CSV). The provider then does in memory what the database does for the SQL provider:
  - joins the tables along the `<Link>` elements (inner and left outer), with the rule of AD41 for unenforced links (a table joined only by unenforced links and without used fields is left out);
  - applies the table replacements (`ReplaceTable`, H6);
  - restricts a subreport's rows to the parent's link values (`DataRequest.PartitionBy`/`PartitionValues`) and reports `PartitionFilterApplied`;
  - returns the requested fields in request order.

  It pushes no filters (empty `AppliedFilters`, AD12); the engine re-checks the selection and always sorts (AD6). The same `.report.xml` then runs against a database or against in-memory data without changes. Today's `InMemoryDataProvider` serves one table that the host has already joined (AD3, columns `alias.field`); that stays as the simple case behind `SetData`.
- **CSV files** (`CsvDataProvider(folder)`, in the same assembly as the in-memory provider), a thin layer over the in-memory provider: table name → `<folder>\<name>.csv`; header line with the plain field names (not `alias.field` as in `RowSource.FromCsv`); values converted to the declared `<Field>` types in the invariant format (decimal point, ISO dates, `true`/`false`, UTF-8 with or without BOM; RFC 4180 through the existing CSV reader); a file is cached and read again when its time stamp or size changes; a missing file or column is a diagnostic that names the table, the file and the field (new SR30xx codes). The CSV files play the role of the database, so a report reads a folder of CSV files exactly as it reads SQL Server. The join logic stays in the in-memory layer, so `DataTable`, JSON and object data get the same joins.

**Notes**

- Sorting stays correct for every provider because the engine always sorts in memory (AD6). Filtering is correct because unapplied conjuncts are evaluated in memory (AD12).
- Acceptance per provider: the T-SQL suites run once per dialect, and T-SQL-03 (pushdown equivalence) must pass against the provider's own test database (test plan §4.5). The in-memory provider must give the same row set as SQL Server for the same data and report.
- Null placement, string comparison and case sensitivity differ between databases; the equivalence tests catch differences in pushed-down filters.
- In-memory joins must match SQL Server for nulls (a null link value never matches), string comparison (collation, trailing blanks ignored) and types; the engine's Crystal equality used for subreport slices (`Engine/InstanceSlices`) is the starting point. Acceptance for the in-memory and CSV providers: the T-SQL test data as CSV files gives the same row sets as SQL Server for the T-SQL-01 (joins) and T-SQL-04 (replacements, subreports) cases, plus the sample application's T-BK-10.
- Effort estimate: in-memory layer 3–5 days, CSV layer about 1 day.

**Open questions**

1. ~~Which provider first, and is there a concrete consumer for it?~~ **Answered 2026-11-25:** the **in-memory provider with the CSV layer** first. Consumer: the sample application „Krümel & Kringel“ ([sample_bakery_app.md](sample_bakery_app.md), BK-Q02), whose reports read its CSV files as a host reads SQL Server. Built as **WP20** of the [implementation plan](implementation_plan.md) (2026-11-30), before the sample application WP19 (BK-Q14).
2. **In-memory joins: algorithm and semantics.** **Decided 2026-11-25: (a)** (spec Q41, AD44).
   - (a) Hash join on the link fields; semantics of the SQL provider against SQL Server, i.e. what Crystal sees through the database: a null link value never matches, strings compare with Crystal's equality (case as the report option says, trailing blanks ignored, as `Engine/InstanceSlices`), link fields of different types are SR30xx at load; unenforced links as AD41; the order of the joined rows is the order of the first table, then of the second (the engine sorts anyway, AD6; ties as spec Q38).
   - (b) Nested loops, same semantics: simpler, but quadratic (two tables of 10,000 rows = 10⁸ comparisons).
   - (c) Exact emulation of Crystal's own in-memory linking (as for non-database sources in Crystal), which can differ from SQL Server.

   **Recommendation: (a).** Data sizes are those of Q25 (row limit per report), where a hash join is linear and simple. The goal is that a report gives the same rows from CSV files as from SQL Server (acceptance above), so SQL Server's semantics, which T-SQL-01/03 already pin down against Crystal, is the reference, not a third behaviour (c).
3. One package per provider, or PostgreSQL/ODBC in a single optional package?
4. **Where do the in-memory and CSV providers live?** **Decided 2026-11-25: (a)**, package `SimpleReports.Data.InMemory` (spec Q41, AD44). Spec Q3 says the core engine does not handle joins (feature description §5, decision log Q3); the in-memory provider joins.
   - (a) A new package **`SimpleReports.Data.InMemory`** (netstandard2.0, net10.0, no dependencies but Core): the in-memory provider with its joins and `CsvDataProvider`. Core keeps today's flat `InMemoryDataProvider` and `RowSource` adapters (AD3, `SetData`); Q3 stays as it is; the architecture tests get one more allowed edge. Hosts that only use SQL Server do not ship it.
   - (b) In Core, and Q3 is amended to „no SQL and no connections in Core; in-memory joins are allowed“. One package less, but the rule that kept Core small is weakened, and every host ships the join code.
   - (c) In the sample application only (no engine feature): contradicts BK-Q02 and leaves B3 open.

   **Recommendation: (a).** It mirrors `Data.Sql`/`Data.SqlServer` (the joins live in a provider package, not in Core), keeps Q3 and the module graph unchanged, and the CSV parser it needs is already public in Core (`RowSource.FromCsv`, the RFC 4180 reader). With the decision this part of B3 moved into the spec (§5, Q41) and the architecture (§6.4, AD44).

## B4 – Named lengths (layout variables) for coordinates in the report XML

**Requirement:** The report XML shall allow named values (variables) for coordinates and sizes, so that elements aligned in rows and columns can be written and changed in one place.

**Motivation:** Today every `x`, `y`, `w` and `h` is a literal length (XSD type `Length`, e.g. `12mm`). A table-like layout repeats the same column positions in the page header, the details, the group footers and the subreports. Moving or widening one column means editing every element in that column, and a missed one breaks the alignment. This matters most when Claude or a person edits a report by hand (spec §7) rather than when the converter writes it.

**Sketch** (to be decided in the analysis)

- Declarations at report level, e.g. `<Layout><Length name="colAmount" value="140mm"/><Length name="wAmount" value="30mm"/></Layout>`, referenced in length attributes as `x="$colAmount"` and `w="$wAmount"`.
- Possibly simple arithmetic over names and lengths (`x="$colAmount + $wAmount + 2mm"`), so that adjacent columns and rows can be derived from each other.
- Resolved **at load time** into plain pt values, as units and styles are today (architecture §4): the object model, the engine, the Page Model and the renderers do not change. It is a definition-level feature only.
- Subreports inherit the names of their parent, or declare their own (open question).

**Notes**

- Affects the XSD (`Length` becomes "a length or an expression over names"; the new `<Layout>` element with documentation, C5), the reader (resolution, cycle and unknown-name diagnostics with suggestions, positions for T-DEF-05), `sr validate` and the reference documentation.
- Validation (SR1201, SR1202, SR1203) runs on the resolved values, so errors should name both the element and the variable it uses.
- The converter (`CrystalBridge extract`, WP13) could detect columns (elements with the same `x` across sections) and write names for them, which would make converted reports easier to edit.
- Not a Crystal feature, so parity is not affected; reports without names stay valid unchanged.

**Open questions** (options and a recommendation each; to be confirmed by the owner)

1. **Names only, or arithmetic as well?**
   - (a) Names only: `x="$colAmount"`. Simplest, but every derived position (next column, right edge) needs its own name and stays out of sync when one changes.
   - (b) Names plus `+` and `-` over names and lengths: `x="$colAmount + $wAmount + 2mm"`. Covers "next column starts after this one plus a gap".
   - (c) Full expressions (`*`, `/`, parentheses, functions such as `max`). Allows grids (`$col0 + 3 * $pitch`), but is a second small language next to the formula language.

   **Recommendation: (b), plus `*` and `/` by a plain number** (`2 * $pitch`, `$w / 2`) and parentheses. That covers columns, rows and centring with a parser of a few dozen lines, and every expression still has one unit (lengths in, a length out). Not the formula language: layout values are constants known at load time and must not depend on data.

2. **Which attributes may use names?**
   - (a) Only element geometry: `x`, `y`, `w`, `h`, `x1`, `y1`, `x2`, `y2`.
   - (b) Every attribute of XSD type `Length` or `Lengths`: also section `height`, page size and margins, padding, line and border widths, corner radius.
   - (c) As (b) plus font `size` (a number in pt, not a length).

   **Recommendation: (b).** One rule ("wherever a length is allowed") is easier to document and to check in the XSD than a list of attributes, and section heights belong to the same row grid as the `y` values. Font sizes stay literal: they are styles' business (`<Style>` with `basedOn` already shares them).

3. **Scope: how do subreports see names?**
   - (a) One namespace per file: subreports see the main report's names and cannot declare their own.
   - (b) Nested scopes: a subreport sees its parent's names and may declare its own, which shadow the parent's.
   - (c) Separate namespaces: a subreport sees only its own names.

   **Recommendation: (b), with shadowing reported as a warning.** Subreport coordinates are relative to the subreport's box, so a subreport usually needs its own column grid, yet sharing a page-wide value such as the body width is useful. The warning catches an accidental reuse of a name.

4. **Should the converter generate names (WP13)?**
   - (a) No: names are for hand-written and hand-edited reports only; the converter writes literal values as today.
   - (b) Yes, always: the converter detects columns and rows and writes names for them.
   - (c) Optional: a converter switch (`extract --layout-names`) that writes names for columns that appear in at least two sections, off by default.

   **Recommendation: (c), after the host reports are migrated.** Parity runs and diff triage are easier when the converted XML shows the plain values Crystal had, so WP15 keeps (a). Once a report is accepted and is maintained by hand, the switch (or `sr` command) can introduce names without changing the Page Model, which a diff of the two renders proves.

5. **Which phase?**
   - (a) Phase 1, as part of WP2's definition work, before the host reports are converted.
   - (b) Phase 2, before the public release, together with the documentation and samples (WP16 follow-up).
   - (c) Later, when hand-editing reports becomes common.

   **Recommendation: (b).** It does not help host parity (M3) and would widen the XSD while the converter is still being finished. It does help everyone who writes reports by hand or with Claude, so it should be in the first public version, and since the names are resolved at load time it is a contained change (reader, XSD, docs, T-DEF tests).

## B5 – Smaller deployments: replace dependencies with smaller alternatives or own code

**Requirement:** Analyse what the deployed files of SimpleReports consist of, and reduce their size by replacing dependencies with smaller alternatives or with own code that implements only the functionality SimpleReports uses.

**Measured (2026-11-27, after WP12):** `dotnet publish` of the `sr` command line (framework-dependent, Release) is 97 MB; for Windows x64 alone, `sr.exe` with what it loads is about 28 MB.

| Part | Size | Used for |
|---|---|---|
| `sr.exe` and the SimpleReports assemblies | 1.0 MB | everything |
| PDFsharp (with System.Security.Cryptography.Pkcs) | 1.8 MB | PDF output; **gone since WP31** (B8) |
| Microsoft.Data.SqlClient with Azure.Identity, Microsoft.Identity.Client, IdentityModel, ConfigurationManager … | 4.9 MB managed, 0.5 MB native per platform | `--server`/`--database` with Windows authentication only |
| PDFtoImage + SkiaSharp (managed) | 0.6 MB | `--png`, `--overlay` |
| SkiaSharp native (`libSkiaSharp`) | 12 MB per platform | rasterizing and drawing the overlay |
| PDFium native (`pdfium.dll`) | 7 MB per platform | rasterizing the PDF |
| native files of the other platforms (win-x86, win-arm64, linux-x64, osx) | ~70 MB | nothing on the dev PC |

The CLI project already drops SkiaSharp's native symbols (85 MB per Windows platform) and the native files of platforms other than Windows, Linux x64 and macOS (WP12).

**Scope of the analysis**

- The `sr` command line and the other dev tools (`sr-printcheck`, CrystalBridge, later `sr-synth`).
- The product packages as the hosts deploy them (`SimpleReports`, `.Core`, `.Pdf`, `.Data.Sql`, `.Data.SqlServer`, `.WinForms`, on net48 x86 and net10.0): every file a host's setup has to ship, per target.

**Candidates** (to be measured and decided in the analysis)

1. **Rasterizer of `--png`/`--overlay` (19 MB per platform):**
   - (a) Windows' own PDF renderer (`Windows.Data.Pdf`, WinRT): nothing to ship, Windows only, rasterizes the PDF as today.
   - (b) An own rasterizer of the Page Model (text from the font files, lines, boxes, images), with an own PNG encoder over `System.IO.Compression` (a few hundred lines). Nothing native, but it shows the Page Model, not the PDF; spec C9 and §8.3 say the PDF is rasterized, so the spec would change, and the level-3 comparison of `sr diff` (WP14) still needs a PDF rasterizer for Crystal's side.
   - (c) Keep PDFium, drop SkiaSharp: render with PDFium into a plain pixel buffer and draw the overlay and encode the PNG with own code (−12 MB per platform).
2. **SQL Server client (5 MB):** only Windows authentication against SQL Server is used. Options: load `Data.SqlServer` only when `--server` is given (no size gain, but no load time); an `sr` build on net48 with the in-box `System.Data.SqlClient`; trimming (`PublishTrimmed`) to drop the Azure and identity code paths, if SqlClient tolerates it.
3. **Platforms:** publish per runtime identifier (`-r win-x64`, 28 MB) instead of a portable folder; decide which platforms the dev tools support at all (the hosts and the dev PC are Windows).
4. **Done (B8, WP31).** **PDFsharp (1.8 MB):** used for writing PDF only; its barcode, charting, snippet and quality assemblies are not used. Check whether they can be left out of the deployment, or replace PDFsharp with an own minimal PDF/A-3b writer for the Page Model's primitives — tracked and evaluated in detail as **[B8](#b8--replace-pdfsharp-624-with-an-own-minimal-pdfa-3b-writer)** (~3–4.5 days). AD23 pins PDFsharp 6.2.4 for its licence, so B8 also removes that constraint.
5. **Self-contained and single-file** publishing for the tools, with trimming, compared with framework-dependent output.

**Notes**

- Product packages carry no native binaries (T-HOST-02, `tools/check-packages.ps1`); any replacement must keep that.
- Own code must keep the determinism of the outputs (G5, T-DET-01…04) and is covered by the same tests as the dependency it replaces (T-PDF-*, T-CLI-04).
- Licences of replacements must allow redistribution in the open-source repository (MIT or compatible).

**Open questions**

1. What size is acceptable for the dev tools, and for a host's deployment?
2. Is an own Page Model rasterizer acceptable for `sr render --png` (spec C9 says the PDF is rasterized)?
3. Which platforms must the dev tools support besides Windows x64?
4. Which phase? Not needed for host parity (M1–M3); a candidate before the public release.

## B6 – Customizable or replaceable WinForms preview dialog layout

**Status:** **done** (2026-12-15).

**Requirement:** Replace the legacy `System.Windows.Forms.PrintPreviewDialog` chrome in `SimpleReports.WinForms` with a clean, usability-optimized, customizable WinForms preview dialog styled after the Bakery sample application (Windows 11 Fluent Light aesthetic).

**Observation & analysis (2026-12-13):**

- Today `PageModelPreviewDialog` (`src/SimpleReports.WinForms/PageModelPreviewDialog.cs`) inherits from `System.Windows.Forms.PrintPreviewDialog`, which wraps `PrintPreviewControl` and a fixed Windows 2000-style `ToolStrip`. `PageModelPreviewDialog` already splices its own `PrintButton` and `SavePdfButton` into that `ToolStrip`.
- **This layout is not mandated by GDI+.** `GdiPageRenderer.DrawPage(Graphics, Page, DeviceSpace, TextDrawing)` (`src/SimpleReports.WinForms/GdiPageRenderer.cs`) draws onto any `Graphics` surface. `PrintPreviewDialog` / `PrintPreviewControl` is purely a WinForms convenience wrapper.
- Replacing `PrintPreviewDialog` with a dedicated `Form` (and reusable `UserControl`) directly unblocks **B7** because it removes `PrintPreviewControl`'s EMF metafile replay.

### Target UI Specification (Fluent Preview Dialog)

#### 1. Visual Style & Technical Constraints

- **Visual language (matching `samples/Bakery/Bakery.App`):** Windows 11 Fluent Light palette:
  - Window & status bar chrome: `#F3F3F3`; command bar & thumbnail rail: `#F9F9F9`; divider hairlines: `#E0E3E8`; page canvas backdrop: `#E2E5EA`.
  - Primary accent button: `#0067C0` (hover `#1975C5`, pressed `#005A9E`, white foreground); secondary buttons: `#FFFFFF` surface with `#D6D8DC` border (hover `#F5F5F5`, active toggle `#E8F2FC` fill / `#B4D3F2` border / `#005A9E` icon).
  - Typography: `Segoe UI` (9 pt / 12–13 px UI labels, `Tabular` alignment for page numbers and percentages), crisp vector/GDI+ line icons (16 px, scaled with DPI).
  - Report pages rendered as pure white `#FFFFFF` sheets with a subtle elevation shadow and 16–20 px vertical spacing between pages.
- **Implementation & packaging constraints:**
  - Pure managed WinForms (`AnyCPU`, targeting `net48` and `net10.0-windows`) with **no native binaries** (`T-HOST-02`) and **no third-party UI libraries** (no WPF dependency in `SimpleReports.WinForms`).
  - Public API on `SimpleReports` / `SimpleReports.WinForms` stays VB.NET-friendly on `.NET Framework 4.8` (no generics in public types—use arrays instead of `IReadOnlyList<T>`, no extension methods, no optional-parameter-only overloads; architecture §10).
  - Respects `src/BannedSymbols.txt` (culture passed explicitly; no `CultureInfo.CurrentCulture`, `DateTime.Now`, etc.).
  - Localized in German (`de`) and English (fallback) via the preview `CultureInfo`, as today.

#### 2. Layout & Numbered UI Elements (`#1`–`#17`)

The dialog is structured into five regions: Title Bar (`#1`), single-row 48 px Command Bar (`#2`–`#12`, grouped Left / Center / Right), Collapsible Left Thumbnail Rail (`#13`), Continuous Scrollable Page Canvas with Floating Search Pill (`#14`–`#15`), and Compact 30 px Bottom Status Bar (`#16`–`#17`).

| # | Element | Region | Labels (`de` / `en`) & Behavior |
|---:|---|---|---|
| **1** | **Window Title Bar** | Top | Document icon + `DocumentName` (e.g. `Rechnung R-2026-0042 – Druckvorschau` / `… – Print Preview`), standard Minimize / Maximize / Close buttons. Initial size: 80 % × 90 % of primary screen working area, centered, resizable (minimum `640 × 440`). `Esc` closes the dialog (unless the inline search bar `#14` is open, in which case `Esc` closes search first). |
| **2** | **Primary Split-Button `Drucken`** | Toolbar Left | High-emphasis accent button (`#0067C0`). **Main click (`Strg+P`):** prints directly to `printerName` if configured, or opens the standard print dialog (`PageModelPrinter.PrintWithDialog`) when `printerName == null`. **Dropdown (`▾`, `Strg+Umschalt+P`):** offers `Drucken…` / `Print…` (print dialog) and quick selection of installed printers (optional). Hidden when `allowPrint == false`. |
| **3** | **`Als PDF speichern…`** | Toolbar Left | Secondary button with PDF icon (`Strg+S`). Opens `SaveFileDialog` with sanitized `DocumentName + ".pdf"` and writes the exact bytes produced by `PdfRenderer.Render` for the previewed `PageModel` (`T-GDI-04`). |
| **4** | **Host-Action Slot (optional)** | Toolbar Left | Extensibility slot for host-registered custom toolbar buttons (e.g. *Per E-Mail senden…*, *Archivieren*). Rendered only when the host supplies custom actions in `PreviewOptions`; hidden by default so the toolbar stays uncluttered. |
| **5** | **Sidebar Toggle** | Toolbar Center | Toggle button (*Seitenübersicht* / *Pages pane*) that expands or collapses the left thumbnail rail (`#13`). Collapsed by default on 1-page reports; configurable via `PreviewOptions`. |
| **6** | **First / Previous Page (`\|<` `‹`)** | Toolbar Center | Jumps to page 1 (`Home`) or previous page (`PgUp`). Disabled when on page 1 or when the report has 0 pages. |
| **7** | **Editable Page Input + Total** | Toolbar Center | Compact numeric text box showing the 1-based active page followed by `von N` / `of N`. Pressing `Enter` jumps to the entered page (clamped to `1..N`); invalid input reverts on blur. Updates automatically as the user scrolls. |
| **8** | **Next / Last Page (`›` `>\|`)** | Toolbar Center | Jumps to next page (`PgDn`) or last page (`End`). Disabled when on page `N` or when the report has 0 pages. |
| **9** | **Zoom Controls (`−` / Dropdown / `+`)** | Toolbar Right | Step-out (`−`, `Strg+-`), zoom preset dropdown (`Seitenbreite` / `Page Width`, `Ganze Seite` / `Whole Page`, `50 %`, `75 %`, `100 %`, `125 %`, `150 %`, `200 %`, `400 %`), and step-in (`+`, `Strg++`; `Strg+0` resets to default zoom). Default initial zoom: **`100 %`** (or `Seitenbreite` when configured)—avoiding legacy `Auto` downscaling (B7). |
| **10** | **Fit Mode Quick-Toggle** | Toolbar Right | One-click toggle between *Seitenbreite* (Page Width) and *Ganze Seite* (Whole Page). Highlighted when a fit mode is active; clears highlight when a manual percentage is chosen. |
| **11** | **Page Layout Toggle** | Toolbar Right | Switches between **Single Page** continuous vertical scroll (default) and **Two-Page Spread** side-by-side layout. Replaces the legacy 1/2/3/4/6-page toolbar buttons. |
| **12** | **Search Toggle** | Toolbar Right | Magnifying-glass toggle button (`Strg+F`). Opens and focuses the floating inline search pill (`#14`); clicking again or pressing `Esc` closes it and clears highlights. |
| **13** | **Collapsible Thumbnail Rail** | Left Pane | `158 px` wide scrollable list of scaled page thumbnails (`SEITEN (N)` / `PAGES (N)`) rendered lazily from the `PageModel`, with page number below each thumbnail and a `#0067C0` border highlight on the active page. Clicking a thumbnail scrolls smoothly to that page. |
| **14** | **Floating Inline Search Pill** | Viewport Top-Right | Non-modal rounded overlay card anchored top-right inside the viewport (`z-order` above pages): search text box, match counter (`1 / 2`, or `0 / 0` when none), Previous (`▲`, `Shift+F3`) and Next (`▼`, `F3`) match buttons, and Close (`×`, `Esc`). Searches `TextItem` runs in the `PageModel` (case-insensitive substring), highlights all matches on visible pages, emphasizes the current match, and scrolls to it. |
| **15** | **Direct-Rendered Page Canvas** | Main Viewport | Double-buffered, continuously scrollable surface on `#E2E5EA` backdrop. Renders visible pages only (virtualized by viewport bounds) directly at active zoom × monitor DPI without `PrintPreviewControl` EMF replay (enabling B7 sharp text). Supports vertical/horizontal scrollbars, `Strg+Mausrad` zoom centered around the cursor, and drag-to-pan when zoomed beyond viewport width. |
| **16** | **Status Bar: Document Info** | Bottom Left | Displays active page paper format and orientation (e.g. `A4 Hochformat (210 × 297 mm) · Seite 1 von 3` / `A4 Portrait (210 × 297 mm) · Page 1 of 3`), derived from `Page.WidthPt`/`Page.HeightPt`. |
| **17** | **Status Bar: Zoom Slider** | Bottom Right | Smooth continuous zoom slider (`25 %`–`400 %`, logarithmic or piecewise linear with snap detent at `100 %`) flanked by `−` / `+` and a right-aligned tabular percentage readout (`100 %`). Synchronized bidirectionally with `#9`, `#10`, and `Strg+Mausrad`. |

#### 3. Empty Report & Error Handling

- **Empty report (`Model.Pages.Count == 0`, AD46):** Hide the thumbnail rail (`#13`), disable `#2` (Print), `#3` (Save as PDF), `#5`–`#12`, and `#17`, and display the centered notice (`Keine Datensätze: der Bericht hat keine Seiten.` / `No records: the report has no pages.`) on the canvas (`#15`).
- **Print / Save I/O errors:** Catch `IOException`, `UnauthorizedAccessException`, and `ReportException` and report them via an error dialog (or inline banner) without crashing the preview.

#### 4. Customization & Embeddability API (Sketch)

To support both drop-in modal previews and host customization/embedding:

- **`ReportPreviewControl : UserControl`** (`SimpleReports.WinForms`): reusable embeddable control containing regions `#2`–`#17` so hosts can embed report previews directly inside MDI children, tabs, or custom forms.
- **`PageModelPreviewDialog : Form`** (`SimpleReports.WinForms`): modal dialog hosting `ReportPreviewControl` (preserving existing `ReportEngine.ShowPreview(...)` overloads and `SaveAsPdf(string)` / `PrintButton` / `SavePdfButton` / `Notice` test hooks or clean equivalents).
- **`PreviewOptions`** (plain VB.NET-friendly class, passed to an optional `ShowPreview(owner, options)` overload):
  - `AllowPrint` (`bool`, default `true`), `AllowSavePdf` (`bool`, default `true`), `AllowSearch` (`bool`, default `true`), `ShowThumbnails` (`bool`, default auto: `Pages.Count > 1`), `ShowStatusBar` (`bool`, default `true`), `ShowPageLayoutToggle` (`bool`, default `true`).
  - `InitialZoomMode` (`Zoom100` | `PageWidth` | `WholePage`, default `Zoom100`).
  - `PrinterName` (`string?`), `Title` (`string?`), `CustomActions` (`PreviewAction[]`, rendered in slot `#4`, where each `PreviewAction` holds `Text`, optional `Icon`, and an `EventHandler` / callback receiving the previewed `PageModel` and `SaveAsPdf` helper).

#### 5. Acceptance Criteria

1. All existing `ReportEngine.ShowPreview(...)` overloads work unchanged on `net48` (x86 & x64) and `net10.0-windows`.
2. `SaveAsPdf(path)` from the preview produces byte-identical PDFs to `ReportEngine.RenderPdf` (`T-GDI-04`).
3. Page navigation (`#6`–`#8`, `#13`, keyboard shortcuts), zoom synchronization (`#9`, `#10`, `#17`, `Strg+Mausrad`), text search (`#12`, `#14`), two-page spread (`#11`), custom host actions (`#4`), and empty-report notice (`AD46`) are covered by automated tests.
4. `SimpleReports.WinForms` ships zero native binaries (`T-HOST-02`, `tools/check-packages.ps1`) and passes `SimpleReports.Architecture.Tests` and `BannedSymbols`.

**Open questions**

1. Should the Print split-button (`#2`) dropdown list installed Windows printers directly, or simply offer `Drucken` (direct) vs. `Drucken…` (standard Windows print dialog)?
2. Should `ReportPreviewControl` (`UserControl`) be exposed publicly in the same WP as the new `PageModelPreviewDialog`, or kept internal until a host requests embedded previews?
3. Which phase? Pairs naturally with **B7** (rendering backend for `#15`) and host GUI modernization work.

## B7 – Sharp text rendering in preview "Auto" zoom mode

**Status:** **done** (2026-12-15).

**Requirement:** Text in the WinForms preview dialog shall render sharply in `"Auto"` zoom mode (fit-to-page), comparable to Crystal Reports' preview viewer.

**Observation & root-cause analysis (Host A pilot verification, 2026-12-13):**

When running a host report in Host A, the legacy SimpleReports preview appeared noticeably blurry in `"Auto"` zoom mode, whereas Crystal's preview of the same report was sharp. Three mechanisms caused this:

1. **Unhinted glyph outlines with grayscale anti-aliasing (`TextDrawing.Outlines`, primary cause):**
   - `PageModelPrintDocument.OnPrintPage` (`src/SimpleReports.WinForms/PageModelPrintDocument.cs`) switches preview rendering to `TextDrawing.Outlines` (AD16 G3 / M-02, introduced because GDI `ExtTextOutW` replayed through `PrintPreviewControl`'s EMF metafile looked jagged and unevenly spaced).
   - `GdiPageRenderer.DrawOutlines` (`src/SimpleReports.WinForms/GdiPageRenderer.cs`) converts every glyph to a vector path via `GraphicsPath.AddString(...)` and fills it with `SmoothingMode.AntiAlias` (`g.FillPath`).
   - `GraphicsPath.FillPath` performs **no TrueType hinting / pixel-grid snapping** and uses **grayscale anti-aliasing only** (no Windows ClearType RGB subpixel rendering).
   - In `"Auto"` zoom, `PrintPreviewDialog` scales an entire A4 page to fit vertically in the window (typically **~65–80% zoom**). At that fractional scale, 8–10 pt stems are narrower than 1 screen pixel and straddle pixel boundaries, so grayscale AA smears them into soft gray pixels. At 100%–150% zoom, stems cover more pixels and look much sharper.
2. **`PrintPreviewControl` EMF metafile replay vs. Crystal's direct hinted screen rendering:**
   - `PrintPreviewDialog` records each page into an Enhanced Metafile (`PreviewPrintController`) and replays it scaled into the viewport.
   - Crystal's WinForms viewer renders text directly to the screen at the active zoom using hinted GDI / ClearType text (and defaults to a larger zoom such as 100% / Page Width), keeping stems snapped to screen pixels.
3. **High-DPI scaling multiplier in DPI-unaware hosts:**
   - Hosts without a DPI-awareness `app.manifest` are virtualized at 96 DPI by Windows on 125%/150%/200% displays and DWM bitmap-stretched, compounding the softness of unhinted outlines at fractional `"Auto"` zoom.

**Candidate fixes**

1. **Minimal workaround:** Default the preview to `100%` or *Page Width* (`AutoZoom = false; Zoom = 1.0`) instead of `"Auto"`, avoiding the ~70% scale on initial open (does not fix `"Auto"` zoom itself).
2. **Custom preview canvas (combined with B6):** Drop `PrintPreviewControl` EMF replay and render directly at the active screen zoom + monitor DPI using hinted ClearType / DirectWrite (e.g., Direct2D/DirectWrite via P/Invoke or managed wrapper, keeping T-HOST-02's no-native-binaries rule).
3. **PDF-based preview (combined with B6):** Render the already-generated PDF bytes via Windows' built-in `Windows.Data.Pdf` (WinRT, no native binaries to ship; cf. B5 candidate 1a) or an optional PDF viewer package, guaranteeing 100% visual parity with `Save as PDF` and sharp subpixel rendering at any zoom.

**Notes**

- Product packages (`SimpleReports.WinForms`) must continue to ship without native binaries (T-HOST-02, `tools/check-packages.ps1`).
- Printing (`TextDrawing.Gdi` via `ExtTextOutW`) and PDF output (`SimpleReports.Pdf`) are unaffected by this issue.

**Open questions**

1. Should the quick workaround (default zoom = 100% / Page Width) be applied immediately while a custom preview (B6 + B7) is designed?
2. Which rendering backend is preferred for the custom preview canvas: direct ClearType/DirectWrite rendering of the Page Model, or `Windows.Data.Pdf` rasterization of the PDF at target zoom × monitor DPI?
3. Should the host integration guide also document adding a Per-Monitor-V2 DPI manifest for hosts running on High-DPI displays?

## B8 – Replace PDFsharp 6.2.4 with an own minimal PDF/A-3b writer

**Done 2026-12-23** ([WP31_plan.md](WP31_plan.md)): 1–40 % of PDFsharp's time in the 19 scenarios, no third-party package left in `SimpleReports.Pdf`.

**Specification:** [pdf_writer_spec.md](pdf_writer_spec.md) (decided 2026-12-22), with the requirements, the measured PDFsharp baseline, the performance scenarios and the removal gate: PDFsharp is removed only when the new writer needs at most half its time in every scenario. The two open questions below are decided there: before release 1.0 (`PW-Q10`), and no byte identity across runtimes (`PW-Q6`).

**Requirement:** Replace `PDFsharp 6.2.4` in `SimpleReports.Pdf` with a zero-dependency, pure-managed PDF writer reduced to the exact primitives SimpleReports draws (`TextItem`, `LineItem`, `RectItem`, `ImageItem`, clipping, underline/strikethrough, and native PDF/A-3b with embedded files and XMP).

**Origin:** Evaluated on 2026-12-15 as **Option C** of [einvoice_spec.md](einvoice_spec.md) `EI-Q3` (deferred in favour of Option A's ~60-line post-save incremental update under the 2-day effort criterion); also listed as candidate 4 of **[B5](#b5--smaller-deployments-replace-dependencies-with-smaller-alternatives-or-own-code-reduced-to-what-is-used)**.

**Benefits**
- Eliminates the frozen `PDFsharp 6.2.4` MIT dependency (AD23 / RK19; PDFsharp 6.5+ is AGPL-3.0) and shrinks host deployments by ~1.8 MB (B5).
- Removes both post-save workarounds (K1 determinism patches and K1b XMP incremental update) in favour of a clean single-xref PDF with native PDF/A-3b `/Metadata`.
- Enables cross-runtime byte-identical PDFs if paired with deterministic compression (K1 F2).

**Effort evaluation (2026-12-15, agent coding + owner spec review)**

| Component (`netstandard2.0` + `net10.0`, zero third-party deps) | Scope & risk | Estimate |
|---|---|---:|
| 1. PDF container, xref, Flate streams, content streams (4 primitives, clip, dash, underline/strikeout) + native PDF/A-3b (`/AF`, `OutputIntent`, XMP) | Straightforward (~600 LOC) | ~0.5–1 day |
| 2. Pure-managed image decoding (no `System.Drawing` on `netstandard2.0`): PNG (filters 0–4, RGB/RGBA alpha compositing for PDF/A-3b, palette, grayscale, interlaced), JPEG SOF header parsing, BMP | Moderate (~450–600 LOC + edge cases) | ~0.5–1 day |
| 3. TrueType binary font subsetting (`T-PDF-02`): `glyf`/`loca` + composite glyph closure, `hmtx`/`head`/`hhea`/`maxp`/`OS/2`/`cmap`/`post`/`name` rebuild with checksums, TTC extraction, `Type0`/`CIDFontType2`/`ToUnicode` CMap/`W` widths array passing **veraPDF `3b`** + PDFium + Adobe Reader | **Main effort & risk driver** (~900–1,200 LOC; `TrueTypeFont.cs` currently reads metrics only, no binary subsetting) | ~1.5–2 days |
| 4. Golden PDF regeneration (`tests/det/samples.sha256`), `T-PDF-01`…`05`, `T-DET-01`…`04`, `T-PERF-02` (1,000-page speed), visual & veraPDF verification on `net48` + `net10.0` | Mandatory full regression gate | ~0.5 day |
| **Total** | | **~3–4.5 days** |

**Open questions**

1. Which phase? Candidate for post-v1 / B5 deployment-size work, or earlier if a PDFsharp 6.2.4 limitation blocks a real PDF/A-3b case (e.g. image transparency or color spaces).
2. Should deterministic Flate compression (managed Zlib or stored/fixed-Huffman level) be included so `net48` and `net10.0` produce byte-identical PDFs without stream decompression (AD24)?

## B9 – Snap lines and box borders to a common grid

**Status:** **new** (filed 2026-12-23 by the owner, during the approval of WP32).

**Requirement:** When a frame or table is drawn from single lines (or from lines and boxes), its lines shall meet exactly. A "snap to grid" or similar rule shall prevent lines that are slightly out of line with each other, and lines that run past a line meant as the border of the rectangle.

**Observations (WP32)**

- Reports taken over from Crystal place lines by hand. Ends that should meet are often some tenths of a point apart. Spanning lines (`toSection`) add their own end offset, so vertical lines and the closing horizontal line rarely end at the same place.
- Crystal has the same small offsets in its printout. The rule is therefore an improvement over Crystal, not parity.
- Crystal draws the border of a box inside the box; we draw it centred on the box's edge. The two differ by half the line width.

**Notes**

- The rule must not move text or page breaks, and it must give the same result on every run and runtime (goal G5).
- `sr diff` accepts lines up to 3 pt apart, so a small snap distance keeps the host reports passing.

**Open questions**

1. Where does it apply: in the layout (the Page Model, so PDF, print and preview are the same), or only when the report is converted from Crystal?
2. What do lines snap to: a fixed grid, or other lines and box edges within a small distance (for example 1 pt)?
3. Is it on for all reports, or an option per report?
4. Do line ends that stick out get cut at the crossing line, or only when they are within the snap distance?
