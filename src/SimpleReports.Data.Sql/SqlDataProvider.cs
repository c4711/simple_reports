using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace SimpleReports.Data.Sql
{
    /// <summary>
    /// Executes a <see cref="DataRequest"/> through ADO.NET (architecture §7, AD11): one connection and one
    /// <c>SELECT</c> per fetch, the row limit while reading, values converted to the declared field types.
    /// A dialect package derives from it and supplies the connection.
    /// </summary>
    public abstract class SqlDataProvider : IDataProvider
    {
        protected abstract ISqlDialect Dialect { get; }

        /// <summary>Opens a new connection; pooling makes this cheap.</summary>
        protected abstract DbConnection OpenConnection();

        /// <summary>The command timeout in seconds (0 = none).</summary>
        protected virtual int CommandTimeoutSeconds => 60;

        /// <summary>The message of SR3001 for a database error; providers add the server, the database and a reason.</summary>
        protected virtual string DescribeError(DbException exception) => "SQL error: " + exception.Message;

        public FetchResult Fetch(DataRequest request, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            SqlQuery query = SqlQueryBuilder.Build(request, Dialect);
            IReadOnlyList<RowField> fields = request.Fields;
            var rows = new List<Value[]>();
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using (DbConnection connection = OpenConnection())
                using (DbCommand command = connection.CreateCommand())
                {
                    command.CommandText = query.Text;
                    command.CommandType = CommandType.Text;
                    command.CommandTimeout = CommandTimeoutSeconds;
                    foreach (DbParameter p in query.Parameters) command.Parameters.Add(p);
                    using (cancellationToken.Register(() => Cancel(command)))
                    using (DbDataReader reader = command.ExecuteReader())
                    {
                        var readers = ColumnReaders(reader, fields);
                        while (reader.Read())
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (rows.Count >= request.RowLimit)
                                throw SqlQueryBuilder.Error(SimpleReports.Diagnostics.DiagnosticCodes.RowLimit, "The report reads more than " + request.RowLimit.ToString(CultureInfo.InvariantCulture)
                                    + " rows (row limit). Narrow the record selection or raise the limit (ReportEngineOptions.RowLimit).");
                            var row = new Value[fields.Count];
                            for (int i = 0; i < fields.Count; i++)
                            {
                                if (reader.IsDBNull(i))
                                {
                                    row[i] = Value.Null;
                                    continue;
                                }
                                object raw = reader.GetValue(i);
                                try
                                {
                                    row[i] = readers[i](raw);
                                }
                                catch (Exception ex) when (ex is InvalidCastException || ex is OverflowException)
                                {
                                    throw SqlQueryBuilder.Error(SimpleReports.Diagnostics.DiagnosticCodes.DataConversion, "Row " + (rows.Count + 1).ToString(CultureInfo.InvariantCulture) + ", column " + fields[i].Field.Name
                                        + ": the value " + Convert.ToString(raw, CultureInfo.InvariantCulture) + " does not convert to " + Name(fields[i].Type) + ".");
                                }
                            }
                            rows.Add(row);
                        }
                    }
                }
            }
            catch (DbException ex)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw SqlQueryBuilder.Error(SimpleReports.Diagnostics.DiagnosticCodes.SqlError, DescribeError(ex));
            }
            return new FetchResult(new RowSet(fields, rows), query.AppliedFilters, query.PartitionFilterApplied);
        }

        private static void Cancel(DbCommand command)
        {
            try
            {
                command.Cancel();
            }
            catch (Exception)
            {
                // Cancel is best effort; the token is checked after every row.
            }
        }

        /// <summary>
        /// Checks each column's database type against the field's declared type (Q23, SR3023) and picks its converter.
        /// As in Crystal, strings lose their trailing blanks, date-times keep second resolution and a Date field drops the
        /// time (K8, K10, AD32).
        /// </summary>
        private Func<object, Value>[] ColumnReaders(DbDataReader reader, IReadOnlyList<RowField> fields)
        {
            var result = new Func<object, Value>[fields.Count];
            var errors = new List<string>();
            for (int i = 0; i < fields.Count; i++)
            {
                string databaseType = reader.GetDataTypeName(i).ToLowerInvariant();
                IReadOnlyList<string> accepted = Dialect.ColumnTypes(fields[i].Type);
                if (!accepted.Contains(databaseType))
                {
                    errors.Add("Column " + fields[i].Field.Name + " is " + databaseType + ", but the field is declared " + Name(fields[i].Type)
                        + "; " + Name(fields[i].Type) + " reads " + string.Join(", ", accepted) + ".");
                    continue;
                }
                result[i] = Converter(fields[i].Type);
            }
            if (errors.Count > 0)
                throw new SimpleReports.Diagnostics.ReportException(errors.Select(e =>
                    new SimpleReports.Diagnostics.Diagnostic(SimpleReports.Diagnostics.DiagnosticCodes.ColumnType, SimpleReports.Diagnostics.DiagnosticSeverity.Error, e, SimpleReports.Diagnostics.SourceLocation.None)).ToArray());
            return result;
        }

        private static Func<object, Value> Converter(FieldType type)
        {
            switch (type)
            {
                case FieldType.String:
                    return raw => Value.FromString(((string)raw).TrimEnd(' '));
                case FieldType.Number:
                    return raw => Value.FromNumber(raw is decimal m ? (double)m : Convert.ToDouble(raw, CultureInfo.InvariantCulture));
                case FieldType.Currency:
                    return raw => Value.FromCurrency(raw is decimal m ? m : Convert.ToDecimal(raw, CultureInfo.InvariantCulture));
                case FieldType.Boolean:
                    return raw => Value.FromBoolean((bool)raw);
                case FieldType.Date:
                    return raw => Value.FromDate((DateTime)raw);
                case FieldType.DateTime:
                    return raw => Value.FromDateTime((DateTime)raw);
                case FieldType.Time:
                    return raw => Value.FromTime((TimeSpan)raw);
                default:
                    throw new ArgumentOutOfRangeException(nameof(type));
            }
        }

        /// <summary>The type as the report XML writes it.</summary>
        private static string Name(FieldType type) => type.ToString().ToLowerInvariant();
    }
}
