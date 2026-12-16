using System.Text;
using SimpleReports;
using SimpleReports.Data;
using SimpleReports.Data.InMemory;
using SimpleReports.Pdf;

namespace Bakery;

/// <summary>
/// The reports as a host application runs them (§9.3): one engine on the folder of CSV files; for each run the report is
/// loaded, its record selection, parameters, culture and time are set. No joins and no report rows here: the reports read
/// the CSV files as they would read a database.
/// </summary>
public sealed class ReportService : IDisposable
{
    public const string InvoiceReport = "invoice.report.xml";
    public const string DailyRevenueReport = "daily_revenue.report.xml";
    private const string LogoFile = "logo.png";

    private readonly string _reportsFolder;
    private readonly DataFolder _data;
    private readonly IClock _clock;
    private readonly ReportEngineOptions _options;
    private readonly ReportEngine _engine;
    private readonly string _workFolder;
    private readonly Lock _gate = new();

    /// <param name="reportsFolder">The report files, <c>Reports\</c> next to the program.</param>
    /// <param name="dataFolder">The CSV files.</param>
    /// <param name="provider">Another source of the same tables, for example a <c>ReportConnection</c> to SQL Server; the reports are the same.</param>
    public ReportService(string reportsFolder, string dataFolder, IClock clock, ReportEngineOptions? options = null, IDataProvider? provider = null)
    {
        _reportsFolder = reportsFolder;
        _data = new DataFolder(dataFolder);
        _clock = clock;
        _options = options ?? new ReportEngineOptions();
        _engine = new ReportEngine(provider ?? new CsvDataProvider(dataFolder), _options);
        _workFolder = Path.Combine(Path.GetTempPath(), "SimpleReports.Bakery", Guid.NewGuid().ToString("N"));
    }

    /// <summary>The invoice as it is stored.</summary>
    public Report Invoice(BakeryData data, Invoice invoice) => Invoice(_engine, data.Company, invoice);

    /// <summary>Builds PDF/A-3b ZUGFeRD / Factur-X EN 16931 options for an issued invoice, cross-checked against <see cref="Invoice.GrossTotal"/>.</summary>
    public PdfOptions InvoicePdfOptions(BakeryData data, Invoice invoice) => ZugFerdExport.ToPdfOptions(data, invoice);

    /// <summary>Renders an issued invoice as a hybrid ZUGFeRD / Factur-X EN 16931 PDF/A-3b document.</summary>
    public byte[] RenderInvoiceZugFerd(BakeryData data, Invoice invoice)
    {
        using var pdf = new MemoryStream();
        Invoice(data, invoice).RenderPdf(pdf, InvoicePdfOptions(data, invoice));
        return pdf.ToArray();
    }

    /// <summary>
    /// The PDF of an invoice that is not written yet: the tables that change are registered, so they take the place of their
    /// files. Archived with the same save as the data (BK-R14).
    /// </summary>
    public byte[] RenderInvoice(BakeryData next, Invoice invoice)
    {
        var provider = new CsvDataProvider(_data.FullPath);
        Dictionary<string, byte[]> files = DataFiles.Changes(null, next);
        foreach (string file in new[] { DataFiles.Invoices.File, DataFiles.OrderLines.File })
            provider.RegisterCsv(Path.GetFileNameWithoutExtension(file), Encoding.UTF8.GetString(files[file]));
        using var pdf = new MemoryStream();
        Invoice(new ReportEngine(provider, _options), next.Company, invoice).RenderPdf(pdf);
        return pdf.ToArray();
    }

    /// <summary>All invoices of a day (§7.2).</summary>
    public Report DailyRevenue(BakeryData data, DateOnly day)
    {
        Report report = Load(_engine, DailyRevenueReport, data.Company);
        report.SetParameter("Day", day.ToDateTime(TimeOnly.MinValue));
        report.SetParameter("CompanyName", data.Company.Name);
        return report;
    }

    private Report Invoice(ReportEngine engine, CompanyInfo company, Invoice invoice)
    {
        Report report = Load(engine, InvoiceReport, company);
        report.RecordSelection = "{inv.invoice_no} = \"" + invoice.InvoiceNo.Replace("\"", "\"\"") + "\"";
        report.SetParameter("CompanyName", company.Name);
        report.SetParameter("CompanyAddress", company.AddressLine);
        report.SetParameter("BankLine", company.BankLine);
        report.SetParameter("TaxLine", company.TaxLine);
        report.SetParameter("PaymentText", Texts.Payment(invoice));
        return report;
    }

    private Report Load(ReportEngine engine, string file, CompanyInfo company)
    {
        Report report = engine.Load(Stage(file, company));
        report.Culture = Texts.German;
        report.Now = _clock.Now;
        return report;
    }

    /// <summary>
    /// A report finds its images in its own folder only (SR4010), but the logo belongs to the data (BK-R32). So the report
    /// file and the logo are copied side by side into a working folder, again whenever one of them has changed (BK-R24).
    /// </summary>
    private string Stage(string file, CompanyInfo company)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(_workFolder);
            string report = Path.Combine(_workFolder, file);
            string source = Path.Combine(_reportsFolder, file);
            // A missing report file is the engine's message (SR1002), not a copy error.
            if (!File.Exists(source)) return source;
            CopyIfChanged(source, report);

            string logo = Path.Combine(_workFolder, LogoFile);
            string own = company.Logo.Length > 0 ? _data.PathOf(company.Logo) : "";
            if (own.Length > 0 && File.Exists(own)) CopyIfChanged(own, logo);
            else File.WriteAllBytes(logo, BlankImage);
            return report;
        }
    }

    private static void CopyIfChanged(string source, string target)
    {
        var from = new FileInfo(source);
        var to = new FileInfo(target);
        if (!to.Exists || to.Length != from.Length || to.LastWriteTimeUtc != from.LastWriteTimeUtc) File.Copy(source, target, true);
    }

    /// <summary>A white pixel (PNG) for a company without a logo.</summary>
    private static readonly byte[] BlankImage = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGP4//8/AAX+Av4N70a4AAAAAElFTkSuQmCC");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_workFolder)) Directory.Delete(_workFolder, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left to Windows' cleanup of the temporary folder.
        }
    }
}
