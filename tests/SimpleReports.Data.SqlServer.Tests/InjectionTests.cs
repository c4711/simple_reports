using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml.Linq;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Engine;
using Xunit;
using static SimpleReports.Data.SqlServer.Tests.SqlKit;
#if NETFRAMEWORK
using System.Data.SqlClient;
#else
using Microsoft.Data.SqlClient;
#endif

namespace SimpleReports.Data.SqlServer.Tests
{
    /// <summary>
    /// T-SQL-05 – injection resistance (§9, Q23): hostile parameter values, hostile <c>ReplaceTable</c> names (SR3101) and
    /// hostile field names. An Extended Events session records every statement the provider's connection sends; all of
    /// them are a single parameterized <c>SELECT</c>, and the canary table is unchanged.
    /// </summary>
    [Collection("Sql")]
    [Trait("Category", "Sql")]
    public sealed class InjectionTests
    {
        private static readonly string[] HostileValues =
        {
            "x'; DROP TABLE dbo.canary; --",
            "' OR 1=1 --",
            "]; DELETE FROM dbo.canary; --",
            "%' ; TRUNCATE TABLE dbo.canary --",
            "*'; UPDATE dbo.canary SET id = 2; --*",
            "ʼ; DROP TABLE dbo.canary; --",   // modifier letter apostrophe
        };

        private static readonly string[] HostileTables =
        {
            "canary; DROP TABLE canary",
            "customer]; DROP TABLE canary; --",
            "x' OR 1=1",
            "customer--",
            "[customer]",
            "otherdb.dbo.customer",
            "customer/**/",
            "customer\nDROP",
            "customer\n",
        };

        private const string Data = @"
<Table name=""customer"" alias=""cu"">
  <Field name=""CustNo"" type=""number""/>
  <Field name=""Name"" type=""string""/>
</Table>";

        private readonly SqlServerFixture _sql;

        public InjectionTests(SqlServerFixture sql) { _sql = sql; }

        [Fact]
        public void OnlySelectStatementsReachTheServer()
        {
            string app = "SrTsql05-" + SqlServerFixture.Framework;
            string session = "sr_tsql05_" + SqlServerFixture.Framework;
            var builder = new SqlConnectionStringBuilder(_sql.ConnectionString(_sql.Database)) { ApplicationName = app };
            ReportConnection connection = ReportConnection.FromConnectionString(builder.ConnectionString);

            StartTrace(session, app);
            int fetches = 0;
            try
            {
                ReportDefinition report = Report(Data, new[] { "{cu.Name}" }, parameters: @"<Parameters><Parameter name=""P"" type=""string""/></Parameters>");
                foreach (string hostile in HostileValues)
                {
                    foreach (string selection in new[] { "{cu.Name} = {?P}", "{cu.Name} startswith {?P}", "{cu.Name} like {?P}", "{cu.Name} in [{?P}, 'Alpha']" })
                    {
                        var parameters = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["P"] = hostile };
                        ReportRun run = Run(report, connection, selection, parameters);
                        fetches++;
                        Assert.True(run.Rows.Count <= 1, selection + " with " + hostile);
                    }
                }

                // Hostile ReplaceTable names never reach the server: SR3101 before connecting.
                foreach (string table in HostileTables)
                {
                    var parameters = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["P"] = "Alpha" };
                    ReportRun? run = TryRun(report, connection, out DiagnosticBag bag, "{cu.Name} = {?P}", parameters, new Dictionary<string, string> { ["customer"] = table });
                    Assert.Null(run);
                    Assert.Equal("SR3101", Assert.Single(bag.Items).Code);
                }

                // Hostile names declared in the report are quoted: the server only sees an unknown column (SR3001).
                foreach (string name in new[] { "Name]; DROP TABLE dbo.canary; --", "Name] FROM customer; DELETE FROM canary; --", "a'b" })
                {
                    DataRequest request = Request(new[] { Table("customer", "cu", (name, FieldType.String)) });
                    var ex = Throws(() => connection.Fetch(request, CancellationToken.None));
                    fetches++;
                    Assert.Equal("SR3001", Assert.Single(ex.Diagnostics).Code);
                    Assert.Contains("a column does not exist", ex.Diagnostics[0].Message);
                }
                foreach (string alias in new[] { "cu]; DROP TABLE dbo.canary; --" })
                {
                    DataRequest request = Request(new[] { Table("customer", alias, ("Name", FieldType.String)) });
                    Assert.Single(connection.Fetch(request, CancellationToken.None).Rows.Rows.Take(1));
                    fetches++;
                }

                List<string> statements = ReadTrace(session, fetches);
                Assert.Equal(fetches, statements.Count);
                var select = new Regex(@"^(exec sp_executesql N'SELECT |SELECT )", RegexOptions.CultureInvariant);
                foreach (string statement in statements)
                    Assert.True(select.IsMatch(statement), "Not a single SELECT: " + statement);
            }
            finally
            {
                StopTrace(session);
            }

            Assert.Equal(new[] { "1" }, _sql.Column("SELECT id FROM dbo.canary"));
        }

        [Fact]
        public void HostileValuesAreComparedAsValues()
        {
            ReportDefinition report = Report(Data, new[] { "{cu.Name}" }, parameters: @"<Parameters><Parameter name=""P"" type=""string""/></Parameters>");
            var parameters = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["P"] = "Alpha' OR '1'='1" };
            Assert.Empty(Run(report, _sql.Connection, "{cu.Name} = {?P}", parameters).Rows);
            parameters["P"] = "Alpha";
            Assert.Single(Run(report, _sql.Connection, "{cu.Name} = {?P}", parameters).Rows);
            // LIKE wildcards in a value are literal for startswith (escaped) and only * ? are wildcards for like.
            parameters["P"] = "%";
            Assert.Empty(Run(report, _sql.Connection, "{cu.Name} startswith {?P}", parameters).Rows);
            Assert.Empty(Run(report, _sql.Connection, "{cu.Name} like {?P}", parameters).Rows);
        }

        [Fact]
        public void AHostileTableNameInTheReportIsRejected()
        {
            ReportDefinition report = Report(Data.Replace("name=\"customer\"", "name=\"customer; DROP TABLE canary\""), new[] { "{cu.Name}" });
            ReportRun? run = TryRun(report, _sql.Connection, out DiagnosticBag bag);
            Assert.Null(run);
            Assert.Equal("SR3101", Assert.Single(bag.Items).Code);
        }

        // ------------------------------------------------------------------ Extended Events

        private void StartTrace(string session, string app)
        {
            StopTrace(session);
            string filter = "WHERE sqlserver.client_app_name = N'" + app + "'";
            _sql.Execute("master",
                "CREATE EVENT SESSION [" + session + "] ON SERVER " +
                "ADD EVENT sqlserver.rpc_completed(SET collect_statement = 1 ACTION(sqlserver.client_app_name) " + filter + "), " +
                "ADD EVENT sqlserver.sql_batch_completed(SET collect_batch_text = 1 ACTION(sqlserver.client_app_name) " + filter + ") " +
                "ADD TARGET package0.ring_buffer WITH (MAX_DISPATCH_LATENCY = 1 SECONDS); " +
                "ALTER EVENT SESSION [" + session + "] ON SERVER STATE = START;");
        }

        private void StopTrace(string session) =>
            _sql.Execute("master", "IF EXISTS (SELECT 1 FROM sys.server_event_sessions WHERE name = N'" + session + "') DROP EVENT SESSION [" + session + "] ON SERVER;");

        /// <summary>The statements recorded, without connection resets; waits until <paramref name="expected"/> arrived (dispatch latency).</summary>
        private List<string> ReadTrace(string session, int expected)
        {
            var watch = Stopwatch.StartNew();
            List<string> statements;
            do
            {
                string xml = string.Join("", _sql.Column(
                    "SELECT CAST(t.target_data AS nvarchar(max)) FROM sys.dm_xe_session_targets t JOIN sys.dm_xe_sessions s ON s.address = t.event_session_address " +
                    "WHERE s.name = N'" + session + "' AND t.target_name = N'ring_buffer'"));
                statements = XDocument.Parse(xml).Root!.Elements("event")
                    .Select(e => e.Elements("data").FirstOrDefault(d => (string?)d.Attribute("name") == "statement" || (string?)d.Attribute("name") == "batch_text"))
                    .Select(d => d?.Element("value")?.Value ?? "")
                    .Where(s => s.Length > 0 && !s.StartsWith("exec sp_reset_connection", StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (statements.Count >= expected) break;
                Thread.Sleep(250);
            }
            while (watch.Elapsed < TimeSpan.FromSeconds(20));
            return statements;
        }
    }
}
