# SimpleReports – Feature Description

Status: **Draft v1.26** (2026-12-26) · Purpose: specification; the software architecture is in [architecture.md](architecture.md)

Changes from v1.25 (2026-12-26, WP33, [checks/WP33_waiting_break.md](checks/WP33_waiting_break.md)): when a page break starts its page (§3.3).

Changes from v1.24 (2026-12-23, WP31.10, [checks/WP31.10_removal.md](checks/WP31.10_removal.md)): the own PDF writer replaces PDFsharp (§2, §6, §6.1, **Q45** done, Q19 superseded).

Changes from v1.23 (2026-12-23, WP32, [checks/WP32_span_ends.md](checks/WP32_span_ends.md)): blank sections and reports without records as in Crystal (§3.7, §6).

Changes from v1.22 (2026-12-23, WP32, [checks/WP32_span_ends.md](checks/WP32_span_ends.md)): `sr diff` also compares lines and boxes (§8.3).

Changes from v1.21 (2026-12-22, backlog B8 accepted, [pdf_writer_spec.md](pdf_writer_spec.md), [WP31_plan.md](WP31_plan.md)):
- **Q45 decided:** an own PDF writer replaces PDFsharp 6.2.4 before release 1.0 (**WP31**). PDFsharp stays the shipped backend until the new writer needs at most half its time in every scenario. Q19 stays in force until then.

Changes from v1.20 (2026-12-16, electronic invoices B1 & B2 accepted, [einvoice_spec.md](einvoice_spec.md), [einvoice_plan.md](einvoice_plan.md)):
- **Q44 decided:** promoted electronic invoices **B1** (PDF/A-3b container with embedded `/AF` associated files in `SimpleReports.Pdf`, **WP28**) and **B2** (optional `SimpleReports.ZugFerd` package for ZUGFeRD / Factur-X EN 16931 and XRechnung 3.0 CII generation, **WP29**) from the backlog into the specification (§2, §5.1, §6.1, §11, §13).

Changes from v1.19 (2026-12-06):
- Owner decision: **WP25** (the 2 faulty host reports) moved to Phase 2; Phase 1 MVP acceptance (§11) covers the **44** remaining host reports.

Changes from v1.18 (WP27 & WP27.1 built, [checks/WP27_subreport_pagination.md](checks/WP27_subreport_pagination.md), [checks/WP27.1_subreport_border.md](checks/WP27.1_subreport_border.md)):
- `<Subreport>` supports `border` and `borderColor` (default `none`, drawn around each printed fragment); Crystal's 2 pt (4 pt for `double`) top and bottom spacing applies only on sides that have a border, while borderless subreports (all 594 corpus subreports) have 0 pt gap (§3.7, reference).

Changes from v1.17 (WP26 built):
- Q35 settled ("Arial (W1)" is drawn as Microsoft Sans Serif), Q42 and Q43 built; `<Field allowClipping>`; A3, A4 and A5 in whole twips as Crystal prints them (§13, reference).

Changes from v1.16 (pre-WP26 review):
- H5 and §3.6: the type guessing leaves the host code (AD45); a report without pages deletes an older output file (Q43); §11 no longer lists "Arial (W1)" in phase 2; §10 names everything that must stay out of the repository.

Changes from v1.15 (pre-WP15 review, [work_log.md](work_log.md)):
- **Q43 decided:** `<Options suppressIfNoRecords="true"/>` (default `false`) suppresses output when the main report has zero rows after selection (`Print` spools nothing, `ShowPreview` shows an empty-report notice, `TryRenderPdf` returns `PageCount = 0` without writing a file, and `CrystalBridge render` / `sr diff --batch` compare 0-page empty runs via `crystal.empty.json`, §3.6, §8.3, §13);
- **Q38 refined:** 33 of 46 host reports warn on non-unique sort keys (12 without a unique key); `.rpt` sort keys are edited only where ties visibly alter headers, totals, group breaks or page splits (§13);
- **Host API ergonomics (PQ3, architecture AD45):** `Report.Parameters`, `Report.HasTable(name)` and `Report.SetParameterFromText(index, text)` for positional VB string parameters and optional table swaps (§5.1, §17);
- **Q35 updated:** two host reports use `"Arial (W1)"` (WP13 finding 19); its print check moves from phase 2 to WP26 (§12, §13); §14 and §15.1 updated.

Changes from v1.14 (WP13, [checks/WP13_crystalbridge.md](checks/WP13_crystalbridge.md)):
- summaries over a group on a formula: `Sum({field}, {@groupFormula})`, and any group as the scope of a declared summary (§3.5); 5 host reports use them;
- mapping rules of the converter: area page breaks, area keep-together, unused formulas and parameters, `enforced="false"` from Crystal's SQL (§8.2);
- Q42 decided: a number too wide for its field prints as `#` characters, as in Crystal, unless clipping is allowed (§13).

Changes from v1.13 (WP16):
- the special field `FileAuthor` moves from the MVP to phase 2: no host report uses it (K15), only 8 corpus reports; it comes with the corpus batch, or with WP13 if a host report turns out to need it (§3.5, §11).

Changes from v1.12 (backlog B3, in-memory and CSV part; sample application [sample_bakery_app.md](sample_bakery_app.md)):
- new optional package **`SimpleReports.Data.InMemory`**: an in-memory provider that joins tables registered by name along `<Link>` like a database, and `CsvDataProvider` that reads each table from a CSV file; the same report runs against SQL Server or CSV files unchanged (§2, §5, Q41);
- Q3 unchanged: Core still does no joins; the joins live in the provider package, as for SQL.

Changes from v1.11 (WP6, Crystal cases in [checks/WP6_text.md](checks/WP6_text.md)):
- text in a box without `canGrow`: the lines Crystal shows, clipped at the box; a one-line left-aligned text object and a field lower than 1.5 lines print the first line unwrapped (§3.4);
- a word wider than its box breaks between characters; centred and right-aligned lines count the spaces that end them (§3.4);
- a growing element ends its section at its last line: the design space below it is not added (§3.4);
- font collections (TTC) are read; a character the font lacks is warning SR4003 (§6).

Changes from v1.10 (WP8, Crystal cases in [checks/WP8_layout.md](checks/WP8_layout.md)):
- a conditional formula **replaces** the design value of a section or element property; an empty or comment-only formula counts as none (§3.3, §3.4);
- keep group together starts the group on a new page whenever it does not fit the rest of the page, also when it is taller than a page (§3.3);
- pages filled by the report header have no page header and no page footer; an element with keepTogether that is taller than a page moves to a new page and splits there (§3.3);
- a subreport continues 2.16 pt below the top of the body on the next page (§3.7); text rotation waits for a report that needs it (§3.4, not in the corpus).

Changes from v1.9:
- .NET 8 support ended on 10 November 2026: every `net8.0` target moved to `net10.0` (LTS until November 2028); `netstandard2.0` and `net48`, which the hosts use, are unchanged.

Changes from v1.8:
- WP2: the **XSD v1** is written and normative: `src/SimpleReports.Core/Definition/simplereports-v1.xsd`, printed by `sr schema`. Decisions it makes on the sketch of §3.2–§3.7:
  - sections have no `canGrow` or `canShrink` (Crystal has neither for sections; the RAS dump of all 546 corpus reports has no "shrink" property); an area keeps its subsections together with `areaKeepTogether`;
  - "Keep Group Together" is `keepTogether` on `<Group>` (§3.3);
  - a parameter without a default is required; there is no `required` attribute;
  - subreports are written in place: `<Subreport>` holds `<SubreportLink>`s and its own report body (§3.7);
  - text borders are `border` (one or four of none, solid, double, dash, dot) and `borderColor`; fields have `nullText`; images have `fit` (fill, contain, none); paper sizes include Legal and the German fanfold sizes, or `width` and `height`.

Changes from v1.7:
- **Capture mode dropped** (Q40): the host helper module does not write data snapshots. Parity data for reports whose data the local test copy lacks (subreports, staging tables) is **synthetic**, generated into a database on the dev PC (§8.3, §17; test plan §5.1).

Changes from v1.6:
- **Phase 0 go/no-go: Go** (Q39, [checks/S4_gonogo.md](checks/S4_gonogo.md)).
- Results of spike steps S2 and S3 ([checks/S2_spike.md](checks/S2_spike.md), [checks/S3_parity.md](checks/S3_parity.md)): `PageNofM` words (Q36), duplicate records (Q37) and tied sort keys (Q38) decided; Crystal's rules for suppress if duplicated, field clipping and text wrapping (§3.4), default alignment and integer formats (§3.6) added.

Changes from v1.5:
- Results of check K15 ([checks/K15_extract.md](checks/K15_extract.md)): the host applications call **46** reports from live code (Q21, H10); all 46 convert; `Today` and `OnFirstRecord`/`OnLastRecord` added to the function library (§4); Q34 settled ("Advance" = per-pair link operators, phase 2); pictures are taken from a Crystal PDF export (§8.2).

Changes from v1.4:
- Results of check K14 ([checks/K14_diff.md](checks/K14_diff.md)): level 2 compares the start of each line and its content without whitespace; our runs come from the Page Model (§8.3).

Changes from v1.3:
- Results of check K12 ([checks/K12_hosts.md](checks/K12_hosts.md)): the hosts use no PDF library; all Crystal call sites map to the API; H1 corrected (one host binds an in-memory journal); §17 mapping extended.

Changes from v1.2:
- Results of check K10 ([checks/K10_pushdown.md](checks/K10_pushdown.md)): record selection on SQL Server gives exactly Crystal's rows, including Crystal's database-dependent effects (§5); "Convert Date-Time to Date" is carried as the stored type of each field, not as a report option (Q31 revised, §3.6, §5).

Changes from v1.1:
- Q30–Q35 decided as recommended:
  - new layout properties `printAtBottomOfPage`, area `keepTogether` and group `keepTogether` (§3.3);
  - report options `convertOtherNullsToDefault` and `caseInsensitiveStrings` (§3.6; `dateTimeAsDate` replaced by per-field types after K10);
  - Crystal's default formats are pinned by K8 and written explicitly by the converter;
  - embedded fields in `Text`, `justify` and multi-column Details are dropped (Q10 and Q22 updated);
  - "Advance" links are settled in K15;
  - "Arial (W1)" moves to phase 2.

Changes from v1.0:
- Results of phase 0 check K7 ([checks/K7_inventory.md](checks/K7_inventory.md)), the second inventory pass over the corpus (now 546 reports) and the 55 host reports: the items left open in §12 are measured. Six new open questions **Q30–Q35** (§13); hidden ("drill-down") sections are converted to suppressed sections, and extraction reads Crystal's own XML serialization of the report model (§8.2).

Changes from v0.9:
- Results of phase 0 checks K5 and K6 ([checks/K5_formulas.md](checks/K5_formulas.md), [checks/K6_rebind.md](checks/K6_rebind.md)):
  - Crystal reference data comes from snapshots **captured by the host helper module** when the host runs a report, because many host reports read staging tables that the host fills just before printing (§8.3, §17);
  - `SetDataSource(DataSet)` rebinding is confirmed (Q7).

Changes from v0.8:
- Results of phase 0 check K3 ([checks/K3_gdiplus.md](checks/K3_gdiplus.md)): printing and preview draw text with GDI and per-glyph positions from the Page Model, using fonts loaded from the Page Model's files (§6).

Changes from v0.7:
- Results of phase 0 check K4 ([checks/K4_pagination.md](checks/K4_pagination.md)): page splitting as in Crystal (§3.3), Keep Together semantics (§3.3, §3.4), growing elements do not push other elements (§3.4), subreports print their own page header and footer once (§3.7).

Changes from v0.6:
- Results of phase 0 check K2 ([checks/K2_textmetrics.md](checks/K2_textmetrics.md)):
  - the Crystal reference is rendered through Crystal's **print path to a fixed 600 dpi PDF printer**, not its PDF export (§8.3);
  - a level 2 "text run" is a line of a text object (§8.3, Q14);
  - line spacing follows GDI metrics at 600 dpi, computed from the font file (§6);
  - a small share of line breaks may differ from Crystal (§6).

Changes from v0.5:
- Aligned with the software architecture, which is **normative for the package structure and the interfaces**:
  - facade package `SimpleReports` and shared SQL layer `Data.Sql` added (§2, §9, §17);
  - `IReportDataSource` replaced by `IDataProvider` (§5);
  - `SetData` without a data source name (§5.1, §15.1);
  - `Report.Diagnostics` added (§5.1).

Changes from v0.4:
- Q22–Q29 decided as recommended and folded into the body. The changes cover:
  - field naming and the escape rule for literal braces (§3.1, §4);
  - subreports and images (§3.4, §3.7);
  - processing model and row limit (§3.5, §6, §9);
  - formula semantics and culture (§3.6, §4);
  - text measurement and the Page Model contract (§2, §6);
  - error model and API (§5.1, §15.1);
  - migration and delivery (§11, §17).
- No open questions remain; §16 is resolved.

Changes from v0.3:
- Q20 decided: printing and screen preview through a GDI+ renderer and the standard `PrintPreviewDialog`.
- Q21 decided: MVP parity is measured on the reports the host applications use.
- Architecture-readiness review (§16): eight new open questions (Q22–Q29). Q22 and Q23 are decided; the §3.2 sketch now uses the structured `<Data>` model and `{alias.field}` references.

Changes from v0.2:
- Q19 decided: the PDF backend is PDFsharp 6.
- Q18 answered by analysing the three host applications (§15). The engine now connects to SQL Server itself, through a `ReportConnection` set once by the host.
- New open questions Q20 (screen preview and printing) and Q21 (which reports first).

v0.2 folded in Q1–Q17 and based the scope on the corpus inventory (§12).

---

## 1. Vision

SimpleReports is a lean, banded reporting engine written in C#. Its feature set is modeled on Crystal Reports, but it has **no graphical designer**: every report is a plain XML file. The primary author of report definitions is an AI agent (Claude), with humans reviewing the result.

To develop and validate the engine, existing Crystal Reports files (`.rpt`) can be **semi-automatically converted** to the XML format. Both engines then render the same data so that their output can be compared.

SimpleReports is **open source** (Q17). Its main consumers are existing **Visual Basic applications on .NET Framework 4.8** (Q16).

### 1.1 Goals

| # | Goal |
|---|------|
| G1 | Reports are defined fully in XML. That includes layout, data binding, grouping, formulas and formatting. Nothing lives in binary or hidden state. |
| G2 | Claude can author, validate, render and check reports **without a human in the loop**: schema, CLI, machine-readable errors and an inspectable render output. |
| G3 | The feature set covers what the reference corpus actually uses (§12), and no more. |
| G4 | The engine is lean: few dependencies, a small code base, no designer and no database drivers in the core. |
| G5 | Output is deterministic: the same input always gives a byte-identical PDF, so regression testing works. |
| G6 | A development tool converts `.rpt` to XML and compares the render results. |
| G7 | Existing VB.NET applications on .NET Framework 4.8 can use the engine directly as a library. |

### 1.2 Non-goals

- No graphical report designer, now or later.
- No report server, scheduler, user management or web portal.
- No pixel-perfect Crystal compatibility. The goal is functional equivalence within the defined tolerances (Q14).
- No interactive viewer features such as drill-down or a parameter prompt UI. The host application or CLI supplies parameters.
- No database code in the core engine (Q3). SQL Server access lives in the separate `Data.SqlServer` package (§15).
- No file output formats other than PDF in v1 (Q6). Printing and screen preview are in scope (Q20).
- No charts (Q8) and no cross-tabs (Q9). Neither appears in the corpus.

---

## 2. Architecture overview

```
┌─────────────────────────────────────────────────────────────────────┐
│ SimpleReports.Core (netstandard2.0 + net10.0, no native deps)       │
│  ├─ Definition   XML → object model, XSD validation, diagnostics    │
│  ├─ Expressions  formula parser + evaluator (Crystal-syntax subset) │
│  ├─ Data         IDataProvider, materialized rows, sort/filter,     │
│  │               group summaries (data phase, Q25)                  │
│  ├─ Engine       band processing, running totals, Previous/Next     │
│  ├─ Fonts        TrueType metrics reader, font resolution (Q27)     │
│  └─ Layout       line breaking, pagination, CanGrow, KeepTogether   │
│                  → Page Model                                       │
├─────────────────────────────────────────────────────────────────────┤
│ Page Model (versioned contract, Q27): pages with pre-broken text    │
│  lines, lines, rectangles, images at exact positions (pt)           │
│  – serializable to JSON (the "layout dump", dev/test artifact)      │
├─────────────────────────────────────────────────────────────────────┤
│ SimpleReports.Pdf (netstandard2.0 + net10.0) → PDF / PDF/A-3b       │
│  own PDF writer (Q45), pure managed, AnyCPU; embedded /AF           │
│  associated files, sRGB OutputIntent & deterministic XMP (Q44)      │
├─────────────────────────────────────────────────────────────────────┤
│ SimpleReports.ZugFerd (netstandard2.0 + net10.0, optional) –        │
│  structured ZUGFeRD / Factur-X (EN 16931) & XRechnung 3.0 CII       │
│  invoice model, validator and XML writer (Q44; zero third-party)    │
├─────────────────────────────────────────────────────────────────────┤
│ SimpleReports.WinForms (net48 + net10.0-windows; Q20)               │
│  → Print(printer), ShowPreview() via PrintDocument (GDI+)           │
├─────────────────────────────────────────────────────────────────────┤
│ SimpleReports.Data.Sql (netstandard2.0 + net10.0) – shared SQL      │
│  layer: SELECT from <Data>, filters → WHERE, one dialect per DB     │
│ SimpleReports.Data.SqlServer (net48 + net10.0) – ReportConnection,  │
│  T-SQL dialect (§15)                                                │
│ SimpleReports.Data.InMemory (netstandard2.0 + net10.0, optional) –  │
│  joins registered tables in memory; CsvDataProvider (§5, Q41)       │
├─────────────────────────────────────────────────────────────────────┤
│ SimpleReports (facade, net48 + net10.0-windows) – ReportEngine,     │
│  Report: the one package the hosts reference                        │
├─────────────────────────────────────────────────────────────────────┤
│ SimpleReports.Cli (net10.0)                                         │
│   render | validate | dump-layout | schema | functions | diff       │
└─────────────────────────────────────────────────────────────────────┘

Separate, dev-only (Windows, .NET Framework 4.8, Crystal runtime):
┌─────────────────────────────────────────────────────────────────────┐
│ SimpleReports.CrystalBridge                                         │
│  ├─ inventory .rpt folder → feature usage statistics                │
│  ├─ extract   .rpt → report.xml + conversion log                    │
│  ├─ render    .rpt + data → reference PDF                           │
│  └─ (data)    optional data snapshot export                         │
└─────────────────────────────────────────────────────────────────────┘
SimpleReports.Compare: reference PDF vs. SimpleReports PDF → diff report
                       (rasterizes PDFs to PNG for visual diff – dev only)
```

The [architecture](architecture.md) is normative for the package structure and the interfaces; this diagram is an overview.

Key design decisions:

1. **The Page Model is the central contract.** Layout produces a renderer-independent list of positioned primitives, and the PDF writer and the GDI+ printer are thin serializers over it. All text is measured and broken into lines **once, in Core**, by its own TrueType metrics reader (Q27), so the PDF, the printout and the preview have identical line breaks. Renderers only draw; they never measure or wrap. The JSON dump of the Page Model is a dev and test artifact, not a product output. It lets Claude and the unit tests check a layout without reading pixels.
2. **The core does not know about databases.** Data comes in through a small interface. Adapters for DataSet/DataTable, `IEnumerable<T>`, JSON and CSV are thin and optional.
3. **Crystal-specific code is kept apart.** It lives in a separate dev-only tool on .NET Framework 4.8, so the engine never depends on Crystal runtimes. Because the Core targets netstandard2.0, CrystalBridge can also reference the Core directly where that helps (e.g. to validate converted XML right after extraction).
4. **.NET Framework 4.8 compatibility is a hard constraint.** Core, Pdf and ZugFerd target `netstandard2.0` as well as `net10.0`. Data.SqlServer targets `net48` and `net10.0` (§15.1). The public API is VB-friendly (§5.1).

---

## 3. Report definition (XML)

### 3.1 General principles

- One file per report: `*.report.xml`, with namespace `urn:simplereports:v1`.
- A shipped **XSD** is the normative definition. The CLI prints it (`sr schema`) so that Claude can always read the current version.
- Units: lengths accept suffixes (`12mm`, `0.5in`, `72pt`, `1440tw`). Without a suffix the default is **pt** (Q5). The converter emits pt, rounded to 0.01.
- Coordinates are relative to the containing section, with the origin at the top left.
- Defaults are explicit and documented. Attributes are omitted when they hold the default, which keeps files short.
- Styles are named and reusable, much like CSS classes but flat, with no cascading except `basedOn`.
- The format is XML, attribute-heavy for compactness (Q15).
- Field references use Crystal's naming `{alias.field}`, with the table aliases declared in `<Data>` (Q22). Converted formulas and selection formulas built by the host stay unchanged.
- `Text` elements hold static text only; braces in them are literal. Fields are separate `Field` elements (Q33: the corpus has no text objects with embedded fields).
- **One report = one file**, with subreports embedded (Q24). Images are separate files next to the report, referenced by relative path. There is no include mechanism in v1.

### 3.2 Structure (sketch)

```xml
<Report xmlns="urn:simplereports:v1" name="InvoiceList" version="1">
  <Page size="A4" orientation="portrait" margins="15mm 15mm 15mm 20mm"/>

  <Parameters>
    <Parameter name="FromDate" type="date"/>
    <Parameter name="Customer" type="string" default=""/>
  </Parameters>

  <!-- Structured data model (Q23): the engine generates the SELECT; fields are {alias.field} (Q22) -->
  <Data>
    <Table name="invoices"  alias="inv">
      <Field name="InvoiceNo"  type="string"/>
      <Field name="CustomerNo" type="number"/>
      <Field name="Date"       type="date"/>
      <Field name="Amount"     type="currency"/>
    </Table>
    <Table name="customers" alias="cust">
      <Field name="CustomerNo" type="number"/>
      <Field name="Name"       type="string"/>
    </Table>
    <Link from="inv.CustomerNo" to="cust.CustomerNo" type="inner"/>
  </Data>

  <RecordSelection>{inv.Date} &gt;= {?FromDate}</RecordSelection>

  <Formulas>
    <Formula name="AmountNet" type="currency">{inv.Amount} / 1.19</Formula>
  </Formulas>

  <Styles>
    <Style name="base"   font="Arial" size="9pt"/>
    <Style name="header" basedOn="base" bold="true" size="11pt"/>
    <Style name="money"  basedOn="base" align="right" format="#,##0.00"/>
  </Styles>

  <Groups>
    <Group name="ByCustomer" on="{cust.Name}" sort="asc" keepTogether="true"/>
  </Groups>
  <Sort>
    <By field="{inv.Date}" direction="asc"/>
  </Sort>

  <Summaries>
    <Summary name="CustTotal"  fn="sum"   of="{inv.Amount}" scope="ByCustomer"/>
    <Summary name="GrandTotal" fn="sum"   of="{inv.Amount}" scope="report"/>
  </Summaries>

  <Sections>
    <PageHeader height="20mm">
      <Text x="0" y="0" w="100mm" h="8mm" style="header">Invoice list</Text>
      <Field x="140mm" y="0" w="40mm" h="5mm" style="base" align="right" value="PageNofM"/>
      <Line x1="0" y1="18mm" x2="180mm" y2="18mm" width="0.5pt"/>
    </PageHeader>

    <GroupHeader group="ByCustomer" height="7mm">
      <Field x="0" y="1mm" w="120mm" h="5mm" style="header" value="{cust.Name}"/>
    </GroupHeader>

    <Details height="5mm">
      <Field x="0"     y="0" w="30mm" h="5mm" style="base"  value="{inv.InvoiceNo}"/>
      <Field x="35mm"  y="0" w="25mm" h="5mm" style="base"  value="{inv.Date}" format="dd.MM.yyyy"/>
      <Field x="150mm" y="0" w="30mm" h="5mm" style="money" value="{inv.Amount}">
        <Conditional property="suppress">{inv.Amount} = 0</Conditional>
      </Field>
    </Details>

    <GroupFooter group="ByCustomer" height="7mm">
      <Field x="150mm" y="1mm" w="30mm" h="5mm" style="money" bold="true" value="{#CustTotal}"/>
    </GroupFooter>

    <ReportFooter height="10mm">
      <Field x="150mm" y="2mm" w="30mm" h="5mm" style="money" bold="true" value="{#GrandTotal}"/>
    </ReportFooter>
  </Sections>
</Report>
```

### 3.3 Sections (bands)

| Section | Repeats | Notes |
|---|---|---|
| ReportHeader | once | optional `newPageAfter` |
| PageHeader | each page | can be suppressed on the first page |
| GroupHeader *n* | each group change | `repeatOnNewPage` (Crystal: "Repeat Group Header On Each Page") |
| Details | each record | single column (multi-column dropped, Q33) |
| GroupFooter *n* | each group change | |
| ReportFooter | once | |
| PageFooter | each page | anchored to the bottom of the page |

- A section type may have **multiple subsections** (Crystal: Details a/b/c), each with its own suppression. This is MVP: 282 of 537 corpus reports have several Details subsections.
- Section properties: `name`, `height`, `keepTogether`, `areaKeepTogether`, `newPageBefore`, `newPageAfter`, `suppress`, `suppressBlank`, `underlay`, `backColor`, `resetPageNumberAfter`, `printAtBottomOfPage`; group headers also `repeatOnNewPage`. Sections grow with their growing elements; there is no section `canGrow` or `canShrink` (Crystal has neither, WP2).
- **Area and group properties (Q30):**
  - `areaKeepTogether` on a subsection (Crystal: Keep Together of the area) keeps all subsections of one instance on the same page, e.g. Details a/b/c of one record;
  - `keepTogether` on a `<Group>` (Crystal: "Keep Group Together") starts the group on a new page when the whole group does not fit on the rest of the page, also when it is taller than a page (WP8);
  - `printAtBottomOfPage` (used on group footers) places the section at the bottom of the page body; the following content starts on the next page.

  The exact Crystal behaviour of each is pinned with a Crystal-generated case in WP8, as for K4.
- **Page splitting (as in Crystal, check K4):** when a section does not fit into the rest of the page, each growing element keeps as many whole lines on the page as fit and continues at the top of the next page; there is no common break line across elements. Fixed elements are cut at the bottom of the page body and keep their offset from the cut on the next page. Section `keepTogether` is checked against the section's **design height**: a section whose design height does not fit moves to the next page, and a section taller than a page starts on a new page and is then split.
- **Report header pages (WP8, as in Crystal):** while the report header prints, pages have no page header and no page footer; the page header follows the report header on the page where it ends. An element with `keepTogether` that is taller than a page moves to a new page and splits there (warning SR4030).
- **Page breaks before sections that do not print (WP33, as in Crystal):** a break (`newPageAfter`, `printAtBottomOfPage`) starts its page only when a later section is not suppressed, evaluated with the page number of the old page. A blank section counts as printed here. The new page then begins with the first section after the break that is not suppressed with the new page number. `resetPageNumberAfter` takes effect on that page.
  - **Known difference (WP33-Q1):** in Crystal, a group footer that is suppressed by a formula or blank still breaks the page with its own `newPageAfter`, without the page number reset. Here, `newPageAfter` of a section that does not print has no effect.
- Any of them can be a formula (§3.4 `Conditional`). The formula **replaces** the design value, also when the design value is set; a formula that is empty or only a comment counts as no formula (WP8, measured in Crystal). The corpus uses conditional `suppress` very heavily (1,598 section formulas), plus conditional `newPageAfter` (64) and `resetPageNumberAfter` (15).

### 3.4 Report elements

| Element | Scope | Corpus usage (reports of 537) | Description |
|---|---|---|---|
| `Text` | MVP | 532 | static text, one or more paragraphs; no embedded fields (Q33) |
| `Field` | MVP | 535 | expression with format; database field, formula, parameter, summary, running total, group name or special field |
| `Line` | MVP | 525 (75 span sections) | horizontal or vertical; width, color, style (solid, dash, dot); may span sections (Q11) |
| `Box` | MVP | 69 | border, fill, corner radius; may span sections (Q11) |
| `Image` | MVP | 86 | static image from a file next to the report (relative path, Q24); fit modes. The converter extracts embedded Crystal images into files. Data-bound (blob) images are not used in the corpus, so they are deferred |
| `Subreport` | MVP | 112 (230 subreports) | embedded in the parent file, with its own `<Data>`, linked by parameter mapping. In-place only; the corpus has no on-demand subreports. Semantics in §3.7 |
| `FieldHeading` | MVP | 8 | treated as `Text` by the converter |
| `Barcode`, `RichText` | not planned | 0 | add only if a new report needs it |
| `Chart`, `CrossTab` | dropped | 0 | Q8, Q9 |

Common properties of `Text` and `Field`: `name`, `x`, `y`, `w`, `h`, `style`, font properties (`font`, `size`, `bold`, `italic`, `underline`, `strike`, `color`), `align` (left, center, right; `justify` dropped, Q33), `vAlign`, `canGrow` (254 reports), `maxLines`, `border` and `borderColor`, `backColor`, `padding`, `suppress`, `rotation` (0, 90 or 270; not rendered yet, SR1901: no corpus report rotates text, K7), `keepTogether` (default true, as in Crystal). `Field` adds `value`, `format`, `nullText` and `suppressIfDuplicated`. The XSD lists the attributes of `Line`, `Box`, `Image` and `Subreport`.

**Fields and text objects (S3, WP6).** Text wraps at spaces only, never after a hyphen; a word wider than the box starts a new line and breaks between characters. Centred and right-aligned lines are placed with the spaces that end them (a `Text` object's trailing spaces count, a field's value is trimmed). A growing element shows all its lines and ends its section at its last line when it grows below the section's design height. An element without `canGrow` shows line k when its box is at least (k − 1) · 1.2 line heights high (at least one line) and clips everything at its box. If that is one line, a left-aligned `Text` object prints its first paragraph unwrapped, cut at the box edge; a `Field` lower than 1.5 line heights always prints the first line of its value unwrapped. This is what Crystal prints (WP6 cases).

**Suppress if duplicated (S3).** `suppressIfDuplicated` acts in Details sections only; in other sections the value always prints (Crystal printed every value in a group footer). The comparison restarts on each page: the first record on a page shows its value again.

Element `keepTogether` corresponds to Crystal's "Keep Object Together": if the element would be split across pages and fits on an empty page, its section moves to the next page. Defaults follow Crystal, and the converter copies the flag from each report. **Growing elements never push other elements:** elements below a growing element keep their design position, as in Crystal.

Any property can be made conditional with `<Conditional property="...">expression</Conditional>`. This matches the Crystal "x-2" formula buttons. In the corpus, object-level conditionals are almost all `suppress` (1,373). A handful are font style or color (~30), border (7) and suppress-if-duplicated (4). The MVP implements `suppress`, `color`, `bold`, `italic`, `underline`, `strike` and `backColor`; the XSD enforces this list.

### 3.5 Data features

| Feature | Scope | Corpus usage (reports) |
|---|---|---|
| Record selection (boolean expression) | MVP | 260 |
| Sorting, multiple keys (group sort first, then record sort) | MVP | – |
| Groups, nested, on a field or an expression, "on any change" | MVP | 467 (max 5 levels, avg 1.9) |
| Date grouping (by week, month, …), specified-order grouping | dropped | 0 |
| Group selection, Top N | dropped | 0 |
| Summaries: `sum` | MVP | 319 |
| Summaries: `count`, `avg`, `min`, `max` | MVP (cheap) | via running totals |
| Summaries: `distinctCount`, `stdDev`, `variance`, `median`, `percentOf` | dropped | 0 |
| Running totals: `sum`, `count`, `max`, `avg`, with evaluate and reset conditions | MVP | 199 |
| Parameters: string, number, date, single discrete value | MVP | 102 |
| Parameters: multi-value, ranges | dropped | 0 |
| Subreport links (`Pm-…` parameters) | MVP | 112 |
| Special fields: `PrintDate` (301), `PageNumber` (223), `PageNofM` (209; words from the report culture, Q36), `TotalPageCount` (13), `PrintTime` (3), `RecordNumber` (1) | MVP | – |
| Special field `FileAuthor` (8; the author from Crystal's report summary, not used by the host reports) | phase 2 | – |

**Processing model (Q25).** The row set of each (sub)report is **materialized**, as in Crystal. Processing then runs in three phases:

1. **Data phase.** `WHERE` and `ORDER BY` are pushed to SQL where possible; otherwise the engine sorts and filters in memory. All group summaries are computed in this phase, so group headers can show group totals.
2. **Layout phase.** A forward pass evaluates running totals, `Previous`/`Next` and conditional formatting, and produces the Page Model.
3. **Page-count phase.** If a layout-affecting formula (suppression, page break) uses `TotalPageCount`, the layout runs a second time with the known total, as Crystal does. Otherwise only the `PageNofM`/`TotalPageCount` placeholders are patched.

Crystal's evaluation-time model (`WhilePrintingRecords`, global and shared variables) is not needed: the corpus has no variables at all, and only 3 formulas use `WhileReadingRecords`, which is a no-op in this model (Q2).

### 3.6 Formatting

- Number format strings in .NET custom format syntax (`#,##0.00`). The converter maps Crystal number options (decimals, thousands separator, negative format, currency symbol) to this syntax.
- Date and time formats in .NET syntax.
- **Culture** (Q26): the default is the host process's current culture, which matches Crystal's use of the Windows regional settings. It can be overridden per report (`culture="de-DE"`) and per render call. The CLI and tests always set it explicitly, for determinism.
- Null handling: `nullText` per field, plus the report-wide options "convert null to default" and "convert other nulls to default" (as in Crystal, Q31).
- **Report options with semantic effect (Q31, Q43)**:
  - `convertOtherNullsToDefault` (16 host reports), written by the converter;
  - `caseInsensitiveStrings` (Crystal: "Database Server is Case-Insensitive", 18 host reports), written by the converter: string comparison in formulas and record selection ignores case;
  - `suppressIfNoRecords` (default `false`, Q43): when the main report has zero rows after selection, the layout produces zero pages (`Print` spools nothing, `ShowPreview` shows an empty-report notice without printable pages, `TryRenderPdf` returns `PageCount = 0` without writing a file, and `RenderPdf` raises diagnostic SR5003; both delete an older file at the given path (architecture §10); RAS XML does not expose Crystal's "Suppress Printing If No Records", so empty-result parity runs identify which converted reports set it).

  Their semantics are pinned by conformance and layout cases (K8, K10, WP26).
- **Date-Time to Date (Q31, revised after K10):** Crystal's option "Convert Date-Time Field: To Date" (42 host reports) takes effect when Crystal maps the database fields, and the report stores the result as each field's type. The converter therefore copies the **stored type of each field** (Date or DateTime) into `<Data>`; a `datetime` column bound to a Date field loses its time. There is no report option for it.
- **Explicit formats (Q32):** the converter writes an explicit format for every field, including fields that use Crystal's "system default" format; K8 pins those defaults. Only `ToText` without a format argument uses an engine default.
- **Defaults the converter writes explicitly (S3):**
  - horizontal alignment: Crystal's "Default" puts number fields on the right, and strings and dates on the left;
  - integer fields without an explicit format, including `PageNumber`, print without decimals (`#,##0`);
  - "no leading zero" on a format without decimals still prints `0` for zero.
- Boolean format options: True/False, Yes/No, Y/N, 1/0, or custom.
- Default formats (fields without an explicit format, and `ToText` without a format argument) follow **Crystal's defaults**. The conformance suite (§4) pins them down.

### 3.7 Subreport semantics (Q24)

- **Instance.** A subreport object sits in a section of the parent report. Every time that section is printed, the subreport runs once more, using the link values of the current parent row. Each run is an instance.
- **Data.** One query reads the rows for **all instances**; they are split in memory by link value, and each instance gets its own slice. One query per instance is the fallback for very large subreport tables. The Q25 memory estimate shows that the single query is safe for the host reports.
- **Isolation.** Each instance is a fresh run, as in Crystal:
  - `Previous`/`Next` see only the rows of the current instance. On the first row `Previous` is null, on the last row `Next` is null; they never see rows of the previous instance or of the parent.
  - Running totals and `RecordNumber` restart with each instance.
- **Layout.**
  - A subreport prints its report header/footer, group and details sections. Its own **page header and page footer print once**, as ordinary sections before and after its body (Crystal behaviour confirmed in K4); they do not repeat on every page.
  - It can grow and break across pages inside its parent section, section by section like a growing text. `<Subreport>` accepts `border` and `borderColor` (default `none`, drawn around each printed fragment); a top or bottom border reserves 2 pt (4 pt for `double`) on that side, whereas a borderless subreport continues directly at the top of the body with 0 pt gap (WP8, WP27.1).
  - An instance without rows prints each of its sections once, with nulls, as a main report without records does (WP32). It can be suppressed ("suppress blank subreport").

---

## 4. Expression / formula language

Decision (Q1): a **subset of Crystal formula syntax** (not Basic syntax), implemented as a small hand-written parser and interpreter. The corpus has 12,665 formulas, 3,087 conditional formulas and 420 record selection formulas, none of them in Basic syntax.

Scope, derived from the corpus:

- Literals: number, string (`"..."` and `'...'`), date (`#2026-01-31#`, `Date(2026,1,31)`), boolean.
- References: `{alias.field}` (Crystal naming, Q22), `{@formula}` (286 reports), `{?parameter}` (140), `{#runningTotal}` (169), and special-field keywords (`PageNumber` in 161 reports, `TotalPageCount`).
- Operators: arithmetic, `&` and `+` for strings, comparison, `And`/`Or`/`Not`, `In`, `Like`, `StartsWith`, `To` ranges.
- Control flow: `If … Then … Else`, `Select … Case … Default`, `IIf`; statement sequences separated by `;`; comments (`//`).
- **No variables** (local, global or shared) and **no loops** in the MVP; none appear in the corpus.
- **`Previous()` / `Next()` / `PreviousIsNull()` / `NextIsNull()`** are needed (72 reports). The data pipeline must therefore keep a one-record look-behind and look-ahead.
- **Function library**: about 30 functions cover 100 % of the corpus. In order of use: `ToText`, `Sum` (summary access, e.g. `Sum({field}, {group})`), `Round`, `Mid`, `Len`/`Length`, `Trim`, `Abs`, `Right`, `Previous`, `Left`, `IsNull`, `CStr`, `Year`, `IsDate`, `TrimLeft`, `Remainder`, `Truncate`, `Month`, `Date`, `ReplicateString`, `CDbl`, `Day`, `Space`, `TrimRight`, `Val`, `ToNumber`, `Next`; **K15 adds** the keywords `Today` (20 host reports) and `OnFirstRecord`/`OnLastRecord` (2). Other functions are added only when a converted report needs them.
- Strongly typed: `number` (**double**, as in Crystal), `currency` (**decimal**), `string`, `date`, `time`, `datetime`, `boolean` (Q26).
- Errors come with position information (line and column within the XML file).
- **Semantics reference (Q26): Crystal's behaviour is normative**. This covers rounding (`Round` rounds half away from zero), null propagation, string comparison, integer division, coercion with `+`, and the `ToText` defaults. A **formula conformance suite** is built in phase 0: CrystalBridge evaluates each test formula in a generated one-line Crystal report, and the engine must produce the same text.

---

## 5. Data access

Data reaches the engine through `IDataProvider`. It returns a materialized `RowSet` for each (sub)report (Q25) and may apply filters and sorting in the database. The interface, the filter model and the provider rules are specified in the architecture ([architecture.md](architecture.md) §6.2, AD10–AD13).

Adapters for rows the host supplies itself, each a few dozen lines:

- `DataSet` / `DataTable` / `IDataReader` (ADO.NET). This is the most important adapter for the VB.NET host applications.
- `IEnumerable<T>` (by reflection).
- JSON (array of objects) and CSV. These are the main formats for Claude, the CLI and the tests.

The **core** engine does not handle joins, SQL generation or connections (Q3). It consumes a flat row set for each report and each subreport.

**Data that is not in a database (Q41).** The optional package **`SimpleReports.Data.InMemory`** reads a report's `<Data>` like a database does, from tables the host holds in memory or in files:

- **In-memory provider.** The host registers each `<Data>` table under its table name (`DataTable`, `IDataReader`, `IEnumerable<T>`, JSON, CSV). For each request the provider joins the tables along the `<Link>` elements (inner and left outer; unenforced links as the SQL provider, AD41), applies the table replacements (`ReplaceTable`), restricts a subreport's rows to the parent's link values, and returns the requested fields. It pushes no filters; the engine evaluates the selection and sorts in memory as always.
- **Join semantics are SQL Server's**, so a report gives the same rows from memory as from the database: a null link value never matches; strings compare with Crystal's equality (case per the report option, trailing blanks ignored); link fields of different kinds are an error before reading. The join is a hash join on the link fields, linear in the row counts of Q25.
- **`CsvDataProvider(folder)`** registers `<folder>\<table>.csv` for each table: RFC 4180, a header line with the plain field names, values in the invariant format (decimal point, ISO dates, `true`/`false`), UTF-8 with or without BOM, converted to the declared `<Field>` types. A file is read again when it changes on disk. A missing file or column is a diagnostic naming the table, the file and the field.
- **Acceptance:** for the same data, the in-memory and CSV providers give the same row sets as `Data.SqlServer` (the T-SQL join, replacement and subreport cases on CSV data).

```csharp
var engine = new ReportEngine(new CsvDataProvider(@"C:\data"));   // instead of a ReportConnection
```

Today's flat `SetData`/`SetSubreportData` (one table the host has already joined, AD3) stays as the simple case in Core.

Corpus facts that matter here: 443 of 537 reports join several tables (up to 9) through Crystal table links, across 130 distinct tables. None use SQL commands or stored procedures. The converter therefore maps tables, links and used fields 1:1 into the **structured data model** (`<Data>` with `<Table>`, `<Field>`, `<Link>`, Q23). The engine generates the SQL from it.

The host applications let Crystal read SQL Server directly (Q18, §15). The normal migration path is therefore the package **`SimpleReports.Data.SqlServer`**: it generates a parameterized `SELECT` from `<Data>` and runs it over the `ReportConnection` the host configures once (server name or connection string, database override for test systems), and pushes simple selection formulas down as a SQL `WHERE`. Connection data never appears in report files.

### 5.1 Host API (VB.NET-friendly)

- One entry class with overloads, no generics required, no async required, and no extension methods needed from VB:

  ```vb
  Dim engine As New ReportEngine(connection)       ' one instance per application (Q28)
  Dim report = engine.Load("invoice.report.xml")
  report.SetParameter("FromDate", #2026-01-01#)    ' or by position: SetParameter(0, …)
  report.SetData(myDataTable)                      ' only when the host supplies rows itself (columns alias.field);
  report.SetSubreportData("Positions", positionsTable) ' otherwise ReportConnection (§15.1)
  report.RenderPdf("C:\out\invoice.pdf")      ' or RenderPdf(stream)
  ```

- Further members required by the host applications (§15): `RecordSelection` (runtime formula that replaces the report's own), `ReplaceTable(old, new)` and `HasTable(name)`, `Parameters` (declared parameter names, types and default flags) and `SetParameterFromText(index, text)` (parses a positional VB string in `Report.Culture` according to the parameter's declared type, architecture AD45), `RowCount`, `Diagnostics` (warnings and errors of the last call), and (Q20) `Print(printerName)` / `ShowPreview()`.
- **Electronic invoices and PDF/A-3b (Q44, [einvoice_spec.md](einvoice_spec.md))**:
  - `Report.RenderPdf(path, options)` / `RenderPdf(stream, options)` and `TryRenderPdf(path, options)` / `TryRenderPdf(stream, options)` accept `SimpleReports.Pdf.PdfOptions` (configuring `PdfConformance.PdfA3b`, `Attachments`, `FacturX`, `Author`, and `UtcOffset`). Convenience factories `PdfOptions.ForFacturX(xmlPath[, conformanceLevel])` and `ForFacturX(xmlBytes[, conformanceLevel])` (plus overloads taking an explicit `DateTime creationDate`) attach `factur-x.xml` and validate/detect the Factur-X profile. When `PdfOptions.CreationDate` is `default` (via parameterless `PdfOptions()` or the no-`DateTime` factories), `Report` stamps its prepared timestamp automatically.
  - `PreviewOptions.PdfOptions` propagates `PdfOptions` to `ShowPreview(...)` so "Save as PDF…" from the preview dialog writes byte-identical PDF/A-3b output.
  - In the optional `SimpleReports.ZugFerd` package, `ZugFerdWriter` exposes VB.NET-friendly throwing and non-throwing entry points: `WriteXml(invoice)` / `TryWriteXml(invoice)` for standalone CII XML, and `ToPdfOptions(invoice[, creationDate])` / `TryToPdfOptions(invoice[, creationDate])` (plus `expectedGrandTotal` cross-check overloads) returning `PdfOptions` ready for `Report.RenderPdf` / `TryRenderPdf`. Validation and writer errors use `ReportException` and `Diagnostic[]` with stable `SR6001`–`SR6099` codes (B1 container errors use `SR5050`–`SR5059`).

- **Error model (Q28)**:
  - The engine **never shows UI**, except the preview dialog itself. It never calls `MsgBox` and never ends the process.
  - Errors (validation, formula runtime errors such as division by zero or a null, a missing font or image, SQL errors, exceeding the row limit) raise **one `ReportException`** that carries the list of diagnostics.
  - `TryRenderPdf(…)` returns a result object instead of throwing, for unattended runs such as the nightly job.
  - A report with untranslated formulas fails validation and does not render.
- **Diagnostics** are plain objects with a stable code, severity, location and message. Messages are in **English**; hosts translate the codes they show to end users if needed. `PrintPreviewDialog` follows the .NET language pack.
- **State and threading** (Q28):
  - No static mutable state. The host creates **one `ReportEngine(connection)` instance** and keeps it, e.g. in a module.
  - `ReportConnection` is immutable; `WithDatabase(…)` returns a new connection.
  - The engine instance is thread-safe; a report instance is used by one thread at a time.
  - The API is synchronous only.

---

## 6. Layout and rendering

- **Layout engine**: runs the layout and page-count phases of the processing model (§3.5, Q25). Placeholders for `PageNofM` and `TotalPageCount` are patched without re-layout, because their width is reserved by their field box. A full second layout pass runs only when `TotalPageCount` affects suppression or page breaks.
- Supported: `CanGrow` (text wrapping), `KeepTogether` (element, section, area and group), print at bottom of page, `newPageBefore/After`, page header and footer repeats, repeating group headers, multiple subsections, underlay sections, suppressed blank sections (337 reports), page number reset, and lines and boxes spanning sections. Spanning lines and boxes are a post-processing step on the Page Model (Q11).
- **Blank sections (WP32):** a section is blank when it has fields, texts, images or subreports and none of them prints. Lines and boxes do not count: a section with only these, or with no elements, is never blank. A text or subreport that is not suppressed counts as content, also when it shows nothing.
- **No records (WP32):** the report header, group headers, details, group footers and report footer print once each, with null fields. `suppressIfNoRecords` prevents any output.
- **PDF backend: an own writer** (Q45, [pdf_writer_spec.md](pdf_writer_spec.md)). It has no third-party dependency, is pure managed and AnyCPU, so it works in the x86 host processes, and targets netstandard2.0 and .NET 10.
- **Text measurement** is the main source of differences from Crystal, which uses GDI. **Core** contains a small TrueType metrics reader (advance widths, kerning off, about 300–400 LOC, Q27). Layout uses it to break text into lines. The Page Model stores **pre-broken lines with exact positions**, and the PDF and GDI+ renderers only draw them. One metrics source therefore gives identical results in the PDF, the printout and the preview.
  - **Check K2 confirmed the approach:** Crystal's layout widths (the widths that drive alignment) equal the unhinted TrueType widths within ±0.35 pt; no correction factor is needed.
  - **Line spacing** equals GDI's line height at 600 dpi (`tmHeight + tmExternalLeading`). Core computes it from the font tables (`VDMX`, `OS/2`, `hhea`); K2 reproduced it for all corpus fonts and sizes.
  - **Line breaks** of growing text match Crystal's in about 80 % of paragraphs; about 1 in 20 has a different line count. Crystal decides breaks with printer-hinted widths, so its own breaks change with the printer. This deviation is accepted. WP8 measured it on 120 growing paragraphs (75 % and 84 % identical); with WP6's section heights that report has Crystal's page count.
  - **Fonts** are read from TrueType files and collections (`.ttf`, `.ttc`). A character the font has no glyph for prints as the font's missing-glyph box, with warning SR4003; there is no font fallback per character.
  - **Visible change:** Crystal's PDF export draws fonts 10–14 % smaller than their nominal size, while its printout and preview do not. SimpleReports draws text at its nominal size in all outputs, so its PDFs look like Crystal's printouts.
- **Page Model contract (Q27)**: specified and **versioned** as an appendix of the architecture document. It covers:
  - units (pt) and coordinate origin;
  - primitives (text line, line, rectangle, image);
  - font references, colours and clipping rules;
  - page size and orientation per page.

  The three renderers and the golden tests depend on it.
- **Fonts**: the corpus uses only Arial (27,269 objects), Times New Roman (2,043) and Microsoft Sans Serif (470).
  - Core resolves the font family and style to a font file from a folder list: the configured font folder first, then the Windows fonts folder, then the Liberation fonts in CI. The PDF writer embeds the same files.
  - Fonts are subset-embedded in the PDF.
  - A missing font is a validation warning that names the fallback, never a silent substitution.
  - Because the project is open source, the repository and CI must not ship Microsoft fonts. Tests use the metric-compatible **Liberation Sans/Serif** (SIL OFL) instead; production on Windows uses the real fonts.
- **Paper**: A4 portrait (416) and landscape (93) dominate. A few reports use the printer default (21), German fanfold (2) or custom sizes (5). The converter maps "printer default" to A4 and custom sizes to explicit dimensions.
- **Output**: **PDF** (Q6, including PDF/A-3b with embedded associated files, Q44) is the only file format. The Page Model JSON dump stays as a dev/test artifact. PNG images exist only inside the dev tooling, rasterized from the PDF (§8.3), so they never become a product dependency.
- **Printing and screen preview** (Q20) come from the package `SimpleReports.WinForms`. It draws the same Page Model onto a `System.Drawing.Printing.PrintDocument`: text with GDI and explicit per-glyph positions, lines, boxes and images with GDI+ (architecture AD16, check K3):
  - `Print(printerName)`: silent printing to a named printer, with copies, collation, duplex (default simplex, as in the hosts today), paper size and orientation from the report, and an `IsValid` check of the printer.
  - `ShowPreview()`: a modal `PrintPreviewDialog` with zoom, page navigation and a print button, plus a "Save as PDF" button added to its toolbar. The print button opens the print dialog, or prints without one when the host passes a printer name.
  - Every glyph is placed at its position from the Page Model; the renderer never wraps or re-flows text. Text reaches the printer as real text with embedded fonts (not as images), so PDF and archive printers keep it searchable. The fonts are loaded from the Page Model's font files; they do not have to be installed. Hard printer margins are compensated, so objects land at their report positions (checked on the hosts' printer in M-01).
  - Not supported inside Windows services (a `System.Drawing` printing limitation). The hosts only print interactively.

### 6.1 PDF/A-3b conformance and embedded files (Q44)

When `PdfOptions.Conformance` is set to `PdfConformance.PdfA3b`, `SimpleReports.Pdf` emits an ISO 19005-3 (PDF/A-3b) container suitable for hybrid electronic invoices (ZUGFeRD / Factur-X) and general associated files; `PdfConformance.Standard` without attachments keeps the existing byte-identical output path untouched:

- **sRGB OutputIntent:** Bundles a CC0 / public-domain sRGB v2 ICC profile (`sRGB-v2-micro.icc`, 456 bytes, `Compact-ICC-Profiles`, attributed in `THIRD-PARTY-NOTICES.md`) as an embedded resource in `SimpleReports.Pdf` and writes a `/GTS_PDFA1` `OutputIntent` (`OutputConditionIdentifier = "sRGB"`).
- **Embedded fonts:** All used TrueType fonts are subset-embedded in the PDF, as in standard PDF output.
- **PNG transparency & image handling:** In PDF/A-3b mode, `SimpleReports.Pdf` emits `/Group << /Type /Group /S /Transparency /CS /DeviceRGB >>` on every page and sets `Interpolate = false` on all images (required by ISO 19005-3 clause `6.2.8-3`), verified against veraPDF `3b` for RGBA PNG, RGB PNG, JPEG, and BMP ([checks/WP28_pdfa3.md](checks/WP28_pdfa3.md)).
- **Associated files (`/AF`):** Each `PdfAttachment` is embedded as an `/EmbeddedFile` stream with its MIME `/Subtype` and deterministic `/Params` (`/Size`, `/ModDate`), referenced by a `/Filespec` (`/F`, `/UF`, `/Desc`, `/EF`, `/AFRelationship`) in both `/Names /EmbeddedFiles` and the catalog `/AF` array. `PdfOptions.ForFacturX(...)` attaches `factur-x.xml` (`text/xml`, `/Alternative`), validates well-formed XML and the `CrossIndustryInvoice` root element, and auto-detects or cross-checks the conformance level.
- **Deterministic XMP metadata:** Written directly by the own PDF writer (Q45), containing `pdfaid:part = 3`, `pdfaid:conformance = B`, `/Info`-consistent metadata with UTC `Z` (or explicit `UtcOffset`, never `TimeZoneInfo.Local`) timestamps, deterministic `DocumentID`/`InstanceID` seeded from the Page Model and attachment hashes (G5), and the Factur-X `pdfaExtension:schemas` block when `FacturX` metadata is present.
- **0-page behaviour (Q43, architecture AD46):** Applies unchanged with `PdfOptions` — when `suppressIfNoRecords="true"` yields zero pages, `RenderPdf` raises `SR5003` and `TryRenderPdf` returns `PageCount = 0` without writing a file (deleting any older file at the target path).

---

## 7. Claude usability (cross-cutting requirements)

These requirements are the reason the project exists and have the same priority as the functional features.

| # | Requirement |
|---|---|
| C1 | **CLI first.** Every capability can be reached from the command line: `sr validate`, `sr render` (PDF), `sr dump-layout` (Page Model JSON), `sr schema`, `sr functions` (lists the formula functions with signatures), `sr diff`. |
| C2 | **Diagnostics are machine-readable**: `--format json` gives code, severity, file, line, column, message and suggestion. Messages are actionable, e.g. "Unknown field `{inv.Amout}`. Did you mean `{inv.Amount}`?". |
| C3 | **Validation goes beyond the XSD**: references resolve, expressions type-check, elements fit inside their section, there are no overlaps (a warning), fonts exist, and summary scopes are valid. |
| C4 | **Output is deterministic**: no timestamps or random IDs in output; `PrintDate` can be overridden with `--now`. |
| C5 | **Self-documentation**: an XSD with `xs:documentation` on every element and attribute, a single `doc/reference.md` generated from the code, and a set of example reports with sample data. |
| C6 | **Small vocabulary**: one way to do each thing, and no aliases except unit suffixes. |
| C7 | **Fast feedback**: rendering a typical report (≤ 50 pages) takes less than 1 s on the CLI. |
| C8 | **Inline sample data**: `<SampleData>` inside the report or a `*.data.json` next to it, so `sr render report.xml` works without a database. |
| C9 | **Visual check**: `sr render --png` (dev tooling) rasterizes the PDF for Claude to look at. `--overlay` draws element bounds and names for visual debugging. |

---

## 8. Crystal Reports extraction and comparison (dev tooling)

### 8.1 Environment (Q13, verified on the development PC)

- **SAP Crystal Reports, version for Microsoft Visual Studio 13.0.39 (SP39)**, 64-bit, plus the **32-bit runtime** for .NET Framework.
- SDK assemblies version 13.0.4000.0 are in the GAC, including the **RAS object model** (`CrystalDecisions.ReportAppServer.*`).
- All 537 corpus reports load through the SDK without errors, so no re-saving of old file versions is needed. Feasibility was proven with a script prototype of the inventory (§12).
- The SAP runtime cannot be redistributed. CrystalBridge is a dev-only tool, and anyone who builds or runs it must install the runtime themselves. It is not part of the published packages.

### 8.2 Extraction (`CrystalBridge extract`)

- Uses the **SAP Crystal Reports SDK for .NET**. **K7:** the RAS object model of a report and of each subreport serializes completely to XML through Crystal's own serializer (`CrystalDecisions.ReportAppServer.XmlSerialize`): report definition with all formatting and conditional formulas (named slots), data definition, tables and links, subreport links, print options and report options. Extraction reads this XML instead of individual SDK properties.
- Mapping rules found in K7:
  - a hidden ("Hide (Drill-Down OK)") area is not printed by Crystal and is converted to `suppress="true"`;
  - "Keep Object Together" is on for every corpus object and is copied per element;
  - Crystal number options map to .NET format sections (no sign, suppress if zero, no leading zero);
  - the printer's "default paper size" becomes A4 (the hosts' printer) and is logged as an approximation;
  - trailing whitespace runs in another font are dropped.
- Mapping rules found in WP13 ([checks/WP13_crystalbridge.md](checks/WP13_crystalbridge.md)):
  - page breaks and page number reset of an **area** act also when its sections are suppressed; the converter writes them on the area's last or first section, or on an empty section next to it when that one can be suppressed;
  - "Keep Together" of an area becomes `areaKeepTogether`;
  - a group "for each day" on a Date field is a plain group; on a DateTime field it groups by `Date(…)`;
  - unused formulas that do not compile are left out (logged); unused parameters are left out of subreports and get a default in the main report;
  - a subreport link filters (`field`) only when the subreport's selection still holds the link's condition.
- Tables, table links (with join type) and used fields are mapped to `<Data>` (§5, Q23).
- **Pictures (K15):** neither the RAS XML serialization nor the RAS object model returns the picture bytes. The converter takes them from a Crystal PDF export of the report, which embeds each picture at its original pixel size, and maps them to the picture objects by position.
- Output: `report.xml` plus a **conversion log** (`report.conversion.json`) that lists:
  - unsupported features (each with object name and Crystal property),
  - formulas that could not be translated, kept verbatim in `<Formula status="untranslated">` so that Claude can rewrite them (a conditional formula, selection or field source moves into a named formula for that),
  - approximations made (e.g. a font replaced, a printer-default paper size).
- Coordinates: Crystal uses twips; the converter converts to pt exactly.
- Formulas: Crystal syntax is passed through 1:1 and only validated against the supported subset.
- Prior art for reference: the open-source **RptToXml** tool, which dumps RPT definitions to XML through the same SDK.

### 8.3 Reference rendering and comparison

- `CrystalBridge render` loads the `.rpt`, feeds it the **same data** that SimpleReports gets (via `SetDataSource(DataSet)`, using the JSON/CSV snapshot converted to a typed DataSet) and the same parameter values, then **prints it through Crystal's print path to a fixed 600 dpi PDF printer** ("Microsoft Print to PDF"). Crystal's PDF export is not used as reference: it draws fonts smaller than their nominal size (K2). Fixing the printer also fixes Crystal's printer-dependent layout. If rebinding fails, a fallback runs the report against the original database and exports the data snapshot from there (Q7).
  - **K6 confirmed rebinding:** two host reports, with joins, table aliases, four subreports and parameters, gave identical output live and from the DataSet.
  - **Where the data comes from (Q40):**
    - the **local test copy** of the database, for reports whose data it holds (as in S3); Crystal and SimpleReports both read it live;
    - a **synthetic parity database** on the dev PC for everything else: reports with subreports (the test copy has only 4–13 rows for them) and reports that read staging tables (the host fills them just before printing, so the copy holds whatever the last run left). It has the same table definitions as the test copy, and a generator fills it per report from a data profile, so that every subreport case and every conditional branch is exercised (test plan §5.1). Crystal reads it live through its normal database path, with the tables redirected the way the hosts redirect them on their test systems; SimpleReports reads it through `ReportConnection.WithDatabase`.
  - Reading the same database live on both sides tests the SQL path too, and avoids `SetDataSource`, which ignores "Convert Date-Time to Date" (K8, K10). `SetDataSource` with JSON snapshots stays available for synthetic golden tests.
  - **Empty-result runs (Q43):** when Crystal prints zero pages ("Suppress Printing If No Records"), `CrystalBridge render` writes `crystal.empty.json` instead of a PDF, and `sr diff --batch` compares 0 pages vs 0 pages as PASS (or reports a mismatch when only one side suppressed output).
- `sr diff` compares on three levels, and lines and boxes:
  1. **Structural**: page count, and the sequence of pages and sections. Must match exactly.
  2. **Text with positions**: our text runs come from the Page Model; the reference PDF's glyphs are extracted with PdfPig (MIT) and matched to them (K14). A **text run is one line of a text object**: its **start position (first glyph)**, which our layout computes for each alignment, and its content **with whitespace removed**. Glyph and word positions inside a line are not compared, because Crystal's printed glyph positions vary with the printer (K2). Must pass within 2 pt horizontally and 1 line vertically, for ≥ 90 % of text runs (Q14). **This is the primary metric.**
  3. **Pixel**: both PDFs are rasterized (e.g. PDFtoImage/PDFium, MIT, dev-only) and a diff image and score are produced. Informational only.
- **Lines and boxes** (WP32, a verdict of its own): both sides must draw the same horizontal and vertical lines, box edges and borders, within 3 pt. Backgrounds, round corners and slanted lines are not compared.
- Output: an HTML or JSON diff report per report and page, with a pass or fail summary. It can be batch-run over the whole corpus.

---

## 9. Non-functional requirements

| Topic | Requirement |
|---|---|
| Platform | Core and Pdf: `netstandard2.0` + `net10.0`, usable from .NET Framework 4.8 (VB.NET) and modern .NET. Data.Sql: `netstandard2.0` + `net10.0`. Data.SqlServer: `net48` + `net10.0`. WinForms (Q20) and the facade `SimpleReports`: `net48` + `net10.0-windows`. CLI: `net10.0`. CrystalBridge: .NET Framework 4.8, Windows. |
| Bitness | Two of the three host executables are x86 (§15, H9). All shipped packages are pure managed and AnyCPU; no native binaries. |
| Dependencies | Core: none besides the BCL (plus `System.Memory`-style polyfills for netstandard2.0 if needed). Pdf: one MIT-licensed PDF library. Dev tooling: PdfPig, PDFtoImage (MIT). No copyleft and no commercial licenses in shipped packages. |
| Size | Core ≤ ~10k LOC as a guideline. |
| Performance | 1,000 pages in under 10 s. |
| Memory (Q25) | Row sets are materialized. Only used columns are selected and filters are pushed down to SQL. A configurable **row limit** per report (default 500,000) fails early with a clear diagnostic. The largest realistic host report needs about 100–250 MB, well within the ≈ 1.2–1.5 GB usable in a 32-bit host process. |
| Security | Report XML is untrusted input: no code execution, no file or network access from formulas, and image paths restricted to a configured base folder. No raw SQL: the engine only generates parameterized `SELECT` statements (Q23), so a report can never write to the database. Read access is governed by the user's SQL Server permissions, as with Crystal. |
| Testing | Golden tests on the Page Model JSON and PDF hashes; public example reports with synthetic data; corpus comparisons run locally only (§10). |
| Versioning | The XML schema carries a version number. Breaking changes require a new namespace version and a migration note. |
| License | Open source; **MIT** recommended (Q17). |

---

## 10. Open-source constraints

The corpus is proprietary customer material, while the engine is public. That leads to these rules:

- **No corpus content in the repository**: no `.rpt` files, no converted XML, no data snapshots, no inventory output, and no report, database, table or field names from the corpus. The same holds for the host applications: no application, server, data source or printer names, no paths and no customer values. Commit messages follow the same rule. The corpus path is local configuration (e.g. an environment variable or an untracked `local.settings.json`). `.gitignore` excludes the working folders.
- Aggregated statistics, as in this document, are fine.
- The public test suite uses **synthetic reports and data** that reproduce the corpus feature patterns. Claude can generate these from the inventory statistics.
- No Microsoft fonts and no SAP binaries in the repository (§6, §8.1).

---

## 11. Phasing

| Phase | Content |
|---|---|
| **0 – Feasibility spike** (1–2 weeks) | CrystalBridge inventory (prototype already done) and extraction of 5 representative reports into XML; a minimal engine that renders text, fields and lines with one group to PDF (PDFsharp) from an x86 .NET 4.8 host and from .NET 8, reading from SQL Server through `ReportConnection`; a text-position diff end to end; the PDFsharp checks from Q19; the first cases of the **formula conformance suite** (Q26); the TrueType metrics reader with identical line breaks in PDF and GDI+ (Q27). **Go/no-go.** |
| **1 – MVP (host parity)** | All sections and subsections, nested groups, sorting, record selection, summaries, running totals, `Previous`/`Next`, formula subset (§4), conditional suppress and font formatting, styles, CanGrow/KeepTogether/suppressBlank, PageNofM, static images, lines and boxes spanning sections, **subreports**, parameters, PDF, **printing and preview** (Q20), CLI, XSD, diagnostics, the VB-friendly API, **`Data.SqlServer`** with `ReportConnection`, and converter, render and diff. **Acceptance:** the **44** Phase 1 host reports (46 of Q21 minus the 2 faulty reports deferred to Phase 2 in WP25) pass the Q14 thresholds. The hosts switch **report by report** (§17). |
| **2 – Corpus coverage and hardening** | Electronic invoices: PDF/A-3b container & embedded XML (B1, **WP28**, before hardening WP22 and public release WP23) and ZUGFeRD / Factur-X EN 16931 & XRechnung 3.0 generation (B2, **WP29**, follow-up after WP28; placement before or after WP23 decided after WP28); two faulty host reports (WP25, deferred from Phase 1); batch comparison over all corpus reports (546 in K7) and the long tail it finds, incl. formula and summary subreport links and the special field `FileAuthor`; hardening (WP22), performance, documentation, and first public release (WP23). |

**Phase 0 result (2026-11-21): Go** (Q39). All go criteria are met; details in [checks/S4_gonogo.md](checks/S4_gonogo.md).

Subreports moved from phase 2 to the MVP because 21 % of the corpus uses them. Charts, cross-tabs, barcodes, rich text and global variables are out of scope (§12).

---

## 12. Corpus inventory (Q12)

The 537 reports in the internal reference corpus define the feature set. All of them were scanned with an SDK-based inventory script, which later becomes `CrystalBridge inventory`. Figures are "number of reports using the feature" unless stated otherwise.

**Size**

| Item | Value |
|---|---|
| Reports / subreports | 537 / 230 (in 112 reports) |
| Objects per report | avg 62, max 187 |
| Formulas / conditional formulas | 12,665 / 3,087 |

**Used: in MVP scope**

| Area | What the corpus uses |
|---|---|
| Groups | 467 reports; ≤ 5 levels; all "on any change" |
| Multiple subsections | Details 282, PageHeader 168, ReportFooter 128, PageFooter 68 |
| Conditional suppress | 322 reports with conditional formatting, almost all suppress (section and object) |
| Suppress blank section | 337 |
| Running totals | Sum 199, Count 78, Max 70, Avg 4 |
| Summaries | Sum only (319) |
| Record selection | 260 |
| `Previous()` / `Next()` | 72 |
| CanGrow | 254 |
| Lines spanning sections | 75 |
| Static images | 86 |
| Parameters | 102; single discrete string, number or date values only |
| Joins via table links | 443 (up to 9 tables) |
| `PageNofM` / `TotalPageCount` | 209 / 13 |

**Rare: supported cheaply or by converter mapping**

- underlay (1), page number reset (1), newPageBefore (9)
- conditional newPageAfter (64), conditional font style/color (~30), conditional border (7)

**Not used: out of scope**

- charts, cross-tabs, OLE objects, blob images
- group selection, Top N, date grouping, specified-order grouping
- SQL expressions, SQL commands, stored procedures
- multi-value and range parameters, on-demand subreports
- variables (local, global or shared), `WhilePrintingRecords`, loops, Basic syntax
- summaries other than Sum (outside running totals)

**Second pass (check K7, 2026-11-18)**

The second pass dumps the complete report model of every report through Crystal's own XML serializer. It covers 546 corpus reports (9 more than the first pass) and the **55 host reports** (Q21). Figures are host / corpus reports; details in [checks/K7_inventory.md](checks/K7_inventory.md).

| Item | Host / corpus | Consequence |
|---|---|---|
| Multi-column Details | 0 / 0 | Q33 |
| Text objects with embedded fields | 0 / 0 | Q33 |
| `justify` | 0 / 1 | Q33 |
| Repeat group header | 37 / 262 | MVP (§3.3) |
| Link types | equal 39 / 289, left outer 15 / 252, right outer 0 / 1, "Advance" 1 / 43; operator always `=`; up to 5 field pairs per link | §5; Q34 |
| Subreport links on formulas or summaries | 0 / 27, 0 / 16 | phase 2 |
| Functions in host reports | 14 (no `Previous`/`Next`) | §4 |
| Hidden ("drill-down") sections with content | 12 / 171 | converted to `suppress` |
| Print at bottom of page, keep group together, area keep-together | 10 / 217, 4 / 27, 27 / 85 | Q30 |
| Report options: DateTime as Date, other nulls to default, case-insensitive strings | 42 / 502, 16 / 179, 18 / 82 | Q31 |
| Number fields in Crystal's default format | 43 / 489 | Q32 |
| Suppress if zero, no leading zero, no minus sign | 20 / 319, 3 / 142, 1 / 29 | converter maps to .NET format sections |
| Font "Arial (W1)" | 2 / 53 (WP13 finding 19; K7 counted 0) | Q35 **Settled 2026-12-02 (WP26.2):** Crystal draws it as **Microsoft Sans Serif** (measured on the host report that uses it); the converter writes that font and logs the approximation. Its widths are within 0.2 pt of Arial over a line. |
| Sections taller than the page body | 0 / 0 | – |

---

## 13. Decision log and open questions

### Resolved

| # | Question | Decision |
|---|---|---|
| Q1 | Formula language | Crystal syntax subset with its own parser and interpreter. Corpus: no Basic syntax at all. |
| Q2 | Evaluation-time model | No variables in the MVP; adding them in phase 2 was planned. **Corpus finding:** no variables and no `WhilePrintingRecords` at all, so the model is dropped entirely. `WhileReadingRecords` (3 uses) is accepted and ignored. |
| Q3 | DB access in the engine | Not in the core. The `Data.SqlServer` package (which replaces the earlier `Data.AdoNet` idea after Q18) generates and runs a `SELECT` from the structured `<Data>` model (Q23) over a host-configured `ReportConnection`. |
| Q4 | Rendering library | SkiaSharp at first; **superseded by Q19** (PDFsharp 6), then by Q45 (own writer). |
| Q5 | Default unit | pt, with mm/in/tw suffixes. |
| Q6 | Output formats in v1 | **PDF only** as a file format. The Page Model JSON stays a dev/test artifact; PNG is dev tooling only. Printing and preview were added by Q20. |
| Q7 | Comparison data | Data snapshot rebound through a DataSet; the live database as fallback. **Revised by Q40:** both engines read the same database live (the local test copy or the synthetic parity database); DataSet rebinding stays for golden tests. |
| Q8 | Charts | Skipped for v1. Corpus: no charts. |
| Q9 | Cross-tabs | Planned for phase 3 if needed. Corpus: no cross-tabs, so **dropped**. |
| Q10 | Multi-column Details | **Dropped** (Q33): no corpus report uses them (K7). |
| Q11 | Lines and boxes spanning sections | MVP, with a `toSection` attribute. Corpus: 75 reports. |
| Q12 | Which corpus drives the scope | The internal corpus of 537 reports (location kept in local configuration). Results in §12. |
| Q13 | Crystal version and SDK | CR for VS 13.0.39 (SP39), 64-bit, plus the 32-bit runtime; SDK 13.0.4000.0 with RAS in the GAC; all 537 reports load (§8.1). |
| Q14 | Parity thresholds | Structure must match exactly; text positions within 2 pt / 1 line for ≥ 90 % of runs; pixel diff informational only. **K2:** a run is a line of a text object (start position by alignment, content); the reference is Crystal's print path to a fixed 600 dpi PDF printer. |
| Q15 | XML or JSON/YAML | XML. |
| Q16 | Target framework | Multi-target as recommended, **plus netstandard2.0** so that VB.NET applications on .NET Framework 4.8 can reference Core and Pdf (Data.SqlServer targets net48 directly). This reverses the earlier "no .NET Standard" advice. The CLI stays on net10.0. |
| Q17 | License | Open source. MIT recommended (permissive, fits all dependencies). Corpus confidentiality rules in §10. |
| Q18 | How do the host applications supply data today? | Analysed in the three host applications (names and paths kept in local configuration, §10). Result: **option A**, Crystal connects to SQL Server itself. Additional requirement: the engine connects with the **same SQL Server name** the host application uses, so only one connection is configured. Details and consequences in §15. |
| Q19 | PDF backend | **Superseded by Q45** (own PDF writer, WP31, 2026-12-23). Before: **PDFsharp 6** (MIT, pure managed, no native binaries), subject to the phase 0 checks: fonts embed and subset correctly, PdfPig extracts text with correct positions, output is deterministic. The host analysis confirms the choice: two of the three host executables run as **x86** (§15). **Phase 0 result (K1, K1b):** pinned to **6.2.4**, the last MIT version (6.5+ is AGPL-3.0); determinism and own XMP through a small post-save layer (architecture AD23). |
| Q20 | Screen preview and direct printing | **GDI+ renderer over the Page Model** in `SimpleReports.WinForms`, in the MVP: `Print(printerName)` for silent printing, `PrintPreviewDialog` as the viewer (§6). Rejected: opening a PDF reader. It changes the modal behaviour, depends on the reader installed per user, leaves temp files behind, and cannot print silently to a named printer. Hosts can still call `RenderPdf` and open the file themselves. |
| Q21 | Which reports first | MVP parity is measured on the **reports the three host applications call from live code: 46** (K15; the earlier count of 55 included 9 Access reports that occur only in commented-out code). The rest of the corpus is phase 2 coverage. |
| Q22 | Field naming | Crystal naming `{alias.field}`, one flat row set per (sub)report (§3.1, §4). `Text` has no embedded fields (Q33), so no brace escape is needed. |
| Q23 | Query representation | Structured `<Data>` model (tables, links, typed fields); the engine generates parameterized T-SQL `SELECT`; **no raw `<Sql>`**; views for anything the model cannot express (§5, §9). |
| Q24 | Subreports | Embedded in the parent file; images as separate files; one query for all instances, split by link value; instance isolation for `Previous`/`Next`, running totals and `RecordNumber` (§3.7). |
| Q25 | Processing model and memory | Materialized row sets; data phase, layout phase, page-count phase with a second layout only when `TotalPageCount` affects the layout; configurable row limit (§3.5, §6, §9). |
| Q26 | Formula and formatting semantics | Crystal's behaviour is normative; Number = double, Currency = decimal; default culture = host's current culture; formula conformance suite against Crystal (§3.6, §4). **K8:** 337 cases measured, incl. nulls, collation, rounding, default formats and the report options ([checks/K8_semantics.md](checks/K8_semantics.md)). |
| Q27 | Text measurement and Page Model | TrueType metrics reader in Core; the Page Model holds pre-broken lines and is a versioned contract (appendix of the architecture document); renderers only draw (§2, §6). |
| Q28 | Error model and API | No UI from the engine; one `ReportException` plus `TryRenderPdf`; English diagnostics with stable codes; no static state, one `ReportEngine(connection)` per application; synchronous API (§5.1). |
| Q29 | Migration and coexistence | Per-report switch through a small helper in each host; delivery as NuGet packages from a local feed until the first public release; acceptance per report by the Q14 diff plus a human sign-off (§17). |

| Q30 | Layout properties used by host reports but missing in §3.3 (K7) | **MVP:** `printAtBottomOfPage` on sections (10 host reports), `keepTogether` on areas (27) and on groups (4) (§3.3). |
| Q31 | Report options with semantic effect (K7) | Report-level options `convertOtherNullsToDefault` (16 host reports) and `caseInsensitiveStrings` (18), written by the converter; semantics pinned by K8 and K10. **Revised after K10:** "Date-Time to Date" (42) is carried as each field's stored type in `<Data>`, not as an option (§3.6). |
| Q32 | Crystal's "system default" formats (43 host reports) | K8 pins the defaults for Number, Currency and Date in de-DE; the converter writes an explicit format for every field (§3.6). |
| Q33 | Planned features without use (K7) | **Dropped:** embedded fields in `Text` and the `{{` escape (0 reports), `justify` (0 host, 1 corpus report), multi-column Details (0, Q10) together with the column cursor. |
| Q34 | Link type "Advance" | **Settled by K15:** "Advance" marks a link whose field pairs use different operators (e.g. `=`, `=`, `<=`); RAS stores only the type, Crystal's generated SQL shows the operators. No live host report uses it, so it is phase 2: `<Link>` gets an optional operator per pair, and the converter reads the operators from Crystal's SQL. |
| Q35 | Font face "Arial (W1)" (53 corpus reports, 2 host reports, WP13 finding 19) | **Revised 2026-12-01 (WP26):** WP13 found 2 host reports using "Arial (W1)" (currently mapped to Arial). Confirm with a Crystal print check in WP26 what Crystal draws (the engine API reports Microsoft Sans Serif), then map accordingly in the converter before WP15. |
| Q36 | Words of `PageNofM` (S3) | **Decided 2026-11-21: the report culture.** Crystal takes the words from its installed language (the German runtime prints "Seite N von M"), not from the culture. The engine uses the report culture (§3.6): German cultures print "Seite N von M", all others "Page N of M". The hosts run in German, so their output matches Crystal's. |
| Q37 | Duplicate records (S3) | **Decided 2026-11-21: not merged.** The SQL Crystal reports through its SDK (`GetSQLStatement`) starts with `SELECT DISTINCT`, which suggested that records equal in all used fields print once. The printout disproves it: in a host report with two such records, Crystal printed both and summed both. The engine therefore keeps every record, as Crystal does. The owner first decided to merge on the basis of the SQL text; that decision was reversed when the printout was checked. The order of records with equal sort keys is decided in Q38. |
| Q38 | Records with equal sort keys (S3) | **Decided 2026-11-21, refined 2026-12-01 (PQ2):** When the sort keys of a report (group fields, then record sort) do not identify a record uniquely, Crystal prints tied records in the order SQL Server returns them for its own query, which the engine cannot reproduce (S3: R5 loses 11 % in level 2, and page headers show another record). The converter (`CrystalBridge extract`) writes a warning to the conversion log when the sort keys are not unique (judged from the table's primary key and unique indexes over the sorted fields). **WP13 found 33 of 46 host reports warn (12 read a table without a unique key):** the owner edits the `.rpt` only where ties visibly alter headers, group breaks, running totals or page splits on real data (such as R5); for the rest, parity runs on unique-key synthetic data (WP18) or an `export-data` snapshot, `.report.xml` may gain a deterministic tie-breaker `<Sort>` afterwards (G5), and harmless adjacent-row swaps are accepted at sign-off. |
| Q39 | Phase 0 go/no-go (S4) | **Decided 2026-11-21: Go.** Every go criterion of the implementation plan (§3) and the test plan (§8) is met: K1, K3 and K9 pass; K2 passes without its fallback; K4 found Crystal's rule; K8 has 337 cases; the x86 smoke passes; level 2 is 88.8–100 % on the five S3 host reports, with level 1 passing on all five; K13 is 6× below its limit. T-DET-02 passes after a fix found in S4 (the XMP UUIDs now come from the Page Model hash). T-FONT-04 holds by design and gets its test in WP10. Subreports, and the line breaks of growing text, are not measured on host reports yet; they are tracked as risks (RK24, RK20, RK22). The spike code in `src/` is the base of phase 1; WP7 and WP8 restructure the band processor and the paginator. Phase 1 is re-estimated at 79–124 days. Review: [checks/S4_gonogo.md](checks/S4_gonogo.md). |
| Q40 | Parity data without capture mode | **Decided 2026-11-21: synthetic data.** The owner ruled out capture mode (snapshots written by the host helper module on the test systems). Reports whose data the local test copy lacks (subreports: 4–13 rows; staging tables) are compared against Crystal on a **synthetic parity database** on the dev PC: same table definitions as the test copy, filled per report by a generator from a data profile that covers the subreport cases and the report's conditional branches (test plan §5.1). Both engines read it live. Real data is checked only in the human sign-off on the test system. Risk RK26: synthetic data can miss patterns of real data. |
| Q41 | Data that is not in a database (backlog B3, in-memory and CSV part) | **Decided 2026-11-25:** a new optional package `SimpleReports.Data.InMemory` (netstandard2.0, net10.0; depends only on Core): an in-memory provider that joins registered tables along `<Link>` with a hash join in SQL Server's semantics (null never matches, Crystal's string equality, AD41 for unenforced links), plus `CsvDataProvider(folder)` with one CSV file per table (§5). Q3 stays: Core does no joins. First consumer: the sample application ([sample_bakery_app.md](sample_bakery_app.md)). Work package WP20. PostgreSQL and ODBC stay in backlog B3. |
| Q42 | Numbers too wide for their field (WP13 finding 14) | **Decided 2026-11-29, as recommended:** a number that does not fit its field prints as `#` characters, as Crystal does by default; an attribute allows clipping instead (Crystal: "Allow Field Clipping"; RAS does not expose it, so the converter cannot read it; measured 2026-12-01: off in a new report, where the numbers print as `#`). Until then the engine clips the text, which can show a wrong number. The exact rule (when a number counts as too wide, how many `#`) comes from a Crystal case first (WP26.2, [checks/WP26_templates.md](checks/WP26_templates.md)). **Built 2026-12-02 (WP26.2, [checks/WP26_layout.md](checks/WP26_layout.md)):** too wide means the text plus the width of a minus sign (for a number without one) is wider than the field, in whole twips; then as many `#` as fit print from the left edge. `allowClipping="true"` on `<Field>` cuts the number off instead. |
| Q43 | Empty reports ("Suppress Printing If No Records", WP13 finding 16, PQ1) | **Decided 2026-12-01, as recommended:** new option `<Options suppressIfNoRecords="true"/>` (default `false`, preserving intentional empty-state pages such as `daily_revenue`). When `true` and the main report has zero rows after selection, layout returns a 0-page `PageModel`: `Print` spools nothing, `ShowPreview` shows an empty-report notice without printable pages, `TryRenderPdf` succeeds with `RowCount = 0, PageCount = 0` without writing a file, and `RenderPdf` raises SR5003 (architecture AD46). Because RAS XML does not expose Crystal's flag, `CrystalBridge render` writes `crystal.empty.json` on 0-page printouts and `sr diff --batch` compares 0 pages vs 0 pages as PASS (revealing mismatches on empty-result parity runs so converted reports set the option where Crystal has it). **Measured 2026-12-01:** 33 of 46 host reports print nothing without records ([checks/WP26_templates.md](checks/WP26_templates.md)); the designer of Crystal Reports for Visual Studio cannot set the flag. **Built 2026-12-02 (WP26.3).** The empty run in `CrystalBridge extract --database` sets the option where Crystal prints nothing. |
| Q44 | Electronic invoices – PDF/A-3b with embedded XML (B1) and ZUGFeRD / Factur-X & XRechnung 3.0 generation (B2) | **Decided 2026-12-15** ([einvoice_spec.md](einvoice_spec.md) `EI-Q1`–`EI-Q14`, [einvoice_plan.md](einvoice_plan.md) `EI-P1`–`EI-P5`): **B1 (`WP28`)** extends `SimpleReports.Pdf` with PDF/A-3b conformance (CC0 sRGB ICC `OutputIntent`, PNG transparency handling, general `/AF` embedded files + `PdfOptions.ForFacturX(...)` profile detection/cross-check, deterministic UTC/`UtcOffset` timestamps and post-save XMP incremental update over pinned PDFsharp 6.2.4), `Report.RenderPdf`/`TryRenderPdf(..., PdfOptions)`, `PreviewOptions.PdfOptions`, CLI flags, and `SR5050`–`SR5059` diagnostics; `AD46` 0-page behaviour is unchanged. **B2 (`WP29`)** adds the optional zero-dependency `SimpleReports.ZugFerd` package (VB.NET-friendly EN 16931 / `BASIC` / `BASIC WL` / `XRechnung 3.0` invoice model incl. 0 %-VAT exemption reasons, `BG-3` preceding invoice and line allowances/charges, in-house deterministic CII D16B `XmlWriter`, `Diagnostic[]` + `SR6001`–`SR6099` validator, throwing/`Try*` APIs, and `samples/Bakery` export). Dev-only Java validators (veraPDF, Mustang/KoSIT) run under `Category=EInvoice` (configured in `local/einvoice.json`, enforceable via `-RequireEInvoice`). B1 (`WP28`) runs next before `WP22`/`WP23`; B2 (`WP29`) placement relative to `WP23` is decided after `WP28`. |
| Q45 | Own PDF writer instead of PDFsharp (B8) | **Decided 2026-12-22** ([pdf_writer_spec.md](pdf_writer_spec.md) `PW-Q1`–`PW-Q10`, [WP31_plan.md](WP31_plan.md)): `SimpleReports.Pdf` gets an own writer without third-party dependencies, before release 1.0 (**WP31**). Gate: at most 50 % of PDFsharp's time in each of 19 scenarios on net48 x86 and net10.0 x64, files at most 10 % larger (75 % for transparent PNG and BMP), same appearance. **Done 2026-12-23:** the gate has passed ([checks/WP31.9_gate.md](checks/WP31.9_gate.md)); Q19 is superseded. |

### Open

None. The architecture-readiness review (§16), the K7 questions (Q30–Q35), the spike questions (Q36–Q40) and Q41–Q45 are resolved.

---

## 14. Next steps

All pre-Phase-0 and Phase 0 setup steps below are done; live project tracking and next steps are maintained in [implementation_plan.md](implementation_plan.md) §7.

1. ~~Check production row counts for the tables used by the host reports, to confirm the Q25 memory estimate.~~ Done in check K11 (2026-11-19): largest host report ≈ 126 MB ([checks/K11_rowcounts.md](checks/K11_rowcounts.md)).
2. ~~Repository: git initialised (2026-11-04), `.gitignore` excludes `/local/` and `*.rpt`; `LICENSE` (MIT), `build.ps1`, `CLAUDE.md` and `AGENTS.md` added.~~ Done (S1, WP1, IMP-1).
3. ~~Write the implementation plan, based on the software architecture ([architecture.md](architecture.md)) and the test plan ([test_plan.md](test_plan.md)).~~ Done ([implementation_plan.md](implementation_plan.md)).
4. ~~Phase 0 spike (K1–K15, S1–S3).~~ Done (2026-11-19).
5. ~~Write the XSD v1 and `doc/reference.md`.~~ Done (WP2, WP16).
6. ~~Go/no-go review based on the spike results.~~ Done in S4 (2026-11-21): **Go** (Q39).

---

## 15. How the host applications use Crystal today (Q18 analysis, 2026-11-04)

Three VB.NET applications on .NET Framework 4.8 are to move to SimpleReports. What they do with Crystal today, and what that means for the engine:

| # | Finding | Consequence for SimpleReports |
|---|---|---|
| H1 | **No `SetDataSource` anywhere.** Every live report reads directly from SQL Server through a user ODBC DSN stored in the `.rpt`. The database name in the `.rpt` is empty, so it comes from the DSN. Access sources only remain in reports that are no longer called. | Data access by the engine itself is the normal case for migration, not an option. The converter must produce a complete `<Data>` model (tables, links, fields) for every report and subreport (§5, Q23). Access sources are out of scope. **K12 (2026-11-19):** one host now binds an in-memory journal to two reports with `SetDataSource` (→ `SetData`, AD34). |
| H2 | The applications read the **SQL Server name from a one-line server file**. They build a SqlClient connection string (`Data Source=<server>; Initial Catalog=<db>; Integrated Security=true`) and create the ODBC DSN from it at start-up. | New **`ReportConnection`** in the host API. The application passes its server name, or its ready-made SqlClient connection string, once. The engine connects through **SqlClient with Windows authentication**, so it needs no ODBC DSN. |
| H3 | On **test systems** every table of a report and its subreports is redirected to another database (e.g. an autotest database) after loading, and the `.rpt` stays unchanged. | `ReportConnection` has a **database override** that applies to the main report and all subreports. One setting replaces the redirect loops. |
| H4 | The host code builds **record selection formulas at runtime in Crystal syntax**, e.g. `{table.no} >= 100 and {table.no} <= 200` (28 call sites). `"-"` clears the report's own formula. | The API accepts a runtime record-selection formula that replaces the report's own. This confirms Q1 (Crystal syntax). To avoid reading whole tables, the engine **translates simple selection formulas into a SQL `WHERE`** (comparisons, `and`/`or`/`not`, `in`, ranges, against literals and parameters). It filters in memory whatever cannot be translated, as Crystal itself does. |
| H5 | **Parameters are set by position** (`SetParameterValue(0…4, …)`). The type is guessed from the string value (date, then integer, then text). | `SetParameter(index, value)` in addition to `SetParameter(name, value)`. Parameter order is preserved in the XML. `SetParameterFromText(index, text)` converts by the declared type, so the guessing is not carried over (AD45). |
| H6 | A convention `"*+,x,old,new"` swaps a **table for another table** at runtime, e.g. a copy table (13 call sites). | `report.ReplaceTable("old", "new")`, applied to the generated query. |
| H7 | **Outputs:** PDF export (all three applications, for e-mail, archive and portal upload), a **screen viewer** (11 call sites), **direct printing** to a named printer (6 call sites). | PDF covers only part of it, so a viewer and printing are needed (Q20). |
| H8 | The nightly run checks **"no rows"** before exporting, so it never uploads an empty PDF. | The API exposes the row count of the main data source, e.g. `report.RowCount` or a `NoData` result. |
| H9 | **Bitness:** two of the three host executables are x86 (one also has x64 configurations); a shared core library is AnyCPU. | The engine and PDF backend must be pure managed (AnyCPU). This confirms Q19. |
| H10 | **Scope:** about 60 distinct report files are referenced in code; 54 of them are in the corpus. **K15:** 46 are called from live code (all in the corpus, all SQL Server); the others occur only in comments. | See Q21. |

### 15.1 Connection API (sketch)

```vb
' once at application start, from the same server file the application already uses
Dim connection = ReportConnection.SqlServer(servername, "maindb")
' or: ReportConnection.FromConnectionString(appConnectionString)

' test system: redirect all tables of all (sub)reports (WithDatabase returns a new, immutable connection)
If isTestSystem Then connection = connection.WithDatabase("maindb_autotest")

' one engine instance per application, kept e.g. in a module (Q28)
Engine = New ReportEngine(connection)

Dim report = Engine.Load(path)
report.SetParameter(0, CDate(fp1))
report.RecordSelection = "{tabx.nr} >= 100 and {tabx.nr} <= 200"
report.ReplaceTable("tabx", "tabx_copy")
If report.RowCount = 0 Then ...
report.RenderPdf(target)          ' or report.Print(printerName) / report.ShowPreview() (Q20)
```

- Package: **`SimpleReports.Data.SqlServer`**, which replaces the generic `Data.AdoNet` idea. It targets **net48**, using the in-box `System.Data.SqlClient`, so it has no dependencies and works for x86. It also targets **net10.0**, using `Microsoft.Data.SqlClient`, for the CLI and tests.
- The core stays database-agnostic (Q3). `SetData(DataTable)` remains for hosts and tests that supply their own rows.
- Credentials never appear in report files. The `.report.xml` holds only the structured data model (Q23). Server, database and authentication come from the host, or from `--server`/`--database` options or an environment variable on the CLI.

---

## 16. Architecture-readiness review (2026-11-04)

**Status (v0.5): resolved.** All eight questions (Q22–Q29) were decided as recommended and folded into the body. All contradictions R1–R8 are resolved. The specification is ready for the software architecture. One remaining check is not a decision: the production row counts (§14).

Original verdict (v0.4): the functional scope was clear and backed by data: features (§3, §12), formula subset (§4), host integration (§15), outputs (Q6, Q20) and quality targets (Q14). Several cross-cutting **contracts** were still ambiguous or contradictory. They decide the module boundaries and interfaces, so an architecture written at that point would have had to guess them. Q22, Q23, Q25 and Q27 were blocking; Q24, Q26, Q28 and Q29 could have been settled while writing the architecture. The questions below are kept for the record; each carries its decision.

### Contradictions found

| # | Where | Contradiction | Resolved by |
|---|---|---|---|
| R1 | §3.2 vs §15 (H4) | Fields are referenced as `{dataSource.field}` (`{main.Amount}`), but host-built selection formulas and all corpus formulas use Crystal's `{table.field}` (`{tabx.nr}`) across several joined tables. | Q22 (decided) |
| R2 | §3.2 `<Query>` vs §15 (H3, H4, H6) | `<Query>` is free-text SQL, yet the engine must swap tables, redirect the database and add a `WHERE` to it. That needs SQL parsing or a structured query model. | Q23 (decided) |
| R3 | §9 security vs §15 | Report XML is called untrusted input, but it carries SQL that the engine runs under the user's Windows account. | Q23 (decided) |
| R4 | §6 / §9 vs §3.5 | "Single forward pass" and "memory grows with page count, not record count" conflict with sorting, group totals shown in group **headers** (Crystal pre-computes them), and `Next()` look-ahead. | Q25 (decided) |
| R5 | §6 vs §4 | `TotalPageCount` is "resolved without re-layout", but formulas may use page numbers to **suppress sections** (161 corpus reports use `PageNumber` in formulas, 13 use `TotalPageCount`). That changes the layout. | Q25 (decided) |
| R6 | §6 vs Q20 | Layout measures text "through PDFsharp's font resolver", but Core must not depend on the PDF package, and the GDI+ renderer must reproduce the same line breaks. | Q27 (decided) |
| R7 | §5.1 vs §15.1 | "No static mutable state" vs `ReportEngine.DefaultConnection` as a static property. | Q28 (decided) |
| R8 | §4 vs Crystal | Numbers are typed `decimal`; Crystal uses `double` for Number. Rounding, `ToText` defaults and null behaviour are not specified, although they decide whether the parity thresholds (Q14) can be met. | Q26 (decided) |

### Questions raised by the review (all decided)

**Q22 – Field naming and the row model of a report** *(blocking)*

Crystal reports join up to 9 tables and reference fields as `{table.field}`, with aliases for tables used twice (e.g. `{tabx_1.nr}`). The host applications build selection formulas with those names (H4).

- A: Keep Crystal's naming. A report has **one flat row set per (sub)report**; its columns are named `alias.field`; formulas use `{alias.field}` exactly as in Crystal. The name `main` disappears.
- B: Rename to `{dataSource.field}` (the current §3.2 sketch). Every formula and every host-built selection would need rewriting.
- Also needed: an escape rule for literal braces in `Text` with embedded fields.
- **Recommendation: A.** Converted formulas and host code stay unchanged, which is the point of Q1. Embedded fields in `Text` use `{…}`; a literal brace is written `{{`. *(Superseded by Q33: `Text` has no embedded fields.)*

**Decision:** as recommended

**Q23 – How queries are represented** *(blocking)*

The engine must swap tables (H6), redirect the database (H3), push selection formulas down as `WHERE` (H4), filter subreports by their link fields, and know the column types.

**Options**

- **A: free-text SQL** in `<Query>`, written by the converter from the Crystal links.
- **B: a structured data model**, like Crystal's own:
  - `<Table name alias>` elements, `<Link from to type="inner|leftOuter">` and the used fields with their types;
  - the engine generates the T-SQL `SELECT … FROM … JOIN … WHERE … ORDER BY`;
  - identifiers are bracket-quoted and all literals become `SqlParameter`s, so there is no injection risk.
- **Raw `<Sql>` escape hatch** (considered as an add-on to B): a complete SQL text in the report, passed to SQL Server unchanged. It would cover Command objects, `UNION`, CTEs and stored procedures, which the structured model cannot express. SQL Server runs whatever the text says, including `UPDATE`, `DELETE`, `DROP` or `EXEC`, with the Windows rights of the user. It would therefore only be acceptable from report folders the host declares as trusted in code (e.g. `TrustedReportFolders`), which is a weak protection: anyone who can write to that folder can add SQL.

**Comparison**

| Requirement | A: free-text SQL | B: structured tables/links |
|---|---|---|
| SQL generation from Crystal links | in the converter (~300–500 LOC) | in the engine (~400–700 LOC: joins incl. left outer, aliases, quoting, parameters, ORDER BY) |
| Database redirect for test systems (H3) | free (connection's database) | free |
| `WHERE` pushdown (H4) and subreport link filter | wrapper `SELECT * FROM (<sql>) q WHERE …`, no parsing needed | appended directly |
| Swapping a table (H6) | text replacement on identifiers is fragile with aliases, comments and partial matches; reliable only with a T-SQL parser (Microsoft ScriptDom, ~2–3 MB) | rename one `<Table>` element |
| Offline validation (C3, no database) | needs a separate `<Field>` list kept in sync with the SQL by hand | fields and types are part of the model |
| No writes to the database | only by parsing the SQL or through database permissions | by construction: only `SELECT` is ever generated |
| Crystal join semantics (link types, unenforced joins dropping unused tables) | baked into SQL text by the converter | modelled explicitly |

The formula-to-`WHERE` translator (~300–500 LOC) is needed in both. B costs roughly **300–500 LOC more** in the engine than A.

**Corpus facts**

- All data sources in the 537 reports and 230 subreports are plain tables (130 distinct).
- There are no Command objects, no stored procedures and no SQL expression fields.
- No report writes to the database. Crystal only issues `SELECT` for table-based reports, and formulas cannot write.
- Nothing in the corpus needs `<Sql>`.

**Security (R3), precisely**

- With B a report can only **read**: the engine never generates anything but a `SELECT`.
- It does *not* restrict *which* tables a report reads. A report declares its own tables, so it can read anything the user's Windows account may read.
- The security boundary for reading stays the SQL Server permissions of that account, exactly as with Crystal today.

**Decision: B, without the `<Sql>` escape hatch.**

- The structured model of tables, links and typed fields is the only way a report gets data. The engine generates parameterized T-SQL `SELECT` statements from it.
- No raw SQL in report files, and therefore no trusted-folder concept.
- If a future report needs SQL the model cannot express (aggregation, `UNION`, procedure logic), the answer is a **database view**, which the report reads like a table.
- SQL → formula type mapping (`datetime` → DateTime, or Date when the field's stored Crystal type is Date (Q31), `date` → Date, `bit` → Boolean, `int`/`float`/`decimal` → Number, `money` → Currency, `(n)varchar` → String) is part of the XSD and the architecture.
- Consequences for the rest of this document: `<Query>` in §3.2, §5 and §15 has been replaced by the structured model, and the field references in the §3.2 sketch follow Q22.

**Q24 – Subreports: packaging, data retrieval and layout**

230 subreports in 112 reports.

- **Packaging.** Recommendation: the subreport is **embedded** in the parent XML as a nested `<Subreport name>` with the full report structure, as in Crystal; one file stays one report. Images are stored as **separate files next to the report** and referenced by relative path, because base64 would bloat the XML Claude has to read. There is no include mechanism in v1.
- **Instance (definition).** A subreport object sits in a section of the parent report. Every time that section is printed, the subreport runs once more, using the link values of the current parent row. Each run is an **instance**.
  - Example: a subreport "Positions" in the Details section of an invoice list, linked by invoice number. With 500 invoices it is printed 500 times: 500 instances, each showing the positions of one invoice.
- **Data.** Crystal runs the subreport query once per instance, filtered by the link fields. Options:
  - A: **one query per instance**, e.g. `SELECT … FROM positions WHERE invoiceNo = @link`. Simple, but 500 invoices mean 500 round trips to SQL Server (N+1).
  - B: **one query for all instances.** All rows are read once, then split in memory by link value, and each instance gets only its own slice.
  - Recommendation: B by default, with A as a fallback for very large subreport tables. The memory estimate in Q25 supports B.
- **Instance isolation (applies to A and B).** Each instance is a separate, fresh run, as in Crystal:
  - `Previous({field})` / `Next({field})` inside a subreport see only the rows **of the current instance**. On the first row, `Previous` returns null (`PreviousIsNull` is true); on the last row, `Next` returns null. They never see the rows of the previous instance or the parent's rows.
  - Running totals and `RecordNumber` restart with each instance.
  - B must therefore give each instance an isolated row list (a slice), not a window into the shared row set.
  - Example of what breaks otherwise: a subreport hides repeated article names with `Previous({pos.article}) = {pos.article}`. If invoice 1 ends with article X and invoice 2 starts with X, invoice 2 must still print X on its first line.
- **Layout semantics to specify:**
  - a subreport prints only its report header/footer, group and details sections, never page header/footer;
  - it can grow and break across pages inside its parent section;
  - a "suppress blank subreport" rule.

**Decision:** as recommended

**Q25 – Processing model and memory** *(blocking)*

- Proposal: **materialize** the row set of each (sub)report. Crystal does the same and the reports are small. Then:
  1. **Data phase:** push `ORDER BY` and `WHERE` to SQL where possible, otherwise sort and filter in memory. Compute all group summaries in one pass, so group headers can show group totals.
  2. **Layout phase:** run a forward pass that evaluates running totals, `Previous`/`Next` and conditional formatting, and produces the Page Model.
  3. **Page-count phase:** if any layout-affecting formula uses `TotalPageCount`, run the layout a **second time** with the known total (Crystal does the same); otherwise only patch the placeholders.
- NFR replacement for §9: target a row-count limit (e.g. ≤ 1 million rows per report) instead of "memory independent of record count".
- **Recommendation:** as proposed. Streaming is not worth its complexity for this corpus.

**Memory estimate (order of magnitude, 2026-11-04)**

Basis: table sizes in the local test copy of the host database, and the tables used by the 54 host reports and their 28 subreports (inventory).

| Item | Data | Estimate |
|---|---|---|
| Typical host report table | ≤ 3,000 rows (master data, articles, per-day staging tables) | < 5 MB |
| Largest table used by any host report | ≈ 23,000 rows × 104 columns | all columns: ≈ 23k × 104 × ~40 B ≈ **95 MB**; only the ~30 used columns (Q23 selects only used fields): ≈ **25–30 MB** |
| Joins (N:1 lookups, e.g. customer, article) | add columns, not rows | + 20–50 % |
| Subreports, option B | largest subreport table ≈ 3,000 rows; all instances together | < 5 MB |
| Page Model | ~100 primitives × ~200 B per page | ≈ 20 KB/page → 1,000 pages ≈ 20 MB |
| PDF being built | | ≈ 10–50 MB for 1,000 pages |
| **Peak for the largest realistic host report** | | **≈ 100–250 MB** |

Assumptions: ~40 B per materialized value (boxed value plus reference; strings by length). Typed column storage would roughly halve this.

**The binding limit is the 32-bit address space, not the PC's RAM.** Two hosts run as x86 (§15, H9). A 32-bit .NET Framework process can use about 1.2–1.5 GB in practice (2 GB address space minus fragmentation), and the host's own data and the UI already use part of it. Crystal runs in the same process today and has the same limit.

**Risk assessment**

- **Host reports as they are used today: low.** The peak is a factor of about 6–15 below the usable address space. Typical reports need well under 50 MB.
- **Speed**: reading 23k rows takes well under a second. Option B (one query for all subreport instances) saves the N+1 round trips of option A: 500 instances × 2–10 ms ≈ 1–5 s with A, versus ≈ 0.05 s with B.
- **Real risk: unfiltered queries on large history tables.** The largest table in the database has ≈ 3 million rows and is not used by any host report. A report over it without a selective `WHERE` would need ≈ 3–4 GB and fail in an x86 process; Crystal would be impractically slow there as well (tens of thousands of pages).
- **Mitigations** (part of the architecture):
  1. selection pushdown to SQL (H4), so only needed rows are read;
  2. only used columns are selected (Q23);
  3. a configurable **row limit** per report (default e.g. 500,000), which fails early with a clear diagnostic instead of running out of memory;
  4. typed column storage instead of boxed values, if measurements show a need.
- **Caveat (resolved by K11, 2026-11-19):** the local database is as large as production, since no host application is in production yet. Measured worst case for the largest host report: ≈ 126 MB.

**Decision:** as recommended

**Q26 – Formula and formatting semantics: what is the reference?**

Parity depends on details that are not specified yet:

- Number type: Crystal uses `double` for Number and a fixed-point type for Currency.
- Rounding: `Round` in Crystal rounds half away from zero; .NET's default is banker's rounding.
- Null handling: nulls propagate unless "convert null to default" is on, and reports can fail on nulls.
- String comparison: case sensitivity.
- Integer division and type coercion: number ↔ string with `+`.
- Default formats: `ToText` and default field formatting (decimals, thousands separator, date format).
- Culture source: Crystal uses the Windows regional settings at runtime; the spec says per-report `culture`.

**Recommendation:**
- **Crystal's behaviour is the reference.** Number is `double` and Currency is `decimal`, as in Crystal.
- The default culture is the host's current culture, overridable per report and per call.
- Build a **formula conformance suite** in phase 0. CrystalBridge evaluates each test formula in a generated one-line Crystal report, and the engine must produce the same text.

**Decision:** as recommended

**Q27 – Text measurement and the Page Model contract** *(blocking)*

Layout, the PDF writer and the GDI+ printer must agree on line breaks and positions (R6).

- A: Core contains a small **TrueType metrics reader** (advance widths and kerning off, about 300–400 LOC). It resolves font family and style to a file through a font folder list (Windows fonts, the configured folder, Liberation fonts in CI). Layout breaks text into lines; the Page Model stores **pre-broken lines with exact positions**; renderers only draw.
- B: Each renderer supplies a measurer. That is simpler at first, but the PDF and the printout would break lines differently.
- The **Page Model must be specified as a versioned contract** because three renderers and the golden tests depend on it:
  - units (pt) and the coordinate origin;
  - primitives (text line, line, rectangle, image);
  - font references, colours, clipping rules;
  - page size and orientation per page.
- **Recommendation: A**, with the Page Model schema as an appendix of the architecture document.

**Decision:** as recommended 

**Q28 – Error model and API contract**

- **Runtime errors**: what happens on a formula runtime error (division by zero, null, bad conversion), a missing font or image, an untranslated formula, or an SQL error?
  - Crystal aborts and shows an error dialog; the hosts show `MsgBox`.
  - Recommendation: the engine never shows UI (except the preview dialog itself). It throws a single `ReportException` with diagnostics; a `TryRender…` variant returns a result object for the nightly run.
  - Untranslated formulas are a validation error, and a report that has them does not render.
- **Static state (R7)**: recommendation: no static default. Hosts create **one `ReportEngine(connection)` instance** and keep it in a module, and `WithDatabase` returns a new connection object.
- **Threading and async**: synchronous API only; one report instance per thread; the engine instance is thread-safe.
- **Message language**: diagnostics in English with stable codes; hosts translate the codes they show to end users if needed. `PrintPreviewDialog` follows the .NET language pack.

**Decision:** as recommended

**Q29 – Migration and coexistence with Crystal**

The hosts call reports by `.rpt` file name from a report folder (about 60 names). The spec does not say how the switch-over happens.

- A: Big bang: all reports are converted, accepted, and switched in one release.
- B: **Per report**: a small helper module *in each host* (not in the engine) checks for `<name>.report.xml` next to `<name>.rpt` and uses SimpleReports if it exists, Crystal otherwise. This keeps today's `fpreport…` signatures and allows fallback by deleting one file.
- Also undecided at the time: how the engine is delivered to the hosts (NuGet package from a feed, or a project or binary reference), and who accepts a converted report (diff report from §8.3 plus a functional check by a person).
- **Recommendation: B**, with NuGet packages (a local feed until the first public release) and acceptance per report through the Q14 diff plus a human sign-off.

**Decision:** as recommended

---

## 17. Migration and delivery (Q29)

- **Per-report switch.** Each host application gets a small helper module (in the host, not in the engine). It keeps today's report-call signatures and decides per report:
  - if `<name>.report.xml` exists next to `<name>.rpt` in the report folder, SimpleReports renders the report;
  - otherwise Crystal does, as today.

  Fallback for a single report means deleting one file. Crystal stays installed until the last host report is migrated.
- **Mapping of the host calls** to the API (§15):
  - selection formula → `RecordSelection` (`"-"` → empty);
  - positional parameters → `SetParameterFromText(index, …)` (or `SetParameter(index, …)`, bounded by `Parameters.Count`; architecture AD45);
  - `"*+,x,old,new"` → `If report.HasTable(old) Then report.ReplaceTable(old, new)` (architecture AD45);
  - viewer → `ShowPreview()` (print button hidden → `ShowPreview(False)`), the viewer's print dialog → `Print()`, printer → `Print(printerName)` with simplex, export → `RenderPdf` / `TryRenderPdf`, "no rows" check → `RowCount`;
  - in-memory data (`SetDataSource` with a DataTable named like the report's table) → `SetData(table)` (K12, architecture AD34);
  - start-up check of a report's ODBC data sources → the helper checks the `ReportConnection`;
  - test-system redirect → `ReportConnection.WithDatabase`.
- **No capture mode** (Q40). The helper module does not write data. Parity data comes from the local test copy or the synthetic parity database (§8.3). Real data meets a converted report only in the host scenario and the human sign-off on the host's test system (test plan §7).
- **Delivery.** NuGet packages: `SimpleReports` (the package the hosts reference) with its dependencies `SimpleReports.Core`, `.Pdf`, `.WinForms`, `.Data.Sql` and `.Data.SqlServer`, from a **local feed** (a folder or network share) until the first public release on nuget.org. Each host references a fixed version.
- **Acceptance per report.**
  1. The converted report passes the Q14 thresholds in the diff report (§8.3), against the same data.
  2. A person signs it off functionally (content, printout, preview).
  3. Only then is its `.report.xml` deployed to the report folder.
