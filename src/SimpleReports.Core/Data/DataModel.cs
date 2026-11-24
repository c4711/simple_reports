using System;
using System.Collections.Generic;
using System.Linq;

namespace SimpleReports.Data
{
    /// <summary>Formula types of the report language (spec §4, Q26).</summary>
    public enum FieldType
    {
        String,
        Number,
        Currency,
        Boolean,
        Date,
        DateTime,
        Time,
    }

    /// <summary>A reference to a data field, written <c>{alias.field}</c> in formulas (Q22). Compared case-insensitively.</summary>
    public sealed class FieldRef : IEquatable<FieldRef>
    {
        public FieldRef(string alias, string field)
        {
            Alias = alias;
            Field = field;
        }

        public string Alias { get; }
        public string Field { get; }

        /// <summary>The column name in a row set: <c>alias.field</c>.</summary>
        public string Name => Alias + "." + Field;

        public bool Equals(FieldRef? other) =>
            other != null
            && string.Equals(Alias, other.Alias, StringComparison.OrdinalIgnoreCase)
            && string.Equals(Field, other.Field, StringComparison.OrdinalIgnoreCase);

        public override bool Equals(object? obj) => Equals(obj as FieldRef);

        public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Name);

        public override string ToString() => "{" + Name + "}";
    }

    public sealed class FieldDefinition
    {
        public FieldDefinition(string name, FieldType type)
        {
            Name = name;
            Type = type;
        }

        public string Name { get; }
        public FieldType Type { get; }
    }

    public sealed class TableDefinition
    {
        public TableDefinition(string name, string alias, IReadOnlyList<FieldDefinition> fields)
        {
            Name = name;
            Alias = alias;
            Fields = fields;
        }

        /// <summary>The database table name, optionally schema-qualified.</summary>
        public string Name { get; }
        public string Alias { get; }
        public IReadOnlyList<FieldDefinition> Fields { get; }

        public FieldDefinition? FindField(string name) =>
            Fields.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    public enum LinkType
    {
        Inner,
        LeftOuter,
    }

    public sealed class LinkDefinition
    {
        public LinkDefinition(FieldRef from, FieldRef to, LinkType type)
            : this(from, to, type, enforced: true)
        {
        }

        public LinkDefinition(FieldRef from, FieldRef to, LinkType type, bool enforced)
        {
            From = from;
            To = to;
            Type = type;
            Enforced = enforced;
        }

        public FieldRef From { get; }
        public FieldRef To { get; }
        public LinkType Type { get; }

        /// <summary>
        /// True (the default): the join is always made. False: as Crystal's "Not Enforced" link, a table that is joined
        /// only by unenforced links and of which the report uses no field is left out of the query (architecture §7.2, AD41).
        /// </summary>
        public bool Enforced { get; }
    }

    /// <summary>The structured data model of a report (<c>&lt;Data&gt;</c>, Q23).</summary>
    public sealed class DataModel
    {
        public DataModel(IReadOnlyList<TableDefinition> tables, IReadOnlyList<LinkDefinition> links)
        {
            Tables = tables;
            Links = links;
        }

        public IReadOnlyList<TableDefinition> Tables { get; }
        public IReadOnlyList<LinkDefinition> Links { get; }

        public TableDefinition? FindTable(string alias) =>
            Tables.FirstOrDefault(t => string.Equals(t.Alias, alias, StringComparison.OrdinalIgnoreCase));

        public FieldDefinition? FindField(FieldRef field) => FindTable(field.Alias)?.FindField(field.Field);
    }
}
