using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Diagnostics;
using Xunit;

namespace SimpleReports.Core.Tests.Data
{
    /// <summary>T-DATA-01: the adapters give identical row sets for the same data; the JSON and CSV readers.</summary>
    public sealed class AdapterTests
    {
        private static readonly RowField[] Fields =
        {
            new RowField(new FieldRef("t", "Name"), FieldType.String),
            new RowField(new FieldRef("t", "Qty"), FieldType.Number),
            new RowField(new FieldRef("t", "Price"), FieldType.Currency),
            new RowField(new FieldRef("t", "Paid"), FieldType.Boolean),
            new RowField(new FieldRef("t", "Day"), FieldType.Date),
            new RowField(new FieldRef("t", "At"), FieldType.DateTime),
            new RowField(new FieldRef("t", "Time"), FieldType.Time),
        };

        public sealed class Item
        {
            public string? Name { get; set; }
            public double? Qty { get; set; }
            public decimal? Price { get; set; }
            public bool? Paid { get; set; }
            public DateTime? Day { get; set; }
            public DateTime? At { get; set; }
            public TimeSpan? Time { get; set; }
        }

        private static readonly Item[] Items =
        {
            new Item { Name = "Alpha  ", Qty = 1.5, Price = 0.1m, Paid = true, Day = new DateTime(2026, 1, 31, 13, 5, 0), At = new DateTime(2026, 1, 31, 13, 5, 9, 750), Time = new TimeSpan(8, 30, 0) },
            new Item(),
            new Item { Name = "  Straße", Qty = -2, Price = 1234567.89m, Paid = false, Day = new DateTime(2026, 12, 1), At = new DateTime(2026, 12, 1), Time = new TimeSpan(23, 59, 59) },
        };

        private const string ItemsJson = @"[
  { ""t.Name"": ""Alpha  "", ""t.Qty"": 1.5, ""t.Price"": 0.1, ""t.Paid"": true, ""t.Day"": ""2026-01-31T13:05:00"", ""t.At"": ""2026-01-31T13:05:09.750"", ""t.Time"": ""08:30:00"" },
  { ""t.Name"": null },
  { ""t.Name"": ""  Straße"", ""t.Qty"": -2, ""t.Price"": 1234567.89, ""t.Paid"": false, ""t.Day"": ""2026-12-01"", ""t.At"": ""2026-12-01 00:00:00"", ""t.Time"": ""23:59:59"" }
]";

        private const string ItemsCsv =
            "t.Name,t.Qty,t.Price,t.Paid,t.Day,t.At,t.Time\r\n" +
            "\"Alpha  \",1.5,0.1,true,2026-01-31T13:05:00,2026-01-31T13:05:09.750,08:30:00\r\n" +
            ",,,,,,\r\n" +
            "  Straße,-2,1234567.89,false,2026-12-01,2026-12-01 00:00:00,23:59:59\r\n";

        private static DataTable ItemsTable()
        {
            var table = new DataTable("Items");
            table.Columns.Add("t.Name", typeof(string));
            table.Columns.Add("t.Qty", typeof(double));
            table.Columns.Add("t.Price", typeof(decimal));
            table.Columns.Add("t.Paid", typeof(bool));
            table.Columns.Add("t.Day", typeof(DateTime));
            table.Columns.Add("t.At", typeof(DateTime));
            table.Columns.Add("t.Time", typeof(TimeSpan));
            foreach (Item i in Items)
                table.Rows.Add(i.Name ?? (object)DBNull.Value, i.Qty ?? (object)DBNull.Value, i.Price ?? (object)DBNull.Value, i.Paid ?? (object)DBNull.Value,
                    i.Day ?? (object)DBNull.Value, i.At ?? (object)DBNull.Value, i.Time ?? (object)DBNull.Value);
            return table;
        }

        private static string Read(RowSource source) => DataKit.Dump(source.ToRowSet(Fields, 100, CancellationToken.None));

        [Fact]
        public void AllAdaptersGiveTheSameRowSet()
        {
            string expected = string.Join("\n",
                "String:\"Alpha\" | Number:1.5 | Currency:$0.1 | Boolean:true | Date:#2026-01-31# | DateTime:#2026-01-31 13:05:09# | Time:#08:30:00#",
                "Null:null | Null:null | Null:null | Null:null | Null:null | Null:null | Null:null",
                "String:\"  Straße\" | Number:-2 | Currency:$1234567.89 | Boolean:false | Date:#2026-12-01# | DateTime:#2026-12-01 00:00:00# | Time:#23:59:59#");

            Assert.Equal(expected, Read(RowSource.FromDataTable(ItemsTable())));
            using (DataTableReader reader = ItemsTable().CreateDataReader())
                Assert.Equal(expected, Read(RowSource.FromDataReader(reader)));
            Assert.Equal(expected, Read(RowSource.FromObjects(Items, "t")));
            Assert.Equal(expected, Read(RowSource.FromJson(ItemsJson)));
            Assert.Equal(expected, Read(RowSource.FromCsv(ItemsCsv)));
            Assert.Equal(expected, Read(RowSource.FromCsv(ItemsCsv.Replace(',', ';'), ';')));
        }

        [Fact]
        public void PlainColumnNamesMatchWhenTheSourceIsNamedLikeTheAlias()
        {
            // AD34: SetData with a DataTable named like the alias and plain column names, as Crystal's SetDataSource.
            var table = new DataTable("t");
            table.Columns.Add("NAME", typeof(string));
            table.Rows.Add("x");
            var name = new[] { Fields[0] };
            Assert.Equal("String:\"x\"", DataKit.Dump(RowSource.FromDataTable(table).ToRowSet(name, 10, CancellationToken.None)));

            table.TableName = "other";
            ReportException ex = Assert.Throws<ReportException>(() => RowSource.FromDataTable(table).ToRowSet(name, 10, CancellationToken.None));
            Diagnostic d = Assert.Single(ex.Diagnostics);
            Assert.Equal(DiagnosticCodes.MissingColumn, d.Code);
            Assert.Equal("The supplied data has no column for {t.Name}. Name the column 't.Name'. The data has the columns: NAME.", d.Message);
        }

        [Fact]
        public void ValuesThatDoNotFitTheDeclaredTypeAreReportedWithRowAndColumn()
        {
            ReportException ex = Assert.Throws<ReportException>(() => Read(RowSource.FromCsv("t.Name,t.Qty\na,1\nb,1,5\n")));
            Assert.Equal(DiagnosticCodes.InvalidData, ex.Diagnostics[0].Code);
            Assert.Equal("Invalid CSV at line 3: the record has 3 fields, the header has 2.", ex.Diagnostics[0].Message);

            var qty = new[] { Fields[1] };
            ex = Assert.Throws<ReportException>(() => RowSource.FromCsv("t.Qty\n1\n1,5\n", ';').ToRowSet(qty, 10, CancellationToken.None));
            Assert.Equal(DiagnosticCodes.DataConversion, ex.Diagnostics[0].Code);
            Assert.Equal("Row 2, column 't.Qty': \"1,5\" is not a number; the field {t.Qty} is declared as number.", ex.Diagnostics[0].Message);

            var day = new[] { Fields[4] };
            ex = Assert.Throws<ReportException>(() => RowSource.FromJson("[{\"t.Day\": \"31.01.2026\"}]").ToRowSet(day, 10, CancellationToken.None));
            Assert.Equal("Row 1, column 't.Day': \"31.01.2026\" is not a date (yyyy-MM-dd or yyyy-MM-ddTHH:mm:ss); the field {t.Day} is declared as date.", ex.Diagnostics[0].Message);
        }

        [Fact]
        public void TheRowLimitStopsReading()
        {
            // T-DATA-07: SR3010 from every source, before the rows are converted.
            ReportException ex = Assert.Throws<ReportException>(() => RowSource.FromObjects(Items, "t").ToRowSet(Fields, 2, CancellationToken.None));
            Assert.Equal(DiagnosticCodes.RowLimit, Assert.Single(ex.Diagnostics).Code);
            Assert.Equal(3, RowSource.FromObjects(Items, "t").ToRowSet(Fields, 3, CancellationToken.None).Rows.Count);

            using (DataTableReader reader = ItemsTable().CreateDataReader())
                Assert.Equal(DiagnosticCodes.RowLimit, Assert.Throws<ReportException>(() => RowSource.FromDataReader(reader, null, 1)).Diagnostics[0].Code);
        }

        [Fact]
        public void CsvFollowsRfc4180()
        {
            RowSource source = RowSource.FromCsv("t.a,t.b\r\n\"x, \"\"y\"\"\r\nz\",\"\"\n,plain \"q\"\n\n");
            var fields = new[] { new RowField(new FieldRef("t", "a"), FieldType.String), new RowField(new FieldRef("t", "b"), FieldType.String) };
            Assert.Equal("String:\"x, \"\"y\"\"\r\nz\" | String:\"\"\nNull:null | String:\"plain \"\"q\"\"\"", DataKit.Dump(source.ToRowSet(fields, 10, CancellationToken.None)));

            foreach (string bad in new[] { "", "a,a\n1,2", "a,\n1,2", "a\n\"x\"y", "a\n\"open" })
                Assert.Equal(DiagnosticCodes.InvalidData, Assert.Throws<ReportException>(() => RowSource.FromCsv(bad)).Diagnostics[0].Code);
        }

        [Fact]
        public void JsonMustBeAnArrayOfFlatObjects()
        {
            foreach (string bad in new[] { "{}", "[1]", "[{\"a\": [1]}]", "[{\"a\": {}}]", "[{\"a\": 1, \"a\": 2}]", "[" })
                Assert.Equal(DiagnosticCodes.InvalidData, Assert.Throws<ReportException>(() => RowSource.FromJson(bad)).Diagnostics[0].Code);

            // Columns are the union of the properties in first-seen order; a missing property is null.
            RowSource source = RowSource.FromJson("[{\"t.b\": 1}, {\"t.a\": \"x\"}]");
            Assert.Equal(new[] { "t.b", "t.a" }, source.Columns);
        }

        [Fact]
        public void AnEmptyJsonArrayIsNoRowsForAnyFields()
        {
            // T-CLI-05 task 02, finding 13: [] cannot name its columns, so it is no rows rather than SR3020. CSV names its
            // columns in the header line, so it still needs them without rows.
            var fields = new[] { new RowField(new FieldRef("t", "n"), FieldType.Number), new RowField(new FieldRef("t", "s"), FieldType.String) };
            RowSet rows = RowSource.FromJson(" [ ] ").ToRowSet(fields, 10, CancellationToken.None);
            Assert.Empty(rows.Rows);
            Assert.Equal(2, rows.Fields.Count);
            Assert.Empty(RowSource.FromCsv("t.n,t.s\n").ToRowSet(fields, 10, CancellationToken.None).Rows);
            Assert.Equal(DiagnosticCodes.MissingColumn,
                Assert.Throws<ReportException>(() => RowSource.FromCsv("t.n\n").ToRowSet(fields, 10, CancellationToken.None)).Diagnostics[0].Code);
        }

        public static IEnumerable<object[]> ValidJson() => new[]
        {
            new object[] { "[]" },
            new object[] { " [ { \"a\" : 1 , \"b\" : \"x\\u00e9\\n\\\"\\\\\\/\\b\\f\\r\\t\", \"c\": true, \"d\": null, \"e\": -0.5e-3, \"f\": false } ] " },
            new object[] { "{\"a\": [1, [2, {}], []], \"b\": {\"c\": 0}}" },
            new object[] { "\"\\ud83d\\ude00 \u00df\"" },
            new object[] { "123456789012345678901234567890.123456789" },
            new object[] { "\uFEFF[1E+2, 0, -0, 1.0e5]" },
            new object[] { new string('[', 64) + new string(']', 64) },
        };

        public static IEnumerable<object[]> InvalidJson() => new[]
        {
            new object[] { "" },
            new object[] { "[1,]" },
            new object[] { "{\"a\":1,}" },
            new object[] { "{\"a\":1,\"a\":2}" },
            new object[] { "[01]" },
            new object[] { "[1.]" },
            new object[] { "[-]" },
            new object[] { "[.5]" },
            new object[] { "\"abc" },
            new object[] { "// c\n[]" },
            new object[] { "[1] x" },
            new object[] { "{'a':1}" },
            new object[] { "[\"\\x\"]" },
            new object[] { "[\"a\tb\"]" },
            new object[] { "[True]" },
            new object[] { "[NaN]" },
            new object[] { new string('[', 65) + new string(']', 65) },
        };

        private static string DumpJson(object? node)
        {
            switch (node)
            {
                case null: return "null";
                case bool b: return b ? "true" : "false";
                case string s: return "s:" + string.Join(",", s.Select(c => ((int)c).ToString("x4", System.Globalization.CultureInfo.InvariantCulture)));
                case JsonNumber n: return "n:" + n.Text;
                case JsonObject o: return "{" + string.Join(",", o.Select(p => DumpJson(p.Key) + "=" + DumpJson(p.Value))) + "}";
                case List<object?> a: return "[" + string.Join(",", a.Select(DumpJson)) + "]";
                default: throw new InvalidOperationException(node.GetType().Name);
            }
        }

        [Theory]
        [MemberData(nameof(ValidJson))]
        public void OwnJsonReaderAcceptsValidJsonLikeSystemTextJson(string json)
        {
            // AD5: the netstandard2.0 reader and System.Text.Json give the same document.
            string own = DumpJson(Json.ParseOwn(json));
            using (var document = System.Text.Json.JsonDocument.Parse(json.TrimStart('\uFEFF'), new System.Text.Json.JsonDocumentOptions { MaxDepth = 64 }))
                Assert.Equal(own, DumpJson(FromSystemTextJson(document.RootElement)));
            Assert.Equal(own, DumpJson(Json.Parse(json)));
        }

        [Theory]
        [MemberData(nameof(InvalidJson))]
        public void OwnJsonReaderRejectsWhatSystemTextJsonRejects(string json)
        {
            Assert.Throws<FormatException>(() => Json.ParseOwn(json));
            Assert.Throws<FormatException>(() => Json.Parse(json));
        }

        private static object? FromSystemTextJson(System.Text.Json.JsonElement e)
        {
            switch (e.ValueKind)
            {
                case System.Text.Json.JsonValueKind.Object:
                    {
                        var o = new JsonObject();
                        foreach (System.Text.Json.JsonProperty p in e.EnumerateObject()) o.Add(new KeyValuePair<string, object?>(p.Name, FromSystemTextJson(p.Value)));
                        return o;
                    }
                case System.Text.Json.JsonValueKind.Array: return e.EnumerateArray().Select(FromSystemTextJson).ToList();
                case System.Text.Json.JsonValueKind.String: return e.GetString();
                case System.Text.Json.JsonValueKind.Number: return new JsonNumber(e.GetRawText());
                case System.Text.Json.JsonValueKind.True: return true;
                case System.Text.Json.JsonValueKind.False: return false;
                default: return null;
            }
        }

        [Fact]
        public void JsonErrorsNameLineAndColumn()
        {
            FormatException ex = Assert.Throws<FormatException>(() => Json.ParseOwn("[\n  1,\n  x]"));
            Assert.Equal("Invalid JSON at line 3, column 3: unexpected character 'x'.", ex.Message);
        }
    }
}
