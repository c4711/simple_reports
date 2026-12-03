using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Xunit;

namespace SimpleReports.Synth.Tests
{
    /// <summary>
    /// In-memory unit tests for <c>sr-synth</c> (no SQL Server required):
    /// T-SYN-01 (determinism) and T-SYN-02 (schema conformance, multi-field links, SC1–SC10, dateMode).
    /// </summary>
    public sealed class DataGeneratorTests
    {
        private static List<TableSchema> BuildSampleSchemas()
        {
            var parent = new TableSchema(
                "dbo",
                "Orders",
                new List<ColumnSchema>
                {
                    new ColumnSchema(1, "CompanyCode", "nvarchar", 16, 0, 0, isNullable: false, isIdentity: false, isComputed: false, null),
                    new ColumnSchema(2, "OrderYear", "smallint", 2, 5, 0, isNullable: false, isIdentity: false, isComputed: false, null),
                    new ColumnSchema(3, "OrderNo", "int", 4, 10, 0, isNullable: false, isIdentity: true, isComputed: false, null),
                    new ColumnSchema(4, "Region", "varchar", 10, 0, 0, isNullable: false, isIdentity: false, isComputed: false, null),
                    new ColumnSchema(5, "Category", "tinyint", 1, 3, 0, isNullable: false, isIdentity: false, isComputed: false, null),
                    new ColumnSchema(6, "OrderDate", "datetime", 8, 23, 3, isNullable: false, isIdentity: false, isComputed: false, null),
                    new ColumnSchema(7, "Total", "decimal", 9, 10, 2, isNullable: false, isIdentity: false, isComputed: false, null),
                    new ColumnSchema(8, "Notes", "nvarchar", 80, 0, 0, isNullable: true, isIdentity: false, isComputed: false, null),
                    new ColumnSchema(9, "Status", "varchar", 12, 0, 0, isNullable: false, isIdentity: false, isComputed: false, null),
                },
                new List<IndexSchema>
                {
                    new IndexSchema("PK_Orders", isPrimaryKey: true, isUnique: true, null, new[]
                    {
                        new IndexColumnSchema("CompanyCode", false),
                        new IndexColumnSchema("OrderYear", false),
                        new IndexColumnSchema("OrderNo", false),
                    }),
                    new IndexSchema("UX_Orders_OrderNo", isPrimaryKey: false, isUnique: true, null, new[]
                    {
                        new IndexColumnSchema("OrderNo", false)
                    })
                });

            var child = new TableSchema(
                "dbo",
                "OrderLines",
                new List<ColumnSchema>
                {
                    new ColumnSchema(1, "LineId", "int", 4, 10, 0, isNullable: false, isIdentity: true, isComputed: false, null),
                    new ColumnSchema(2, "CompanyCode", "nvarchar", 16, 0, 0, isNullable: true, isIdentity: false, isComputed: false, null),
                    new ColumnSchema(3, "OrderYear", "smallint", 2, 5, 0, isNullable: false, isIdentity: false, isComputed: false, null),
                    new ColumnSchema(4, "OrderNo", "int", 4, 10, 0, isNullable: false, isIdentity: false, isComputed: false, null),
                    new ColumnSchema(5, "Region", "varchar", 10, 0, 0, isNullable: false, isIdentity: false, isComputed: false, null),
                    new ColumnSchema(6, "Category", "tinyint", 1, 3, 0, isNullable: false, isIdentity: false, isComputed: false, null),
                    new ColumnSchema(7, "Description", "nvarchar", 100, 0, 0, isNullable: false, isIdentity: false, isComputed: false, null),
                    new ColumnSchema(8, "Qty", "decimal", 5, 6, 2, isNullable: false, isIdentity: false, isComputed: false, null),
                },
                new List<IndexSchema>
                {
                    new IndexSchema("PK_OrderLines", isPrimaryKey: true, isUnique: true, null, new[]
                    {
                        new IndexColumnSchema("LineId", false)
                    })
                });

            return new List<TableSchema> { parent, child };
        }

        private const string SampleProfileJson = @"
{
  ""seed"": 12345,
  ""tables"": [
    {
      ""name"": ""dbo.Orders"",
      ""rows"": 10,
      ""sortKeys"": [""OrderDate"", ""OrderNo""],
      ""columns"": {
        ""CompanyCode"": { ""values"": [""DE"", ""AT"", ""CH""], ""cycleValues"": true },
        ""OrderYear"": { ""min"": 2024, ""max"": 2026 },
        ""OrderNo"": { ""sequenceStart"": 1001 },
        ""Region"": { ""values"": [""NORTH"", ""SOUTH"", ""EAST"", ""WEST""] },
        ""Category"": { ""min"": 1, ""max"": 5 },
        ""OrderDate"": { ""min"": ""2025-01-01"", ""max"": ""2025-12-31"", ""dateMode"": ""midnightAndTime"" },
        ""Total"": { ""min"": 0, ""max"": 5000.50 },
        ""Notes"": { ""overflowWidth"": 25, ""multilineRate"": 0.5, ""nullRate"": 0.2 },
        ""Status"": { ""values"": [""OPEN"", ""CLOSED"", ""CANCELLED""], ""cycleValues"": true }
      }
    },
    {
      ""name"": ""dbo.OrderLines"",
      ""rows"": 0,
      ""columns"": {
        ""LineId"": { ""sequenceStart"": 1 },
        ""Description"": { ""overflowWidth"": 30, ""multilineRate"": 0.3 },
        ""Qty"": { ""min"": 1, ""max"": 99.5 }
      }
    }
  ],
  ""links"": [
    {
      ""parentTable"": ""dbo.Orders"",
      ""childTable"": ""dbo.OrderLines"",
      ""pairs"": [
        { ""parentColumn"": ""CompanyCode"", ""childColumn"": ""CompanyCode"" },
        { ""parentColumn"": ""OrderYear"", ""childColumn"": ""OrderYear"" },
        { ""parentColumn"": ""OrderNo"", ""childColumn"": ""OrderNo"" },
        { ""parentColumn"": ""Region"", ""childColumn"": ""Region"" },
        { ""parentColumn"": ""Category"", ""childColumn"": ""Category"" }
      ],
      ""distribution"": {
        ""zero"": 2,
        ""one"": 2,
        ""few"": 3,
        ""fewMin"": 2,
        ""fewMax"": 4,
        ""many"": 1,
        ""manyMin"": 45,
        ""manyMax"": 50,
        ""defaultMin"": 1,
        ""defaultMax"": 2,
        ""nullLinkCount"": 2,
        ""unmatchedCount"": 2
      }
    }
  ]
}";

        [Fact]
        public void T_SYN_01_SameProfileAndSeedProduceIdenticalRows()
        {
            var schemas = BuildSampleSchemas();
            SynthProfile profile = SynthProfile.Parse(SampleProfileJson);

            GeneratedDataset run1 = DataGenerator.Generate(profile, schemas);
            GeneratedDataset run2 = DataGenerator.Generate(profile, schemas);

            Assert.Equal(run1.Tables.Count, run2.Tables.Count);
            for (int t = 0; t < run1.Tables.Count; t++)
            {
                Assert.Equal(run1.Tables[t].Schema.FullName, run2.Tables[t].Schema.FullName);
                Assert.Equal(run1.Tables[t].Rows.Count, run2.Tables[t].Rows.Count);
                for (int r = 0; r < run1.Tables[t].Rows.Count; r++)
                {
                    Assert.Equal(run1.Tables[t].Rows[r], run2.Tables[t].Rows[r]);
                }
            }
        }

        [Fact]
        public void T_SYN_02_SchemaConstraintsMultiFieldLinksAndDateMode()
        {
            var schemas = BuildSampleSchemas();
            SynthProfile profile = SynthProfile.Parse(SampleProfileJson);
            GeneratedDataset dataset = DataGenerator.Generate(profile, schemas);

            GeneratedTable orders = dataset.FindTable("dbo.Orders")!;
            GeneratedTable lines = dataset.FindTable("dbo.OrderLines")!;
            Assert.Equal(10, orders.Rows.Count);

            // 1. Check types, lengths, precision/scale, nullability, PK, unique index, sortKeys
            var orderNoSet = new HashSet<int>();
            var sortKeySet = new HashSet<string>();
            int midnightCount = 0;
            int nonMidnightCount = 0;

            foreach (object?[] row in orders.Rows)
            {
                string company = Assert.IsType<string>(row[0]);
                Assert.InRange(company.Length, 1, 8); // nvarchar(16 bytes) = 8 chars

                short year = Assert.IsType<short>(row[1]);
                Assert.InRange(year, (short)2024, (short)2026);

                int orderNo = Assert.IsType<int>(row[2]);
                Assert.True(orderNoSet.Add(orderNo), "OrderNo must be unique (UX_Orders_OrderNo)");

                string region = Assert.IsType<string>(row[3]);
                Assert.True(region.Length <= 10);

                byte cat = Assert.IsType<byte>(row[4]);
                Assert.InRange(cat, (byte)1, (byte)5);

                DateTime dt = Assert.IsType<DateTime>(row[5]);
                if (dt.TimeOfDay == TimeSpan.Zero) midnightCount++;
                else nonMidnightCount++;

                Assert.True(sortKeySet.Add($"{dt:O}|{orderNo}"), "sortKeys must be unique");

                decimal total = Assert.IsType<decimal>(row[6]);
                Assert.InRange(total, 0m, 99999999.99m);

                if (row[7] != null)
                {
                    string notes = Assert.IsType<string>(row[7]);
                    Assert.True(notes.Length <= 40, "Notes nvarchar(80 bytes) must be <= 40 chars");
                }

                string status = Assert.IsType<string>(row[8]);
                Assert.True(status.Length <= 12);
            }

            Assert.True(midnightCount > 0, "midnightAndTime must produce midnight timestamps");
            Assert.True(nonMidnightCount > 0, "midnightAndTime must produce non-midnight timestamps");

            // 2. Check 5-pair multi-field links (SC1, SC2, SC3, SC4/SC5, SC8)
            var parentKeys = orders.Rows
                .Select(r => $"{r[0]}|{r[1]}|{r[2]}|{r[3]}|{r[4]}")
                .ToList();
            var parentKeySet = new HashSet<string>(parentKeys);
            var countsByParent = parentKeys.ToDictionary(k => k, _ => 0);

            int nullLinkRows = 0;
            int unmatchedRows = 0;
            var lineIdSet = new HashSet<int>();

            foreach (object?[] line in lines.Rows)
            {
                int lineId = Assert.IsType<int>(line[0]);
                Assert.True(lineIdSet.Add(lineId), "PK LineId must be unique");

                string desc = Assert.IsType<string>(line[6]);
                Assert.True(desc.Length <= 50, "Description nvarchar(100 bytes) must be <= 50 chars");

                decimal qty = Assert.IsType<decimal>(line[7]);
                Assert.InRange(qty, 1m, 9999.99m);

                if (line[1] == null)
                {
                    nullLinkRows++;
                    continue;
                }

                string childKey = $"{line[1]}|{line[2]}|{line[3]}|{line[4]}|{line[5]}";
                if (parentKeySet.Contains(childKey))
                {
                    countsByParent[childKey]++;
                }
                else
                {
                    unmatchedRows++;
                }
            }

            Assert.Equal(2, nullLinkRows);
            Assert.Equal(2, unmatchedRows);
            // First 2 parents have 0 children (SC1)
            Assert.Equal(0, countsByParent[parentKeys[0]]);
            Assert.Equal(0, countsByParent[parentKeys[1]]);
            // Next 2 parents have 1 child (SC2)
            Assert.Equal(1, countsByParent[parentKeys[2]]);
            Assert.Equal(1, countsByParent[parentKeys[3]]);
            // Next 3 parents have 2..4 children (SC3)
            for (int i = 4; i < 7; i++)
                Assert.InRange(countsByParent[parentKeys[i]], 2, 4);
            // Next 1 parent has 45..50 children (SC4/SC5)
            Assert.InRange(countsByParent[parentKeys[7]], 45, 50);
            // Remaining 2 parents have 1..2 children
            Assert.InRange(countsByParent[parentKeys[8]], 1, 2);
            Assert.InRange(countsByParent[parentKeys[9]], 1, 2);
        }

        [Fact]
        public void DiscoverTablesFromReportsFindsMainAndSubreportTables()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "sr-synth-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string reportPath = Path.Combine(tempDir, "sample.report.xml");
                File.WriteAllText(reportPath, @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""urn:simplereports:v1"">
  <Data>
    <Table name=""dbo.ParentTable"" alias=""ParentTable"" />
  </Data>
  <Sections>
    <Detail height=""20"">
      <Subreport name=""Sub1"" x=""0"" y=""0"" width=""100"" height=""10"">
        <Data>
          <Table name=""dbo.ChildTable"" alias=""ChildTable"" />
          <Table name=""LookupTable"" alias=""LookupTable"" />
        </Data>
      </Subreport>
    </Detail>
  </Sections>
</Report>");

                List<string> tables = SchemaCopier.DiscoverTablesFromReports(new[] { tempDir });
                Assert.Equal(new[] { "dbo.ChildTable", "dbo.ParentTable", "LookupTable" }, tables);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
