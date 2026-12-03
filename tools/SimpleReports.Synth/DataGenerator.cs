using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace SimpleReports.Synth
{
    public sealed class GeneratedTable
    {
        public TableSchema Schema { get; }
        public List<object?[]> Rows { get; }

        public GeneratedTable(TableSchema schema, List<object?[]> rows)
        {
            Schema = schema;
            Rows = rows;
        }
    }

    public sealed class GeneratedDataset
    {
        public int Seed { get; }
        public List<GeneratedTable> Tables { get; }

        public GeneratedDataset(int seed, List<GeneratedTable> tables)
        {
            Seed = seed;
            Tables = tables;
        }

        public GeneratedTable? FindTable(string tableName)
        {
            var (schema, name) = SchemaCopier.SplitTableName(tableName);
            string full = $"{schema}.{name}";
            foreach (GeneratedTable t in Tables)
            {
                if (string.Equals(t.Schema.FullName, full, StringComparison.OrdinalIgnoreCase))
                    return t;
            }
            if (!tableName.Contains('.'))
            {
                foreach (GeneratedTable t in Tables)
                {
                    if (string.Equals(t.Schema.Name, name, StringComparison.OrdinalIgnoreCase))
                        return t;
                }
            }
            return null;
        }
    }

    /// <summary>
    /// Deterministic in-memory row generator (architecture §13.4, test plan §5.1, T-SYN-01, T-SYN-02).
    /// </summary>
    public static class DataGenerator
    {
        private static readonly string[] SampleWords =
        {
            "Alpha", "Beta", "Gamma", "Delta", "Epsilon", "North", "South", "East", "West",
            "Standard", "Express", "Priority", "Invoice", "Order", "Article", "Summary",
            "Detail", "Report", "Sample", "Record", "Item", "Group", "Section", "Total",
            "Amount", "Balance", "Credit", "Debit", "Status", "Active", "Pending", "Closed"
        };

        public static GeneratedDataset Generate(SynthProfile profile, IReadOnlyList<TableSchema> availableSchemas, int? seedOverride = null)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (availableSchemas == null) throw new ArgumentNullException(nameof(availableSchemas));

            int seed = seedOverride ?? profile.Seed;
            var rng = new DeterministicRandom(seed);

            // Resolve every table referenced by profile.Tables or profile.Links.
            var tableProfiles = new Dictionary<string, TableProfile>(StringComparer.OrdinalIgnoreCase);
            var tableSchemas = new Dictionary<string, TableSchema>(StringComparer.OrdinalIgnoreCase);
            var declaredOrder = new List<string>();

            TableSchema ResolveSchema(string rawName)
            {
                var (sch, name) = SchemaCopier.SplitTableName(rawName);
                string full = $"{sch}.{name}";
                TableSchema? found = availableSchemas.FirstOrDefault(t => string.Equals(t.FullName, full, StringComparison.OrdinalIgnoreCase));
                if (found == null && !rawName.Contains('.'))
                {
                    var matches = availableSchemas.Where(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (matches.Count == 1) found = matches[0];
                }
                if (found == null)
                    throw new InvalidOperationException($"Table '{rawName}' referenced in profile was not found in the target database schema.");
                return found;
            }

            void RegisterTable(string rawName, TableProfile? tp)
            {
                TableSchema schema = ResolveSchema(rawName);
                if (!tableSchemas.ContainsKey(schema.FullName))
                {
                    tableSchemas[schema.FullName] = schema;
                    declaredOrder.Add(schema.FullName);
                }
                if (tp != null)
                {
                    tableProfiles[schema.FullName] = tp;
                }
                else if (!tableProfiles.ContainsKey(schema.FullName))
                {
                    tableProfiles[schema.FullName] = new TableProfile { Name = schema.FullName, Rows = 0 };
                }
            }

            foreach (TableProfile tp in profile.Tables)
            {
                RegisterTable(tp.Name, tp);
            }

            var resolvedLinks = new List<ResolvedLink>();
            foreach (LinkProfile link in profile.Links)
            {
                RegisterTable(link.ParentTable, null);
                RegisterTable(link.ChildTable, null);
                TableSchema parentSchema = ResolveSchema(link.ParentTable);
                TableSchema childSchema = ResolveSchema(link.ChildTable);

                if (link.Pairs == null || link.Pairs.Count == 0)
                    throw new InvalidOperationException($"Link from '{parentSchema.FullName}' to '{childSchema.FullName}' has no field pairs.");

                var pairs = new List<(int ParentColIdx, int ChildColIdx, ColumnSchema ParentCol, ColumnSchema ChildCol)>();
                foreach (LinkFieldPair pair in link.Pairs)
                {
                    int pIdx = FindColumnIndex(parentSchema, pair.ParentColumn);
                    int cIdx = FindColumnIndex(childSchema, pair.ChildColumn);
                    if (pIdx < 0)
                        throw new InvalidOperationException($"Parent column '{pair.ParentColumn}' not found on table '{parentSchema.FullName}'.");
                    if (cIdx < 0)
                        throw new InvalidOperationException($"Child column '{pair.ChildColumn}' not found on table '{childSchema.FullName}'.");
                    pairs.Add((pIdx, cIdx, parentSchema.Columns[pIdx], childSchema.Columns[cIdx]));
                }

                resolvedLinks.Add(new ResolvedLink(parentSchema.FullName, childSchema.FullName, pairs, link.Distribution));
            }

            // Topological sort so parent tables are always generated before child tables.
            List<string> generationOrder = TopologicalSort(declaredOrder, resolvedLinks);

            var generatedByName = new Dictionary<string, GeneratedTable>(StringComparer.OrdinalIgnoreCase);
            var resultTables = new List<GeneratedTable>(generationOrder.Count);

            foreach (string fullName in generationOrder)
            {
                TableSchema schema = tableSchemas[fullName];
                TableProfile tp = tableProfiles[fullName];
                var incomingLinks = resolvedLinks.Where(l => string.Equals(l.ChildTable, fullName, StringComparison.OrdinalIgnoreCase)).ToList();

                GeneratedTable generated = GenerateTable(schema, tp, incomingLinks, generatedByName, rng);
                generatedByName[fullName] = generated;
                resultTables.Add(generated);
            }

            return new GeneratedDataset(seed, resultTables);
        }

        private static List<string> TopologicalSort(List<string> tables, List<ResolvedLink> links)
        {
            var inDegree = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var dependents = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var orderIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < tables.Count; i++)
            {
                inDegree[tables[i]] = 0;
                dependents[tables[i]] = new List<string>();
                orderIndex[tables[i]] = i;
            }

            var seenEdges = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ResolvedLink link in links)
            {
                if (string.Equals(link.ParentTable, link.ChildTable, StringComparison.OrdinalIgnoreCase))
                    continue; // self-link ignored for ordering
                string edgeKey = $"{link.ParentTable}->{link.ChildTable}";
                if (seenEdges.Add(edgeKey))
                {
                    dependents[link.ParentTable].Add(link.ChildTable);
                    inDegree[link.ChildTable]++;
                }
            }

            var ready = new List<string>();
            foreach (string t in tables)
            {
                if (inDegree[t] == 0)
                    ready.Add(t);
            }

            var sorted = new List<string>(tables.Count);
            while (ready.Count > 0)
            {
                ready.Sort((a, b) => orderIndex[a].CompareTo(orderIndex[b]));
                string current = ready[0];
                ready.RemoveAt(0);
                sorted.Add(current);

                foreach (string child in dependents[current])
                {
                    inDegree[child]--;
                    if (inDegree[child] == 0)
                        ready.Add(child);
                }
            }

            if (sorted.Count != tables.Count)
            {
                throw new InvalidOperationException("Link cycle detected among tables in profile.");
            }

            return sorted;
        }

        private static GeneratedTable GenerateTable(
            TableSchema schema,
            TableProfile profile,
            List<ResolvedLink> incomingLinks,
            Dictionary<string, GeneratedTable> generatedTables,
            DeterministicRandom rng)
        {
            // Map column rules case-insensitively by column index.
            var rules = new ColumnRule?[schema.Columns.Count];
            if (profile.Columns != null)
            {
                foreach (var kv in profile.Columns.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                {
                    int idx = FindColumnIndex(schema, kv.Key);
                    if (idx < 0)
                        throw new InvalidOperationException($"Column '{kv.Key}' in profile for table '{schema.FullName}' does not exist in schema.");
                    rules[idx] = kv.Value;
                }
            }

            // Collect uniqueness constraints (PK, unique indexes, sortKeys/uniqueBy unless allowTies, column.unique).
            var uniqueConstraints = BuildUniqueConstraints(schema, profile, rules);
            var seenSets = uniqueConstraints.Select(_ => new HashSet<string>(StringComparer.Ordinal)).ToList();

            // Build row templates (pinned link values and/or explicit row values).
            var rowPlans = BuildRowPlans(schema, profile, incomingLinks, generatedTables, rng);

            var rows = new List<object?[]>(rowPlans.Count);
            for (int rowIndex = 0; rowIndex < rowPlans.Count; rowIndex++)
            {
                RowPlan plan = rowPlans[rowIndex];
                object?[] row = GenerateRowWithUniqueness(schema, rules, plan, rowIndex, uniqueConstraints, seenSets, rng);
                rows.Add(row);
            }

            return new GeneratedTable(schema, rows);
        }

        private static List<UniqueConstraint> BuildUniqueConstraints(TableSchema schema, TableProfile profile, ColumnRule?[] rules)
        {
            var list = new List<UniqueConstraint>();

            foreach (IndexSchema ix in schema.Indexes)
            {
                if (!ix.IsPrimaryKey && !ix.IsUnique) continue;
                var indices = new List<int>();
                foreach (IndexColumnSchema ic in ix.Columns)
                {
                    int idx = FindColumnIndex(schema, ic.ColumnName);
                    if (idx >= 0) indices.Add(idx);
                }
                if (indices.Count > 0)
                {
                    bool ignoreNulls = !string.IsNullOrWhiteSpace(ix.FilterDefinition) &&
                                       ix.FilterDefinition.IndexOf("IS NOT NULL", StringComparison.OrdinalIgnoreCase) >= 0;
                    list.Add(new UniqueConstraint(ix.Name, indices.ToArray(), ignoreNulls));
                }
            }

            if (!profile.AllowTies)
            {
                AddColumnListConstraint(schema, profile.SortKeys, "sortKeys", list);
                AddColumnListConstraint(schema, profile.UniqueBy, "uniqueBy", list);
            }

            for (int i = 0; i < rules.Length; i++)
            {
                if (rules[i]?.Unique == true)
                {
                    list.Add(new UniqueConstraint($"col:{schema.Columns[i].Name}", new[] { i }, ignoreNulls: false));
                }
            }

            return list;
        }

        private static void AddColumnListConstraint(TableSchema schema, List<string>? colNames, string label, List<UniqueConstraint> target)
        {
            if (colNames == null || colNames.Count == 0) return;
            var indices = new List<int>();
            foreach (string colName in colNames)
            {
                int idx = FindColumnIndex(schema, colName);
                if (idx < 0)
                    throw new InvalidOperationException($"Column '{colName}' in {label} for table '{schema.FullName}' does not exist in schema.");
                indices.Add(idx);
            }
            if (indices.Count > 0)
            {
                target.Add(new UniqueConstraint(label, indices.ToArray(), ignoreNulls: false));
            }
        }

        private static List<RowPlan> BuildRowPlans(
            TableSchema schema,
            TableProfile profile,
            List<ResolvedLink> incomingLinks,
            Dictionary<string, GeneratedTable> generatedTables,
            DeterministicRandom rng)
        {
            var plans = new List<RowPlan>();

            // Determine primary link (first link with a Distribution, or first incoming link if profile.Rows == 0).
            ResolvedLink? primaryLink = incomingLinks.FirstOrDefault(l => l.Distribution != null);
            if (primaryLink == null && incomingLinks.Count > 0 && profile.Rows <= 0)
            {
                primaryLink = incomingLinks[0];
            }

            var secondaryLinks = incomingLinks.Where(l => l != primaryLink).ToList();

            if (primaryLink != null)
            {
                GeneratedTable parent = generatedTables[primaryLink.ParentTable];
                LinkDistribution dist = primaryLink.Distribution ?? new LinkDistribution();

                int parentCount = parent.Rows.Count;
                for (int pIdx = 0; pIdx < parentCount; pIdx++)
                {
                    int childCount;
                    if (pIdx < dist.Zero)
                    {
                        childCount = 0;
                    }
                    else if (pIdx < dist.Zero + dist.One)
                    {
                        childCount = 1;
                    }
                    else if (pIdx < dist.Zero + dist.One + dist.Few)
                    {
                        childCount = rng.NextInt(dist.FewMin, Math.Max(dist.FewMin, dist.FewMax) + 1);
                    }
                    else if (pIdx < dist.Zero + dist.One + dist.Few + dist.Many)
                    {
                        childCount = rng.NextInt(dist.ManyMin, Math.Max(dist.ManyMin, dist.ManyMax) + 1);
                    }
                    else
                    {
                        childCount = rng.NextInt(dist.DefaultMin, Math.Max(dist.DefaultMin, dist.DefaultMax) + 1);
                    }

                    object?[] parentRow = parent.Rows[pIdx];
                    for (int c = 0; c < childCount; c++)
                    {
                        var pinned = new Dictionary<int, object?>();
                        foreach (var pair in primaryLink.Pairs)
                        {
                            pinned[pair.ChildColIdx] = ConvertValue(parentRow[pair.ParentColIdx], pair.ChildCol);
                        }
                        plans.Add(new RowPlan(pinned));
                    }
                }

                // SC1: rows with NULL in the first nullable link column.
                for (int n = 0; n < dist.NullLinkCount; n++)
                {
                    var pinned = new Dictionary<int, object?>();
                    bool setNull = false;
                    foreach (var pair in primaryLink.Pairs)
                    {
                        if (!setNull && pair.ChildCol.IsNullable)
                        {
                            pinned[pair.ChildColIdx] = null;
                            setNull = true;
                        }
                        else if (parent.Rows.Count > 0)
                        {
                            pinned[pair.ChildColIdx] = ConvertValue(parent.Rows[n % parent.Rows.Count][pair.ParentColIdx], pair.ChildCol);
                        }
                    }
                    plans.Add(new RowPlan(pinned));
                }

                // SC1: rows with unmatched link values (guaranteed not to equal any parent key).
                for (int u = 0; u < dist.UnmatchedCount; u++)
                {
                    var pinned = new Dictionary<int, object?>();
                    var firstPair = primaryLink.Pairs[0];
                    var existingParentValues = new HashSet<string>(StringComparer.Ordinal);
                    foreach (object?[] pr in parent.Rows)
                    {
                        existingParentValues.Add(CanonicalKey(pr[firstPair.ParentColIdx]));
                    }

                    object unmatchedVal = GenerateUnmatchedValue(firstPair.ChildCol, existingParentValues, u, rng);
                    pinned[firstPair.ChildColIdx] = unmatchedVal;

                    for (int k = 1; k < primaryLink.Pairs.Count; k++)
                    {
                        var pair = primaryLink.Pairs[k];
                        if (parent.Rows.Count > 0)
                            pinned[pair.ChildColIdx] = ConvertValue(parent.Rows[u % parent.Rows.Count][pair.ParentColIdx], pair.ChildCol);
                    }
                    plans.Add(new RowPlan(pinned));
                }
            }
            else
            {
                int generatedCount = Math.Max(0, profile.Rows);
                for (int i = 0; i < generatedCount; i++)
                {
                    plans.Add(new RowPlan(new Dictionary<int, object?>()));
                }
            }

            // Append explicitRows (each pinned to its specified column values).
            if (profile.ExplicitRows != null)
            {
                foreach (Dictionary<string, JsonElement> explicitRow in profile.ExplicitRows)
                {
                    var pinned = new Dictionary<int, object?>();
                    foreach (var kv in explicitRow.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                    {
                        int colIdx = FindColumnIndex(schema, kv.Key);
                        if (colIdx < 0)
                            throw new InvalidOperationException($"Column '{kv.Key}' in explicitRows for table '{schema.FullName}' does not exist in schema.");
                        pinned[colIdx] = ConvertJsonElement(kv.Value, schema.Columns[colIdx]);
                    }
                    plans.Add(new RowPlan(pinned));
                }
            }

            // Apply secondary links (e.g. lookup tables) to any row that didn't explicitly pin those columns.
            for (int r = 0; r < plans.Count; r++)
            {
                foreach (ResolvedLink sec in secondaryLinks)
                {
                    GeneratedTable parent = generatedTables[sec.ParentTable];
                    if (parent.Rows.Count == 0) continue;
                    object?[] parentRow = parent.Rows[r % parent.Rows.Count];
                    foreach (var pair in sec.Pairs)
                    {
                        if (!plans[r].Pinned.ContainsKey(pair.ChildColIdx))
                        {
                            plans[r].Pinned[pair.ChildColIdx] = ConvertValue(parentRow[pair.ParentColIdx], pair.ChildCol);
                        }
                    }
                }
            }

            return plans;
        }

        private static object GenerateUnmatchedValue(ColumnSchema col, HashSet<string> existingParentKeys, int index, DeterministicRandom rng)
        {
            for (int attempt = 0; attempt < 128; attempt++)
            {
                object candidate;
                switch (col.SqlTypeName)
                {
                    case "tinyint":
                        candidate = (byte)(255 - ((index + attempt) % 256));
                        break;
                    case "smallint":
                        candidate = (short)(30000 + index + attempt);
                        break;
                    case "int":
                        candidate = 900000000 + index * 100 + attempt;
                        break;
                    case "bigint":
                        candidate = 900000000000L + index * 100L + attempt;
                        break;
                    case "decimal":
                    case "numeric":
                    case "money":
                    case "smallmoney":
                        candidate = ClampDecimal(900000m + index * 10m + attempt, col);
                        break;
                    case "varchar":
                    case "nvarchar":
                    case "char":
                    case "nchar":
                    case "text":
                    case "ntext":
                        candidate = ClampString($"UNM{index}_{attempt}", col);
                        break;
                    case "uniqueidentifier":
                        candidate = rng.NextGuid();
                        break;
                    case "date":
                    case "datetime":
                    case "datetime2":
                        candidate = new DateTime(1999, 1, 1).AddDays(index + attempt);
                        break;
                    case "smalldatetime":
                        candidate = new DateTime(1999, 1, 1).AddDays(index + attempt);
                        break;
                    default:
                        candidate = GenerateColumnValue(col, null, 999999 + index + attempt, rng) ?? (object)(999999 + index + attempt);
                        break;
                }

                if (!existingParentKeys.Contains(CanonicalKey(candidate)))
                    return candidate;
            }

            throw new InvalidOperationException($"Could not generate an unmatched link value for column '{col.Name}' ({col.SqlTypeName}).");
        }

        private static object?[] GenerateRowWithUniqueness(
            TableSchema schema,
            ColumnRule?[] rules,
            RowPlan plan,
            int rowIndex,
            List<UniqueConstraint> constraints,
            List<HashSet<string>> seenSets,
            DeterministicRandom rng)
        {
            int colCount = schema.Columns.Count;
            var row = new object?[colCount];

            for (int attempt = 0; attempt < 64; attempt++)
            {
                for (int c = 0; c < colCount; c++)
                {
                    if (plan.Pinned.TryGetValue(c, out object? pinnedVal))
                    {
                        row[c] = pinnedVal;
                    }
                    else
                    {
                        row[c] = GenerateColumnValue(schema.Columns[c], rules[c], rowIndex, rng);
                    }
                }

                if (CheckAndRecordUniqueness(row, constraints, seenSets, record: false))
                {
                    CheckAndRecordUniqueness(row, constraints, seenSets, record: true);
                    return row;
                }
            }

            // Deterministic fallback: bump the first unpinned key column of any colliding constraint.
            for (int bump = 1; bump <= 10000; bump++)
            {
                bool allOk = true;
                for (int k = 0; k < constraints.Count; k++)
                {
                    UniqueConstraint uc = constraints[k];
                    if (IsNullSkipped(row, uc)) continue;
                    string key = BuildCompositeKey(row, uc.ColumnIndices);
                    if (seenSets[k].Contains(key))
                    {
                        allOk = false;
                        int targetCol = uc.ColumnIndices.FirstOrDefault(ci => !plan.Pinned.ContainsKey(ci));
                        if (plan.Pinned.ContainsKey(targetCol))
                        {
                            // All columns in this constraint are pinned; bump the last one only if not a link collision
                            targetCol = uc.ColumnIndices[uc.ColumnIndices.Length - 1];
                        }
                        row[targetCol] = BumpValue(schema.Columns[targetCol], row[targetCol], rowIndex + bump, rng);
                    }
                }
                if (allOk && CheckAndRecordUniqueness(row, constraints, seenSets, record: false))
                {
                    CheckAndRecordUniqueness(row, constraints, seenSets, record: true);
                    return row;
                }
            }

            // Record even if unable to resolve (e.g. explicit duplicate pinned row), letting SQL Server report if invalid.
            CheckAndRecordUniqueness(row, constraints, seenSets, record: true);
            return row;
        }

        private static bool CheckAndRecordUniqueness(
            object?[] row,
            List<UniqueConstraint> constraints,
            List<HashSet<string>> seenSets,
            bool record)
        {
            for (int k = 0; k < constraints.Count; k++)
            {
                UniqueConstraint uc = constraints[k];
                if (IsNullSkipped(row, uc)) continue;
                string key = BuildCompositeKey(row, uc.ColumnIndices);
                if (record)
                {
                    seenSets[k].Add(key);
                }
                else if (seenSets[k].Contains(key))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool IsNullSkipped(object?[] row, UniqueConstraint uc)
        {
            if (!uc.IgnoreNulls) return false;
            foreach (int ci in uc.ColumnIndices)
            {
                if (row[ci] == null) return true;
            }
            return false;
        }

        private static string BuildCompositeKey(object?[] row, int[] colIndices)
        {
            if (colIndices.Length == 1)
                return CanonicalKey(row[colIndices[0]]);
            var sb = new StringBuilder();
            for (int i = 0; i < colIndices.Length; i++)
            {
                if (i > 0) sb.Append('\u001F');
                sb.Append(CanonicalKey(row[colIndices[i]]));
            }
            return sb.ToString();
        }

        private static string CanonicalKey(object? value)
        {
            if (value == null || value == DBNull.Value) return "\u0000NULL";
            if (value is DateTime dt) return dt.ToString("O", CultureInfo.InvariantCulture);
            if (value is DateTimeOffset dto) return dto.ToString("O", CultureInfo.InvariantCulture);
            if (value is decimal dec) return dec.ToString("G29", CultureInfo.InvariantCulture);
            if (value is byte[] bytes) return Convert.ToBase64String(bytes);
            if (value is string s) return s.ToUpperInvariant(); // Latin1_General_CI_AS is case-insensitive
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        }

        private static object BumpValue(ColumnSchema col, object? current, int salt, DeterministicRandom rng)
        {
            switch (col.SqlTypeName)
            {
                case "tinyint":
                    return (byte)(salt % 256);
                case "smallint":
                    return (short)((salt % 30000) + 1);
                case "int":
                    return 100000 + salt;
                case "bigint":
                    return 100000L + salt;
                case "decimal":
                case "numeric":
                case "money":
                case "smallmoney":
                    return ClampDecimal(salt, col);
                case "float":
                    return (double)salt;
                case "real":
                    return (float)salt;
                case "varchar":
                case "nvarchar":
                case "char":
                case "nchar":
                case "text":
                case "ntext":
                    string suffix = $"_{salt.ToString(CultureInfo.InvariantCulture)}";
                    string baseStr = current as string ?? "V";
                    int? cap = col.CharCapacity;
                    if (cap.HasValue)
                    {
                        if (suffix.Length >= cap.Value)
                            return salt.ToString(CultureInfo.InvariantCulture).Substring(0, Math.Min(cap.Value, salt.ToString(CultureInfo.InvariantCulture).Length));
                        int keep = Math.Max(0, cap.Value - suffix.Length);
                        if (baseStr.Length > keep) baseStr = baseStr.Substring(0, keep);
                    }
                    return baseStr + suffix;
                case "date":
                    return new DateTime(2020, 1, 1).AddDays(salt % 3650);
                case "datetime":
                case "datetime2":
                    return new DateTime(2020, 1, 1).AddSeconds(salt * 61L);
                case "smalldatetime":
                    return new DateTime(2020, 1, 1).AddMinutes(salt);
                case "uniqueidentifier":
                    return rng.NextGuid();
                default:
                    return current ?? GenerateColumnValue(col, null, salt, rng) ?? (object)salt;
            }
        }

        private static object? GenerateColumnValue(ColumnSchema col, ColumnRule? rule, int rowIndex, DeterministicRandom rng)
        {
            if (rule?.Fixed.HasValue == true)
            {
                return ConvertJsonElement(rule.Fixed.Value, col);
            }

            // Null rate (only if column allows nulls)
            if (col.IsNullable && rule?.NullRate.HasValue == true && rule.NullRate.Value > 0)
            {
                if (rng.NextBool(rule.NullRate.Value))
                    return null;
            }

            // Explicit domain values (values / inList)
            List<JsonElement>? domain = rule?.Values ?? rule?.InList;
            if (domain != null && domain.Count > 0)
            {
                int pick = PickDomainIndex(domain.Count, rule!.Weights, rule.CycleValues, rowIndex, rng);
                object? val = ConvertJsonElement(domain[pick], col);
                if (val == null && !col.IsNullable)
                {
                    // Fallback to first non-null value or type default
                    val = domain.Select(e => ConvertJsonElement(e, col)).FirstOrDefault(v => v != null)
                          ?? GenerateDefaultByType(col, rule, rowIndex, rng);
                }
                return val;
            }

            // Sequence
            if (rule?.SequenceStart.HasValue == true)
            {
                long seq = rule.SequenceStart.Value + rowIndex * rule.SequenceStep;
                if (IsStringType(col.SqlTypeName))
                {
                    string s = (rule.Prefix ?? string.Empty) + seq.ToString(CultureInfo.InvariantCulture);
                    return ClampString(s, col);
                }
                return ConvertNumeric(seq, col);
            }

            return GenerateDefaultByType(col, rule, rowIndex, rng);
        }

        private static int PickDomainIndex(int count, List<double>? weights, bool cycle, int rowIndex, DeterministicRandom rng)
        {
            if (cycle)
                return rowIndex % count;

            if (weights != null && weights.Count == count)
            {
                double total = 0;
                for (int i = 0; i < count; i++)
                    total += Math.Max(0, weights[i]);
                if (total > 0)
                {
                    double r = rng.NextDouble() * total;
                    double acc = 0;
                    for (int i = 0; i < count; i++)
                    {
                        acc += Math.Max(0, weights[i]);
                        if (r < acc) return i;
                    }
                    return count - 1;
                }
            }

            return rng.NextInt(0, count);
        }

        private static object? GenerateDefaultByType(ColumnSchema col, ColumnRule? rule, int rowIndex, DeterministicRandom rng)
        {
            JsonElement? minEl = rule?.Min ?? rule?.Range?.Min;
            JsonElement? maxEl = rule?.Max ?? rule?.Range?.Max;

            switch (col.SqlTypeName)
            {
                case "bit":
                    return rng.NextBool(0.5);

                case "tinyint":
                {
                    long lo = Math.Clamp(ReadInt64(minEl, 0), 0, 255);
                    long hi = Math.Clamp(ReadInt64(maxEl, 250), lo, 255);
                    return (byte)rng.NextInt64(lo, hi);
                }

                case "smallint":
                {
                    long lo = Math.Clamp(ReadInt64(minEl, 1), short.MinValue, short.MaxValue);
                    long hi = Math.Clamp(ReadInt64(maxEl, 10000), lo, short.MaxValue);
                    return (short)rng.NextInt64(lo, hi);
                }

                case "int":
                {
                    long lo = Math.Clamp(ReadInt64(minEl, 1), int.MinValue, int.MaxValue);
                    long hi = Math.Clamp(ReadInt64(maxEl, 100000), lo, int.MaxValue);
                    return (int)rng.NextInt64(lo, hi);
                }

                case "bigint":
                {
                    long lo = ReadInt64(minEl, 1);
                    long hi = Math.Max(lo, ReadInt64(maxEl, 1000000));
                    return rng.NextInt64(lo, hi);
                }

                case "decimal":
                case "numeric":
                case "money":
                case "smallmoney":
                {
                    decimal maxAllowed = GetMaxDecimalMagnitude(col);
                    decimal lo = ReadDecimal(minEl, 0m);
                    decimal hi = ReadDecimal(maxEl, Math.Min(9999.99m, maxAllowed));
                    if (lo < -maxAllowed) lo = -maxAllowed;
                    if (hi > maxAllowed) hi = maxAllowed;
                    if (hi < lo) hi = lo;
                    double frac = rng.NextDouble();
                    decimal raw = lo + (decimal)frac * (hi - lo);
                    return ClampDecimal(raw, col);
                }

                case "float":
                {
                    double lo = ReadDouble(minEl, 0.0);
                    double hi = Math.Max(lo, ReadDouble(maxEl, 1000.0));
                    return Math.Round(lo + rng.NextDouble() * (hi - lo), 4);
                }

                case "real":
                {
                    double lo = ReadDouble(minEl, 0.0);
                    double hi = Math.Max(lo, ReadDouble(maxEl, 1000.0));
                    return (float)Math.Round(lo + rng.NextDouble() * (hi - lo), 3);
                }

                case "date":
                {
                    DateTime lo = ReadDateTime(minEl, new DateTime(2024, 1, 1)).Date;
                    DateTime hi = ReadDateTime(maxEl, new DateTime(2026, 12, 31)).Date;
                    if (hi < lo) hi = lo;
                    int days = (int)(hi - lo).TotalDays;
                    return lo.AddDays(rng.NextInt(0, days + 1));
                }

                case "datetime":
                case "datetime2":
                {
                    DateTime minBound = col.SqlTypeName == "datetime" ? new DateTime(1753, 1, 1) : new DateTime(1900, 1, 1);
                    DateTime lo = ReadDateTime(minEl, new DateTime(2024, 1, 1));
                    DateTime hi = ReadDateTime(maxEl, new DateTime(2026, 12, 31));
                    if (lo < minBound) lo = minBound;
                    if (hi < lo) hi = lo;
                    int days = (int)(hi.Date - lo.Date).TotalDays;
                    DateTime datePart = lo.Date.AddDays(rng.NextInt(0, days + 1));
                    string mode = (rule?.DateMode ?? "midnightAndTime").ToLowerInvariant();
                    if (mode == "midnight")
                    {
                        return datePart;
                    }
                    if (mode == "datetime" || (mode == "midnightandtime" && (rowIndex % 2 == 1)))
                    {
                        int h = rng.NextInt(8, 19);
                        int m = rng.NextInt(0, 60);
                        int s = rng.NextInt(0, 60);
                        return datePart.AddHours(h).AddMinutes(m).AddSeconds(s);
                    }
                    return datePart;
                }

                case "smalldatetime":
                {
                    DateTime lo = ReadDateTime(minEl, new DateTime(2024, 1, 1));
                    DateTime hi = ReadDateTime(maxEl, new DateTime(2026, 12, 31));
                    DateTime minBound = new DateTime(1900, 1, 1);
                    DateTime maxBound = new DateTime(2079, 6, 5);
                    if (lo < minBound) lo = minBound;
                    if (hi > maxBound) hi = maxBound;
                    if (hi < lo) hi = lo;
                    int days = (int)(hi.Date - lo.Date).TotalDays;
                    DateTime datePart = lo.Date.AddDays(rng.NextInt(0, days + 1));
                    string mode = (rule?.DateMode ?? "midnightAndTime").ToLowerInvariant();
                    if (mode == "midnight") return datePart;
                    if (mode == "datetime" || (mode == "midnightandtime" && (rowIndex % 2 == 1)))
                    {
                        return datePart.AddHours(rng.NextInt(8, 19)).AddMinutes(rng.NextInt(0, 60));
                    }
                    return datePart;
                }

                case "datetimeoffset":
                {
                    DateTime dt = (DateTime)GenerateDefaultByType(
                        new ColumnSchema(col.ColumnId, col.Name, "datetime2", col.MaxLength, col.Precision, col.Scale, col.IsNullable, false, false, null),
                        rule, rowIndex, rng)!;
                    return new DateTimeOffset(dt, TimeSpan.Zero);
                }

                case "time":
                {
                    return new TimeSpan(rng.NextInt(0, 24), rng.NextInt(0, 60), rng.NextInt(0, 60));
                }

                case "uniqueidentifier":
                    return rng.NextGuid();

                case "varchar":
                case "nvarchar":
                case "char":
                case "nchar":
                case "text":
                case "ntext":
                    return GenerateString(col, rule, rowIndex, rng);

                case "varbinary":
                case "binary":
                case "image":
                case "timestamp":
                case "rowversion":
                {
                    int len = col.MaxLength < 0 ? 16 : Math.Min((int)col.MaxLength, 16);
                    if (col.SqlTypeName == "binary" && col.MaxLength > 0) len = col.MaxLength;
                    if (col.SqlTypeName == "timestamp" || col.SqlTypeName == "rowversion") len = 8;
                    return rng.NextBytes(len);
                }

                case "xml":
                    return $"<item id=\"{rowIndex}\" />";

                default:
                    return ClampString($"Val_{rowIndex}", col);
            }
        }

        private static string GenerateString(ColumnSchema col, ColumnRule? rule, int rowIndex, DeterministicRandom rng)
        {
            int cap = col.CharCapacity ?? 4000;
            if (cap <= 0) return string.Empty;

            int targetLen;
            if (rule?.OverflowWidth.HasValue == true)
            {
                int ow = rule.OverflowWidth.Value;
                // Cycle short, exact width, and overflow width (SC10)
                int bucket = rowIndex % 3;
                targetLen = bucket == 0 ? Math.Max(1, ow / 2)
                          : bucket == 1 ? ow
                          : ow + Math.Max(8, ow / 3);
                targetLen = Math.Min(targetLen, cap);
            }
            else
            {
                int minLen = Math.Clamp(rule?.MinLength ?? Math.Min(4, cap), 0, cap);
                int defaultMax = Math.Min(cap, Math.Max(minLen, 24));
                int maxLen = Math.Clamp(rule?.MaxLength ?? defaultMax, minLen, cap);
                targetLen = rng.NextInt(minLen, maxLen + 1);
            }

            bool multiline = rule?.MultilineRate.HasValue == true &&
                             rule.MultilineRate.Value > 0 &&
                             targetLen >= 10 &&
                             rng.NextBool(rule.MultilineRate.Value);

            var sb = new StringBuilder(targetLen + 16);
            if (!string.IsNullOrEmpty(rule?.Prefix))
            {
                sb.Append(rule!.Prefix);
            }

            int wordCount = 0;
            while (sb.Length < targetLen)
            {
                if (sb.Length > 0)
                {
                    if (multiline && wordCount > 0 && wordCount % 3 == 0 && sb.Length + 2 < targetLen)
                        sb.Append("\r\n");
                    else
                        sb.Append(' ');
                }
                sb.Append(SampleWords[rng.NextInt(0, SampleWords.Length)]);
                wordCount++;
            }

            string s = sb.ToString();
            if (s.Length > targetLen)
                s = s.Substring(0, targetLen).TrimEnd();
            if (s.Length == 0 && targetLen > 0)
                s = new string('X', Math.Min(targetLen, cap));

            return ClampString(s, col);
        }

        private static bool IsStringType(string sqlType) =>
            sqlType == "varchar" || sqlType == "nvarchar" || sqlType == "char" ||
            sqlType == "nchar" || sqlType == "text" || sqlType == "ntext";

        public static string ClampString(string value, ColumnSchema col)
        {
            int? cap = col.CharCapacity;
            if (cap.HasValue && value.Length > cap.Value)
                return value.Substring(0, cap.Value);
            return value;
        }

        private static decimal GetMaxDecimalMagnitude(ColumnSchema col)
        {
            if (col.SqlTypeName == "smallmoney") return 214748.3647m;
            if (col.SqlTypeName == "money") return 922337203685477.5807m;

            int intDigits = Math.Max(0, col.Precision - col.Scale);
            if (intDigits >= 28) return 999999999999999999999999999m;
            decimal p = 1m;
            for (int i = 0; i < intDigits; i++) p *= 10m;
            decimal step = 1m;
            for (int i = 0; i < col.Scale; i++) step /= 10m;
            return p - step;
        }

        private static decimal ClampDecimal(decimal value, ColumnSchema col)
        {
            int scale = col.SqlTypeName == "money" || col.SqlTypeName == "smallmoney" ? 4 : col.Scale;
            decimal max = GetMaxDecimalMagnitude(col);
            decimal clamped = Math.Clamp(value, -max, max);
            return Math.Round(clamped, scale, MidpointRounding.AwayFromZero);
        }

        private static object ConvertNumeric(long value, ColumnSchema col)
        {
            switch (col.SqlTypeName)
            {
                case "tinyint": return (byte)Math.Clamp(value, 0, 255);
                case "smallint": return (short)Math.Clamp(value, short.MinValue, short.MaxValue);
                case "int": return (int)Math.Clamp(value, int.MinValue, int.MaxValue);
                case "bigint": return value;
                case "decimal":
                case "numeric":
                case "money":
                case "smallmoney":
                    return ClampDecimal(value, col);
                case "float": return (double)value;
                case "real": return (float)value;
                case "bit": return value != 0;
                default: return ClampString(value.ToString(CultureInfo.InvariantCulture), col);
            }
        }

        private static object? ConvertValue(object? raw, ColumnSchema targetCol)
        {
            if (raw == null || raw == DBNull.Value)
                return targetCol.IsNullable ? null : GenerateDefaultByType(targetCol, null, 0, new DeterministicRandom(0));

            switch (targetCol.SqlTypeName)
            {
                case "bit": return Convert.ToBoolean(raw, CultureInfo.InvariantCulture);
                case "tinyint": return Convert.ToByte(raw, CultureInfo.InvariantCulture);
                case "smallint": return Convert.ToInt16(raw, CultureInfo.InvariantCulture);
                case "int": return Convert.ToInt32(raw, CultureInfo.InvariantCulture);
                case "bigint": return Convert.ToInt64(raw, CultureInfo.InvariantCulture);
                case "decimal":
                case "numeric":
                case "money":
                case "smallmoney":
                    return ClampDecimal(Convert.ToDecimal(raw, CultureInfo.InvariantCulture), targetCol);
                case "float": return Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                case "real": return Convert.ToSingle(raw, CultureInfo.InvariantCulture);
                case "date":
                    return Convert.ToDateTime(raw, CultureInfo.InvariantCulture).Date;
                case "datetime":
                case "datetime2":
                case "smalldatetime":
                    return Convert.ToDateTime(raw, CultureInfo.InvariantCulture);
                case "uniqueidentifier":
                    return raw is Guid g ? g : Guid.Parse(Convert.ToString(raw, CultureInfo.InvariantCulture)!);
                case "varchar":
                case "nvarchar":
                case "char":
                case "nchar":
                case "text":
                case "ntext":
                    return ClampString(Convert.ToString(raw, CultureInfo.InvariantCulture) ?? string.Empty, targetCol);
                default:
                    return raw;
            }
        }

        private static object? ConvertJsonElement(JsonElement el, ColumnSchema col)
        {
            if (el.ValueKind == JsonValueKind.Null || el.ValueKind == JsonValueKind.Undefined)
                return null;

            switch (col.SqlTypeName)
            {
                case "bit":
                    return el.ValueKind == JsonValueKind.True || (el.ValueKind == JsonValueKind.Number && el.GetInt32() != 0) ||
                           (el.ValueKind == JsonValueKind.String && (el.GetString() == "1" || string.Equals(el.GetString(), "true", StringComparison.OrdinalIgnoreCase)));
                case "tinyint":
                    return (byte)Math.Clamp(ReadInt64(el, 0), 0, 255);
                case "smallint":
                    return (short)Math.Clamp(ReadInt64(el, 0), short.MinValue, short.MaxValue);
                case "int":
                    return (int)Math.Clamp(ReadInt64(el, 0), int.MinValue, int.MaxValue);
                case "bigint":
                    return ReadInt64(el, 0);
                case "decimal":
                case "numeric":
                case "money":
                case "smallmoney":
                    return ClampDecimal(ReadDecimal(el, 0m), col);
                case "float":
                    return ReadDouble(el, 0.0);
                case "real":
                    return (float)ReadDouble(el, 0.0);
                case "date":
                    return ReadDateTime(el, new DateTime(2025, 1, 1)).Date;
                case "datetime":
                case "datetime2":
                case "smalldatetime":
                    return ReadDateTime(el, new DateTime(2025, 1, 1));
                case "datetimeoffset":
                    return DateTimeOffset.Parse(el.GetString()!, CultureInfo.InvariantCulture);
                case "time":
                    return TimeSpan.Parse(el.GetString()!, CultureInfo.InvariantCulture);
                case "uniqueidentifier":
                    return Guid.Parse(el.GetString()!);
                case "varbinary":
                case "binary":
                case "image":
                    return el.ValueKind == JsonValueKind.String ? Convert.FromBase64String(el.GetString()!) : Array.Empty<byte>();
                default:
                    string s = el.ValueKind == JsonValueKind.String ? el.GetString() ?? string.Empty : el.GetRawText();
                    return ClampString(s, col);
            }
        }

        private static long ReadInt64(JsonElement? el, long fallback)
        {
            if (!el.HasValue) return fallback;
            JsonElement v = el.Value;
            if (v.ValueKind == JsonValueKind.Number)
            {
                if (v.TryGetInt64(out long l)) return l;
                if (v.TryGetDouble(out double d)) return (long)d;
            }
            if (v.ValueKind == JsonValueKind.String && long.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed))
                return parsed;
            return fallback;
        }

        private static decimal ReadDecimal(JsonElement? el, decimal fallback)
        {
            if (!el.HasValue) return fallback;
            JsonElement v = el.Value;
            if (v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out decimal d)) return d;
            if (v.ValueKind == JsonValueKind.String && decimal.TryParse(v.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal parsed))
                return parsed;
            return fallback;
        }

        private static double ReadDouble(JsonElement? el, double fallback)
        {
            if (!el.HasValue) return fallback;
            JsonElement v = el.Value;
            if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d)) return d;
            if (v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
                return parsed;
            return fallback;
        }

        private static DateTime ReadDateTime(JsonElement? el, DateTime fallback)
        {
            if (!el.HasValue) return fallback;
            JsonElement v = el.Value;
            if (v.ValueKind == JsonValueKind.String && DateTime.TryParse(v.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed))
                return parsed;
            return fallback;
        }

        private static int FindColumnIndex(TableSchema schema, string columnName)
        {
            for (int i = 0; i < schema.Columns.Count; i++)
            {
                if (string.Equals(schema.Columns[i].Name, columnName, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        private sealed class ResolvedLink
        {
            public string ParentTable { get; }
            public string ChildTable { get; }
            public List<(int ParentColIdx, int ChildColIdx, ColumnSchema ParentCol, ColumnSchema ChildCol)> Pairs { get; }
            public LinkDistribution? Distribution { get; }

            public ResolvedLink(
                string parentTable,
                string childTable,
                List<(int ParentColIdx, int ChildColIdx, ColumnSchema ParentCol, ColumnSchema ChildCol)> pairs,
                LinkDistribution? distribution)
            {
                ParentTable = parentTable;
                ChildTable = childTable;
                Pairs = pairs;
                Distribution = distribution;
            }
        }

        private sealed class RowPlan
        {
            public Dictionary<int, object?> Pinned { get; }

            public RowPlan(Dictionary<int, object?> pinned)
            {
                Pinned = pinned;
            }
        }

        private sealed class UniqueConstraint
        {
            public string Name { get; }
            public int[] ColumnIndices { get; }
            public bool IgnoreNulls { get; }

            public UniqueConstraint(string name, int[] columnIndices, bool ignoreNulls)
            {
                Name = name;
                ColumnIndices = columnIndices;
                IgnoreNulls = ignoreNulls;
            }
        }
    }
}
