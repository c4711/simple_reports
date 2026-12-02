using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Data.SqlServer;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Processing;

namespace SimpleReports.Cli
{
    /// <summary>
    /// The options <c>sr render</c>, <c>sr dump-layout</c> and <c>sr diff</c> share (architecture §13.1): the report, its data, parameters,
    /// culture, print time, fonts and the diagnostics format; and the render they describe.
    /// <para>
    /// Data of the main report, first match wins: <c>--data</c>; with <c>--server</c>/<c>--database</c> the database;
    /// <c>&lt;name&gt;.data.json|csv</c> next to <c>&lt;name&gt;.report.xml</c>; the report's <c>&lt;SampleData&gt;</c> (C8).
    /// A subreport likewise: <c>--subreport-data</c>; the database; <c>&lt;name&gt;.&lt;subreport&gt;.json|csv</c>; its
    /// <c>&lt;SampleData&gt;</c>.
    /// </para>
    /// </summary>
    internal sealed class RenderInputs
    {
        private static readonly string[] NowFormats = { "yyyy-MM-dd", "yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss" };

        private readonly string _command;
        private readonly List<string> _fonts = new List<string>();
        private readonly List<KeyValuePair<string, string>> _parameters = new List<KeyValuePair<string, string>>();
        private readonly Dictionary<string, string> _subreportData = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<KeyValuePair<string, string>> _replacements = new List<KeyValuePair<string, string>>();
        private string? _data, _nowText, _server, _database, _select;
        private bool _coverage;
        private string _culture = Program.DefaultCulture;

        public RenderInputs(string command)
        {
            _command = command;
        }

        public string? Report { get; private set; }

        /// <summary>text or json: the format of the diagnostics.</summary>
        public string Format { get; private set; } = "text";

        public DateTime Now { get; private set; }

        /// <summary>The font folders, after <see cref="Check"/>.</summary>
        public IReadOnlyList<string> Fonts => _fonts;

        /// <summary>Whether an option was given that only matters for rendering a report (all but the fonts and the format).</summary>
        public bool HasRenderOptions { get; private set; }

        /// <summary>Reads the shared option at <paramref name="i"/>; false when it is not one of them.</summary>
        public bool TryRead(string[] args, ref int i)
        {
            string option = args[i];
            if (!ReadOption(args, ref i)) return false;
            if (option.StartsWith("--", StringComparison.Ordinal) && option != "--fonts" && option != "--format") HasRenderOptions = true;
            return true;
        }

        private bool ReadOption(string[] args, ref int i)
        {
            switch (args[i])
            {
                case "--data": _data = Program.Value(args, ref i); return true;
                case "--subreport-data":
                    {
                        KeyValuePair<string, string> pair = Program.Pair(args, ref i);
                        _subreportData[pair.Key] = pair.Value;
                        return true;
                    }
                case "--param": _parameters.Add(Program.Pair(args, ref i)); return true;
                case "--select": _select = Program.Value(args, ref i); return true;
                case "--replace": _replacements.Add(Program.Pair(args, ref i)); return true;
                case "--coverage": _coverage = true; return true;
                case "--culture": _culture = Program.Value(args, ref i); return true;
                case "--now": _nowText = Program.Value(args, ref i); return true;
                case "--fonts": _fonts.Add(Program.Value(args, ref i)); return true;
                case "--server": _server = Program.Value(args, ref i); return true;
                case "--database": _database = Program.Value(args, ref i); return true;
                case "--format":
                    Format = Program.Value(args, ref i);
                    if (Format != "text" && Format != "json") throw new UsageException("--format must be text or json.");
                    return true;
                default:
                    if (args[i].StartsWith("--", StringComparison.Ordinal)) return false;
                    if (Report != null) throw new UsageException("sr " + _command + " takes one report file.");
                    Report = args[i];
                    return true;
            }
        }

        /// <summary>Checks the options together; throws <see cref="UsageException"/>.</summary>
        public void Check()
        {
            if (Report == null) throw new UsageException("sr " + _command + " needs a report file.");
            CheckWithoutReport();
        }

        /// <summary>Like <see cref="Check"/>, for a command that renders no report.</summary>
        public void CheckWithoutReport()
        {
            if (!ReportReader.IsKnownCulture(_culture)) throw new UsageException("Unknown culture '" + _culture + "'. Use a culture name such as de-DE or en-US.");
            DateTime now = DateTime.Now;
            if (_nowText != null && !DateTime.TryParseExact(_nowText, NowFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out now))
                throw new UsageException("--now must be a date or date-time such as 2026-11-24 or 2026-11-24T09:00:00, not '" + _nowText + "'.");
            Now = now;
            if (_fonts.Count == 0) _fonts.Add(Environment.GetFolderPath(Environment.SpecialFolder.Fonts));
            foreach (string folder in _fonts)
                if (!Directory.Exists(folder)) throw new UsageException("Font folder not found: " + folder);
            if (_data != null && !File.Exists(_data)) throw new UsageException("Data file not found: " + _data);
            foreach (KeyValuePair<string, string> file in _subreportData)
                if (!File.Exists(file.Value)) throw new UsageException("Data file not found: " + file.Value);
            if (_server != null || _database != null)
            {
                _server ??= Environment.GetEnvironmentVariable("SR_SERVER");
                _database ??= Environment.GetEnvironmentVariable("SR_DATABASE");
                if (string.IsNullOrEmpty(_server)) throw new UsageException("--database needs --server (or the environment variable SR_SERVER), e.g. --server .\\SQLEXPRESS.");
                if (string.IsNullOrEmpty(_database)) throw new UsageException("--server needs --database (or the environment variable SR_DATABASE).");
            }
        }

        /// <summary>
        /// Loads and renders the report. Report errors (also from loading) are in the result's diagnostics; a
        /// <c>--subreport-data</c> name the report does not have is a usage error.
        /// </summary>
        /// <param name="frames">Record element and section frames for an overlay.</param>
        public RenderOutcome Render(bool frames)
        {
            var diagnostics = new List<Diagnostic>();
            var processor = new ReportProcessor(new ProcessorOptions(_fonts));
            RenderResult? result = null;
            try
            {
                ReportDefinition definition = processor.Load(Report!, out IReadOnlyList<Diagnostic> warnings);
                diagnostics.AddRange(warnings);

                List<SubreportElement> subreports = definition.Sections.SelectMany(s => s.Elements.OfType<SubreportElement>())
                    .Where(e => e.Name != null).GroupBy(e => e.Name!, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
                foreach (string name in _subreportData.Keys)
                    if (!subreports.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
                        throw new UsageException("The report has no subreport '" + name + "'" + (subreports.Count == 0 ? "." : "; its subreports are: "
                            + string.Join(", ", subreports.Select(s => s.Name)) + "."));

                foreach (KeyValuePair<string, string> r in _replacements)
                {
                    List<string> tables = new[] { definition }.Concat(subreports.Select(s => s.Report)).SelectMany(d => d.Data.Tables).Select(t => t.Name)
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    if (!tables.Contains(r.Key, StringComparer.OrdinalIgnoreCase))
                        throw new UsageException("The report reads no table '" + r.Key + "'" + (tables.Count == 0 ? "." : "; its tables are: " + string.Join(", ", tables) + "."));
                }

                ReportConnection? database = _server != null ? ReportConnection.SqlServer(_server, _database!) : null;
                string stem = Stem(Report!);
                var request = new RenderRequest(CultureInfo.GetCultureInfo(_culture), Now) { ElementFrames = frames, Coverage = _coverage, RecordSelection = _select };
                foreach (KeyValuePair<string, string> p in _parameters) request.Parameters[p.Key] = p.Value;
                foreach (KeyValuePair<string, string> r in _replacements) request.TableReplacements[r.Key] = r.Value;
                foreach (SubreportElement subreport in subreports)
                {
                    string name = subreport.Name!;
                    request.SubreportProviders[name] = _subreportData.TryGetValue(name, out string? given) ? FromFile(given)
                        : database != null ? database
                        : Provider(DataFile(stem, name), subreport.Report.SampleData, name);
                }
                IDataProvider main = _data != null ? FromFile(_data)
                    : database != null ? database
                    : Provider(DataFile(stem, "data"), definition.SampleData, null);
                result = processor.Render(definition, request, main, CancellationToken.None);
                diagnostics.AddRange(result.Diagnostics);
            }
            catch (ReportException ex)
            {
                diagnostics.AddRange(ex.Diagnostics);
            }
            bool failed = result?.PageModel == null || diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);
            return new RenderOutcome(failed ? null : result, diagnostics);
        }

        private static IDataProvider Provider(string? file, SampleData? sample, string? subreport)
        {
            if (file != null) return FromFile(file);
            if (sample != null) return new InMemoryDataProvider(sample.ToRowSource());
            return new NoDataProvider(subreport);
        }

        private static IDataProvider FromFile(string file)
        {
            string text = File.ReadAllText(file);
            return new InMemoryDataProvider(file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) ? RowSource.FromCsv(text) : RowSource.FromJson(text));
        }

        /// <summary>The report's path without <c>.report.xml</c> (or its extension): the start of its data files' names.</summary>
        public static string Stem(string report)
        {
            const string suffix = ".report.xml";
            string full = Path.GetFullPath(report);
            if (full.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return full.Substring(0, full.Length - suffix.Length);
            return Path.Combine(Path.GetDirectoryName(full)!, Path.GetFileNameWithoutExtension(full));
        }

        private static string? DataFile(string stem, string name)
        {
            foreach (string extension in new[] { ".json", ".csv" })
            {
                string file = stem + "." + name + extension;
                if (File.Exists(file)) return file;
            }
            return null;
        }

        /// <summary>No data for a report that reads data (SR3004); a report without fields prints its sections once.</summary>
        private sealed class NoDataProvider : IDataProvider
        {
            private readonly string? _subreport;

            public NoDataProvider(string? subreport)
            {
                _subreport = subreport;
            }

            public FetchResult Fetch(DataRequest request, CancellationToken cancellationToken)
            {
                if (request.Fields.Count == 0) return new FetchResult(new RowSet(request.Fields, new List<Value[]>()), Array.Empty<int>());
                string message = _subreport == null
                    ? "The report reads data, but there is none. Pass --data, put <name>.data.json or <name>.data.csv next to the report, "
                        + "add <SampleData> to the report, or read a database with --server and --database."
                    : "Subreport '" + _subreport + "' reads data, but there is none. Pass --subreport-data " + _subreport + "=<file>, put <name>." + _subreport
                        + ".json next to the report, or add <SampleData> to the subreport.";
                throw new ReportException(new[] { new Diagnostic(DiagnosticCodes.NoDataSource, DiagnosticSeverity.Error, message, SourceLocation.None) });
            }
        }
    }

    /// <summary>A render's result (null when it failed) and all its diagnostics, including the load warnings.</summary>
    internal sealed class RenderOutcome
    {
        public RenderOutcome(RenderResult? result, List<Diagnostic> diagnostics)
        {
            Result = result;
            Diagnostics = diagnostics;
        }

        /// <summary>Null when the render failed; then <see cref="Diagnostics"/> holds an error.</summary>
        public RenderResult? Result { get; }

        public List<Diagnostic> Diagnostics { get; }
    }

    internal sealed class UsageException : Exception
    {
        public UsageException(string message) : base(message) { }
    }
}
