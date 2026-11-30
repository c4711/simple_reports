# SimpleReports – Backlog

Items that are wanted but not yet part of the specification ([feature_description.md](feature_description.md)). An item moves into the spec once it is decided and scheduled into a phase. Until then it does not change the v1 scope.

Status values: **new** (filed, not analysed) · **analysed** (open questions answered) · **accepted** (in the spec, with a phase) · **rejected**.

| ID | Title | Status | Filed |
|---|---|---|---|
| B1 | Embed XML files into PDF documents for electronic invoices | new | 2026-11-18 |
| B2 | Generate and embed a valid ZUGFeRD file through the API | new | 2026-11-18 |
| B3 | Additional data providers (PostgreSQL, ODBC, in-memory data, CSV files) | **accepted** for in-memory and CSV (spec Q41, WP20); new for PostgreSQL and ODBC | 2026-11-18 |
| B4 | Named lengths (layout variables) for coordinates in the report XML | new | 2026-11-24 |
| B5 | Smaller deployments: replace dependencies with smaller alternatives or own code reduced to what is used | new | 2026-11-27 |

---

## B1 – Embed XML files into PDF documents for electronic invoices

**Requirement:** The report engine shall enable the embedding of XML files into PDF documents for electronic invoices.

**Concrete consumer (K12, 2026-11-19):** one host application already produces Factur-X invoices: it writes `factur-x.xml` and prints the invoice to a virtual PDF printer that embeds the file. B1 could replace that printer with `RenderPdf` plus the attachment.

**Notes**

- Hybrid e-invoice formats (ZUGFeRD, Factur-X) require **PDF/A-3** with the XML as an embedded file associated with the document (`/AF` array, `AFRelationship`, typically `Alternative` or `Data`), plus XMP metadata declaring the embedded invoice.
- That makes PDF/A-3 conformance the real work, not the attachment itself: embedded fonts (already planned, spec §6), an output intent with an ICC profile, no transparency issues, XMP metadata, and no features PDF/A forbids.
- Affects `SimpleReports.Pdf` (attachment, PDF/A-3 mode) and the API (`RenderPdf` overload or options object that takes the XML file or stream).
- Must stay deterministic (G5): XMP dates and document ID from the render request, as for the PDF itself (architecture §9.1).

**Open questions**

1. ~~Does PDFsharp 6 (Q19) support PDF/A-3 output and associated files well enough?~~ **Answered by check K1b (2026-11-18):** yes with PDFsharp 6.2.4 plus an incremental update for our own XMP; the result passes veraPDF PDF/A-3b with an embedded `factur-x.xml` ([report](checks/K1b_pdfa3.md), architecture AD23).
1a. A **freely redistributable sRGB ICC profile** is needed for the output intent (the K1b test used the Windows profile, which may not be shipped).
2. Only invoice XML, or arbitrary attachments (several files, any MIME type)?
3. Is a PDF/A validator (e.g. veraPDF, as a dev/test-only tool) acceptable as a test dependency?
4. Which phase? It is outside the MVP host-parity scope (spec §11) unless a host needs it.

## B2 – Generate and embed a valid ZUGFeRD file through the API

**Requirement:** There shall be a possibility, via the API, to automatically generate a valid ZUGFeRD file that is embedded.

**Depends on:** B1.

**Notes**

- The engine knows layout, not invoice semantics. Generating ZUGFeRD needs a structured **invoice data model** (seller, buyer, tax IDs, lines, tax breakdown, totals, payment terms) that the host fills, or a mapping from report fields to that model. This is a new public API surface and possibly a separate package (e.g. `SimpleReports.ZugFerd`), keeping Core free of it (architecture AD2).
- Output: UN/CEFACT Cross Industry Invoice (CII) XML, embedded as `factur-x.xml` (ZUGFeRD 2.1 and later) with the matching XMP extension schema, in a PDF/A-3 document (B1).
- **"Valid"** has to be defined: XML schema valid **and** passing the EN 16931 business rules (Schematron) for the chosen profile. Only the profiles EN 16931 (COMFORT), EXTENDED and XRECHNUNG count as a full e-invoice under EN 16931; MINIMUM and BASIC WL do not.
- The printed invoice and the XML must state the same amounts; a consistency check between both is advisable.

**Open questions**

1. Which ZUGFeRD version and profile(s)? (Recommendation to be made during analysis; EN 16931 is the usual minimum for B2B.)
2. Where does the data come from: an invoice object built by the host, or fields mapped in the report XML?
3. Build the CII writer in-house or use an existing library (licence must fit MIT, spec §9)?
4. Which validator is used in tests (e.g. the official Schematron rules, Mustang or KoSIT validator as dev-only tools)?
5. Is XRechnung (pure XML, no PDF) also wanted, since it shares the data model?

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
| PDFsharp (with System.Security.Cryptography.Pkcs) | 1.8 MB | PDF output (AD23) |
| Microsoft.Data.SqlClient with Azure.Identity, Microsoft.Identity.Client, IdentityModel, ConfigurationManager … | 4.9 MB managed, 0.5 MB native per platform | `--server`/`--database` with Windows authentication only |
| PDFtoImage + SkiaSharp (managed) | 0.6 MB | `--png`, `--overlay` |
| SkiaSharp native (`libSkiaSharp`) | 12 MB per platform | rasterizing and drawing the overlay |
| PDFium native (`pdfium.dll`) | 7 MB per platform | rasterizing the PDF |
| native files of the other platforms (win-x86, win-arm64, linux-x64, osx) | ~70 MB | nothing on the dev PC |

The CLI project already drops SkiaSharp's native symbols (85 MB per Windows platform) and the native files of platforms other than Windows, Linux x64 and macOS (WP12).

**Scope of the analysis**

- The `sr` command line and the other dev tools (`sr-compare`, `sr-printcheck`, later CrystalBridge and `sr-synth`).
- The product packages as the hosts deploy them (`SimpleReports`, `.Core`, `.Pdf`, `.Data.Sql`, `.Data.SqlServer`, `.WinForms`, on net48 x86 and net10.0): every file a host's setup has to ship, per target.

**Candidates** (to be measured and decided in the analysis)

1. **Rasterizer of `--png`/`--overlay` (19 MB per platform):**
   - (a) Windows' own PDF renderer (`Windows.Data.Pdf`, WinRT): nothing to ship, Windows only, rasterizes the PDF as today.
   - (b) An own rasterizer of the Page Model (text from the font files, lines, boxes, images), with an own PNG encoder over `System.IO.Compression` (a few hundred lines). Nothing native, but it shows the Page Model, not the PDF; spec C9 and §8.3 say the PDF is rasterized, so the spec would change, and the level-3 comparison of `sr diff` (WP14) still needs a PDF rasterizer for Crystal's side.
   - (c) Keep PDFium, drop SkiaSharp: render with PDFium into a plain pixel buffer and draw the overlay and encode the PNG with own code (−12 MB per platform).
2. **SQL Server client (5 MB):** only Windows authentication against SQL Server is used. Options: load `Data.SqlServer` only when `--server` is given (no size gain, but no load time); an `sr` build on net48 with the in-box `System.Data.SqlClient`; trimming (`PublishTrimmed`) to drop the Azure and identity code paths, if SqlClient tolerates it.
3. **Platforms:** publish per runtime identifier (`-r win-x64`, 28 MB) instead of a portable folder; decide which platforms the dev tools support at all (the hosts and the dev PC are Windows).
4. **PDFsharp (1.8 MB):** used for writing PDF only; its barcode, charting, snippet and quality assemblies are not used. Check whether they can be left out of the deployment, or whether an own PDF writer for the Page Model's primitives (text with embedded font subsets, lines, rectangles, images) would be smaller and as deterministic. AD23 pins PDFsharp 6.2.4 for its licence, so a replacement also removes that constraint.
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
