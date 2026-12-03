using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Data.SqlClient;
using Xunit;

namespace SimpleReports.Synth.Tests
{
    /// <summary>
    /// SQL Server integration tests for <c>sr-synth</c>:
    /// T-SYN-01 (end-to-end DB determinism), T-SYN-02 (schema copy + fill + constraints),
    /// and T-SYN-04 (extended-property guard refuses unmarked databases and leaves sentinel rows untouched).
    /// </summary>
    [Trait("Category", "Sql")]
    public sealed class SynthSqlIntegrationTests : IDisposable
    {
        private readonly string _server;
        private readonly string _sourceDb;
        private readonly string _unmarkedDb;
        private readonly string _synthDb;
        private readonly string _tempDir;

        public SynthSqlIntegrationTests()
        {
            string? configured = Environment.GetEnvironmentVariable("SR_TEST_SQLSERVER");
            _server = string.IsNullOrEmpty(configured) ? @".\SQLEXPRESS" : configured!;

            string suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
            _sourceDb = "SimpleReportsSynthSrc_" + suffix;
            _unmarkedDb = "SimpleReportsSynthUnmarked_" + suffix;
            _synthDb = "SimpleReportsSynthTarget_" + suffix;
            _tempDir = Path.Combine(Path.GetTempPath(), "sr-synth-sql-" + suffix);
            Directory.CreateDirectory(_tempDir);

            // Create temporary source DB and unmarked DB
            Execute("master", $"CREATE DATABASE [{_sourceDb}] COLLATE Latin1_General_CI_AS");
            Execute(_sourceDb, @"
CREATE TABLE dbo.Parent (
    ParentId int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    Code nvarchar(12) NOT NULL,
    OrderDate datetime NOT NULL,
    Amount decimal(12,2) NOT NULL,
    Note nvarchar(50) NULL,
    CONSTRAINT UX_Parent_Code UNIQUE (Code)
);
CREATE TABLE dbo.Child (
    ChildId int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    ParentId int NULL,
    ParentCode nvarchar(12) NOT NULL,
    Detail nvarchar(60) NOT NULL,
    Qty int NOT NULL
);
INSERT INTO dbo.Parent (Code, OrderDate, Amount, Note) VALUES (N'SRC-1', '2025-01-01', 10.00, N'source row');
");

            Execute("master", $"CREATE DATABASE [{_unmarkedDb}] COLLATE Latin1_General_CI_AS");
            Execute(_unmarkedDb, @"
CREATE TABLE dbo.Sentinel (Id int NOT NULL PRIMARY KEY, Marker nvarchar(50) NOT NULL);
INSERT INTO dbo.Sentinel VALUES (1, N'DO_NOT_TOUCH');
CREATE TABLE dbo.Parent (
    ParentId int NOT NULL PRIMARY KEY,
    Code nvarchar(12) NOT NULL,
    OrderDate datetime NOT NULL,
    Amount decimal(12,2) NOT NULL,
    Note nvarchar(50) NULL
);
INSERT INTO dbo.Parent VALUES (999, N'KEEP', '2025-05-05', 123.45, N'sentinel');
");
        }

        [Fact]
        public void T_SYN_04_GuardRefusesUnmarkedDatabaseAndLeavesSentinelUntouched()
        {
            string profilePath = WriteProfile("guard.profile.json");

            // 1. sr-synth schema against unmarked DB must fail non-zero and not touch Sentinel
            using var swOut1 = new StringWriter();
            using var swErr1 = new StringWriter();
            int exitSchema = Program.Run(
                new[] { "schema", "--source-server", _server, "--source-database", _sourceDb, "--server", _server, "--database", _unmarkedDb, "--all" },
                swOut1, swErr1);

            Assert.NotEqual(0, exitSchema);
            Assert.Contains(DatabaseGuard.ExtendedPropertyName, swErr1.ToString());
            Assert.Equal("DO_NOT_TOUCH", ScalarString(_unmarkedDb, "SELECT Marker FROM dbo.Sentinel WHERE Id = 1"));
            Assert.Equal(1, ScalarInt(_unmarkedDb, "SELECT COUNT(*) FROM dbo.Parent WHERE ParentId = 999"));

            // 2. sr-synth fill against unmarked DB must fail non-zero and not truncate Parent or Sentinel
            using var swOut2 = new StringWriter();
            using var swErr2 = new StringWriter();
            int exitFill = Program.Run(
                new[] { "fill", profilePath, "--server", _server, "--database", _unmarkedDb },
                swOut2, swErr2);

            Assert.NotEqual(0, exitFill);
            Assert.Contains(DatabaseGuard.ExtendedPropertyName, swErr2.ToString());
            Assert.Equal("DO_NOT_TOUCH", ScalarString(_unmarkedDb, "SELECT Marker FROM dbo.Sentinel WHERE Id = 1"));
            Assert.Equal(1, ScalarInt(_unmarkedDb, "SELECT COUNT(*) FROM dbo.Parent WHERE ParentId = 999"));
        }

        [Fact]
        public void T_SYN_01_02_04_SchemaCreatesMarkedDbAndFillIsDeterministic()
        {
            string profilePath = WriteProfile("e2e.profile.json");

            // 1. sr-synth schema creates and marks _synthDb (and copies 0 rows from _sourceDb)
            using var swOut = new StringWriter();
            using var swErr = new StringWriter();
            int exitSchema = Program.Run(
                new[] { "schema", "--source-server", _server, "--source-database", _sourceDb, "--server", _server, "--database", _synthDb, "--all" },
                swOut, swErr);

            Assert.Equal(0, exitSchema);
            Assert.True(DatabaseGuard.HasSynthMark(_server, _synthDb));
            Assert.Equal(0, ScalarInt(_synthDb, "SELECT COUNT(*) FROM dbo.Parent"));
            // Source DB remains untouched
            Assert.Equal(1, ScalarInt(_sourceDb, "SELECT COUNT(*) FROM dbo.Parent"));

            // Re-running schema on already-marked DB is idempotent
            int exitSchema2 = Program.Run(
                new[] { "schema", "--source-server", _server, "--source-database", _sourceDb, "--server", _server, "--database", _synthDb, "--all" },
                new StringWriter(), new StringWriter());
            Assert.Equal(0, exitSchema2);

            // 2. First fill
            int exitFill1 = Program.Run(
                new[] { "fill", profilePath, "--server", _server, "--database", _synthDb },
                new StringWriter(), new StringWriter());
            Assert.Equal(0, exitFill1);

            List<string> parentRun1 = DumpRows(_synthDb, "SELECT ParentId, Code, CONVERT(varchar(30), OrderDate, 126), Amount, Note FROM dbo.Parent ORDER BY ParentId");
            List<string> childRun1 = DumpRows(_synthDb, "SELECT ChildId, ParentId, ParentCode, Detail, Qty FROM dbo.Child ORDER BY ChildId");

            Assert.Equal(6, parentRun1.Count);
            Assert.True(childRun1.Count > 6);

            // 3. Second fill with same profile and seed -> identical rows in SQL Server (T-SYN-01)
            int exitFill2 = Program.Run(
                new[] { "fill", profilePath, "--server", _server, "--database", _synthDb },
                new StringWriter(), new StringWriter());
            Assert.Equal(0, exitFill2);

            List<string> parentRun2 = DumpRows(_synthDb, "SELECT ParentId, Code, CONVERT(varchar(30), OrderDate, 126), Amount, Note FROM dbo.Parent ORDER BY ParentId");
            List<string> childRun2 = DumpRows(_synthDb, "SELECT ChildId, ParentId, ParentCode, Detail, Qty FROM dbo.Child ORDER BY ChildId");

            Assert.Equal(parentRun1, parentRun2);
            Assert.Equal(childRun1, childRun2);

            // 4. Verify link integrity in SQL Server (T-SYN-02): 1 null link + 1 unmatched + matched children
            int matchedChildren = ScalarInt(_synthDb,
                "SELECT COUNT(*) FROM dbo.Child c INNER JOIN dbo.Parent p ON p.ParentId = c.ParentId AND p.Code = c.ParentCode");
            int nullChildren = ScalarInt(_synthDb, "SELECT COUNT(*) FROM dbo.Child WHERE ParentId IS NULL");
            int unmatchedChildren = ScalarInt(_synthDb,
                "SELECT COUNT(*) FROM dbo.Child c WHERE c.ParentId IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.Parent p WHERE p.ParentId = c.ParentId AND p.Code = c.ParentCode)");

            Assert.Equal(1, nullChildren);
            Assert.Equal(1, unmatchedChildren);
            Assert.Equal(childRun1.Count - 2, matchedChildren);
        }

        private string WriteProfile(string fileName)
        {
            string path = Path.Combine(_tempDir, fileName);
            File.WriteAllText(path, @"
{
  ""seed"": 77,
  ""tables"": [
    {
      ""name"": ""dbo.Parent"",
      ""rows"": 6,
      ""sortKeys"": [""OrderDate"", ""ParentId""],
      ""columns"": {
        ""ParentId"": { ""sequenceStart"": 100 },
        ""Code"": { ""prefix"": ""P-"", ""sequenceStart"": 1 },
        ""OrderDate"": { ""min"": ""2025-01-01"", ""max"": ""2025-06-30"", ""dateMode"": ""midnightAndTime"" },
        ""Amount"": { ""min"": 10, ""max"": 500 },
        ""Note"": { ""nullRate"": 0.3, ""overflowWidth"": 20 }
      }
    },
    {
      ""name"": ""dbo.Child"",
      ""rows"": 0,
      ""columns"": {
        ""ChildId"": { ""sequenceStart"": 1 },
        ""Qty"": { ""min"": 1, ""max"": 20 }
      }
    }
  ],
  ""links"": [
    {
      ""parentTable"": ""dbo.Parent"",
      ""childTable"": ""dbo.Child"",
      ""pairs"": [
        { ""parentColumn"": ""ParentId"", ""childColumn"": ""ParentId"" },
        { ""parentColumn"": ""Code"", ""childColumn"": ""ParentCode"" }
      ],
      ""distribution"": {
        ""zero"": 1,
        ""one"": 1,
        ""few"": 2,
        ""fewMin"": 2,
        ""fewMax"": 4,
        ""many"": 1,
        ""manyMin"": 10,
        ""manyMax"": 12,
        ""defaultMin"": 1,
        ""defaultMax"": 2,
        ""nullLinkCount"": 1,
        ""unmatchedCount"": 1
      }
    }
  ]
}");
            return path;
        }

        private void Execute(string database, string sql)
        {
            using var conn = new SqlConnection(DatabaseGuard.BuildWriteConnectionString(_server, database));
            conn.Open();
            using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 120 };
            cmd.ExecuteNonQuery();
        }

        private int ScalarInt(string database, string sql)
        {
            using var conn = new SqlConnection(DatabaseGuard.BuildReadOnlyConnectionString(_server, database));
            conn.Open();
            using var cmd = new SqlCommand(sql, conn);
            return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        }

        private string ScalarString(string database, string sql)
        {
            using var conn = new SqlConnection(DatabaseGuard.BuildReadOnlyConnectionString(_server, database));
            conn.Open();
            using var cmd = new SqlCommand(sql, conn);
            return Convert.ToString(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) ?? string.Empty;
        }

        private List<string> DumpRows(string database, string sql)
        {
            var rows = new List<string>();
            using var conn = new SqlConnection(DatabaseGuard.BuildReadOnlyConnectionString(_server, database));
            conn.Open();
            using var cmd = new SqlCommand(sql, conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var parts = new string[reader.FieldCount];
                for (int i = 0; i < reader.FieldCount; i++)
                {
                    parts[i] = reader.IsDBNull(i) ? "<NULL>" : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture)!;
                }
                rows.Add(string.Join("|", parts));
            }
            return rows;
        }

        private void Drop(string database)
        {
            try
            {
                Execute("master", $"IF DB_ID(N'{database}') IS NOT NULL BEGIN ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}]; END");
            }
            catch
            {
                // Best-effort cleanup
            }
        }

        public void Dispose()
        {
            SqlConnection.ClearAllPools();
            Drop(_sourceDb);
            Drop(_unmarkedDb);
            Drop(_synthDb);
            try
            {
                if (Directory.Exists(_tempDir))
                    Directory.Delete(_tempDir, recursive: true);
            }
            catch
            {
                // Best-effort cleanup
            }
        }
    }
}
