using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SimpleReports.Diagnostics;
using Xunit;
using static SimpleReports.Data.SqlServer.Tests.SqlKit;

namespace SimpleReports.Data.SqlServer.Tests
{
    /// <summary>
    /// T-SQL-02 – type mapping (Q23, architecture §7.2): every SQL type of the mapping read into every field type it
    /// maps to, with nulls and edge values (dbo.types rows 1–3); every other combination is SR3023 before reading.
    /// </summary>
    [Collection("Sql")]
    [Trait("Category", "Sql")]
    public sealed class TypeMappingTests
    {
        private readonly SqlServerFixture _sql;

        public TypeMappingTests(SqlServerFixture sql) { _sql = sql; }

        /// <summary>column, field type, canonical values of rows 1, 2 (all nulls) and 3.</summary>
        public static IEnumerable<object[]> Mapped() => new[]
        {
            // Strings lose trailing blanks, keep leading ones (K8, K10).
            M("c_char", FieldType.String, "String:\"ab\"", "String:\"  x\""),
            M("c_nchar", FieldType.String, "String:\"äb\"", "String:\"\""),
            M("c_varchar", FieldType.String, "String:\"Müller\"", "String:\"\""),
            M("c_nvarchar", FieldType.String, "String:\"Straße\"", "String:\" lead\""),
            M("c_text", FieldType.String, "String:\"text\"", "String:\"\""),
            M("c_ntext", FieldType.String, "String:\"ntext ß\"", "String:\"\""),
            // Numbers are doubles (Q26); bigint beyond 2^53 rounds, as in Crystal's Number.
            M("c_tinyint", FieldType.Number, N(255), N(0)),
            M("c_smallint", FieldType.Number, N(-32768), N(0)),
            M("c_int", FieldType.Number, N(2147483647), N(-1)),
            M("c_bigint", FieldType.Number, N(9007199254740992), N(-9007199254740992)),
            M("c_real", FieldType.Number, N((double)1.5f), N((double)(-0.1f))),
            M("c_float", FieldType.Number, N(1.005), N(2.675)),
            M("c_decimal", FieldType.Number, N(12345.6789), N(-0.0001)),
            M("c_numeric", FieldType.Number, N(-0.05), N(99999999.99)),
            M("c_money", FieldType.Number, N(922337203685477.5807), N(0)),
            M("c_smallmoney", FieldType.Number, N(-214748.3648), N(0.0001)),
            // Currency is decimal and exact.
            M("c_money", FieldType.Currency, "Currency:$922337203685477.5807", "Currency:$0.0000"),
            M("c_smallmoney", FieldType.Currency, "Currency:$-214748.3648", "Currency:$0.0001"),
            M("c_decimal", FieldType.Currency, "Currency:$12345.6789", "Currency:$-0.0001"),
            M("c_numeric", FieldType.Currency, "Currency:$-0.05", "Currency:$99999999.99"),
            M("c_bigint", FieldType.Currency, "Currency:$9007199254740993", "Currency:$-9007199254740993"),
            M("c_int", FieldType.Currency, "Currency:$2147483647", "Currency:$-1"),
            M("c_tinyint", FieldType.Currency, "Currency:$255", "Currency:$0"),
            M("c_smallint", FieldType.Currency, "Currency:$-32768", "Currency:$0"),
            M("c_bit", FieldType.Boolean, "Boolean:true", "Boolean:false"),
            // Date drops the time; DateTime keeps whole seconds (fractions are cut, K10).
            M("c_date", FieldType.Date, "Date:#2026-01-31#", "Date:#0001-01-01#"),
            M("c_datetime", FieldType.Date, "Date:#2026-01-31#", "Date:#1753-01-01#"),
            M("c_datetime2", FieldType.Date, "Date:#2026-01-31#", "Date:#9999-12-31#"),
            M("c_smalldatetime", FieldType.Date, "Date:#2026-01-31#", "Date:#2079-06-06#"),
            M("c_date", FieldType.DateTime, "DateTime:#2026-01-31 00:00:00#", "DateTime:#0001-01-01 00:00:00#"),
            M("c_datetime", FieldType.DateTime, "DateTime:#2026-01-31 13:05:09#", "DateTime:#1753-01-01 00:00:00#"),
            M("c_datetime2", FieldType.DateTime, "DateTime:#2026-01-31 23:59:59#", "DateTime:#9999-12-31 23:59:59#"),
            M("c_smalldatetime", FieldType.DateTime, "DateTime:#2026-01-31 13:05:00#", "DateTime:#2079-06-06 23:59:00#"),
            M("c_time", FieldType.Time, "Time:#23:59:59#", "Time:#00:00:00#"),
        };

        private static object[] M(string column, FieldType type, string row1, string row3) => new object[] { column, type, row1, row3 };

        private static string N(double d) => Canonical(Value.FromNumber(d));

        private Value[] Read(string column, FieldType type)
        {
            DataRequest request = Request(new[] { Table("types", "ty", ("id", FieldType.Number), (column, type)) },
                sort: new[] { new SortKey(new FieldRef("ty", "id"), false) });
            return _sql.Connection.Fetch(request, CancellationToken.None).Rows.Rows.Select(r => r[1]).ToArray();
        }

        [Theory]
        [MemberData(nameof(Mapped))]
        public void EachMappedTypeReads(string column, FieldType type, string row1, string row3)
        {
            Value[] values = Read(column, type);
            Assert.Equal(new[] { row1, "null", row3 }, values.Select(Canonical));
        }

        [Fact]
        public void TheMappingTableIsCoveredByTheCases()
        {
            var covered = new HashSet<string>(Mapped().Select(m => ((string)m[0]).Substring(2) + "/" + m[1]));
            var missing = TSqlDialect.TypeMapping.SelectMany(kv => kv.Value.Select(t => t + "/" + kv.Key)).Where(x => !covered.Contains(x)).ToList();
            Assert.True(missing.Count == 0, "Not tested: " + string.Join(", ", missing));
        }

        [Theory]
        [InlineData("c_guid", FieldType.String, "uniqueidentifier")]
        [InlineData("c_varbinary", FieldType.String, "varbinary")]
        [InlineData("c_dto", FieldType.DateTime, "datetimeoffset")]
        [InlineData("c_xml", FieldType.String, "xml")]
        [InlineData("c_float", FieldType.Currency, "float")]
        [InlineData("c_nvarchar", FieldType.Number, "nvarchar")]
        [InlineData("c_int", FieldType.Boolean, "int")]
        [InlineData("c_time", FieldType.DateTime, "time")]
        [InlineData("c_datetime", FieldType.Time, "datetime")]
        [InlineData("c_bit", FieldType.Number, "bit")]
        public void OtherTypesAreSR3023BeforeReading(string column, FieldType type, string databaseType)
        {
            var ex = Throws(() => Read(column, type));
            Diagnostic d = Assert.Single(ex.Diagnostics);
            Assert.Equal(DiagnosticCodes.ColumnType, d.Code);
            Assert.Contains("ty." + column + " is " + databaseType, d.Message);
            Assert.Contains(type.ToString().ToLowerInvariant() + " reads ", d.Message);
        }

        [Fact]
        public void AllMismatchesAreReportedAtOnce()
        {
            DataRequest request = Request(new[] { Table("types", "ty", ("c_int", FieldType.String), ("c_char", FieldType.Number), ("c_bit", FieldType.Boolean)) });
            var ex = Throws(() => _sql.Connection.Fetch(request, CancellationToken.None));
            Assert.Equal(new[] { "SR3023", "SR3023" }, ex.Diagnostics.Select(d => d.Code));
        }
    }
}
