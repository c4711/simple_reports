using System;
using Microsoft.Data.SqlClient;

namespace SimpleReports.Synth
{
    /// <summary>
    /// Enforces the extended-property guard (architecture §13.4, T-SYN-04) so <c>sr-synth</c>
    /// can never modify or truncate a database it did not create and mark.
    /// </summary>
    public static class DatabaseGuard
    {
        /// <summary>Database-level extended property written by <c>sr-synth schema</c> and required by <c>sr-synth fill</c>.</summary>
        public const string ExtendedPropertyName = "SimpleReports.Synth";
        public const string ExtendedPropertyValue = "1";

        public static string BuildReadOnlyConnectionString(string server, string database)
        {
            var builder = new SqlConnectionStringBuilder
            {
                DataSource = server,
                InitialCatalog = database,
                IntegratedSecurity = true,
                Encrypt = SqlConnectionEncryptOption.Optional,
                ApplicationIntent = ApplicationIntent.ReadOnly
            };
            return builder.ConnectionString;
        }

        public static string BuildWriteConnectionString(string server, string database)
        {
            var builder = new SqlConnectionStringBuilder
            {
                DataSource = server,
                InitialCatalog = database,
                IntegratedSecurity = true,
                Encrypt = SqlConnectionEncryptOption.Optional
            };
            return builder.ConnectionString;
        }

        public static string QuoteIdent(string identifier)
        {
            if (string.IsNullOrWhiteSpace(identifier))
                throw new ArgumentException("SQL identifier must not be empty.", nameof(identifier));
            return "[" + identifier.Replace("]", "]]") + "]";
        }

        /// <summary>
        /// Ensures the target database exists and carries the <see cref="ExtendedPropertyName"/> mark.
        /// If the database does not exist, creates it with <c>Latin1_General_CI_AS</c> collation and marks it.
        /// If the database already exists without the mark, throws <see cref="SynthGuardException"/> without modifying anything.
        /// </summary>
        public static bool EnsureTargetDatabaseForSchema(string server, string database)
        {
            if (string.IsNullOrWhiteSpace(server)) throw new ArgumentException("Target server is required.", nameof(server));
            if (string.IsNullOrWhiteSpace(database)) throw new ArgumentException("Target database is required.", nameof(database));

            bool exists = DatabaseExists(server, database);
            if (!exists)
            {
                using var master = new SqlConnection(BuildWriteConnectionString(server, "master"));
                master.Open();
                using (var createCmd = new SqlCommand($"CREATE DATABASE {QuoteIdent(database)} COLLATE Latin1_General_CI_AS", master) { CommandTimeout = 120 })
                {
                    createCmd.ExecuteNonQuery();
                }

                using var target = new SqlConnection(BuildWriteConnectionString(server, database));
                target.Open();
                using var markCmd = new SqlCommand(
                    "EXEC sys.sp_addextendedproperty @name = @name, @value = @value;",
                    target);
                markCmd.Parameters.AddWithValue("@name", ExtendedPropertyName);
                markCmd.Parameters.AddWithValue("@value", ExtendedPropertyValue);
                markCmd.ExecuteNonQuery();
                return true;
            }

            if (!HasSynthMark(server, database))
            {
                throw new SynthGuardException(
                    $"Refused: database '{database}' on '{server}' already exists and does not carry the extended property '{ExtendedPropertyName}'. " +
                    "No changes were made.");
            }

            return false;
        }

        /// <summary>
        /// Verifies that the target database exists and carries the <see cref="ExtendedPropertyName"/> mark.
        /// Throws <see cref="SynthGuardException"/> otherwise without touching any data.
        /// </summary>
        public static void VerifyTargetDatabaseMarked(string server, string database)
        {
            if (string.IsNullOrWhiteSpace(server)) throw new ArgumentException("Target server is required.", nameof(server));
            if (string.IsNullOrWhiteSpace(database)) throw new ArgumentException("Target database is required.", nameof(database));

            if (!DatabaseExists(server, database))
            {
                throw new SynthGuardException(
                    $"Refused: target database '{database}' on '{server}' does not exist. Run 'sr-synth schema' first.");
            }

            if (!HasSynthMark(server, database))
            {
                throw new SynthGuardException(
                    $"Refused: database '{database}' on '{server}' does not carry the extended property '{ExtendedPropertyName}'. " +
                    "No tables were truncated or modified.");
            }
        }

        public static bool DatabaseExists(string server, string database)
        {
            using var master = new SqlConnection(BuildReadOnlyConnectionString(server, "master"));
            master.Open();
            using var cmd = new SqlCommand("SELECT DB_ID(@db);", master);
            cmd.Parameters.AddWithValue("@db", database);
            object? result = cmd.ExecuteScalar();
            return result != null && result != DBNull.Value;
        }

        public static bool HasSynthMark(string server, string database)
        {
            using var conn = new SqlConnection(BuildReadOnlyConnectionString(server, database));
            conn.Open();
            using var cmd = new SqlCommand(
                "SELECT COUNT(*) FROM sys.extended_properties WHERE class = 0 AND name = @name;",
                conn);
            cmd.Parameters.AddWithValue("@name", ExtendedPropertyName);
            object? result = cmd.ExecuteScalar();
            return result != null && result != DBNull.Value && Convert.ToInt32(result, System.Globalization.CultureInfo.InvariantCulture) > 0;
        }
    }

    public sealed class SynthGuardException : Exception
    {
        public SynthGuardException(string message) : base(message) { }
    }
}
