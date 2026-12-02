using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using SimpleReports.Cli;
using SimpleReports.Data;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Cli.Tests
{
    /// <summary>
    /// <c>sr render --server --database</c> (WP12, architecture §13.1) against SQL Server Express: the spike report reads
    /// its rows from a database made from tests/sql/spike.sql, with the same result as from the same rows in a file.
    /// Server: SR_TEST_SQLSERVER, default <c>.\SQLEXPRESS</c>. Runs in build.ps1's SQL step (Category=Sql).
    /// </summary>
    [Trait("Category", "Sql")]
    public sealed class RenderSqlTests : IDisposable
    {
        private const string Database = "SimpleReportsCliTests";
        private readonly string _server = Environment.GetEnvironmentVariable("SR_TEST_SQLSERVER") is { Length: > 0 } s ? s : ".\\SQLEXPRESS";
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "sr-render-sql-" + Guid.NewGuid().ToString("N"));

        public RenderSqlTests()
        {
            Directory.CreateDirectory(_dir);
            Execute("master", "IF DB_ID('" + Database + "') IS NOT NULL BEGIN ALTER DATABASE [" + Database + "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE ["
                + Database + "]; END; CREATE DATABASE [" + Database + "] COLLATE Latin1_General_CI_AS;");
            var batch = new StringBuilder();
            foreach (string line in File.ReadAllLines(Path.Combine(TestPaths.Root, "tests", "sql", "spike.sql")))
            {
                if (line.Trim().Equals("GO", StringComparison.OrdinalIgnoreCase))
                {
                    Execute(Database, batch.ToString());
                    batch.Clear();
                }
                else batch.AppendLine(line);
            }
            if (batch.ToString().Trim().Length > 0) Execute(Database, batch.ToString());
        }

        public void Dispose()
        {
            Execute("master", "ALTER DATABASE [" + Database + "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [" + Database + "];");
            Directory.Delete(_dir, true);
        }

        private void Execute(string database, string sql)
        {
            var builder = new SqlConnectionStringBuilder { DataSource = _server, InitialCatalog = database, IntegratedSecurity = true, Encrypt = SqlConnectionEncryptOption.Optional };
            using (var connection = new SqlConnection(builder.ConnectionString))
            using (var command = new SqlCommand(sql, connection))
            {
                connection.Open();
                command.ExecuteNonQuery();
            }
        }

        private static (int Exit, string Out, string Err) Run(params string[] args)
        {
            var output = new StringWriter();
            var error = new StringWriter();
            int exit = Program.Run(args, output, error);
            return (exit, output.ToString(), error.ToString());
        }

        [Fact]
        public void RendersFromTheDatabaseAsFromTheSameRowsInAFile()
        {
            string pdf = Path.Combine(_dir, "orders.pdf");
            var (exit, output, _) = Run("render", TestPaths.SpikeReport, "--fonts", TestPaths.Fonts, "--now", "2026-11-24T09:00",
                "--server", _server, "--database", Database, "--param", "MinAmount=250", "--out", pdf);
            Assert.True(exit == Program.ExitOk, output);
            Assert.True(new FileInfo(pdf).Length > 1000);

            // The same 150 orders, generated in memory (tests/Shared/SpikeData.cs), as a data file.
            string data = Path.Combine(_dir, "orders.json");
            RowSet rows = SpikeData.Orders();
            File.WriteAllText(data, JsonSerializer.Serialize(rows.Rows.Select(r =>
                rows.Fields.Select((f, i) => (f.Field.Name, Value: r[i].IsNull ? null : r[i].ToObject())).ToDictionary(p => p.Name, p => p.Value))));
            string fromDatabase = Run("dump-layout", TestPaths.SpikeReport, "--fonts", TestPaths.Fonts, "--now", "2026-11-24T09:00",
                "--server", _server, "--database", Database, "--param", "MinAmount=250").Out;
            string fromFile = Run("dump-layout", TestPaths.SpikeReport, "--fonts", TestPaths.Fonts, "--now", "2026-11-24T09:00",
                "--data", data, "--param", "MinAmount=250").Out;
            Assert.Contains("\"pages\"", fromDatabase);
            Assert.Equal(fromFile, fromDatabase);
        }

        /// <summary>T-SYN-03: a conjunct SQL Server applied is counted on the rows it excluded; T-CLI-01: --select and --replace read the database.</summary>
        [Fact]
        public void CoverageCountsPushedConjuncts()
        {
            var (exit, output, _) = Run("render", TestPaths.SpikeReport, "--fonts", TestPaths.Fonts, "--now", "2026-11-24T09:00", "--server", _server, "--database", Database,
                "--out", Path.Combine(_dir, "c.pdf"), "--select", "{ord.Amount} >= 250 and {cust.Country} = 'DE'", "--coverage", "--format", "json");
            Assert.True(exit == Program.ExitOk, output);
            using JsonDocument doc = JsonDocument.Parse(output);
            JsonElement[] entries = doc.RootElement.GetProperty("coverage").GetProperty("entries").EnumerateArray().Where(e => e.GetProperty("property").GetString() == "selection").ToArray();
            Assert.Equal(2, entries.Length);
            foreach (JsonElement e in entries)
            {
                int total = e.GetProperty("true").GetInt32() + e.GetProperty("false").GetInt32() + e.GetProperty("null").GetInt32();
                Assert.True(e.GetProperty("true").GetInt32() > 0 && e.GetProperty("false").GetInt32() > 0, e.GetRawText());
                Assert.Equal(150, total);
            }

            string text = Run("render", TestPaths.SpikeReport, "--fonts", TestPaths.Fonts, "--now", "2026-11-24T09:00", "--server", _server, "--database", Database,
                "--out", Path.Combine(_dir, "c.pdf"), "--select", "", "--replace", "orders=no_such_table").Out;
            Assert.Contains("no_such_table", text);
        }

        [Fact]
        public void AMissingDatabaseIsSR3001()
        {
            var (exit, output, _) = Run("render", TestPaths.SpikeReport, "--fonts", TestPaths.Fonts, "--server", _server, "--database", "SimpleReportsNoSuchDatabase",
                "--out", Path.Combine(_dir, "x.pdf"));
            Assert.Equal(Program.ExitReportErrors, exit);
            Assert.Contains("error SR3001", output);
        }
    }
}
