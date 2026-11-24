using System;
using System.Data.Common;
using System.Globalization;
using SimpleReports.Data.Sql;
#if NETFRAMEWORK
using System.Data.SqlClient;
#else
using Microsoft.Data.SqlClient;
#endif

namespace SimpleReports.Data.SqlServer
{
    /// <summary>
    /// The connection a host configures once (spec §15.1, architecture §7.1). Immutable and thread-safe;
    /// <see cref="WithDatabase"/> and <see cref="WithCommandTimeout"/> return copies. Windows authentication by default.
    /// Every fetch, for the main report and for every subreport, opens its own pooled connection to <see cref="Database"/>,
    /// so a database override applies to all of them (H3).
    /// </summary>
    public sealed class ReportConnection : SqlDataProvider
    {
        /// <summary>The default command timeout in seconds.</summary>
        public const int DefaultCommandTimeout = 60;

        private readonly string _connectionString;

        private ReportConnection(string connectionString, int commandTimeoutSeconds)
        {
            if (commandTimeoutSeconds < 0) throw new ArgumentOutOfRangeException(nameof(commandTimeoutSeconds), "The command timeout cannot be negative.");
            _connectionString = connectionString;
            CommandTimeout = commandTimeoutSeconds;
            var builder = new SqlConnectionStringBuilder(connectionString);
            Server = builder.DataSource;
            Database = builder.InitialCatalog;
        }

        /// <summary>Server name as the host uses it (e.g. <c>.\SQLEXPRESS</c>), database, Windows authentication.</summary>
        public static ReportConnection SqlServer(string server, string database)
        {
            if (string.IsNullOrEmpty(server)) throw new ArgumentException("The server name is required.", nameof(server));
            var builder = new SqlConnectionStringBuilder
            {
                DataSource = server,
                InitialCatalog = database ?? "",
                IntegratedSecurity = true,
                ApplicationName = "SimpleReports",
            };
#if !NETFRAMEWORK
            // Same as System.Data.SqlClient on net48, which the hosts use today.
            builder.Encrypt = SqlConnectionEncryptOption.Optional;
#endif
            return new ReportConnection(builder.ConnectionString, DefaultCommandTimeout);
        }

        /// <summary>Any SQL Server connection string; credentials stay in the host, never in report files.</summary>
        public static ReportConnection FromConnectionString(string connectionString)
        {
            if (connectionString == null) throw new ArgumentNullException(nameof(connectionString));
            return new ReportConnection(new SqlConnectionStringBuilder(connectionString).ConnectionString, DefaultCommandTimeout);
        }

        /// <summary>The same connection against another database (H3: test systems), for the main report and all subreports.</summary>
        public ReportConnection WithDatabase(string database)
        {
            if (string.IsNullOrEmpty(database)) throw new ArgumentException("The database name is required.", nameof(database));
            var builder = new SqlConnectionStringBuilder(_connectionString) { InitialCatalog = database };
            return new ReportConnection(builder.ConnectionString, CommandTimeout);
        }

        /// <summary>The same connection with another command timeout in seconds (0 = none).</summary>
        public ReportConnection WithCommandTimeout(int seconds) => new ReportConnection(_connectionString, seconds);

        public string Server { get; }

        public string Database { get; }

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

        /// <summary>SR3001 with the server, the database and what kind of error it is (T-SQL-07).</summary>
        protected override string DescribeError(DbException exception)
        {
            string where = "SQL Server '" + Server + "', database '" + Database + "': ";
            string reason = exception is SqlException sql ? Reason(sql) : "error";
            return where + reason + ". " + exception.Message.Trim();
        }

        private string Reason(SqlException exception)
        {
            switch (exception.Number)
            {
                case -2:
                    return "the query timed out after " + CommandTimeout.ToString(CultureInfo.InvariantCulture) + " s (ReportConnection.WithCommandTimeout)";
                case 208:
                    return "a table or view does not exist (check <Data>, ReplaceTable and the database)";
                case 207:
                    return "a column does not exist (check the fields in <Data>)";
                case 229:
                case 230:
                case 262:
                case 300:
                    return "permission denied";
                case 4060:
                    return "the database cannot be opened (it does not exist or the login has no access)";
                case 916:
                case 18456:
                    return "the login failed or has no access";
                case -1:
                case 2:
                case 53:
                case 258:
                case 1225:
                case 10060:
                case 10061:
                case 11001:
                    return "the server cannot be reached";
                default:
                    return "error " + exception.Number.ToString(CultureInfo.InvariantCulture);
            }
        }
    }
}
