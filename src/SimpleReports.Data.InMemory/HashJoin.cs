using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using SimpleReports.Diagnostics;

namespace SimpleReports.Data.InMemory
{
    /// <summary>
    /// One request's join (AD44): a hash table per joined table, probed row by row from the first table, so that only the
    /// result is held besides the tables. Rows come in the first table's order, then in the joined tables' order.
    /// <para>
    /// Link and partition values compare with <see cref="DataRequest.Equality"/>; a null matches nothing. Dates and
    /// date-times compare as stored, i.e. with their time, also for a field declared <c>date</c>: a database's join does
    /// not know the declared type.
    /// </para>
    /// </summary>
    internal sealed class HashJoin
    {
        private readonly DataRequest _request;
        private readonly Step[] _steps;

        /// <summary>For each partition field: its step and column.</summary>
        private readonly List<(int Step, int Column)> _partition = new List<(int, int)>();

        public HashJoin(DataRequest request, IReadOnlyList<JoinStep> plan)
        {
            _request = request;
            _steps = plan.Select(p => new Step(p)).ToArray();

            // The output columns: the used fields, tables in model order (the request's field order). A table that is left
            // out has none.
            int offset = 0;
            foreach (TableDefinition table in request.Model.Tables)
            {
                Step? step = _steps.FirstOrDefault(s => ReferenceEquals(s.Join.Table, table));
                if (step == null) continue;
                step.Offset = offset;
                step.Width = table.Fields.Count;
                offset += step.Width;
                foreach (FieldDefinition f in table.Fields) step.Columns.Add(new RowField(new FieldRef(table.Alias, f.Name), f.Type));
            }

            // The key columns, after the output columns.
            var errors = new List<Diagnostic>();
            foreach (Step step in _steps)
                foreach (LinkDefinition link in step.Join.Links)
                {
                    FieldType? from = request.LinkFieldType(link.From), to = request.LinkFieldType(link.To);
                    if (from == null || to == null)
                    {
                        errors.Add(Error(DiagnosticCodes.InvalidLinks, "Link " + link.From + " → " + link.To + ": the type of " + (from == null ? link.From : link.To) + " is not known."));
                        continue;
                    }
                    if (Family(from.Value) != Family(to.Value))
                    {
                        errors.Add(Error(DiagnosticCodes.ColumnType, "Link " + link.From + " → " + link.To + " joins a " + TypeName(from.Value) + " field with a "
                            + TypeName(to.Value) + " field; link fields must be of the same kind."));
                        continue;
                    }
                    bool toIsNew = Same(link.To.Alias, step.Join.Table.Alias);
                    int earlier = IndexOfStep(toIsNew ? link.From.Alias : link.To.Alias);
                    step.OwnKey.Add(toIsNew ? step.KeyColumn(link.To, to.Value) : step.KeyColumn(link.From, from.Value));
                    step.ProbeKey.Add((earlier, toIsNew ? _steps[earlier].KeyColumn(link.From, from.Value) : _steps[earlier].KeyColumn(link.To, to.Value)));
                }
            if (errors.Count > 0) throw new ReportException(errors.ToArray());

            foreach (FieldRef field in request.PartitionBy)
            {
                int step = IndexOfStep(field.Alias);
                _partition.Add((step, _steps[step].KeyColumn(field, request.Model.FindField(field)!.Type)));
            }
        }

        /// <summary>A diagnostic per field of step <paramref name="index"/> that the source has no column for.</summary>
        public IEnumerable<Diagnostic> MissingColumns(int index, TableSource source)
        {
            if (!source.Rows.HasColumns) yield break;
            foreach (FieldRef field in _steps[index].Columns.Select(c => c.Field).Distinct())
                if (source.Rows.TableColumnOf(source.TableName, field) < 0)
                    yield return Error(source.MissingColumnCode, "The " + source.Origin + " has no column '" + field.Field + "' for " + field + ". Its columns: "
                        + (source.Rows.Columns.Count == 0 ? "(none)" : string.Join(", ", source.Rows.Columns)) + ".");
        }

        public RowSet Run(IReadOnlyList<TableSource> sources, CancellationToken cancellationToken)
        {
            for (int i = 0; i < _steps.Length; i++)
            {
                Step step = _steps[i];
                step.Rows = sources[i].Rows.ReadTable(sources[i].TableName, sources[i].Origin, step.Columns, cancellationToken).Rows;
                if (i == 0) continue;
                step.Index = new Dictionary<Value[], List<Value[]>>(_request.Equality);
                foreach (Value[] row in step.Rows)
                {
                    Value[]? key = Key(step.OwnKey.Count, k => row[step.OwnKey[k]]);
                    if (key == null) continue;
                    if (!step.Index.TryGetValue(key, out List<Value[]>? matches)) step.Index.Add(key, matches = new List<Value[]>());
                    matches.Add(row);
                }
            }

            HashSet<Value[]>? partition = null;
            if (_partition.Count > 0)
            {
                partition = new HashSet<Value[]>(_request.Equality);
                foreach (Value[] tuple in _request.PartitionValues)
                {
                    Value[]? key = Key(tuple.Length, k => AsStored(tuple[k]));
                    if (key != null) partition.Add(key);
                }
            }

            IReadOnlyList<RowField> fields = _request.Fields;
            var result = new List<Value[]>();
            var current = new Value[]?[_steps.Length];
            foreach (Value[] row in _steps[0].Rows)
            {
                current[0] = row;
                Extend(1, current, partition, fields.Count, result, cancellationToken);
            }
            return new RowSet(fields, result);
        }

        /// <summary>Joins step <paramref name="index"/> to the rows so far, then the steps after it; emits complete rows.</summary>
        private void Extend(int index, Value[]?[] current, HashSet<Value[]>? partition, int width, List<Value[]> result, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (index == _steps.Length)
            {
                if (partition != null)
                {
                    Value[]? key = Key(_partition.Count, k => At(current, _partition[k]));
                    if (key == null || !partition.Contains(key)) return;
                }
                if (result.Count >= _request.RowLimit)
                    throw new ReportException(new[] { Error(DiagnosticCodes.RowLimit, "The report reads more than " + _request.RowLimit.ToString(CultureInfo.InvariantCulture)
                        + " rows (row limit). Narrow the links or raise ReportEngineOptions.RowLimit; in-memory tables are limited before the record selection.") });
                var row = new Value[width];   // null where an outer join found no row
                for (int i = 0; i < _steps.Length; i++)
                    if (current[i] != null) Array.Copy(current[i]!, 0, row, _steps[i].Offset, _steps[i].Width);
                result.Add(row);
                return;
            }

            Step step = _steps[index];
            Value[]? probe = Key(step.ProbeKey.Count, k => At(current, step.ProbeKey[k]));
            if (probe != null && step.Index!.TryGetValue(probe, out List<Value[]>? matches))
            {
                foreach (Value[] match in matches)
                {
                    current[index] = match;
                    Extend(index + 1, current, partition, width, result, cancellationToken);
                }
            }
            else if (step.Join.Type == LinkType.LeftOuter)
            {
                current[index] = null;
                Extend(index + 1, current, partition, width, result, cancellationToken);
            }
        }

        /// <summary>The value of a column of the rows so far; null where an outer join found no row.</summary>
        private static Value At(Value[]?[] current, (int Step, int Column) column)
        {
            Value[]? row = current[column.Step];
            return row == null ? Value.Null : row[column.Column];
        }

        /// <summary>A key tuple, or null when one of its values is null: it matches nothing.</summary>
        private static Value[]? Key(int length, Func<int, Value> value)
        {
            var key = new Value[length];
            for (int k = 0; k < length; k++)
            {
                key[k] = value(k);
                if (key[k].IsNull) return null;
            }
            return key;
        }

        /// <summary>A date as the date-time at midnight, as the database compares it with a date-time.</summary>
        private static Value AsStored(Value value) => value.Kind == ValueKind.Date ? Value.FromDateTime(value.AsDateTime) : value;

        private int IndexOfStep(string alias) => Array.FindIndex(_steps, s => Same(s.Join.Table.Alias, alias));

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static string TypeName(FieldType type) => type.ToString().ToLowerInvariant();

        /// <summary>Types whose values can be equal share a family.</summary>
        private static FieldType Family(FieldType type) =>
            type == FieldType.Currency ? FieldType.Number : type == FieldType.Date ? FieldType.DateTime : type;

        private static Diagnostic Error(string code, string message) => new Diagnostic(code, DiagnosticSeverity.Error, message, SourceLocation.None);

        /// <summary>One table of the join with the columns read from it.</summary>
        private sealed class Step
        {
            public Step(JoinStep join) { Join = join; }

            public JoinStep Join { get; }

            /// <summary>The output columns, then the key columns.</summary>
            public List<RowField> Columns { get; } = new List<RowField>();

            /// <summary>The number of output columns, and where they go in a result row.</summary>
            public int Width { get; set; }
            public int Offset { get; set; }

            /// <summary>The key columns of this table, and the columns of earlier steps they are probed with.</summary>
            public List<int> OwnKey { get; } = new List<int>();
            public List<(int Step, int Column)> ProbeKey { get; } = new List<(int, int)>();

            public IReadOnlyList<Value[]> Rows { get; set; } = Array.Empty<Value[]>();
            public Dictionary<Value[], List<Value[]>>? Index { get; set; }

            /// <summary>The column that holds a key field as stored (a date with its time); added when there is none.</summary>
            public int KeyColumn(FieldRef field, FieldType declared)
            {
                FieldType type = declared == FieldType.Date ? FieldType.DateTime : declared;
                int column = Columns.FindIndex(c => c.Type == type && c.Field.Equals(field));
                if (column >= 0) return column;
                Columns.Add(new RowField(field, type));
                return Columns.Count - 1;
            }
        }
    }
}
