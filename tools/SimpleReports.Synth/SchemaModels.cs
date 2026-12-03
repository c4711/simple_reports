using System;
using System.Collections.Generic;

namespace SimpleReports.Synth
{
    public sealed class TableSchema
    {
        public string Schema { get; }
        public string Name { get; }
        public IReadOnlyList<ColumnSchema> Columns { get; }
        public IReadOnlyList<IndexSchema> Indexes { get; }

        public TableSchema(string schema, string name, IReadOnlyList<ColumnSchema> columns, IReadOnlyList<IndexSchema> indexes)
        {
            Schema = schema;
            Name = name;
            Columns = columns;
            Indexes = indexes;
        }

        public string FullName => $"{Schema}.{Name}";

        public ColumnSchema? FindColumn(string columnName)
        {
            foreach (ColumnSchema col in Columns)
            {
                if (string.Equals(col.Name, columnName, StringComparison.OrdinalIgnoreCase))
                    return col;
            }
            return null;
        }
    }

    public sealed class ColumnSchema
    {
        public int ColumnId { get; }
        public string Name { get; }
        public string SqlTypeName { get; }
        public short MaxLength { get; }
        public byte Precision { get; }
        public byte Scale { get; }
        public bool IsNullable { get; }
        public bool IsIdentity { get; }
        public bool IsComputed { get; }
        public string? CollationName { get; }

        public ColumnSchema(
            int columnId,
            string name,
            string sqlTypeName,
            short maxLength,
            byte precision,
            byte scale,
            bool isNullable,
            bool isIdentity,
            bool isComputed,
            string? collationName)
        {
            ColumnId = columnId;
            Name = name;
            SqlTypeName = sqlTypeName.ToLowerInvariant();
            MaxLength = maxLength;
            Precision = precision;
            Scale = scale;
            IsNullable = isNullable;
            IsIdentity = isIdentity;
            IsComputed = isComputed;
            CollationName = collationName;
        }

        /// <summary>Maximum character count for string types, or null if MAX / non-string.</summary>
        public int? CharCapacity
        {
            get
            {
                switch (SqlTypeName)
                {
                    case "nvarchar":
                    case "nchar":
                        return MaxLength < 0 ? null : MaxLength / 2;
                    case "varchar":
                    case "char":
                        return MaxLength < 0 ? null : MaxLength;
                    case "text":
                    case "ntext":
                        return null;
                    default:
                        return null;
                }
            }
        }
    }

    public sealed class IndexSchema
    {
        public string Name { get; }
        public bool IsPrimaryKey { get; }
        public bool IsUnique { get; }
        public string? FilterDefinition { get; }
        public IReadOnlyList<IndexColumnSchema> Columns { get; }

        public IndexSchema(
            string name,
            bool isPrimaryKey,
            bool isUnique,
            string? filterDefinition,
            IReadOnlyList<IndexColumnSchema> columns)
        {
            Name = name;
            IsPrimaryKey = isPrimaryKey;
            IsUnique = isUnique;
            FilterDefinition = filterDefinition;
            Columns = columns;
        }
    }

    public sealed class IndexColumnSchema
    {
        public string ColumnName { get; }
        public bool IsDescending { get; }

        public IndexColumnSchema(string columnName, bool isDescending)
        {
            ColumnName = columnName;
            IsDescending = isDescending;
        }
    }
}
