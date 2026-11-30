using System.Globalization;
using Microsoft.Data.SqlClient;
using SimpleReports;
using SimpleReports.Data;
using SimpleReports.Data.InMemory;
using SimpleReports.Data.SqlServer;

namespace Bakery.Tests;

/// <summary>The generated data as tables of a SQL Server database, created for the test and dropped afterwards.</summary>
public sealed class SqlCopy : IDisposable
{
    private const string Database = "SimpleReportsBakeryTests";

    private static readonly string[] Whole = ["customer_no", "product_no", "line_no", "quantity", "vat_rate", "net_days", "discount_days"];
    private static readonly string[] Money = ["unit_price", "net_total", "vat_total", "gross_total", "discount_percent"];
    private static readonly string[] Dates = ["order_date", "delivery_date", "invoice_date", "due_date", "discount_date", "payment_date"];
    private static readonly string[] Bits = ["active", "price_overridden"];

    public SqlCopy()
    {
        Server = Environment.GetEnvironmentVariable("SR_TEST_SQLSERVER") is { Length: > 0 } server ? server : @".\SQLEXPRESS";
        Drop();
        Execute("master", "CREATE DATABASE [" + Database + "] COLLATE Latin1_General_CI_AS");
        foreach (string file in DataFiles.Names.Where(n => n.EndsWith(".csv")))
        {
            CsvTable table = CsvTable.Read(Sample.Store.Folder.Read(file), file);
            string name = Path.GetFileNameWithoutExtension(file);
            Execute(Database, "CREATE TABLE dbo." + name + " (" + string.Join(", ", table.Header.Select(c => c + " " + SqlType(c) + " NULL")) + ")");
            foreach ((string?[] fields, _) in table.Rows)
                Execute(Database, "INSERT dbo." + name + " VALUES (" + string.Join(", ", fields.Select(f => f == null ? "NULL" : "N'" + f.Replace("'", "''") + "'")) + ")");
        }
    }

    public SampleStore Sample { get; } = new();

    private string Server { get; }

    public ReportConnection Connection => ReportConnection.SqlServer(Server, Database);

    private static string SqlType(string column) =>
        Whole.Contains(column) ? "int" : Money.Contains(column) ? "decimal(12,2)" : Dates.Contains(column) ? "date" : Bits.Contains(column) ? "bit"
        : column.EndsWith("_at") ? "datetime2(0)" : "nvarchar(200)";

    private void Execute(string database, string sql)
    {
        var builder = new SqlConnectionStringBuilder { DataSource = Server, InitialCatalog = database, IntegratedSecurity = true, Encrypt = SqlConnectionEncryptOption.Optional };
        using var connection = new SqlConnection(builder.ConnectionString);
        connection.Open();
        using var command = new SqlCommand(sql, connection);
        command.ExecuteNonQuery();
    }

    private void Drop() =>
        Execute("master", "IF DB_ID(N'" + Database + "') IS NOT NULL BEGIN ALTER DATABASE [" + Database + "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [" + Database + "]; END");

    public void Dispose()
    {
        SqlConnection.ClearAllPools();
        Drop();
        Sample.Dispose();
    }
}

/// <summary>
/// T-BK-10: the reports read the CSV files as they read SQL Server (backlog B3): the same report files on the same data give
/// the same rows for every report and subreport and byte-identical PDFs.
/// </summary>
[Trait("Category", "Sql")]
public sealed class SqlParityTests(SqlCopy sql) : IClassFixture<SqlCopy>
{
    /// <summary>Keeps what the engine fetches, per (sub)report.</summary>
    private sealed class Recorder(IDataProvider inner) : IDataProvider
    {
        public List<RowSet> Fetches { get; } = [];

        public FetchResult Fetch(DataRequest request, CancellationToken cancellationToken)
        {
            FetchResult result = inner.Fetch(request, cancellationToken);
            Fetches.Add(result.Rows);
            return result;
        }

        /// <summary>
        /// The rows of fetch <paramref name="i"/> as text, sorted. SQL Server applies the selection, the CSV provider leaves it
        /// to the engine, so the rows of the main report are restricted to it here.
        /// </summary>
        public List<string> Rows(int i, string field, Func<Value, bool> selected)
        {
            RowSet rows = Fetches[i];
            int column = rows.IndexOf(new FieldRef("inv", field));
            Assert.True(column >= 0, field);
            return rows.Rows.Where(r => selected(r[column]))
                .Select(r => string.Join("|", r.Select((v, c) => rows.Fields[c].Field + "=" + (v.IsNull ? "null" : v.Kind + ":" + Convert.ToString(v.ToObject(), CultureInfo.InvariantCulture)))))
                .Order(StringComparer.Ordinal).ToList();
        }
    }

    private static byte[] Run(Report report, out int rowCount)
    {
        rowCount = report.RowCount;
        return ReportFixture.Pdf(report);
    }

    private (Recorder Csv, Recorder Sql, byte[] CsvPdf, byte[] SqlPdf) Both(Func<ReportService, Report> report)
    {
        string folder = sql.Sample.Folder.FullPath;
        var csvRows = new Recorder(new CsvDataProvider(folder));
        var sqlRows = new Recorder(sql.Connection);
        using var csvService = new ReportService(Kit.ReportsFolder, folder, sql.Sample.Clock, Kit.Options, csvRows);
        using var sqlService = new ReportService(Kit.ReportsFolder, folder, sql.Sample.Clock, Kit.Options, sqlRows);
        byte[] csvPdf = Run(report(csvService), out int csvCount), sqlPdf = Run(report(sqlService), out int sqlCount);
        Assert.Equal(csvCount, sqlCount);
        Assert.Equal(csvRows.Fetches.Count, sqlRows.Fetches.Count);
        return (csvRows, sqlRows, csvPdf, sqlPdf);
    }

    [Fact]
    public void EveryInvoiceIsTheSameFromSqlServerAndFromTheFiles()
    {
        foreach (Invoice invoice in sql.Sample.Data.Invoices)
        {
            var both = Both(s => s.Invoice(sql.Sample.Data, invoice));
            List<string> expected = both.Sql.Rows(0, "invoice_no", _ => true);
            Assert.Equal(sql.Sample.Data.Order(invoice.OrderNo)!.Lines.Count, expected.Count);
            Assert.Equal(expected, both.Csv.Rows(0, "invoice_no", v => v.AsString == invoice.InvoiceNo));
            Assert.True(both.SqlPdf.SequenceEqual(both.CsvPdf), invoice.InvoiceNo);
        }
    }

    [Fact]
    public void EveryDayIsTheSameFromSqlServerAndFromTheFiles()
    {
        List<DateOnly> days = sql.Sample.Data.Invoices.Select(i => i.InvoiceDate).Distinct().ToList();
        foreach (DateOnly day in days.Append(Kit.Today))   // today has no invoices
        {
            var both = Both(s => s.DailyRevenue(sql.Sample.Data, day));
            // The main report and its two subreports.
            if (day != Kit.Today) Assert.Equal(3, both.Sql.Fetches.Count);
            for (int i = 0; i < both.Sql.Fetches.Count; i++)
            {
                bool OfTheDay(Value v) => v.AsDateTime.Date == day.ToDateTime(TimeOnly.MinValue);
                Assert.Equal(both.Sql.Rows(i, "invoice_date", _ => true), both.Csv.Rows(i, "invoice_date", OfTheDay));
            }
            Assert.True(both.SqlPdf.SequenceEqual(both.CsvPdf), day.ToString());
        }
    }
}
