using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
#if !NET48
using System.Diagnostics.CodeAnalysis;
#endif
using System.Globalization;
using SimpleReports.Data;
using SimpleReports.Data.Sql;

namespace SimpleReports.Benchmarks
{
    /// <summary>
    /// Streaming fake SqlDataProvider for T-PERF-05: generates rows on the fly in DbDataReader.Read()
    /// without pre-allocating 500,000 rows in the test harness, so PeakWorkingSet64 measures only the engine.
    /// </summary>
    internal sealed class StreamingSqlDataProvider : SqlDataProvider
    {
        private readonly int _rowCount;
        private readonly ISqlDialect _dialect = new FakeSqlDialect();

        public StreamingSqlDataProvider(int rowCount)
        {
            _rowCount = rowCount;
        }

        protected override ISqlDialect Dialect => _dialect;

        protected override DbConnection OpenConnection() => new FakeDbConnection(_rowCount);

        private sealed class FakeSqlDialect : ISqlDialect
        {
            private static readonly string[] StringTypes = { "nvarchar", "varchar" };
            private static readonly string[] NumberTypes = { "int", "float", "decimal" };
            private static readonly string[] CurrencyTypes = { "money", "decimal" };
            private static readonly string[] BoolTypes = { "bit" };
            private static readonly string[] DateTypes = { "date", "datetime" };

            public string QuoteTable(string name) => "[" + name + "]";
            public string QuoteIdentifier(string name) => "[" + name + "]";
            public DbParameter CreateParameter(string name, Value value, FieldType fieldType) => new FakeDbParameter { ParameterName = "@" + name, Value = DBNull.Value };
            public string ParameterMarker(string name) => "@" + name;
            public string EscapeLike(string text) => text;
            public string LikeEscapeClause => "";
            public int MaxParameters => 2000;

            public IReadOnlyList<string> ColumnTypes(FieldType fieldType) => fieldType switch
            {
                FieldType.String => StringTypes,
                FieldType.Number => NumberTypes,
                FieldType.Currency => CurrencyTypes,
                FieldType.Boolean => BoolTypes,
                _ => DateTypes
            };
        }

        private sealed class FakeDbConnection : DbConnection
        {
            private readonly int _rowCount;
            private string _connectionString = "";

            public FakeDbConnection(int rowCount) => _rowCount = rowCount;

#if !NET48
            [AllowNull]
#endif
            public override string ConnectionString { get => _connectionString; set => _connectionString = value ?? ""; }
            public override string Database => "Synthetic";
            public override string DataSource => "Synthetic";
            public override string ServerVersion => "1.0";
            public override ConnectionState State => ConnectionState.Open;

            public override void ChangeDatabase(string databaseName) { }
            public override void Close() { }
            public override void Open() { }
            protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => throw new NotSupportedException();
            protected override DbCommand CreateDbCommand() => new FakeDbCommand(_rowCount);
        }

        private sealed class FakeDbCommand : DbCommand
        {
            private readonly int _rowCount;
            private readonly FakeDbParameterCollection _parameters = new FakeDbParameterCollection();
            private string _commandText = "";

            public FakeDbCommand(int rowCount) => _rowCount = rowCount;

#if !NET48
            [AllowNull]
#endif
            public override string CommandText { get => _commandText; set => _commandText = value ?? ""; }
            public override int CommandTimeout { get; set; }
            public override CommandType CommandType { get; set; }
            public override bool DesignTimeVisible { get; set; }
            public override UpdateRowSource UpdatedRowSource { get; set; }
            protected override DbConnection? DbConnection { get; set; }
            protected override DbParameterCollection DbParameterCollection => _parameters;
            protected override DbTransaction? DbTransaction { get; set; }

            public override void Cancel() { }
            public override int ExecuteNonQuery() => 0;
            public override object? ExecuteScalar() => null;
            public override void Prepare() { }
            protected override DbParameter CreateDbParameter() => new FakeDbParameter();
            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => new FakeDbDataReader(_rowCount);
        }

        private sealed class FakeDbParameter : DbParameter
        {
            private string _name = "";
            private string _source = "";
            public override DbType DbType { get; set; }
            public override ParameterDirection Direction { get; set; }
            public override bool IsNullable { get; set; }
#if !NET48
            [AllowNull]
#endif
            public override string ParameterName { get => _name; set => _name = value ?? ""; }
            public override int Size { get; set; }
#if !NET48
            [AllowNull]
#endif
            public override string SourceColumn { get => _source; set => _source = value ?? ""; }
            public override bool SourceColumnNullMapping { get; set; }
            public override object? Value { get; set; }
            public override void ResetDbType() { }
        }

        private sealed class FakeDbParameterCollection : DbParameterCollection
        {
            private readonly List<object> _items = new List<object>();
            public override int Count => _items.Count;
            public override object SyncRoot => _items;
            public override int Add(object value) { _items.Add(value); return _items.Count - 1; }
            public override void AddRange(Array values) { foreach (object v in values) _items.Add(v); }
            public override void Clear() => _items.Clear();
            public override bool Contains(object value) => _items.Contains(value);
            public override bool Contains(string value) => false;
            public override void CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);
            public override IEnumerator GetEnumerator() => _items.GetEnumerator();
            public override int IndexOf(object value) => _items.IndexOf(value);
            public override int IndexOf(string parameterName) => -1;
            public override void Insert(int index, object value) => _items.Insert(index, value);
            public override void Remove(object value) => _items.Remove(value);
            public override void RemoveAt(int index) => _items.RemoveAt(index);
            public override void RemoveAt(string parameterName) { }
            protected override DbParameter GetParameter(int index) => (DbParameter)_items[index];
            protected override DbParameter GetParameter(string parameterName) => throw new NotSupportedException();
            protected override void SetParameter(int index, DbParameter value) => _items[index] = value;
            protected override void SetParameter(string parameterName, DbParameter value) => throw new NotSupportedException();
        }

        private sealed class FakeDbDataReader : DbDataReader
        {
            private readonly int _rowCount;
            private int _index = -1;
            private static readonly DateTime BaseDate = new DateTime(2026, 1, 1);
            private static readonly string[] Categories = { "CAT-A", "CAT-B", "CAT-C", "CAT-D", "CAT-E" };

            public FakeDbDataReader(int rowCount) => _rowCount = rowCount;

            public override int FieldCount => 5;
            public override int Depth => 0;
            public override bool HasRows => _rowCount > 0;
            public override bool IsClosed => false;
            public override int RecordsAffected => -1;

            public override bool Read() => ++_index < _rowCount;
            public override bool NextResult() => false;
            public override bool IsDBNull(int ordinal) => false;

            public override string GetName(int ordinal) => ordinal switch
            {
                0 => "Id",
                1 => "Code",
                2 => "Category",
                3 => "DocDate",
                _ => "Amount"
            };

            public override string GetDataTypeName(int ordinal) => ordinal switch
            {
                0 => "int",
                1 => "nvarchar",
                2 => "nvarchar",
                3 => "date",
                _ => "decimal"
            };

            public override Type GetFieldType(int ordinal) => ordinal switch
            {
                0 => typeof(int),
                1 => typeof(string),
                2 => typeof(string),
                3 => typeof(DateTime),
                _ => typeof(decimal)
            };

            public override object GetValue(int ordinal) => ordinal switch
            {
                0 => _index + 1,
                1 => "R-" + (_index + 1).ToString("D6", CultureInfo.InvariantCulture),
                2 => Categories[_index % Categories.Length],
                3 => BaseDate.AddDays(_index % 365),
                _ => ((_index % 1000) + 1) * 1.50m
            };

            public override object this[int ordinal] => GetValue(ordinal);
            public override object this[string name] => GetValue(GetOrdinal(name));
            public override int GetOrdinal(string name) => name switch { "Id" => 0, "Code" => 1, "Category" => 2, "DocDate" => 3, "Amount" => 4, _ => -1 };
            public override int GetValues(object[] values) { for (int i = 0; i < FieldCount; i++) values[i] = GetValue(i); return FieldCount; }
            public override bool GetBoolean(int ordinal) => Convert.ToBoolean(GetValue(ordinal), CultureInfo.InvariantCulture);
            public override byte GetByte(int ordinal) => Convert.ToByte(GetValue(ordinal), CultureInfo.InvariantCulture);
            public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length) => 0;
            public override char GetChar(int ordinal) => Convert.ToChar(GetValue(ordinal), CultureInfo.InvariantCulture);
            public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length) => 0;
            public override DateTime GetDateTime(int ordinal) => (DateTime)GetValue(ordinal);
            public override decimal GetDecimal(int ordinal) => (decimal)GetValue(ordinal);
            public override double GetDouble(int ordinal) => Convert.ToDouble(GetValue(ordinal), CultureInfo.InvariantCulture);
            public override float GetFloat(int ordinal) => Convert.ToSingle(GetValue(ordinal), CultureInfo.InvariantCulture);
            public override Guid GetGuid(int ordinal) => Guid.Empty;
            public override short GetInt16(int ordinal) => Convert.ToInt16(GetValue(ordinal), CultureInfo.InvariantCulture);
            public override int GetInt32(int ordinal) => (int)GetValue(ordinal);
            public override long GetInt64(int ordinal) => Convert.ToInt64(GetValue(ordinal), CultureInfo.InvariantCulture);
            public override string GetString(int ordinal) => (string)GetValue(ordinal);
            public override IEnumerator GetEnumerator() => throw new NotSupportedException();
        }
    }
}
