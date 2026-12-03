using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using Microsoft.Data.SqlClient;

namespace SimpleReports.Synth
{
    /// <summary>
    /// Verifies the <c>SimpleReports.Synth</c> mark, clears all tables in the synthetic database,
    /// and bulk-inserts deterministically generated rows in a single transaction.
    /// </summary>
    public static class DatabaseFiller
    {
        public static GeneratedDataset Fill(
            string server,
            string database,
            SynthProfile profile,
            int? seedOverride = null,
            TextWriter? log = null)
        {
            // Guard MUST run before any schema read or table truncation (T-SYN-04).
            DatabaseGuard.VerifyTargetDatabaseMarked(server, database);

            List<TableSchema> targetSchemas = SchemaCopier.ReadSchemas(server, database, requestedTables: null);
            GeneratedDataset dataset = DataGenerator.Generate(profile, targetSchemas, seedOverride);

            using var conn = new SqlConnection(DatabaseGuard.BuildWriteConnectionString(server, database));
            conn.Open();
            using SqlTransaction tx = conn.BeginTransaction();

            // Truncate every user table in the synthetic database so no stale rows remain from a prior report.
            foreach (TableSchema table in targetSchemas)
            {
                string fullQuoted = $"{DatabaseGuard.QuoteIdent(table.Schema)}.{DatabaseGuard.QuoteIdent(table.Name)}";
                using var cmd = new SqlCommand($"TRUNCATE TABLE {fullQuoted};", conn, tx) { CommandTimeout = 120 };
                cmd.ExecuteNonQuery();
            }

            foreach (GeneratedTable genTable in dataset.Tables)
            {
                if (genTable.Rows.Count == 0)
                {
                    log?.WriteLine($"  fill: {genTable.Schema.FullName} -> 0 rows");
                    continue;
                }

                DataTable dt = BuildDataTable(genTable);
                string fullQuoted = $"{DatabaseGuard.QuoteIdent(genTable.Schema.Schema)}.{DatabaseGuard.QuoteIdent(genTable.Schema.Name)}";

                using var bulk = new SqlBulkCopy(conn, SqlBulkCopyOptions.CheckConstraints | SqlBulkCopyOptions.KeepNulls, tx)
                {
                    DestinationTableName = fullQuoted,
                    BulkCopyTimeout = 120
                };

                foreach (ColumnSchema col in genTable.Schema.Columns)
                {
                    bulk.ColumnMappings.Add(col.Name, col.Name);
                }

                bulk.WriteToServer(dt);
                log?.WriteLine($"  fill: {genTable.Schema.FullName} -> {genTable.Rows.Count} rows");
            }

            tx.Commit();
            return dataset;
        }

        private static DataTable BuildDataTable(GeneratedTable genTable)
        {
            var dt = new DataTable(genTable.Schema.Name);
            foreach (ColumnSchema col in genTable.Schema.Columns)
            {
                var dc = new DataColumn(col.Name, MapClrType(col.SqlTypeName))
                {
                    AllowDBNull = true
                };
                dt.Columns.Add(dc);
            }

            foreach (object?[] row in genTable.Rows)
            {
                var dr = dt.NewRow();
                for (int i = 0; i < row.Length; i++)
                {
                    dr[i] = row[i] ?? DBNull.Value;
                }
                dt.Rows.Add(dr);
            }

            return dt;
        }

        private static Type MapClrType(string sqlTypeName)
        {
            switch (sqlTypeName)
            {
                case "bit": return typeof(bool);
                case "tinyint": return typeof(byte);
                case "smallint": return typeof(short);
                case "int": return typeof(int);
                case "bigint": return typeof(long);
                case "decimal":
                case "numeric":
                case "money":
                case "smallmoney":
                    return typeof(decimal);
                case "float": return typeof(double);
                case "real": return typeof(float);
                case "date":
                case "datetime":
                case "datetime2":
                case "smalldatetime":
                    return typeof(DateTime);
                case "datetimeoffset": return typeof(DateTimeOffset);
                case "time": return typeof(TimeSpan);
                case "uniqueidentifier": return typeof(Guid);
                case "varbinary":
                case "binary":
                case "image":
                case "timestamp":
                case "rowversion":
                    return typeof(byte[]);
                default:
                    return typeof(string);
            }
        }
    }
}
