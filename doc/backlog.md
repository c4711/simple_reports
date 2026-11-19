# SimpleReports – Backlog

Items that are wanted but not yet part of the specification ([feature_description.md](feature_description.md)). An item moves into the spec once it is decided and scheduled into a phase. Until then it does not change the v1 scope.

Status values: **new** (filed, not analysed) · **analysed** (open questions answered) · **accepted** (in the spec, with a phase) · **rejected**.

| ID | Title | Status | Filed |
|---|---|---|---|
| B1 | Embed XML files into PDF documents for electronic invoices | new | 2026-11-18 |
| B2 | Generate and embed a valid ZUGFeRD file through the API | new | 2026-11-18 |
| B3 | Additional data providers (PostgreSQL, ODBC, in-memory data) | new | 2026-11-18 |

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
