# Check K12 – Host applications: PDF libraries and Crystal call sites

Status: **passed: no PDF library in any host; all call sites map to the API after three small additions (AD34)** · Date: 2026-11-19 · Plan: [implementation_plan.md](../implementation_plan.md) §2, group B

## Question

1. Do the host applications reference PDFsharp or another PDF library with a process-wide font resolver? That would conflict with AD15, the one content-addressed font resolver per process.
2. Can the per-report helper module (spec §17) wrap every Crystal call site with the SimpleReports API?

## Method

- A read-only scan of the three host applications' source code (VB.NET, .NET Framework 4.8): projects, references, package references, binaries in the output folders, and every line that uses the Crystal API (`spikes/K12_hosts/scan.py`).
- Then the call sites and wrapper modules were read to map each use to the API. The detailed call-site list stays in `local/k12/` (host code, spec §10).
- The hosts' own project and file names are not used in this report; they are called host A, B and C.

## Results

### 1. No PDF library, no font resolver

- None of the three hosts, their test projects, or their output folders reference PDFsharp, MigraDoc, iText, PDFium, QuestPDF, Syncfusion, Spire or Aspose.
- No code touches `GlobalFontSettings` or `IFontResolver`.
- Non-Microsoft packages are only a UI library (host C) and a UI-test library (tests).
- **AD15 holds without exception.** The coordination fallback (an AD15 exception) is not needed.

### 2. All Crystal use goes through a few wrappers

| Host | Crystal entry points | Calls through them |
|---|---|---|
| A | two viewer/print forms, a PDF-export module, a shared load helper | 76 report calls in hosts A and B together, each through a wrapper function with the same signature: report file, print mode, selection formula, printer, up to 8 positional values |
| B | six viewer/print/export forms, a test-system redirect routine, **one direct use** (an export loop outside the forms) | |
| C | one class behind an interface (`Export(report, selection, target)`, `DataSources(report)`) | 1 class, already designed to be replaced by a fake in tests |

The per-report switch of spec §17 therefore sits in about ten functions, not in 76 call sites. Host C already has the interface the switch needs.

### 3. Mapping of every use to the API

| Crystal use in the hosts | Count | SimpleReports | Status |
|---|---|---|---|
| `ReportDocument.Load(path)` | all | `Engine.Load(path)` (helper picks `.report.xml` or `.rpt`, §17) | ✓ |
| `SetParameterValue(index, value)`, type guessed in the host (date, integer, text) | 73 lines | `SetParameter(index, value)` (H5) | ✓ |
| `RecordSelectionFormula = …`, viewer `SelectionFormula = …`; `""` keeps the report's own formula, `"-"` clears it | 34 + 31 lines | `RecordSelection` (helper maps `"-"` → `""`, `""` → `Nothing`) | ✓ |
| `"*+,x,old,new"`: `Table.Location` replaced for one table | per wrapper | `ReplaceTable(old, new)` (H6) | ✓ |
| Test system: `ApplyLogOnInfo` with another `DatabaseName` on all tables of the main report and subreports (Access tables skipped) | 2 routines | `ReportConnection.WithDatabase` (H3) | ✓ |
| `ExportToDisk` / `Export()` as PDF | 6 (in the wrappers) | `RenderPdf(path)` | ✓ |
| `PrintToPrinter(0, True, 0, 0)` with `PrinterName` and **duplex forced to simplex** | 6 (in the wrappers) | `Print(printerName)` overload with duplex | ✓ (overload already planned) |
| Viewer (`CrystalReportViewer`, modal) | 16 | `ShowPreview()` | ✓ |
| Viewer: print button shown or hidden per call; group tree and tool panel hidden | 17 + 8 | `ShowPreview` option "allow printing"; the preview has no group tree | **addition** |
| Viewer's own print dialog (`PrintReport()`, print mode 1) | 3 | `Print()` **without** a printer name: shows the Windows print dialog | **addition** |
| `Rows.Count = 0` before export (no empty PDF) | 1 | `RowCount` (H8) | ✓ |
| `SetDataSource(DataTable)`: a journal built in memory; the DataTable is named like the report's table and has **plain column names** (no alias prefix) | 2 | `SetData(table)` expects `alias.field` columns (AD3) | **addition** |
| Start-up check: the ODBC data sources a report reads (host C) | 1 | no DSN with SimpleReports; the helper checks the `ReportConnection` instead (e.g. open a connection) | helper only |
| `Refresh()`, `Close()`, `Database.Tables.Dispose()` | some | not needed (each render reads its data; `Report` holds no connection) | ✓ |
| Catching Crystal exception types (`EngineException`, …) with a message box | per wrapper | `ReportException` / `TryRenderPdf` (Q28); the helper keeps the message boxes | ✓ |

**Correction of spec H1** ("no `SetDataSource` anywhere"): since 2026-11, host A binds an in-memory journal to two reports. That is the only use.

### 4. Further observations

- **PDF printers as print targets.**
  - Host B prints invoices to a virtual PDF printer that **embeds the Factur-X XML** (`factur-x.xml`) into the PDF. The XML is generated by the host from a template.
  - Host A prints to a PDF printer and waits for the file.
  - `Print(printerName)` reaches these printers exactly as today, with real text (K3).
  - This gives backlog **B1** (embedded XML for e-invoices) a concrete consumer: B1 could later replace the printer-based embedding with `RenderPdf` plus the attachment.
- **Bitness:** x86, x64 and AnyCPU configurations as in spec H9; host C is net48 x86 (SDK-style project). This confirms Q19 (pure managed, AnyCPU).

## Consequences

1. **AD15 confirmed;** RK (font resolver conflict) closed.
2. **New decision AD34 – three API additions for the hosts:**
   - `Report.SetData(table)` also accepts a DataTable whose `TableName` is a table alias of the report and whose columns are plain field names, as Crystal's `SetDataSource` does. Columns are matched to `alias.field` by name. The existing `alias.field` form stays.
   - `Report.Print()` without a printer name shows the Windows print dialog (printer, copies, pages), like the Crystal viewer's print button.
   - `Report.ShowPreview(allowPrint As Boolean)`: the preview's print button can be hidden.
3. **Spec §17** gets the mapping additions: the viewer's print dialog → `Print()`; print button hidden → `ShowPreview(False)`; start-up check of data sources → helper checks the `ReportConnection`.
4. **Backlog B1** records the concrete consumer (Factur-X embedding of host B, today done by a PDF printer).
