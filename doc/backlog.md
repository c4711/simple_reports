# SimpleReports – Backlog

Items that are wanted but not yet part of the specification ([feature_description.md](feature_description.md)). An item moves into the spec once it is decided and scheduled into a phase. Until then it does not change the v1 scope.

Status values: **new** (filed, not analysed) · **analysed** (open questions answered) · **accepted** (in the spec, with a phase) · **rejected**.

| ID | Title | Status | Filed |
|---|---|---|---|
| B1 | Embed XML files into PDF documents for electronic invoices | new | 2026-11-18 |
| B2 | Generate and embed a valid ZUGFeRD file through the API | new | 2026-11-18 |
| B3 | Additional data providers (PostgreSQL, ODBC, in-memory data) | new | 2026-11-18 |
| B4 | Named lengths (layout variables) for coordinates in the report XML | new | 2026-11-24 |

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
- **In-memory data** (in Core, extending today's `InMemoryDataProvider`): the host registers the data for each `<Data>` table under its table name (`DataTable`, `IDataReader`, `IEnumerable<T>`, JSON or CSV). The provider then joins the tables in memory along the `<Link>` elements (inner and left outer), applies the table replacements and the subreport partitioning, and returns the flat row set. The same `.report.xml` then runs against a database or against in-memory data without changes. Today's `SetData` only accepts one table that the host has already joined (AD3); that stays as the simple case.

**Notes**

- Sorting stays correct for every provider because the engine always sorts in memory (AD6). Filtering is correct because unapplied conjuncts are evaluated in memory (AD12).
- Acceptance per provider: the T-SQL suites run once per dialect, and T-SQL-03 (pushdown equivalence) must pass against the provider's own test database (test plan §4.5). The in-memory provider must give the same row set as SQL Server for the same data and report.
- Null placement, string comparison and case sensitivity differ between databases; the equivalence tests catch differences in pushed-down filters.

**Open questions**

1. Which provider first, and is there a concrete consumer for it?
2. In-memory joins: is a hash join on the link fields enough (data sizes as in Q25), and should join semantics follow Crystal exactly (e.g. unenforced joins)?
3. One package per provider, or PostgreSQL/ODBC in a single optional package?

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
