using System;
using System.Diagnostics;
using System.Threading;
using SimpleReports.Diagnostics;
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
    /// T-SQL-07 – errors become SR3001 with the server, the database and the kind of error; the command timeout is
    /// honoured, and cancellation stops a running query. Permission denied cannot be produced on the dev PC (Windows
    /// authentication only, the test login is sysadmin); its message comes from the same mapping (SQL errors 229/230/262/300).
    /// </summary>
    [Collection("Sql")]
    [Trait("Category", "Sql")]
    public sealed class ErrorTests
    {
        private readonly SqlServerFixture _sql;

        public ErrorTests(SqlServerFixture sql) { _sql = sql; }

        private static DataRequest Customers(string table = "customer", string field = "Name") =>
            Request(new[] { Table(table, "cu", (field, FieldType.String)) });

        private static Diagnostic Error(ReportConnection connection, DataRequest request)
        {
            var ex = Throws(() => connection.Fetch(request, CancellationToken.None));
            return Assert.Single(ex.Diagnostics);
        }

        private static void Hold(SqlConnection blocker, SqlTransaction transaction)
        {
            using (var hold = new SqlCommand("SELECT COUNT(*) FROM dbo.customer WITH (TABLOCKX, HOLDLOCK)", blocker, transaction)) hold.ExecuteScalar();
        }

        [Fact]
        public void AnUnreachableServer()
        {
            ReportConnection connection = ReportConnection.FromConnectionString(
                "Data Source=tcp:127.0.0.1,1;Initial Catalog=Nowhere;Integrated Security=true;Connect Timeout=3;Encrypt=false;ConnectRetryCount=0");
            var watch = Stopwatch.StartNew();
            Diagnostic d = Error(connection, Customers());
            Assert.Equal("SR3001", d.Code);
            Assert.StartsWith("SQL Server 'tcp:127.0.0.1,1', database 'Nowhere': the server cannot be reached.", d.Message);
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), "took " + watch.Elapsed);
        }

        [Fact]
        public void AMissingDatabase()
        {
            Diagnostic d = Error(_sql.Connection.WithDatabase("SimpleReportsDoesNotExist"), Customers());
            Assert.Equal("SR3001", d.Code);
            Assert.Contains("database 'SimpleReportsDoesNotExist': the database cannot be opened", d.Message);
        }

        [Fact]
        public void AMissingTableOrColumn()
        {
            Diagnostic d = Error(_sql.Connection, Customers("customers_typo"));
            Assert.Equal("SR3001", d.Code);
            Assert.StartsWith("SQL Server '" + _sql.Server + "', database '" + _sql.Database + "': a table or view does not exist", d.Message);
            Assert.Contains("customers_typo", d.Message);

            d = Error(_sql.Connection, Customers(field: "Nmae"));
            Assert.Contains("a column does not exist (check the fields in <Data>)", d.Message);
            Assert.Contains("Nmae", d.Message);
        }

        [Fact]
        public void TheCommandTimeoutIsHonoured()
        {
            using (var blocker = new SqlConnection(_sql.ConnectionString(_sql.Database)))
            {
                blocker.Open();
                using (SqlTransaction transaction = blocker.BeginTransaction())
                {
                    // An exclusive table lock held by an open transaction; the report's SELECT waits for it.
                    Hold(blocker, transaction);

                    var watch = Stopwatch.StartNew();
                    Diagnostic d = Error(_sql.Connection.WithCommandTimeout(1), Customers());
                    Assert.Equal("SR3001", d.Code);
                    Assert.Contains("the query timed out after 1 s", d.Message);
                    Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15), "took " + watch.Elapsed);
                    transaction.Rollback();
                }
            }
        }

        [Fact]
        public void CancellationStopsARunningQuery()
        {
            using (var blocker = new SqlConnection(_sql.ConnectionString(_sql.Database)))
            {
                blocker.Open();
                using (SqlTransaction transaction = blocker.BeginTransaction())
                {
                    Hold(blocker, transaction);

                    using (var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(500)))
                    {
                        var watch = Stopwatch.StartNew();
                        Assert.ThrowsAny<OperationCanceledException>(() => _sql.Connection.WithCommandTimeout(60).Fetch(Customers(), cancel.Token));
                        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15), "took " + watch.Elapsed);
                    }
                    transaction.Rollback();
                }
            }
        }

        [Fact]
        public void ConnectionSettingsAreValidated()
        {
            Assert.Throws<ArgumentException>(() => ReportConnection.SqlServer("", "db"));
            Assert.Throws<ArgumentException>(() => _sql.Connection.WithDatabase(""));
            Assert.Throws<ArgumentOutOfRangeException>(() => _sql.Connection.WithCommandTimeout(-1));
            Assert.Equal(ReportConnection.DefaultCommandTimeout, _sql.Connection.CommandTimeout);
            Assert.Equal(5, _sql.Connection.WithCommandTimeout(5).CommandTimeout);
        }
    }
}
