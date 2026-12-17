<p align="center">
  <img src="doc/assets/logo.png" alt="SimpleReports logo" width="120" height="120" />
</p>

<h1 align="center">SimpleReports</h1>

<p align="center">
  <strong>A lean, deterministic, open-source C# banded reporting engine with built-in PDF/A-3b and ZUGFeRD / XRechnung e-invoicing.</strong>
</p>

<p align="center">
  <img alt="License: MIT" src="https://img.shields.io/badge/license-MIT-blue.svg" />
  <img alt="Target Frameworks" src="https://img.shields.io/badge/.NET-netstandard2.0%20%7C%20net48%20%7C%20net10.0-512BD4.svg" />
  <img alt="Architecture" src="https://img.shields.io/badge/AnyCPU-Pure%20Managed-0EA5E9.svg" />
</p>

---

**SimpleReports** is a lightweight, deterministic banded reporting engine written in C# for `.NET Framework 4.8` (including x86 desktop hosts) and modern `.NET 10` (`netstandard2.0` core). Reports are authored as plain, schema-validated XML files (`*.report.xml`) and rendered identically to PDF, PDF/A-3b, Windows printers, and an embeddable WinForms print preview — without a proprietary graphical designer or native runtime dependencies.

## Bringing Small-Business ERP Systems into the Future

SimpleReports was made for bringing custom-made ERP programs for small businesses into the future. For decades, these applications relied on classic banded report engines to generate invoices, delivery notes, labels, and management lists. Today, many of those legacy report engines are out of maintenance, weighed down by features small businesses never need, or locked into opaque binary formats that resist version control, automated testing, and editing by AI agents. **SimpleReports is built to be the clean, modern successor.**

- **Lean and fast:** A zero-dependency core (`SimpleReports.Core`) compiled as pure managed `AnyCPU` — no native binaries, no bloated runtime installers, and no x86/x64 headaches. Typical business documents render in milliseconds, and 1,000-page reports complete in under three seconds on both `.NET Framework 4.8` (x86) and `.NET 10`.
- **Fully diffable report format:** Every report lives in a single human-readable, XSD-validated `*.report.xml` file. Layout changes show up cleanly in `git diff` and pull requests, and identical inputs produce byte-identical Page Model JSON and deterministic PDFs — making regression testing straightforward and reliable.
- **Easily extensible:** Licensed under the permissive MIT license and backed by clear [architecture documentation](doc/architecture.md), clean package boundaries, and an extensive automated test suite (unit, conformance, architecture, determinism, print, SQL, and fuzz tests). Add custom data providers, plug in your own storage, or tailor the engine without fighting a black box.
- **Efficiently usable by AI agents:** Because reports are plain XML backed by an embedded XSD (`sr schema`), a self-documenting formula library (`sr functions`), structured JSON diagnostics (`sr validate --format json`), and visual layout overlays (`sr render --png --overlay`), AI coding agents can author, inspect, debug, and refine reports autonomously in tight feedback loops.
- **Integrated e-invoice features:** Ready for European electronic invoicing out of the box. Render ISO 19005-3 **PDF/A-3b** documents with `/AF` associated files directly from `SimpleReports.Pdf`, and generate deterministic, pre-flight-validated **ZUGFeRD / Factur-X** (`BASIC WL`, `BASIC`, `EN 16931`) and **XRechnung 3.0** XML with the optional zero-dependency `SimpleReports.ZugFerd` package.

---

## Packages

All shipped libraries are pure managed `AnyCPU` assemblies under the MIT license:

| Package | Target Frameworks | Description |
|---|---|---|
| `SimpleReports.Engine` | `net48`, `net10.0-windows` | Host facade (`ReportEngine`, `Report`) — load reports, bind parameters/data, render PDF/PDF/A-3b, print, and preview. VB.NET-friendly API. |
| `SimpleReports.Core` | `netstandard2.0`, `net10.0` | Engine core: XML report definition, formula evaluator, grouping/sorting/summaries, layout engine, and Page Model. Zero third-party dependencies. |
| `SimpleReports.Pdf` | `netstandard2.0`, `net10.0` | Deterministic PDF and PDF/A-3b renderer with `/AF` attachments and Factur-X XMP metadata (uses MIT-licensed PDFsharp 6.2.4). |
| `SimpleReports.WinForms` | `net48`, `net10.0-windows` | Silent and dialog-based Windows printing plus a modern embeddable/modal Fluent print preview control (`ReportPreviewControl`, `PreviewOptions`). |
| `SimpleReports.Data.Sql` | `netstandard2.0`, `net10.0` | Shared SQL layer (`System.Data.Common`): join planner, parameterized `SELECT` builder, and filter pushdown analysis. |
| `SimpleReports.Data.SqlServer` | `net48`, `net10.0` | SQL Server data provider (`ReportConnection`) with Windows authentication and connection string support. |
| `SimpleReports.Data.InMemory` | `netstandard2.0`, `net10.0` | In-memory (`TableDataProvider`) and CSV-folder (`CsvDataProvider`) providers with hash-join support for database-free apps and tests. |
| `SimpleReports.ZugFerd` | `netstandard2.0`, `net10.0` | Deterministic UN/CEFACT CII D16B XML writer and EN 16931 / XRechnung 3.0 pre-flight validator. Zero third-party dependencies. |

The repository also includes the **`sr` command-line tool** (`src/SimpleReports.Cli`) for validating, rendering, inspecting layouts (`--png --overlay`), diffing, and generating documentation (`sr schema`, `sr functions`, `sr reference`, `sr samples`).

---

## Quick Example

### 1. Define a report (`hello.report.xml`)

```xml
<?xml version="1.0" encoding="utf-8"?>
<Report xmlns="urn:simplereports:v1" name="Hello" version="1">
  <Page size="A4" margins="20mm"/>
  <Sections>
    <ReportHeader height="20mm">
      <Text x="0" y="0" w="170mm" h="8mm" size="16pt" bold="true">Hello, SimpleReports</Text>
      <Text x="0" y="10mm" w="170mm" h="5mm">A single diffable XML file rendered deterministically to PDF or print.</Text>
    </ReportHeader>
  </Sections>
</Report>
```

### 2. Validate and render from the CLI

```powershell
dotnet run --project src\SimpleReports.Cli -c Release -- validate hello.report.xml
dotnet run --project src\SimpleReports.Cli -c Release -- render hello.report.xml --png --overlay
```

### 3. Render from C# or VB.NET

**C#**
```csharp
using SimpleReports;
using SimpleReports.Data.SqlServer;

var engine = new ReportEngine(ReportConnection.SqlServer(@".\SQLEXPRESS", "MyErpDb"));
Report report = engine.Load("Reports/Invoice.report.xml");
report.SetParameter("InvoiceNo", "INV-2026-0042");
report.RenderPdf("INV-2026-0042.pdf");
```

**VB.NET**
```vb
Imports SimpleReports
Imports SimpleReports.Data.SqlServer

Dim engine As New ReportEngine(ReportConnection.SqlServer(".\SQLEXPRESS", "MyErpDb"))
Dim report As Report = engine.Load("Reports\Invoice.report.xml")
report.SetParameter("InvoiceNo", "INV-2026-0042")
report.ShowPreview(Me)
```

---

## Documentation

| Guide | What it covers |
|---|---|
| [Quick Start Guide](doc/quickstart.md) | Step-by-step setup: authoring your first report, validating and inspecting with `sr`, rendering from C# and VB.NET, creating a ZUGFeRD e-invoice, and running the sample app. |
| [Report Creation Reference](doc/report_authoring.md) | Practical end-to-end guide to authoring `*.report.xml` files: page setup, data & joins, parameters, formulas, banded sections, subreports, and the AI-agent authoring workflow. |
| [API Reference](doc/api_reference.md) | Public API reference for `SimpleReports` (facade), `SimpleReports.Data.SqlServer`, `SimpleReports.Data.InMemory`, `SimpleReports.WinForms`, `SimpleReports.Pdf` (PDF/A-3b), and `SimpleReports.ZugFerd`. |
| [Generated Reference](doc/reference.md) | Complete CLI usage, every XSD element and attribute, all formula functions and operators, and every `SRxxxx` diagnostic code (generated by `sr reference`). |
| [Architecture](doc/architecture.md) | Module boundaries, deterministic pipeline, Page Model format, and architectural decisions. |

---

## Samples

- **Feature samples** ([`samples/features/`](samples/features/README.md)): Nine self-contained reports covering every element and attribute in the schema — minimal report, grouped invoice list, running totals, subreports, complex pagination, graphics/conditional formatting, formulas, custom paper labels, and embedded `<SampleData>`.
- **Bakery desktop sample** ([`samples/Bakery/`](samples/Bakery/README.md)): A complete desktop order-processing application (*Krümel & Kringel*) using `CsvDataProvider`, WinForms print preview, and ZUGFeRD EN 16931 PDF/A-3b invoice export.

---

## Building & Testing

```powershell
.\build.ps1
```

`build.ps1` builds all target frameworks (`netstandard2.0`, `net48`, `net10.0`) and runs the full automated test suite. Add `-Pack` to create NuGet packages in `artifacts/packages/` and verify pure-managed `AnyCPU` compliance.

---

## License

SimpleReports is licensed under the [MIT License](LICENSE). Third-party attributions are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
