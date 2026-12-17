using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using SimpleReports.Data.Sql;
#if NETFRAMEWORK
using System.Data.SqlClient;
#else
using Microsoft.Data.SqlClient;
#endif

namespace SimpleReports.Data.SqlServer
{
    /// <summary>T-SQL dialect (AD11): bracket quoting, <c>@p</c> parameters with explicit <see cref="SqlDbType"/>, the type mapping (Q23).</summary>
    internal sealed class TSqlDialect : ISqlDialect
    {
        public static readonly TSqlDialect Instance = new TSqlDialect();

        /// <summary>
        /// The type mapping (Q23): which SQL Server column types each field type reads. The converter writes the type
        /// Crystal stored, so a host report always fits; anything else is SR3023 before the first row is read.
        /// </summary>
        public static readonly IReadOnlyDictionary<FieldType, IReadOnlyList<string>> TypeMapping = new Dictionary<FieldType, IReadOnlyList<string>>
        {
            [FieldType.String] = new[] { "char", "nchar", "varchar", "nvarchar", "text", "ntext" },
            [FieldType.Number] = new[] { "tinyint", "smallint", "int", "bigint", "real", "float", "decimal", "numeric", "money", "smallmoney" },
            [FieldType.Currency] = new[] { "money", "smallmoney", "decimal", "numeric", "tinyint", "smallint", "int", "bigint" },
            [FieldType.Boolean] = new[] { "bit" },
            [FieldType.Date] = new[] { "date", "datetime", "datetime2", "smalldatetime" },
            [FieldType.DateTime] = new[] { "datetime", "datetime2", "smalldatetime", "date" },
            [FieldType.Time] = new[] { "time" },
        };

        /// <summary>SQL Server allows 2,100 parameters per request; 2,000 leaves room and is the subreport IN-list limit (§7.4).</summary>
        public int MaxParameters => 2000;

        public string LikeEscapeClause => " ESCAPE '\\'";

        public IReadOnlyList<string> ColumnTypes(FieldType fieldType) => TypeMapping[fieldType];

        public string QuoteTable(string name)
        {
            SqlIdentifiers.Validate(name);
            string[] parts = name.Split('.');
            return string.Join(".", Array.ConvertAll(parts, Quote));
        }

        /// <summary>Any name of 1–128 characters without NUL, quoted with brackets (<c>]</c> doubled), so it cannot end the identifier.</summary>
        public string QuoteIdentifier(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 128 || name.IndexOf('\0') >= 0)
                throw SqlQueryBuilder.Error(SimpleReports.Diagnostics.DiagnosticCodes.InvalidIdentifier, "Invalid SQL identifier '" + name + "': 1 to 128 characters.");
            return Quote(name);
        }

        private static string Quote(string part) => "[" + part.Replace("]", "]]") + "]";

        public string ParameterMarker(string name) => "@" + name;

        public string EscapeLike(string text) =>
            text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[");

        public DbParameter CreateParameter(string name, Value value, FieldType fieldType)
        {
            SqlDbType type = DbTypeOf(value, fieldType);
            object raw = type == SqlDbType.Decimal ? value.AsCurrency : value.ToObject() ?? DBNull.Value;
            var p = new SqlParameter("@" + name, type) { Value = raw };
            if (type == SqlDbType.NVarChar) p.Size = value.Kind == ValueKind.String && value.AsString.Length > 4000 ? -1 : 4000;
            return p;
        }

        private static SqlDbType DbTypeOf(Value value, FieldType fieldType)
        {
            switch (value.Kind)
            {
                case ValueKind.String: return SqlDbType.NVarChar;
                case ValueKind.Number: return fieldType == FieldType.Currency ? SqlDbType.Decimal : SqlDbType.Float;
                case ValueKind.Currency: return SqlDbType.Decimal;
                case ValueKind.Boolean: return SqlDbType.Bit;
                case ValueKind.Date:
                case ValueKind.DateTime: return SqlDbType.DateTime2;
                case ValueKind.Time: return SqlDbType.Time;
                default: return SqlDbType.NVarChar;
            }
        }
    }
}
