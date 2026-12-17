# SimpleReports Quick Start Guide

This guide takes you from zero to rendering your first report — via the command line, from C# and VB.NET applications, and as a hybrid ZUGFeRD PDF/A-3b e-invoice.

---

## 1. Prerequisites

- **Runtime / Host:** `.NET Framework 4.8` (x86 or x64) or `.NET 10` (`netstandard2.0`-compatible core).
- **Building from source / running the `sr` CLI:** .NET 10 SDK (see [`global.json`](../global.json)).
- **Fonts:** Standard Windows fonts (`%WINDIR%\Fonts`) are discovered automatically, or you can pass custom font directories (`ReportEngineOptions` / `--fonts`).

---

## 2. Installing Packages

In a desktop host application (C# or VB.NET), reference the facade package:

```xml
<PackageReference Include="SimpleReports.Engine" Version="..." />
```

`SimpleReports.Engine` brings in the core engine, deterministic PDF/PDF/A-3b renderer, SQL Server provider, and WinForms print/preview support.

Add optional packages as needed:

- **In-memory / CSV data (no database):** `SimpleReports.Data.InMemory`
- **ZUGFeRD / Factur-X / XRechnung 3.0 XML generation:** `SimpleReports.ZugFerd`
- **Headless server / cross-platform PDF only (no WinForms):** reference `SimpleReports.Core` and `SimpleReports.Pdf` directly.

---

## 3. Author, Validate, and Render Your First Report (CLI)

Save the following as `orders.report.xml`:

```xml
<?xml version="1.0" encoding="utf-8"?>
<Report xmlns="urn:simplereports:v1" name="Orders" version="1" culture="en-US">
  <Page size="A4" margins="20mm"/>

  <Data>
    <Table name="orders" alias="ord">
      <Field name="OrderNo" type="number"/>
      <Field name="Customer" type="string"/>
      <Field name="Date" type="date"/>
      <Field name="Amount" type="currency"/>
    </Table>
  </Data>

  <!-- Inline sample data lets you preview and test without a database -->
  <SampleData format="json"><![CDATA[
    [
      { "ord.OrderNo": 1001, "ord.Customer": "Northwind Bakery", "ord.Date": "2026-11-02", "ord.Amount": 245.50 },
      { "ord.OrderNo": 1002, "ord.Customer": "Alpine Coffee Co.", "ord.Date": "2026-11-03", "ord.Amount": 89.00 },
      { "ord.OrderNo": 1003, "ord.Customer": "Harbor Bistro", "ord.Date": "2026-11-05", "ord.Amount": 412.75 }
    ]
  ]]></SampleData>

  <Styles>
    <Style name="base" font="Arial" size="10pt"/>
    <Style name="heading" basedOn="base" bold="true"/>
    <Style name="money" basedOn="base" align="right" format="#,##0.00"/>
  </Styles>

  <Sort>
    <By field="{ord.OrderNo}"/>
  </Sort>

  <Summaries>
    <Summary name="GrandTotal" fn="sum" of="{ord.Amount}" scope="report"/>
  </Summaries>

  <Sections>
    <ReportHeader height="14mm">
      <Text x="0" y="0" w="170mm" h="8mm" style="heading" size="16pt">Order Summary</Text>
    </ReportHeader>

    <PageHeader height="8mm">
      <Text x="0" y="0" w="25mm" h="5mm" style="heading">Order #</Text>
      <Text x="28mm" y="0" w="80mm" h="5mm" style="heading">Customer</Text>
      <Text x="110mm" y="0" w="28mm" h="5mm" style="heading">Date</Text>
      <Text x="140mm" y="0" w="30mm" h="5mm" style="heading" align="right">Amount</Text>
      <Line x1="0" y1="6.5mm" x2="170mm" y2="6.5mm" width="0.5pt"/>
    </PageHeader>

    <Details height="6mm">
      <Field x="0" y="0.5mm" w="25mm" h="5mm" style="base" value="{ord.OrderNo}" format="0"/>
      <Field x="28mm" y="0.5mm" w="80mm" h="5mm" style="base" value="{ord.Customer}"/>
      <Field x="110mm" y="0.5mm" w="28mm" h="5mm" style="base" value="{ord.Date}" format="yyyy-MM-dd"/>
      <Field x="140mm" y="0.5mm" w="30mm" h="5mm" style="money" value="{ord.Amount}"/>
    </Details>

    <ReportFooter height="10mm">
      <Line x1="130mm" y1="1mm" x2="170mm" y2="1mm" width="0.75pt"/>
      <Text x="110mm" y="2.5mm" w="28mm" h="5mm" style="heading">Total</Text>
      <Field x="140mm" y="2.5mm" w="30mm" h="5mm" style="money" bold="true" value="{#GrandTotal}"/>
    </ReportFooter>
  </Sections>
</Report>
```

Validate the report (checks XSD, names, formulas, fonts, and layout rules without needing live data):

```powershell
dotnet run --project src\SimpleReports.Cli -c Release -- validate orders.report.xml
```

Render to PDF, plus PNG page images and an element/section bounding-box overlay:

```powershell
dotnet run --project src\SimpleReports.Cli -c Release -- render orders.report.xml --now 2026-11-10T09:00 --png --overlay
```

This writes:
- `orders.pdf` — deterministic PDF output
- `orders-1.png` — rendered page image
- `orders-1.overlay.png` — page image with magenta element boxes and dashed blue section boundaries (ideal for visual inspection by humans and AI agents)

---

## 4. Render from C# (In-Memory Objects or DataTable)

Use `ReportEngine` without a database connection when your application already holds the rows in memory:

```csharp
using System;
using SimpleReports;
using SimpleReports.Data;

var engine = new ReportEngine(new ReportEngineOptions());
Report report = engine.Load("orders.report.xml");

var rows = new[]
{
    new { OrderNo = 2001, Customer = "Westside Roasters", Date = new DateTime(2026, 11, 10), Amount = 199.90m },
    new { OrderNo = 2002, Customer = "City Delicatessen", Date = new DateTime(2026, 11, 11), Amount = 340.00m },
};

// "ord" matches the table alias declared in <Data>
report.SetData(RowSource.FromObjects(rows, "ord"));
report.RenderPdf("orders.pdf");
```

If your report joins multiple tables in `<Data>`, use `TableDataProvider` or `CsvDataProvider` from `SimpleReports.Data.InMemory` (see the [API Reference](api_reference.md#2-data-providers)).

---

## 5. Render, Print, and Preview from VB.NET (SQL Server)

`ReportEngine` is thread-safe and designed to be created once at application startup and reused:

```vb
Imports SimpleReports
Imports SimpleReports.Data.SqlServer
Imports SimpleReports.WinForms

Module Reporting
    Private ReadOnly Engine As New ReportEngine(
        ReportConnection.SqlServer(".\SQLEXPRESS", "MyErpDb"))

    Public Sub PreviewInvoice(owner As IWin32Window, invoiceNo As String)
        Dim report As Report = Engine.Load("Reports\Invoice.report.xml")
        report.SetParameter("InvoiceNo", invoiceNo)

        ' Optional: check whether any rows match before opening the preview
        If report.RowCount = 0 Then
            MessageBox.Show(owner, "No matching invoice found.")
            Return
        End If

        ' Show the Fluent WinForms preview (zoom, thumbnails, search, print, Save as PDF)
        report.ShowPreview(owner)
    End Sub

    Public Sub PrintInvoiceSilently(invoiceNo As String, printerName As String)
        Dim report As Report = Engine.Load("Reports\Invoice.report.xml")
        report.SetParameter("InvoiceNo", invoiceNo)
        report.Print(printerName)
    End Sub
End Module
```

For unattended batch exports, use `TryRenderPdf` so report errors return a `PdfResult` instead of throwing `ReportException`:

```vb
Dim result As PdfResult = report.TryRenderPdf("C:\Exports\INV-0042.pdf")
If Not result.Succeeded Then
    LogError(result.ErrorMessage)
End If
```

---

## 6. Generate a ZUGFeRD / Factur-X E-Invoice (PDF/A-3b)

Combine your visual invoice report with `SimpleReports.ZugFerd` to produce a compliant hybrid PDF/A-3b invoice with embedded `factur-x.xml`:

```csharp
using System;
using SimpleReports;
using SimpleReports.Pdf;
using SimpleReports.ZugFerd;

var invoice = new ZugFerdInvoice
{
    InvoiceNumber = "INV-2026-0042",
    IssueDate = new DateTime(2026, 11, 15),
    CurrencyCode = "EUR",
    Profile = ZugFerdProfile.En16931,
    Seller = new ZugFerdParty
    {
        Name = "Muster GmbH",
        Street = "Hauptstrasse 1",
        PostalCode = "10115",
        City = "Berlin",
        CountryCode = "DE",
        VatId = "DE123456789",
    },
    Buyer = new ZugFerdParty
    {
        Name = "Kunde AG",
        Street = "Marktplatz 5",
        PostalCode = "80331",
        City = "Muenchen",
        CountryCode = "DE",
    },
    PaymentMeans = new ZugFerdPaymentMeans
    {
        TypeCode = "58",
        Iban = "DE89370400440532013000",
    },
    PaymentTerms = new ZugFerdPaymentTerms
    {
        DueDate = new DateTime(2026, 11, 29),
    },
    Lines = new[]
    {
        new ZugFerdLine
        {
            LineId = "1",
            ItemName = "Consulting Services",
            Quantity = 8m,
            UnitCode = "HUR",
            NetUnitPrice = 120.00m,
            TaxCategoryCode = "S",
            TaxRatePercent = 19m,
        },
    },
};

// Validates EN 16931 rules, generates CII XML, and configures PDF/A-3b + Factur-X XMP
PdfOptions pdfOptions = ZugFerdWriter.ToPdfOptions(invoice);

report.RenderPdf("INV-2026-0042-zugferd.pdf", pdfOptions);
```

---

## 7. Explore the Built-In Samples

- **Extract all 9 feature samples** into a local folder:
  ```powershell
  dotnet run --project src\SimpleReports.Cli -c Release -- samples --out my-samples
  ```
- **Run the Bakery sample application** (complete WPF/WinForms-preview desktop app with CSV data and ZUGFeRD export):
  ```powershell
  dotnet run --project samples\Bakery\Bakery.App\Bakery.App.csproj
  ```

---

## Next Steps

- [Report Creation Reference](report_authoring.md) — learn all sections, data binding, formulas, subreports, and layout options.
- [API Reference](api_reference.md) — full details on every public class and method.
- [Generated Reference](reference.md) — exhaustive CLI, XSD, formula function, and `SRxxxx` diagnostic catalog.
