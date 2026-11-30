using SimpleReports;
using SimpleReports.Diagnostics;

namespace Bakery.Tests;

/// <summary>The generated data and the report service on it, shared by the report tests.</summary>
public sealed class ReportFixture : IDisposable
{
    public ReportFixture()
    {
        Sample = new SampleStore();
        Reports = new ReportService(Kit.ReportsFolder, Sample.Folder.FullPath, Sample.Clock, Kit.Options);
    }

    public SampleStore Sample { get; }

    public ReportService Reports { get; }

    public BakeryData Data => Sample.Data;

    public static byte[] Pdf(Report report)
    {
        using var stream = new MemoryStream();
        report.RenderPdf(stream);
        // The fonts of the repository take the place of Arial (SR4001); nothing else is worth a message.
        Assert.All(report.Diagnostics, d => Assert.Equal("SR4001", d.Code));
        return stream.ToArray();
    }

    public byte[] Pdf(Invoice invoice) => Pdf(Reports.Invoice(Data, invoice));

    public void Dispose()
    {
        Reports.Dispose();
        Sample.Dispose();
    }
}

/// <summary>T-BK-06 … T-BK-09: both reports on the CSV files.</summary>
public sealed class ReportTests(ReportFixture f) : IClassFixture<ReportFixture>
{
    [Fact]
    public void EveryInvoiceShowsItsLinesAndTheTotalsOfInvoicesCsv()
    {
        Assert.Equal(45, f.Data.Invoices.Count);
        foreach (Invoice invoice in f.Data.Invoices)
        {
            Order order = f.Data.Order(invoice.OrderNo)!;
            List<string> lines = Kit.Lines(f.Pdf(invoice));
            string all = string.Join("\n", lines);
            void Has(string text) => Assert.True(all.Contains(text), invoice.InvoiceNo + " has no „" + text + "“:\n" + all);

            Has("Rechnung " + invoice.InvoiceNo);
            Has("Rechnungsdatum " + Texts.Date(invoice.InvoiceDate));
            Has("Lieferdatum " + Texts.Date(invoice.DeliveryDate));
            Has("Kunden-Nr. " + invoice.CustomerNo);
            Has("Auftrag " + invoice.OrderNo);
            Has(invoice.Name);
            Has(invoice.Street);
            Has(invoice.PostalCode + " " + invoice.City);
            Has("Krümel & Kringel GmbH · Puderzuckerweg 1, 10115 Berlin");
            Has("Steuernummer 00/000/00000 · USt-IdNr. DE000000000");
            foreach (OrderLine line in order.Lines)
                Has(line.LineNo + " " + line.ProductNo + " " + line.Name + " " + line.Quantity + " " + line.Unit + " " + Texts.Money(line.UnitPrice) + " " + line.VatRate + " % " + Texts.Money(line.Amount));

            // The report's own sums equal the application's and the stored ones (§7.3).
            Totals totals = order.Totals;
            Assert.Equal((invoice.NetTotal, invoice.VatTotal, invoice.GrossTotal), (totals.Net, totals.Vat, totals.Gross));
            Has("Summe netto " + Texts.Money(invoice.NetTotal));
            foreach (int rate in Calculation.VatRates)
            {
                VatAmount? vat = totals.Rates.SingleOrDefault(r => r.Rate == rate);
                if (vat != null) Has("zzgl. " + rate + " % USt auf " + Texts.Money(vat.Net) + " " + Texts.Money(vat.Vat));
                else Assert.DoesNotContain("zzgl. " + rate + " %", all);
            }
            Has("Rechnungsbetrag " + Texts.Money(invoice.GrossTotal));
            foreach (string text in Texts.Payment(invoice).Split('\n')) Has(text);
        }
    }

    [Fact]
    public void ALongInvoiceRepeatsItsHeadingsAndCarriesTheSubtotalForward()
    {
        List<Invoice> longOnes = f.Data.Invoices.Where(i => f.Data.Order(i.OrderNo)!.Lines.Count > 30).ToList();
        Assert.Equal(2, longOnes.Count);
        foreach (Invoice invoice in longOnes)
        {
            byte[] pdf = f.Pdf(invoice);
            List<string> pages = Kit.Pages(pdf);
            Assert.True(pages.Count >= 2);
            for (int i = 0; i < pages.Count; i++)
            {
                Assert.Contains("Seite " + (i + 1) + " von " + pages.Count, pages[i]);
                Assert.Contains("Bezeichnung", pages[i]);
                Assert.Equal(i == 0, pages[i].Contains("Kunden-Nr."));
                Assert.Equal(i > 0, pages[i].Contains("Rechnung " + invoice.InvoiceNo + " vom "));
                Assert.Equal(i < pages.Count - 1, pages[i].Contains("Übertrag"));
            }
            // The carried-forward amount is the sum of the lines printed above it.
            List<string> lines = Kit.Lines(pdf);
            IReadOnlyList<OrderLine> order = f.Data.Order(invoice.OrderNo)!.Lines;
            foreach (int at in Enumerable.Range(0, lines.Count).Where(i => lines[i].StartsWith("Übertrag")))
            {
                int printed = order.Count(l => lines.Take(at).Any(t => t.StartsWith(l.LineNo + " " + l.ProductNo + " ")));
                Assert.InRange(printed, 1, order.Count);
                Assert.Equal("Übertrag " + Texts.Money(order.Take(printed).Sum(l => l.Amount)), lines[at]);
            }
        }
        Assert.Single(Kit.Pages(f.Pdf(f.Data.Invoices.First(i => f.Data.Order(i.OrderNo)!.Lines.Count <= 8))));
    }

    [Fact]
    public void TheArchivedInvoiceIsRenderedBeforeItIsWrittenAndEqualsTheStoredOne()
    {
        using var sample = new SampleStore();
        using var reports = new ReportService(Kit.ReportsFolder, sample.Folder.FullPath, sample.Clock, Kit.Options);
        Order ready = sample.Any(OrderState.Ready);
        Invoice invoice = sample.Store.CreateInvoice(ready, reports.RenderInvoice);
        byte[] archived = File.ReadAllBytes(sample.Folder.File(invoice.PdfFile));
        Assert.Equal(ReportFixture.Pdf(reports.Invoice(sample.Data, invoice)), archived);
        Assert.Contains(Kit.Lines(archived), l => l.Contains("Rechnungsbetrag " + Texts.Money(ready.Totals.Gross)));
    }

    [Fact]
    public void TheDailyRevenueIsTheSumOfTheDaysInvoices()
    {
        foreach (IGrouping<DateOnly, Invoice> day in f.Data.Invoices.GroupBy(i => i.InvoiceDate))
        {
            List<string> lines = Kit.Lines(ReportFixture.Pdf(f.Reports.DailyRevenue(f.Data, day.Key)));
            string all = string.Join("\n", lines);
            void Has(string text) => Assert.True(all.Contains(text), day.Key + " has no „" + text + "“:\n" + all);
            List<OrderLine> orderLines = day.SelectMany(i => f.Data.Order(i.OrderNo)!.Lines).ToList();

            Has("Tagesumsatz " + day.Key.ToString("dddd, dd.MM.yyyy", Texts.German));
            foreach (var category in orderLines.GroupBy(l => f.Data.Product(l.ProductNo)!.Category))
            {
                Has("Summe " + category.Key + " " + category.Sum(l => l.Quantity).ToString("#,##0", Texts.German) + " " + Texts.Money(category.Sum(l => l.Amount)));
                foreach (var product in category.GroupBy(l => l.ProductNo))
                    Has(product.Key + " " + product.First().Name + " " + product.Sum(l => l.Quantity) + " " + Texts.Money(product.Sum(l => l.Amount)));
            }
            foreach (int rate in Calculation.VatRates)
            {
                List<VatAmount> vats = day.SelectMany(i => f.Data.Order(i.OrderNo)!.Totals.Rates).Where(r => r.Rate == rate).ToList();
                Has("Summe netto " + rate + " % " + Texts.Money(vats.Sum(v => v.Net)) + " USt " + rate + " % " + Texts.Money(vats.Sum(v => v.Vat)));
            }
            Has("Umsatz brutto " + Texts.Money(day.Sum(i => i.GrossTotal)));
            foreach (Invoice invoice in day)
            {
                Order order = f.Data.Order(invoice.OrderNo)!;
                Has(invoice.InvoiceNo + " " + invoice.Name + " " + order.PaymentTerm + " " + Texts.Money(invoice.NetTotal) + " " + Texts.Money(invoice.GrossTotal)
                    + " " + (order.State == OrderState.Paid ? "bezahlt" : "offen"));
            }
            Has("Anzahl Rechnungen: " + day.Count());
            Assert.DoesNotContain("Keine Rechnungen", all);
        }
    }

    [Fact]
    public void AnEmptyDayPrintsTheHint()
    {
        DateOnly first = f.Data.Invoices.Min(i => i.InvoiceDate), last = f.Data.Invoices.Max(i => i.InvoiceDate);
        DateOnly empty = Enumerable.Range(0, last.DayNumber - first.DayNumber).Select(first.AddDays)
            .Single(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && f.Data.Invoices.All(i => i.InvoiceDate != d));
        Report report = f.Reports.DailyRevenue(f.Data, empty);
        Assert.Equal(0, report.RowCount);
        byte[] pdf = ReportFixture.Pdf(report);
        Assert.Single(Kit.Pages(pdf));
        string all = string.Join("\n", Kit.Lines(pdf));
        Assert.Contains("Tagesumsatz " + empty.ToString("dddd, dd.MM.yyyy", Texts.German), all);
        Assert.Contains("Keine Rechnungen an diesem Tag.", all);
        Assert.DoesNotContain("Menge", all);
        Assert.DoesNotContain("Umsatz brutto", all);
    }

    [Fact]
    public void TwoRendersAreByteIdentical()
    {
        Invoice invoice = f.Data.Invoices[0];
        DateOnly day = invoice.InvoiceDate;
        using var again = new ReportService(Kit.ReportsFolder, f.Sample.Folder.FullPath, f.Sample.Clock, Kit.Options);
        Assert.Equal(f.Pdf(invoice), f.Pdf(invoice));
        Assert.Equal(f.Pdf(invoice), ReportFixture.Pdf(again.Invoice(f.Data, invoice)));
        Assert.Equal(ReportFixture.Pdf(f.Reports.DailyRevenue(f.Data, day)), ReportFixture.Pdf(again.DailyRevenue(f.Data, day)));
    }

    [Theory]
    [InlineData(ReportService.InvoiceReport)]
    [InlineData(ReportService.DailyRevenueReport)]
    public void TheReportFilesValidate(string file)
    {
        var engine = new ReportEngine(Kit.Options);
        Assert.All(engine.Validate(Path.Combine(Kit.ReportsFolder, file)).Diagnostics, d => Assert.Equal("SR4001", d.Code));
    }

    [Fact]
    public void AChangedReportAndAChangedLogoAreUsedAtTheNextRun()
    {
        // BK-R24, BK-R32.
        using var sample = new SampleStore();
        using var folder = new TempFolder();
        foreach (string file in Directory.GetFiles(Kit.ReportsFolder)) File.Copy(file, folder.File(Path.GetFileName(file)));
        using var reports = new ReportService(folder.FullPath, sample.Folder.FullPath, sample.Clock, Kit.Options);
        Invoice invoice = sample.Data.Invoices[0];
        byte[] first = ReportFixture.Pdf(reports.Invoice(sample.Data, invoice));

        string report = folder.File(ReportService.InvoiceReport);
        File.WriteAllText(report, File.ReadAllText(report).Replace(">Rechnungsdatum<", ">Datum der Rechnung<"));
        byte[] changed = ReportFixture.Pdf(reports.Invoice(sample.Data, invoice));
        Assert.Contains(Kit.Lines(changed), l => l.Contains("Datum der Rechnung"));

        sample.Store.SaveCompany(sample.Data.Company with { Logo = "" });
        byte[] noLogo = ReportFixture.Pdf(reports.Invoice(sample.Data, invoice));
        Assert.NotEqual(changed.Length, noLogo.Length);
        sample.Store.SaveCompany(sample.Data.Company with { Logo = "logo.png" });
        Assert.Equal(changed, ReportFixture.Pdf(reports.Invoice(sample.Data, invoice)));
        Assert.NotEqual(first, changed);
    }

    [Fact]
    public void AReportErrorIsAReportExceptionWithItsDiagnostics()
    {
        // BK-R23: what the page shows comes from here.
        using var folder = new TempFolder();
        using var reports = new ReportService(folder.FullPath, f.Sample.Folder.FullPath, f.Sample.Clock, Kit.Options);
        var missing = Assert.Throws<ReportException>(() => reports.DailyRevenue(f.Data, Kit.Today));
        Assert.Equal("SR1002", Assert.Single(missing.Diagnostics).Code);

        File.WriteAllText(folder.File(ReportService.DailyRevenueReport), File.ReadAllText(Path.Combine(Kit.ReportsFolder, ReportService.DailyRevenueReport)).Replace("{line.quantity} *", "{line.qty} *"));
        var broken = Assert.Throws<ReportException>(() => reports.DailyRevenue(f.Data, Kit.Today).RenderPdf(Stream.Null));
        Assert.Contains(broken.Diagnostics, d => d.Code == "SR1101");
    }
}
