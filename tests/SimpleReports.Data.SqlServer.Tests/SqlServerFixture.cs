using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;
#if NETFRAMEWORK
using System.Data.SqlClient;
#else
using Microsoft.Data.SqlClient;
#endif

namespace SimpleReports.Data.SqlServer.Tests
{
    /// <summary>
    /// The SQL Server Express dependency of the T-SQL suite (test plan §11.1). Creates one database per target framework
    /// from tests/sql/sqltests.sql (collation Latin1_General_CI_AS, as the host database) and a second, small database for
    /// <c>WithDatabase</c> (H3); drops both afterwards. Server: SR_TEST_SQLSERVER, default <c>.\SQLEXPRESS</c>, Windows
    /// authentication. The tests carry the trait Category=Sql; build.ps1 runs them only when the server is reachable.
    /// </summary>
    public sealed class SqlServerFixture : IDisposable
    {
#if NETFRAMEWORK
        public const string Framework = "net48";
#else
        public const string Framework = "net10";
#endif

        public SqlServerFixture()
        {
            string? configured = Environment.GetEnvironmentVariable("SR_TEST_SQLSERVER");
            Server = string.IsNullOrEmpty(configured) ? @".\SQLEXPRESS" : configured!;
            Database = "SimpleReportsSqlTests_" + Framework;
            AltDatabase = Database + "_alt";

            try
            {
                using (var c = new SqlConnection(ConnectionString("master"))) c.Open();
            }
            catch (SqlException ex)
            {
                throw new InvalidOperationException("SQL Server is not reachable at " + Server + " (test plan §11.1; set SR_TEST_SQLSERVER or run tools\\setup-devpc.ps1): " + ex.Message, ex);
            }

            Drop(Database);
            Drop(AltDatabase);
            Execute("master", "CREATE DATABASE [" + Database + "] COLLATE Latin1_General_CI_AS");
            Execute("master", "CREATE DATABASE [" + AltDatabase + "] COLLATE Latin1_General_CI_AS");
            RunScript(Database, File.ReadAllText(Path.Combine(SimpleReports.Tests.TestPaths.Root, "tests", "sql", "sqltests.sql"), Encoding.UTF8));
            RunScript(AltDatabase, @"
CREATE TABLE dbo.invoice (InvNo int NOT NULL PRIMARY KEY, CustNo int NULL, InvDate datetime NOT NULL, Total money NOT NULL, Ref nvarchar(20) NULL);
INSERT dbo.invoice VALUES (70001, 1, '2026-07-01', 1, N'alt'), (70002, NULL, '2026-07-02', 2, N'alt');
GO
CREATE TABLE dbo.position (InvNo int NOT NULL, PosNo int NOT NULL, Article nvarchar(20) NOT NULL, Qty int NOT NULL, Price decimal(18,2) NOT NULL);
INSERT dbo.position VALUES (70001, 1, N'ALT', 1, 1);
");
        }

        public string Server { get; }

        public string Database { get; }

        public string AltDatabase { get; }

        /// <summary>A connection as a host builds it (H3: the database comes from the host's configuration).</summary>
        public ReportConnection Connection => ReportConnection.SqlServer(Server, "master").WithDatabase(Database);

        public string ConnectionString(string database)
        {
            var builder = new SqlConnectionStringBuilder { DataSource = Server, InitialCatalog = database, IntegratedSecurity = true };
#if !NETFRAMEWORK
            builder.Encrypt = SqlConnectionEncryptOption.Optional;
#endif
            return builder.ConnectionString;
        }

        public void Execute(string database, string sql)
        {
            using (var c = new SqlConnection(ConnectionString(database)))
            {
                c.Open();
                using (var command = new SqlCommand(sql, c) { CommandTimeout = 120 }) command.ExecuteNonQuery();
            }
        }

        public void Execute(string sql) => Execute(Database, sql);

        public int Scalar(string sql)
        {
            using (var c = new SqlConnection(ConnectionString(Database)))
            {
                c.Open();
                using (var command = new SqlCommand(sql, c)) return Convert.ToInt32(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        /// <summary>The first column of every row, as text (null as "null").</summary>
        public List<string> Column(string sql)
        {
            var result = new List<string>();
            using (var c = new SqlConnection(ConnectionString(Database)))
            {
                c.Open();
                using (var command = new SqlCommand(sql, c))
                using (SqlDataReader reader = command.ExecuteReader())
                    while (reader.Read()) result.Add(reader.IsDBNull(0) ? "null" : Convert.ToString(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)!);
            }
            return result;
        }

        private void RunScript(string database, string script)
        {
            foreach (string batch in Regex.Split(script, @"^\s*GO\s*$", RegexOptions.Multiline))
                if (batch.Trim().Length > 0) Execute(database, batch);
        }

        private void Drop(string database) =>
            Execute("master", "IF DB_ID(N'" + database + "') IS NOT NULL BEGIN ALTER DATABASE [" + database + "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [" + database + "]; END");

        public void Dispose()
        {
            SqlConnection.ClearAllPools();
            Drop(Database);
            Drop(AltDatabase);
        }
    }

    [CollectionDefinition("Sql")]
    public sealed class SqlCollection : ICollectionFixture<SqlServerFixture>
    {
    }
}
