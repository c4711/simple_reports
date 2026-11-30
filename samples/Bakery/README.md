# Krümel & Kringel: a sample application

The order processing of a small (fictional) store for muffins, cupcakes and donuts. It keeps its data in CSV files, takes an order from the draft to the payment and prints two SimpleReports reports: the **invoice** and the **daily revenue**. It is a C# application on .NET 10 (WPF); its user interface and its reports are German.

```text
dotnet run --project samples/Bakery/Bakery.App
```

The first start copies the sample data to `%LOCALAPPDATA%\SimpleReports.Bakery\data`, generates about 60 orders of the last ten working days and archives their invoices as PDF. „Einstellungen → Beispieldaten zurücksetzen …“ starts again. With `--home <folder>` the application uses another folder than `%LOCALAPPDATA%\SimpleReports.Bakery`.

## What it shows

| How to … | Where |
|---|---|
| create the engine on a folder of CSV files and run a report: record selection, parameters, culture, time | [ReportService.cs](Bakery.Core/Reports/ReportService.cs) |
| render from data that is not stored yet: registered tables take the place of their files | `ReportService.RenderInvoice` |
| preview, print without a dialog, print with the dialog | [ReportOutput.cs](Bakery.App/Services/ReportOutput.cs) |
| show report errors to the user, with their codes | `Try` in [PageViewModel.cs](Bakery.App/ViewModels/PageViewModel.cs) |
| reprint an issued invoice from its archived PDF (Windows' PDF renderer; SimpleReports renders reports, not PDF files) | [ArchivedPdf.cs](Bakery.App/Services/ArchivedPdf.cs) |
| write a multi-page invoice: letterhead on page 1, column headings on every page, carried-forward subtotal, VAT per rate by running totals | [invoice.report.xml](Reports/invoice.report.xml) |
| write a grouped report with two subreports and a hint for a day without data | [daily_revenue.report.xml](Reports/daily_revenue.report.xml) |

The report files name tables and fields, not files: the same reports run against SQL Server when the engine gets a `ReportConnection` instead of the `CsvDataProvider`. A test compares both.

Change a report file in `Reports\` next to the program and run it again: it is loaded at each run.

## Projects

- `Bakery.Core`: domain, workflow, calculation, CSV store, sample data generator, report service; no user interface.
- `Bakery.App`: WPF with [WPF-UI](https://github.com/lepoco/wpfui) and the MVVM toolkit (both MIT), output `Bakery.exe`.
- `tests/Bakery.Tests`: the tests. With `SR_BAKERY_SHOTS=<folder>` they also save an image of every page in the light and the dark theme.
- `data`: the master data, the company data and the logo, drawn by `tools/make-bakery-logo.ps1`.

## About the data

All persons, addresses and companies are invented: streets are bakery words, e-mail addresses use `example.com`, phone numbers come from the ranges the Bundesnetzagentur reserves for film and TV, the IBAN is the published example. The invoice has the usual German invoice fields; the sample makes no claim of legal compliance. It is not meant to run a store.

The specification is in [doc/sample_bakery_app.md](../../doc/sample_bakery_app.md).
