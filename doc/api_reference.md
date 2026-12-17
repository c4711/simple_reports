# SimpleReports API Reference

This document describes the public .NET APIs across all shipped SimpleReports packages. All public facade, PDF, WinForms, and ZUGFeRD APIs are designed to be **VB.NET-friendly on `.NET Framework 4.8`** (arrays instead of generic collections in public signatures, no `ref struct`, no optional-parameter-only overloads, and no async-only members) while targeting `.NET 10` (`netstandard2.0` / `net10.0`) as well.

Contents:
1. [Host Facade (`SimpleReports`)](#1-host-facade-simplereports)
2. [Data Providers (`SimpleReports.Data.*` & `RowSource`)](#2-data-providers)
3. [PDF & PDF/A-3b (`SimpleReports.Pdf`)](#3-pdf--pdfa-3b-simplereportspdf)
4. [WinForms Printing & Preview (`SimpleReports.WinForms`)](#4-winforms-printing--preview-simplereportswinforms)
5. [ZUGFeRD / Factur-X / XRechnung (`SimpleReports.ZugFerd`)](#5-zugferd--factur-x--xrechnung-simplereportszugferd)
6. [Diagnostics & Exceptions (`SimpleReports.Diagnostics`)](#6-diagnostics--exceptions)

---

## 1. Host Facade (`SimpleReports`)

Namespace: `SimpleReports` (NuGet package `SimpleReports.Engine`, targets `net48` and `net10.0-windows`).

### `ReportEngine`

Thread-safe application-wide entry point. Create one instance at startup (for example, in a VB.NET `Module` or DI singleton) and reuse it; it caches parsed report definitions and automatically reloads a file when its timestamp or size changes on disk.

#### Constructors

| Signature | Description |
|---|---|
| `ReportEngine(IDataProvider dataProvider)` | Uses `dataProvider` (such as `ReportConnection`, `TableDataProvider`, or `CsvDataProvider`) with default `ReportEngineOptions`. |
| `ReportEngine(IDataProvider dataProvider, ReportEngineOptions options)` | Uses `dataProvider` with custom engine options. |
| `ReportEngine(ReportEngineOptions options)` | No default data provider; every report receives rows via `Report.SetData(...)` (or prints static sections only). |

#### Properties & Methods

| Member | Description |
|---|---|
| `ReportEngineOptions Options { get; }` | Immutable engine configuration. |
| `Report Load(string path)` | Loads and parses `*.report.xml`. Throws `ReportException` on invalid XML/schema/references. Non-fatal load warnings are available on `Report.Diagnostics`. |
| `ValidationResult Validate(string path)` | Performs full static validation without data (schema, names, layout rules, formulas, fonts). Never throws for report errors. |

---

### `ReportEngineOptions`

Immutable configuration for `ReportEngine`.

| Constructor / Property | Default | Description |
|---|---|---|
| `ReportEngineOptions()` | Empty custom folders, Windows fonts enabled, default row limit, default definition cache size | Standard defaults. |
| `ReportEngineOptions(string[] fontFolders, bool includeWindowsFonts, int rowLimit)` | — | Custom font search order (`fontFolders` searched before `%WINDIR%\Fonts`) and maximum rows per report (`SR3010`). |
| `ReportEngineOptions(string[] fontFolders, bool includeWindowsFonts, int rowLimit, int definitionCacheSize)` | — | Also sets parsed definition cache capacity (`0` disables caching and re-reads on every `Load`). |
| `IReadOnlyList<string> FontFolders` | `[]` | Custom font directories searched in order. |
| `bool IncludeWindowsFonts` | `true` | Whether `%WINDIR%\Fonts` is searched after `FontFolders`. |
| `int RowLimit` | `ProcessorOptions.DefaultRowLimit` | Maximum rows allowed per report before raising `SR3010`. |
| `int DefinitionCacheSize` | `ProcessorOptions.DefaultDefinitionCacheSize` | Number of parsed report definitions kept in cache. |

---

### `Report`

Represents a loaded report with per-request state (parameters, record selection, table replacements, in-memory data, culture, and timestamp). Use one `Report` instance from one thread at a time.

Data is fetched lazily and reused across `RowCount`, `RenderPdf`, `Print`, `ShowPreview`, and `DumpLayout`; changing any parameter, selection, table replacement, data source, `Culture`, or `Now` invalidates the cached preparation.

#### Configuration Properties & Methods

| Member | Description |
|---|---|
| `string Name { get; }` | Report name from `<Report name="…">`. |
| `CultureInfo Culture { get; set; }` | Host culture for formatting and string comparison (a `culture` attribute inside the report XML takes precedence). Defaults to `CultureInfo.CurrentCulture` at `Load`. |
| `DateTime? Now { get; set; }` | Explicit print date/time (`PrintDate` / `PrintTime` / `CurrentDateTime` and PDF creation date). `null` uses the clock when data is prepared. Set explicitly for deterministic output. |
| `string? RecordSelection { get; set; }` | Runtime record selection formula in Crystal syntax. `null` uses the report's own `<RecordSelection>`; `""` disables record selection. |
| `Diagnostic[] Diagnostics { get; }` | Warnings and errors from the most recent `Load`, `RowCount`, render, print, or preview call. |
| `ReportParameter[] Parameters { get; }` | Declared parameters in `<Parameters>` declaration order (`Name`, `Type`, `HasDefault`). |
| `void SetParameter(string name, object value)` | Sets a parameter by name (case-insensitive). |
| `void SetParameter(int index, object value)` | Sets a parameter by 0-based index in `<Parameters>` order. |
| `void SetParameterFromText(int index, string? text)` | Sets a parameter from user-entered text (converted in `Culture` when the report runs; `null`/whitespace leaves any existing value or default unchanged). |
| `bool HasTable(string name)` | Returns `true` if the main report or any subreport declares table `name` in `<Data>`. |
| `void ReplaceTable(string oldName, string newName)` | Substitutes `newName` wherever the report and its subreports read `oldName`. |
| `void SetData(DataTable table)` | Supplies rows for the main report from a `DataTable` instead of the engine's `IDataProvider`. Columns match `alias.field` or plain `field` when `table.TableName` matches the alias. |
| `void SetData(RowSource rows)` | Supplies rows for the main report from any `RowSource` (objects, JSON, CSV, `IDataReader`, `DataTable`). |
| `void SetSubreportData(string subreport, DataTable table)` | Supplies rows for a named subreport across all its instances. |
| `void SetSubreportData(string subreport, RowSource rows)` | Supplies rows for a named subreport from a `RowSource`. |

#### Execution, Output & Preview Methods

| Member | Description |
|---|---|
| `int RowCount { get; }` | Main-report row count after record selection. Prepares data once; subsequent render/print/preview calls reuse the prepared rows. |
| `void RenderPdf(string path)` | Renders to a PDF file. Throws `ReportException` on report errors or empty suppressed reports (`SR5003`, deleting any older file at `path`). |
| `void RenderPdf(string path, PdfOptions options)` | Renders to PDF or PDF/A-3b with attachments / Factur-X metadata. If `options.CreationDate == default`, stamps the report's prepared timestamp automatically. |
| `void RenderPdf(Stream stream)` | Renders PDF into `stream`. |
| `void RenderPdf(Stream stream, PdfOptions options)` | Renders PDF / PDF/A-3b with `options` into `stream`. |
| `PdfResult TryRenderPdf(string path)` | Non-throwing PDF export for unattended/batch runs; never throws for report or file-write (`SR5002`) errors. |
| `PdfResult TryRenderPdf(string path, PdfOptions options)` | Non-throwing PDF / PDF/A-3b export with `options`. |
| `PdfResult TryRenderPdf(Stream stream)` | Non-throwing stream PDF export. |
| `PdfResult TryRenderPdf(Stream stream, PdfOptions options)` | Non-throwing stream PDF / PDF/A-3b export with `options`. |
| `void Print(string printerName)` | Prints 1 copy, simplex (one-sided), silently (no dialog or progress window) to `printerName`. |
| `void Print(string printerName, int copies, bool collate, bool duplex)` | Silent printing with explicit copy count, collation, and duplex (`true` = long-edge vertical duplex, `false` = simplex). |
| `void Print()` | Opens the standard Windows print dialog and prints if the user confirms. |
| `void ShowPreview()` | Opens the modal Fluent print preview dialog. |
| `void ShowPreview(bool allowPrint)` | Opens the modal preview; `allowPrint = false` hides the print button. |
| `void ShowPreview(IWin32Window owner)` | Opens the modal preview owned by `owner`. |
| `void ShowPreview(IWin32Window? owner, bool allowPrint)` | Modal preview owned by `owner` with optional print button. |
| `void ShowPreview(IWin32Window? owner, string printerName)` | Modal preview whose print button prints silently (1 copy, simplex) to `printerName`. |
| `void ShowPreview(IWin32Window? owner, PreviewOptions options)` | Modal preview configured with `PreviewOptions` (zoom mode, thumbnails, search, custom host toolbar buttons, `PdfOptions` for "Save as PDF…"). |
| `string DumpLayout()` | Returns the deterministic Page Model JSON string (useful for automated testing and diagnostics). |

### `PdfResult`

Returned by `TryRenderPdf(...)`:

- `bool Succeeded` — `true` when the PDF was written (or when the report legitimately suppressed all pages with `suppressIfNoRecords`).
- `int RowCount` — Main report rows after record selection.
- `int PageCount` — Number of pages written (`0` on error or suppressed empty report).
- `Diagnostic[] Diagnostics` — All warnings and errors from the call.
- `string? ErrorMessage` — First error's formatted message, or `null`.

---

## 2. Data Providers

### `ReportConnection` (`SimpleReports.Data.SqlServer`)

Immutable, thread-safe SQL Server `IDataProvider`. Every fetch opens its own pooled connection (`System.Data.SqlClient` on `net48`, `Microsoft.Data.SqlClient` on `net10.0`) and executes parameterized `SELECT` statements only.

| Member | Description |
|---|---|
| `ReportConnection.SqlServer(string server, string database)` | Creates a connection using Windows integrated authentication (e.g. `.\SQLEXPRESS`, `"MyErpDb"`). Default command timeout: `60` s. |
| `ReportConnection.FromConnectionString(string connectionString)` | Creates a connection from any SQL Server connection string. Credentials remain in host code and are never stored in `*.report.xml`. |
| `ReportConnection WithDatabase(string database)` | Returns a copy targeting another database (useful for test/staging environments; applies to main report and all subreports). |
| `ReportConnection WithCommandTimeout(int seconds)` | Returns a copy with a custom command timeout in seconds (`0` = no timeout). |
| `string Server { get; }` / `string Database { get; }` / `int CommandTimeout { get; }` | Inspection properties. |

### `TableDataProvider` (`SimpleReports.Data.InMemory`)

Thread-safe in-memory `IDataProvider` that executes `<Data>` multi-table joins (inner and left outer hash joins), table replacements, and linked subreport filtering in memory without a database.

| Method | Description |
|---|---|
| `void Register(string tableName, RowSource rows)` | Registers a `RowSource` under `tableName` (case-insensitive; `dbo.` prefix optional). Re-registering replaces the table atomically for subsequent fetches. |
| `void Register(string tableName, DataTable table)` | Snapshots and registers the current rows of `table`. |
| `void Register(string tableName, IDataReader reader)` | Reads `reader` to completion and registers its rows. |
| `void RegisterObjects<T>(string tableName, IEnumerable<T> items)` | Registers POCOs; each public readable property becomes a column. |
| `void RegisterJson(string tableName, string json)` | Registers a JSON array of objects (one object per row). |
| `void RegisterCsv(string tableName, string csv)` | Registers RFC 4180 CSV text with a header row. |

### `CsvDataProvider` (`SimpleReports.Data.InMemory`)

Inherits from `TableDataProvider` and treats a directory of UTF-8 CSV files (`<folder>\<tableName>.csv`) as a database:

- `new CsvDataProvider(string folder)` — Files are loaded lazily on first use and automatically reloaded when last-write time or length changes.
- Values use invariant formatting (`.` decimal separator, ISO 8601 dates, `true`/`false`).
- Tables registered explicitly via `Register(...)` override the corresponding `.csv` file.

### `RowSource` (`SimpleReports.Data`, in `SimpleReports.Core`)

Adapter used by `Report.SetData`, `Report.SetSubreportData`, and `TableDataProvider.Register`:

| Static Factory | Description |
|---|---|
| `RowSource.FromDataTable(DataTable table)` / `(DataTable table, string? alias)` | Wraps a `DataTable` (re-read on each data phase). |
| `RowSource.FromDataReader(IDataReader reader)` / `(IDataReader reader, string? alias, int rowLimit)` | Materializes an `IDataReader`. |
| `RowSource.FromObjects<T>(IEnumerable<T> items, string alias)` | Materializes typed objects (`alias.PropertyName`). |
| `RowSource.FromObjects(IEnumerable items, Type elementType, string alias)` | Non-generic overload (VB.NET-friendly). |
| `RowSource.FromJson(string json)` | Parses a JSON array of row objects (`alias.field` properties). |
| `RowSource.FromCsv(string csv)` / `(string csv, char separator)` | Parses RFC 4180 CSV text with header line. |

---

## 3. PDF & PDF/A-3b (`SimpleReports.Pdf`)

Namespace: `SimpleReports.Pdf` (targets `netstandard2.0` and `net10.0`).

### `PdfOptions`

Configures PDF output for `Report.RenderPdf`, `Report.TryRenderPdf`, `PreviewOptions.PdfOptions`, and low-level `PdfRenderer.Render`.

| Member | Default | Description |
|---|---|---|
| `PdfOptions()` | `CreationDate = default` | Facade stamps the report's prepared timestamp automatically. |
| `PdfOptions(DateTime creationDate)` | — | Explicit deterministic creation/modification date. |
| `DateTime CreationDate { get; }` | `default` | Document creation/modification timestamp. |
| `TimeSpan? UtcOffset { get; set; }` | `null` (UTC `Z`) | Explicit UTC offset for PDF/A-3b timestamps (never reads local time zone). |
| `string? Title { get; set; }` | `null` (report name) | PDF `/Info /Title` and XMP `dc:title`. |
| `string? Author { get; set; }` | `null` | PDF `/Info /Author` and XMP `dc:creator`. |
| `PdfConformance Conformance { get; set; }` | `PdfConformance.Standard` | `Standard` or `PdfA3b` (ISO 19005-3 with sRGB OutputIntent and XMP metadata). |
| `PdfAttachment[] Attachments { get; set; }` | Empty | Associated files embedded in `/Names /EmbeddedFiles` and `/AF`. |
| `FacturXMetadata? FacturX { get; set; }` | `null` | Factur-X / ZUGFeRD XMP extension schema metadata. |
| `PdfOptions WithCreationDate(DateTime creationDate)` | — | Returns a shallow copy with the specified timestamp. |

#### Factur-X Convenience Factories

- `PdfOptions.ForFacturX(string xmlPath)` / `(string xmlPath, string? conformanceLevel)`
- `PdfOptions.ForFacturX(byte[] xmlBytes)` / `(byte[] xmlBytes, string? conformanceLevel)`
- `PdfOptions.ForFacturX(DateTime creationDate, string xmlPath [, string? conformanceLevel])`
- `PdfOptions.ForFacturX(DateTime creationDate, byte[] xmlBytes [, string? conformanceLevel])`

Each sets `Conformance = PdfConformance.PdfA3b`, embeds the XML as `factur-x.xml` (`text/xml`, `PdfAttachmentRelationship.Alternative`), and populates `FacturX` metadata (auto-detecting the conformance level from the XML guideline URN when `conformanceLevel` is `null`).

### Supporting Types

- `PdfConformance`: `Standard`, `PdfA3b`
- `PdfAttachmentRelationship`: `Alternative`, `Data`, `Source`, `Supplement`, `Unspecified`
- `PdfAttachment(string fileName, byte[] content, string mimeType, PdfAttachmentRelationship relationship, string description)`
- `FacturXMetadata(string fileName, string conformanceLevel, string version)`
- `PdfRenderer.ValidateOptions(PdfOptions options)` — returns `Diagnostic[]` (`SR5050`–`SR5055`) without rendering.
- `PdfRenderer.Render(PageModelDocument model, Stream output, PdfOptions options)` — headless rendering directly from a `PageModelDocument`.

---

## 4. WinForms Printing & Preview (`SimpleReports.WinForms`)

Namespace: `SimpleReports.WinForms` (targets `net48` and `net10.0-windows`).

### `PreviewOptions`

Configures `Report.ShowPreview(owner, options)` and `ReportPreviewControl`:

| Property | Default | Description |
|---|---|---|
| `bool AllowPrint` | `true` | Shows/hides the Print split-button. |
| `bool AllowSavePdf` | `true` | Shows/hides "Save as PDF…". |
| `bool AllowSearch` | `true` | Enables inline text search (`Ctrl+F`). |
| `bool ShowThumbnails` | `true` | Enables the collapsible page thumbnail rail. |
| `bool ExpandThumbnailsOnMultiPage` | `true` | Expands thumbnails automatically for multi-page reports. |
| `bool ShowStatusBar` | `true` | Shows/hides the bottom status bar (paper info & zoom slider). |
| `bool ShowPageLayoutToggle` | `true` | Shows/hides the Single / Two-Page spread toggle. |
| `PreviewZoomMode InitialZoomMode` | `PreviewZoomMode.Zoom100` | `Zoom100`, `PageWidth`, or `WholePage`. |
| `string? PrinterName` | `null` | When set, clicking Print sends directly to this printer without a dialog. |
| `string? Title` | `null` | Window title override (defaults to the report name). |
| `PreviewAction[] CustomActions` | Empty | Host-defined toolbar buttons added to the preview command bar. |
| `PdfOptions? PdfOptions` | `null` | PDF export options used by "Save as PDF…" (e.g., so saving from preview writes the exact same PDF/A-3b ZUGFeRD file as `RenderPdf`). |

### Custom Preview Toolbar Actions

```csharp
var options = new PreviewOptions
{
    PdfOptions = ZugFerdWriter.ToPdfOptions(invoice),
    CustomActions = new[]
    {
        new PreviewAction("Send by E-Mail", (sender, e) =>
        {
            string tempPdf = Path.Combine(Path.GetTempPath(), "invoice.pdf");
            e.SaveAsPdf(tempPdf);
            OpenMailDraft(tempPdf);
        }),
    },
};
report.ShowPreview(this, options);
```

### Embeddable Control & Low-Level Printer

- `ReportPreviewControl(PageModelDocument model, PdfOptions pdfOptions, CultureInfo culture [, PreviewOptions options])` — Embed the Fluent preview directly inside a host `Form` or `TabPage`.
- `PageModelPrinter` — Static printing/preview helpers (`Print`, `PrintWithDialog`, `CheckPrinter`, `ShowPreview`) operating directly on a `PageModelDocument`.

---

## 5. ZUGFeRD / Factur-X / XRechnung (`SimpleReports.ZugFerd`)

Namespace: `SimpleReports.ZugFerd` (package `SimpleReports.ZugFerd`, targets `netstandard2.0` and `net10.0`, zero third-party dependencies).

### Profiles (`ZugFerdProfile`)

| Value | Factur-X / ZUGFeRD Profile | Notes |
|---|---|---|
| `BasicWL` | BASIC WL | Header & VAT breakdown only (`TaxBreakdown`); no line items. |
| `Basic` | BASIC | Line items + core EN 16931 fields. |
| `En16931` | EN 16931 (COMFORT) | Default. Primary German/EU B2B profile. |
| `XRechnung` | XRechnung 3.0 | German B2G / public-sector CIUS (requires `BuyerReference`, seller contact, and electronic addresses). |

### `ZugFerdWriter`

Static entry point for deterministic UN/CEFACT CII D16B XML generation and `PdfOptions` creation. Every method runs `ZugFerdValidator` first.

| Method | Returns | Description |
|---|---|---|
| `WriteXml(ZugFerdInvoice invoice [, decimal expectedGrandTotal])` | `byte[]` | Returns UTF-8 (no BOM) CII XML bytes; throws `ReportException` on validation errors. |
| `TryWriteXml(ZugFerdInvoice invoice [, decimal expectedGrandTotal])` | `ZugFerdXmlResult` | Non-throwing variant (`Succeeded`, `XmlBytes`, `Diagnostics`). |
| `ToPdfOptions(ZugFerdInvoice invoice [, DateTime creationDate] [, decimal expectedGrandTotal])` | `PdfOptions` | Validates, generates CII XML, and returns PDF/A-3b `PdfOptions` with embedded `factur-x.xml` and Factur-X XMP metadata. |
| `TryToPdfOptions(ZugFerdInvoice invoice [, DateTime creationDate] [, decimal expectedGrandTotal])` | `ZugFerdPdfOptionsResult` | Non-throwing variant (`Succeeded`, `PdfOptions`, `Diagnostics`). |

Passing `expectedGrandTotal` cross-checks the calculated XML grand total (`BT-112`) against your visual invoice total and raises `SR6071` on any mismatch (even `0.01`).

### `ZugFerdValidator` & `ZugFerdTotals`

- `ZugFerdValidator.Validate(ZugFerdInvoice invoice [, decimal expectedGrandTotal])` — Returns `Diagnostic[]` covering EN 16931, profile-specific, XRechnung 3.0, and arithmetic rules (`SR6001`–`SR6071`).
- `ZugFerdTotals.Calculate(ZugFerdInvoice invoice)` — Deterministically computes `LineTotalAmount` (BT-106), `AllowanceTotalAmount` (BT-107), `ChargeTotalAmount` (BT-108), `TaxBasisTotalAmount` (BT-109), `TaxTotalAmount` (BT-110), `GrandTotalAmount` (BT-112), `PrepaidAmount` (BT-113), `RoundingAmount` (BT-114), `DuePayableAmount` (BT-115), and sorted `TaxBreakdown` (BG-23) using `MidpointRounding.AwayFromZero` to 2 decimal places.

### Invoice Model Types

All model classes are plain VB.NET-friendly POCOs using `decimal` for money/quantities and arrays for collections:

- `ZugFerdInvoice` — Header (`InvoiceNumber`, `IssueDate`, `TypeCode`, `CurrencyCode`, `BuyerReference`, `Profile`), `Seller`, `Buyer`, `DeliveryDate`, `BillingPeriodStart`/`End`, `PrecedingInvoice`, `PaymentMeans`, `PaymentTerms`, `Lines`, `AllowancesCharges`, `Notes`, `TaxBreakdown` (for `BasicWL`), `PrepaidAmount`, `RoundingAmount`.
- `ZugFerdParty` — `PartyId`, `Name`, `Street`, `AdditionalAddress`, `PostalCode`, `City`, `CountryCode`, `VatId`, `TaxNumber`, `ElectronicAddress`, `ElectronicAddressScheme`, `ContactName`, `ContactPhone`, `ContactEmail`.
- `ZugFerdLine` — `LineId`, `ItemName`, `Description`, `SellerItemId`, `Quantity`, `UnitCode` (UN/ECE Rec 20, default `"C62"`), `NetUnitPrice`, `LineNetAmount` (optional; auto-computed if `null`), `AllowancesCharges`, `TaxCategoryCode` (`S`, `Z`, `E`, `AE`, `K`, `G`, `O`), `TaxRatePercent`, `TaxExemptionReason`, `TaxExemptionReasonCode`.
- `ZugFerdAllowanceCharge`, `ZugFerdPaymentMeans`, `ZugFerdPaymentTerms`, `ZugFerdPrecedingInvoice`, `ZugFerdNote`, `ZugFerdTaxBreakdown`.

---

## 6. Diagnostics & Exceptions

Namespace: `SimpleReports.Diagnostics` (in `SimpleReports.Core`).

- **`ReportException`**: Thrown by throwing methods (`Load`, `RowCount`, `RenderPdf`, `Print`, `ShowPreview`, `ZugFerdWriter.WriteXml`/`ToPdfOptions`) when one or more `DiagnosticSeverity.Error` diagnostics occur. Inspect `ex.Diagnostics` (`IReadOnlyList<Diagnostic>`) for stable `SRxxxx` codes, messages, source locations, and fix hints.
- **`Diagnostic`**: Contains `Code` (e.g. `SR1001`, `SR3001`, `SR5050`, `SR6071`), `Severity` (`Error` or `Warning`), `Message`, `Location` (`SourceLocation` with file/line/column/element), and optional `Hint`.

For the complete catalog of every `SRxxxx` diagnostic code, see [`doc/reference.md` §4](reference.md#4-diagnostics).
