using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Text.RegularExpressions;

namespace SimpleReports.Data.Sql
{
    /// <summary>What differs between databases (AD11). One implementation per database; immutable and thread-safe.</summary>
    public interface ISqlDialect
    {
        /// <summary>Validates and quotes a (possibly schema-qualified) table name; throws <see cref="SimpleReports.Diagnostics.ReportException"/> (SR3101) if invalid.</summary>
        string QuoteTable(string name);

        /// <summary>Validates and quotes a column name or alias.</summary>
        string QuoteIdentifier(string name);

        /// <summary>Creates a parameter for a value compared with a field of type <paramref name="fieldType"/>; <paramref name="name"/> is the marker without prefix.</summary>
        DbParameter CreateParameter(string name, Value value, FieldType fieldType);

        /// <summary>The marker for a parameter in SQL text, e.g. <c>@p1</c>.</summary>
        string ParameterMarker(string name);

        /// <summary>Escapes the LIKE wildcards of a literal text; the result is used with <see cref="LikeEscapeClause"/>.</summary>
        string EscapeLike(string text);

        /// <summary>The clause after a LIKE pattern that declares the escape character, with a leading blank.</summary>
        string LikeEscapeClause { get; }

        /// <summary>The most parameters one query may carry; filters and the subreport partition list share it.</summary>
        int MaxParameters { get; }

        /// <summary>
        /// The database column types a field of <paramref name="fieldType"/> can read, as the provider's
        /// <see cref="DbDataReader.GetDataTypeName"/> names them (lower case). This is the dialect's type mapping (Q23).
        /// </summary>
        IReadOnlyList<string> ColumnTypes(FieldType fieldType);
    }

    /// <summary>Identifier rules shared by dialects that quote with brackets or double quotes (architecture §7.2, §9).</summary>
    public static class SqlIdentifiers
    {
        private static readonly Regex Valid = new Regex(@"\A[A-Za-z_][A-Za-z0-9_ $#@.]*\z", RegexOptions.CultureInvariant);   // \z: $ would allow a final newline

        /// <summary>Accepts <c>name</c> or <c>schema.name</c> parts of letters, digits, <c>_ $ # @</c> and blanks; SR3101 otherwise.</summary>
        public static void Validate(string name)
        {
            if (name == null) throw new ArgumentNullException(nameof(name));
            if (name.Length > 256 || !Valid.IsMatch(name) || name.Contains("..") || name.EndsWith(".", StringComparison.Ordinal)
                || name.Split('.').Length > 2)   // no database part: the connection's database applies (H3)
                throw SqlQueryBuilder.Error(SimpleReports.Diagnostics.DiagnosticCodes.InvalidIdentifier, "Invalid SQL table name '" + name + "': use letters, digits, _ $ # @ and blanks, optionally schema-qualified (dbo.orders).");
        }
    }
}
