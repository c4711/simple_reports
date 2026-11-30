using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using SimpleReports.Diagnostics;

namespace SimpleReports.Data.InMemory
{
    /// <summary>
    /// A folder of CSV files read as a database (spec Q41, architecture §6.4): table <c>name</c> is the file
    /// <c>&lt;folder&gt;\name.csv</c>, RFC 4180 with a header line of plain field names, UTF-8 with or without byte order mark,
    /// values in the invariant format (decimal point, ISO dates, <c>true</c>/<c>false</c>). Joins, replacements and
    /// subreports are those of <see cref="TableDataProvider"/>; a registered table takes the place of its file.
    /// <para>
    /// A file is read on first use and again when its last-write time or length changes (as AD9). Files are opened for
    /// shared reading, so an application can write and replace them while the provider lives.
    /// </para>
    /// </summary>
    public sealed class CsvDataProvider : TableDataProvider
    {
        private const int ReadAttempts = 3;

        private readonly ConcurrentDictionary<string, CachedFile> _files = new ConcurrentDictionary<string, CachedFile>(StringComparer.OrdinalIgnoreCase);

        public CsvDataProvider(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder)) throw new ArgumentException("A folder is required.", nameof(folder));
            Folder = Path.GetFullPath(folder);
        }

        /// <summary>The full path of the folder.</summary>
        public string Folder { get; }

        private protected override TableSource Open(string tableName)
        {
            string name = Key(tableName);
            if (!IsFileName(name))
                throw Error(DiagnosticCodes.InvalidIdentifier, "Invalid table name '" + tableName + "': a table of a CSV folder is a plain file name without path parts.");
            string path = Path.Combine(Folder, name + ".csv");
            string origin = "table '" + tableName + "' (file " + path + ")";

            try
            {
                for (int attempt = 1; ; attempt++)
                {
                    var before = new FileInfo(path);
                    if (!before.Exists) throw Error(DiagnosticCodes.CsvFile, "The CSV file of table '" + tableName + "' does not exist: " + path + ".");
                    long time = before.LastWriteTimeUtc.Ticks, length = before.Length;
                    if (_files.TryGetValue(path, out CachedFile? cached) && cached!.Time == time && cached.Length == length)
                        return new TableSource(tableName, cached.Rows, origin, DiagnosticCodes.CsvColumn);

                    byte[] content = ReadAll(path);
                    // A file that was written meanwhile is read again, so that a half-written state is not used.
                    var after = new FileInfo(path);
                    bool stable = after.Exists && after.LastWriteTimeUtc.Ticks == time && after.Length == length && content.Length == length;
                    if (!stable && attempt < ReadAttempts) continue;

                    RowSource rows = Parse(content, origin);
                    if (stable) _files[path] = new CachedFile(rows, time, length);
                    return new TableSource(tableName, rows, origin, DiagnosticCodes.CsvColumn);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw Error(DiagnosticCodes.CsvFile, "The CSV file of table '" + tableName + "' cannot be read: " + path + ". " + ex.Message);
            }
        }

        private static byte[] ReadAll(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var memory = new MemoryStream())
            {
                stream.CopyTo(memory);
                return memory.ToArray();
            }
        }

        private static RowSource Parse(byte[] content, string origin)
        {
            try
            {
                return RowSource.FromCsv(new UTF8Encoding(false, true).GetString(content));
            }
            catch (DecoderFallbackException)
            {
                throw Error(DiagnosticCodes.InvalidData, "Invalid CSV data in " + origin + ": the file is not UTF-8.");
            }
            catch (ReportException ex)
            {
                throw Error(ex.Diagnostics[0].Code, "In " + origin + ": " + ex.Diagnostics[0].Message);
            }
        }

        /// <summary>No path parts, wildcards, streams or device names: a table name never leaves the folder (spec §9).</summary>
        private static bool IsFileName(string name)
        {
            if (name.Length == 0 || name.Length > 200 || name[0] == '.' || name[0] == ' ' || name.Contains("..")) return false;
            foreach (char c in name)
                if (c < ' ' || "\\/:*?\"<>|".IndexOf(c) >= 0) return false;
            // Windows takes CON.csv, NUL.x.csv … for devices.
            string stem = name.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            return !(stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" || stem == "CONIN$" || stem == "CONOUT$"
                || (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal))
                    && "123456789¹²³".IndexOf(stem[3]) >= 0));
        }

        private sealed class CachedFile
        {
            public CachedFile(RowSource rows, long time, long length)
            {
                Rows = rows;
                Time = time;
                Length = length;
            }

            public RowSource Rows { get; }
            public long Time { get; }
            public long Length { get; }
        }
    }
}
