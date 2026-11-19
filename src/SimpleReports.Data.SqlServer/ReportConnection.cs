using System;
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
    /// <summary>
    /// The connection a host configures once (spec §15.1, architecture §7.1). Immutable;
    /// <see cref="WithDatabase"/> returns a copy. Windows authentication by default.
    /// </summary>
    public sealed class ReportConnection : SqlDataProvider
    {
        private readonly string _connectionString;

        private ReportConnection(string connectionString, int commandTimeoutSeconds)
        {
            _connectionString = connectionString;
            CommandTimeout = commandTimeoutSeconds;
        }

        /// <summary>Server name as the host uses it (e.g. <c>.\SQLEXPRESS</c>), database, Windows authentication.</summary>
        public static ReportConnection SqlServer(string server, string database)
        {
            var builder = new SqlConnectionStringBuilder
            {
                DataSource = server,
                InitialCatalog = database,
                IntegratedSecurity = true,
                ApplicationName = "SimpleReports",
            };
#if !NETFRAMEWORK
            // Same as System.Data.SqlClient on net48, which the hosts use today.
            builder.Encrypt = SqlConnectionEncryptOption.Optional;
#endif
            return new ReportConnection(builder.ConnectionString, 60);
        }

        public static ReportConnection FromConnectionString(string connectionString) =>
            new ReportConnection(new SqlConnectionStringBuilder(connectionString).ConnectionString, 60);

        /// <summary>The same connection against another database (H3: test systems).</summary>
        public ReportConnection WithDatabase(string database)
        {
            var builder = new SqlConnectionStringBuilder(_connectionString) { InitialCatalog = database };
            return new ReportConnection(builder.ConnectionString, CommandTimeout);
        }

        public ReportConnection WithCommandTimeout(int seconds) => new ReportConnection(_connectionString, seconds);

        public string Database => new SqlConnectionStringBuilder(_connectionString).InitialCatalog;

        public int CommandTimeout { get; }

        protected override int CommandTimeoutSeconds => CommandTimeout;

        protected override ISqlDialect Dialect => TSqlDialect.Instance;

        protected override DbConnection OpenConnection()
        {
            var connection = new SqlConnection(_connectionString);
            try
            {
                connection.Open();
            }
            catch
            {
                connection.Dispose();
                throw;
            }
            return connection;
        }
    }

    /// <summary>T-SQL dialect (AD11).</summary>
    internal sealed class TSqlDialect : ISqlDialect
    {
        public static readonly TSqlDialect Instance = new TSqlDialect();

        public int MaxParameters => 2000;

        public string LikeEscapeClause => " ESCAPE '\\'";

        public string QuoteTable(string name)
        {
            SqlIdentifiers.Validate(name);
            string[] parts = name.Split('.');
            return string.Join(".", Array.ConvertAll(parts, Quote));
        }

        public string QuoteIdentifier(string name)
        {
            if (name.Length == 0 || name.Length > 128 || name.IndexOf('\0') >= 0)
                throw SqlQueryBuilder.Error("SR3101", "Invalid SQL identifier '" + name + "'.");
            return Quote(name);
        }

        private static string Quote(string part) => "[" + part.Replace("]", "]]") + "]";

        public string ParameterMarker(string name) => "@" + name;

        public string EscapeLike(string prefix) =>
            prefix.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[");

        public DbParameter CreateParameter(string name, Value value, FieldType fieldType)
        {
            SqlDbType type = DbTypeOf(value, fieldType);
            object raw = type == SqlDbType.Decimal ? value.AsCurrency : value.ToObject() ?? DBNull.Value;
            var p = new SqlParameter("@" + name, type) { Value = raw };
            if (p.SqlDbType == SqlDbType.NVarChar) p.Size = -1;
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
