using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Expressions;
using SimpleReports.PageModel;
using SimpleReports.Processing;

namespace SimpleReports.Cli
{
    /// <summary>
    /// <c>sr</c>, the SimpleReports command line (spec C1, architecture §13.1). Exit codes: 0 ok (warnings
    /// allowed), 1 report errors, 2 usage error, 3 internal error.
    /// </summary>
    public static class Program
    {
        public const int ExitOk = 0;
        public const int ExitReportErrors = 1;
        public const int ExitUsage = 2;
        public const int ExitInternal = 3;

        /// <summary>The culture used when neither --culture nor the report's culture attribute is given (spec §3.6).</summary>
        public const string DefaultCulture = "de-DE";

        public static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            return Run(args, Console.Out, Console.Error);
        }

        public static int Run(string[] args, TextWriter output, TextWriter error)
        {
            try
            {
                if (args.Length == 0 || args[0] == "--help" || args[0] == "-h" || args[0] == "help")
                {
                    output.Write(Usage);
                    return args.Length == 0 ? ExitUsage : ExitOk;
                }
                if (args[0] == "--version")
                {
                    output.WriteLine("sr " + Version);
                    return ExitOk;
                }

                string command = args[0];
                string[] rest = args.Skip(1).ToArray();
                switch (command)
                {
                    case "validate": return Validate(rest, output, error);
                    case "schema": return Schema(rest, output, error);
                    case "functions": return Functions(rest, output);
                    case "reference": return Reference(rest, output, error);
                    case "dump-layout": return DumpLayout(rest, output, error);
                    default:
                        error.WriteLine("Unknown command '" + command + "'. Run sr --help for the commands.");
                        return ExitUsage;
                }
            }
            catch (UsageException ex)
            {
                error.WriteLine(ex.Message);
                return ExitUsage;
            }
            catch (Exception ex)
            {
                error.WriteLine("Internal error (a bug in SimpleReports): " + ex);
                return ExitInternal;
            }
        }

        private static string Version =>
            typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0";

        internal const string Usage =
@"sr - the SimpleReports command line

Usage:
  sr validate <report.xml>... [--format text|json] [--culture <name>] [--fonts <folder>]...
      Checks reports without data: schema, names and references, layout rules,
      every formula, fonts, and features this engine version cannot render yet.
      --culture  culture for formula checks; default: the report's culture, else de-DE
      --fonts    font folder, searched in order; default: the Windows fonts folder
  sr dump-layout <report.xml> [--data <file.json|csv>] [--subreport-data <name>=<file>]...
                 [--param <name>=<value>]... [--culture <name>] [--now <date-time>]
                 [--fonts <folder>]... [--out <file>] [--format text|json]
      Renders a report with file data and writes its Page Model (the positioned
      layout, JSON) to --out or to standard output.
      --data     rows of the main report: a JSON array of objects or a CSV file
                 with a header line; properties and columns are named
                 alias.field, as in <Data>, e.g.
                 [{ ""inv.No"": 17, ""inv.Date"": ""2026-01-31"", ""inv.Paid"": true }]
                 Values in invariant notation: 1234.5, 2026-01-31,
                 2026-01-31T08:30:00, 08:30:00, true/false; JSON null for null.
                 Default: <name>.data.json or <name>.data.csv next to
                 <name>.report.xml
      --subreport-data  rows of a subreport by its name; default:
                 <name>.<subreport>.json or .csv next to the report
      --param    a parameter value, invariant format (12.5, 2026-01-31)
      --now      print date and time, e.g. 2026-11-24T09:00:00; default: now
      --culture  default: the report's culture, else de-DE
      --format   of the diagnostics; the Page Model is always JSON
      Diagnostics go to standard output with --out, else to standard error.
  sr schema [report|diagnostics]
      Prints the report XSD (default) or the JSON schema of --format json output.
  sr functions [<name>...] [--format text|json]
      Lists the formula language: functions with signatures and examples, special
      fields, operators and syntax. With names, only those functions.
  sr reference [--out <file>]
      Prints the reference (Markdown): this command line, every element and
      attribute of the report XSD, the formula language and the diagnostic codes.
  sr --version
  sr --help

Exit codes: 0 ok, 1 report errors, 2 usage error, 3 internal error.
";

        // ------------------------------------------------------------------ validate

        private static int Validate(string[] args, TextWriter output, TextWriter error)
        {
            var files = new List<string>();
            var fonts = new List<string>();
            string format = "text";
            string culture = DefaultCulture;
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--format":
                        format = Value(args, ref i);
                        if (format != "text" && format != "json") throw new UsageException("--format must be text or json.");
                        break;
                    case "--culture":
                        culture = Value(args, ref i);
                        break;
                    case "--fonts":
                        fonts.Add(Value(args, ref i));
                        break;
                    case "--help":
                        output.Write(Usage);
                        return ExitOk;
                    default:
                        if (args[i].StartsWith("--", StringComparison.Ordinal)) throw new UsageException("Unknown option '" + args[i] + "' for validate.");
                        files.Add(args[i]);
                        break;
                }
            }
            if (files.Count == 0) throw new UsageException("sr validate needs at least one report file.");

            if (!ReportReader.IsKnownCulture(culture)) throw new UsageException("Unknown culture '" + culture + "'. Use a culture name such as de-DE or en-US.");
            CultureInfo cultureInfo = CultureInfo.GetCultureInfo(culture);

            if (fonts.Count == 0) fonts.Add(Environment.GetFolderPath(Environment.SpecialFolder.Fonts));
            foreach (string folder in fonts)
                if (!Directory.Exists(folder)) throw new UsageException("Font folder not found: " + folder);

            var processor = new ReportProcessor(new ProcessorOptions(fonts));
            var diagnostics = new List<Diagnostic>();
            foreach (string file in files)
                diagnostics.AddRange(processor.Validate(file, cultureInfo).Diagnostics);

            if (format == "json") WriteJson(output, "validate", files.Count, diagnostics);
            else WriteText(output, files.Count, diagnostics);
            return diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error) ? ExitReportErrors : ExitOk;
        }

        private static string Value(string[] args, ref int i)
        {
            if (i + 1 >= args.Length) throw new UsageException(args[i] + " needs a value.");
            return args[++i];
        }

        private static void WriteText(TextWriter output, int files, List<Diagnostic> diagnostics)
        {
            foreach (Diagnostic d in diagnostics) output.WriteLine(d.ToString());
            int errors = diagnostics.Count(d => d.Severity == DiagnosticSeverity.Error);
            int warnings = diagnostics.Count(d => d.Severity == DiagnosticSeverity.Warning);
            output.WriteLine(Plural(files, "file") + ": " + Plural(errors, "error") + ", " + Plural(warnings, "warning") + ".");
        }

        private static string Plural(int n, string word) => n.ToString(CultureInfo.InvariantCulture) + " " + word + (n == 1 ? "" : "s");

        /// <summary>The C2 format; its JSON schema is printed by <c>sr schema diagnostics</c>.</summary>
        internal static void WriteJson(TextWriter output, string command, int files, IReadOnlyList<Diagnostic> diagnostics)
        {
            var buffer = new MemoryStream();
            var options = new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
            using (var json = new Utf8JsonWriter(buffer, options))
            {
                json.WriteStartObject();
                json.WriteNumber("version", 1);
                json.WriteString("command", command);
                json.WriteStartArray("diagnostics");
                foreach (Diagnostic d in diagnostics)
                {
                    json.WriteStartObject();
                    json.WriteString("code", d.Code);
                    json.WriteString("severity", d.Severity.ToString().ToLowerInvariant());
                    json.WriteString("file", d.Location.File);
                    json.WriteNumber("line", d.Location.Line);
                    json.WriteNumber("column", d.Location.Column);
                    json.WriteString("message", d.Message);
                    json.WriteString("suggestion", d.Suggestion);
                    json.WriteEndObject();
                }
                json.WriteEndArray();
                json.WriteStartObject("summary");
                json.WriteNumber("files", files);
                json.WriteNumber("errors", diagnostics.Count(d => d.Severity == DiagnosticSeverity.Error));
                json.WriteNumber("warnings", diagnostics.Count(d => d.Severity == DiagnosticSeverity.Warning));
                json.WriteEndObject();
                json.WriteEndObject();
            }
            output.WriteLine(Encoding.UTF8.GetString(buffer.ToArray()));
        }

        // ------------------------------------------------------------------ dump-layout

        private static readonly string[] NowFormats = { "yyyy-MM-dd", "yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss" };

        private static int DumpLayout(string[] args, TextWriter output, TextWriter error)
        {
            string? report = null, data = null, outFile = null, nowText = null;
            string format = "text";
            string culture = DefaultCulture;
            var fonts = new List<string>();
            var parameters = new List<KeyValuePair<string, string>>();
            var subreportData = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--data": data = Value(args, ref i); break;
                    case "--subreport-data":
                        {
                            KeyValuePair<string, string> pair = Pair(args, ref i);
                            subreportData[pair.Key] = pair.Value;
                            break;
                        }
                    case "--param": parameters.Add(Pair(args, ref i)); break;
                    case "--culture": culture = Value(args, ref i); break;
                    case "--now": nowText = Value(args, ref i); break;
                    case "--fonts": fonts.Add(Value(args, ref i)); break;
                    case "--out": outFile = Value(args, ref i); break;
                    case "--format":
                        format = Value(args, ref i);
                        if (format != "text" && format != "json") throw new UsageException("--format must be text or json.");
                        break;
                    case "--help":
                        output.Write(Usage);
                        return ExitOk;
                    default:
                        if (args[i].StartsWith("--", StringComparison.Ordinal)) throw new UsageException("Unknown option '" + args[i] + "' for dump-layout.");
                        if (report != null) throw new UsageException("sr dump-layout takes one report file.");
                        report = args[i];
                        break;
                }
            }
            if (report == null) throw new UsageException("sr dump-layout needs a report file.");
            if (!ReportReader.IsKnownCulture(culture)) throw new UsageException("Unknown culture '" + culture + "'. Use a culture name such as de-DE or en-US.");
            DateTime now = DateTime.Now;
            if (nowText != null && !DateTime.TryParseExact(nowText, NowFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out now))
                throw new UsageException("--now must be a date or date-time such as 2026-11-24 or 2026-11-24T09:00:00, not '" + nowText + "'.");
            if (fonts.Count == 0) fonts.Add(Environment.GetFolderPath(Environment.SpecialFolder.Fonts));
            foreach (string folder in fonts)
                if (!Directory.Exists(folder)) throw new UsageException("Font folder not found: " + folder);
            if (data != null && !File.Exists(data)) throw new UsageException("Data file not found: " + data);
            foreach (KeyValuePair<string, string> file in subreportData)
                if (!File.Exists(file.Value)) throw new UsageException("Data file not found: " + file.Value);

            TextWriter diagnosticsOut = outFile != null ? output : error;
            var diagnostics = new List<Diagnostic>();
            var processor = new ReportProcessor(new ProcessorOptions(fonts));
            RenderResult? result = null;
            try
            {
                ReportDefinition definition = processor.Load(report, out IReadOnlyList<Diagnostic> warnings);
                diagnostics.AddRange(warnings);

                List<string> subreports = definition.Sections.SelectMany(s => s.Elements.OfType<SubreportElement>())
                    .Select(e => e.Name).Where(n => n != null).Select(n => n!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                foreach (string name in subreportData.Keys)
                    if (!subreports.Contains(name, StringComparer.OrdinalIgnoreCase))
                        throw new UsageException("The report has no subreport '" + name + "'" + (subreports.Count == 0 ? "." : "; its subreports are: " + string.Join(", ", subreports) + "."));

                string stem = Stem(report);
                var request = new RenderRequest(CultureInfo.GetCultureInfo(culture), now);
                foreach (KeyValuePair<string, string> p in parameters) request.Parameters[p.Key] = p.Value;
                foreach (string name in subreports)
                {
                    string? file = subreportData.TryGetValue(name, out string? given) ? given : DataFile(stem, name);
                    request.SubreportProviders[name] = file != null ? new InMemoryDataProvider(ReadRows(file)) : new NoDataProvider(name);
                }
                string? mainFile = data ?? DataFile(stem, "data");
                IDataProvider main = mainFile != null ? new InMemoryDataProvider(ReadRows(mainFile)) : new NoDataProvider(null);
                result = processor.Render(definition, request, main, CancellationToken.None);
                diagnostics.AddRange(result.Diagnostics);
            }
            catch (ReportException ex)
            {
                diagnostics.AddRange(ex.Diagnostics);
            }

            bool failed = result?.PageModel == null || diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);
            if (!failed)
            {
                string json = PageModelJsonWriter.Write(result!.PageModel!);
                if (outFile != null)
                {
                    try
                    {
                        File.WriteAllText(outFile, json, new UTF8Encoding(false));
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is ArgumentException)
                    {
                        diagnostics.Add(new Diagnostic(DiagnosticCodes.OutputNotWritable, DiagnosticSeverity.Error, "Cannot write " + outFile + ": " + ex.Message, SourceLocation.None));
                        failed = true;
                    }
                }
                else
                {
                    output.Write(json);
                }
            }

            if (format == "json") WriteJson(diagnosticsOut, "dump-layout", 1, diagnostics);
            else if (diagnostics.Count > 0 || outFile != null) WriteText(diagnosticsOut, 1, diagnostics);
            return failed ? ExitReportErrors : ExitOk;
        }

        private static KeyValuePair<string, string> Pair(string[] args, ref int i)
        {
            string option = args[i];
            string value = Value(args, ref i);
            int eq = value.IndexOf('=');
            if (eq <= 0) throw new UsageException(option + " needs name=value, not '" + value + "'.");
            return new KeyValuePair<string, string>(value.Substring(0, eq), value.Substring(eq + 1));
        }

        /// <summary>The report's path without <c>.report.xml</c> (or its extension): the start of its data files' names.</summary>
        private static string Stem(string report)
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

        private static RowSource ReadRows(string file)
        {
            string text = File.ReadAllText(file);
            return file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) ? RowSource.FromCsv(text) : RowSource.FromJson(text);
        }

        /// <summary>No data file for a report that reads data (SR3004); a report without fields prints its sections once.</summary>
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
                    ? "The report reads data, but there is no data file. Pass --data, or put <name>.data.json or <name>.data.csv next to the report."
                    : "Subreport '" + _subreport + "' reads data, but there is no data file. Pass --subreport-data " + _subreport + "=<file>, or put <name>." + _subreport + ".json next to the report.";
                throw new ReportException(new[] { new Diagnostic(DiagnosticCodes.NoDataSource, DiagnosticSeverity.Error, message, SourceLocation.None) });
            }
        }

        // ------------------------------------------------------------------ functions

        private static int Functions(string[] args, TextWriter output)
        {
            string format = "text";
            var names = new List<string>();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--format")
                {
                    format = Value(args, ref i);
                    if (format != "text" && format != "json") throw new UsageException("--format must be text or json.");
                }
                else if (args[i].StartsWith("--", StringComparison.Ordinal)) throw new UsageException("Unknown option '" + args[i] + "' for functions.");
                else names.Add(args[i]);
            }

            var functions = FormulaLanguage.Functions.ToList();
            if (names.Count > 0)
            {
                functions = functions.Where(f => names.Any(n => string.Equals(n, f.Name, StringComparison.OrdinalIgnoreCase)
                    || f.Aliases.Any(a => string.Equals(n, a, StringComparison.OrdinalIgnoreCase)))).ToList();
                if (functions.Count == 0) throw new UsageException("No function named " + string.Join(", ", names) + ". Run sr functions for the list.");
            }

            if (format == "json")
            {
                WriteFunctionsJson(output, functions, names.Count == 0);
                return ExitOk;
            }

            foreach (IGrouping<string, FunctionInfo> category in functions.GroupBy(f => f.Category))
            {
                output.WriteLine("== " + category.Key);
                foreach (FunctionInfo f in category)
                {
                    output.WriteLine();
                    output.WriteLine(f.Name + (f.Aliases.Count > 0 ? " (also " + string.Join(", ", f.Aliases) + ")" : ""));
                    foreach (string signature in f.Signatures) output.WriteLine("  " + signature);
                    output.WriteLine("  " + f.Description);
                    output.WriteLine("  Example: " + f.Example);
                }
                output.WriteLine();
            }
            if (names.Count == 0)
            {
                WriteItems(output, "Special fields", FormulaLanguage.SpecialFields);
                WriteItems(output, "Operators, tightest binding first", FormulaLanguage.Operators);
                WriteItems(output, "Syntax", FormulaLanguage.Syntax);
            }
            return ExitOk;
        }

        private static void WriteItems(TextWriter output, string title, IReadOnlyList<LanguageItem> items)
        {
            output.WriteLine("== " + title);
            output.WriteLine();
            foreach (LanguageItem item in items)
            {
                output.WriteLine(item.Name);
                output.WriteLine("  " + item.Description);
            }
            output.WriteLine();
        }

        private static void WriteFunctionsJson(TextWriter output, IReadOnlyList<FunctionInfo> functions, bool everything)
        {
            var buffer = new MemoryStream();
            var options = new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
            using (var json = new Utf8JsonWriter(buffer, options))
            {
                json.WriteStartObject();
                json.WriteNumber("version", 1);
                json.WriteStartArray("functions");
                foreach (FunctionInfo f in functions)
                {
                    json.WriteStartObject();
                    json.WriteString("name", f.Name);
                    json.WriteStartArray("aliases");
                    foreach (string a in f.Aliases) json.WriteStringValue(a);
                    json.WriteEndArray();
                    json.WriteString("category", f.Category);
                    json.WriteStartArray("signatures");
                    foreach (string sig in f.Signatures) json.WriteStringValue(sig);
                    json.WriteEndArray();
                    json.WriteString("description", f.Description);
                    json.WriteString("example", f.Example);
                    json.WriteEndObject();
                }
                json.WriteEndArray();
                if (everything)
                {
                    WriteItemsJson(json, "specialFields", FormulaLanguage.SpecialFields);
                    WriteItemsJson(json, "operators", FormulaLanguage.Operators);
                    WriteItemsJson(json, "syntax", FormulaLanguage.Syntax);
                }
                json.WriteEndObject();
            }
            output.WriteLine(Encoding.UTF8.GetString(buffer.ToArray()));
        }

        private static void WriteItemsJson(Utf8JsonWriter json, string name, IReadOnlyList<LanguageItem> items)
        {
            json.WriteStartArray(name);
            foreach (LanguageItem item in items)
            {
                json.WriteStartObject();
                json.WriteString("name", item.Name);
                json.WriteString("description", item.Description);
                json.WriteEndObject();
            }
            json.WriteEndArray();
        }

        // ------------------------------------------------------------------ reference

        private static int Reference(string[] args, TextWriter output, TextWriter error)
        {
            string? outFile = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--out") outFile = Value(args, ref i);
                else throw new UsageException("Unknown argument '" + args[i] + "' for reference.");
            }
            string text = ReferenceDocument.Build();
            if (outFile == null)
            {
                output.Write(text);
                return ExitOk;
            }
            try
            {
                ReferenceDocument.WriteFile(outFile, text);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is ArgumentException)
            {
                error.WriteLine("Cannot write " + outFile + ": " + ex.Message);
                return ExitReportErrors;
            }
            return ExitOk;
        }

        // ------------------------------------------------------------------ schema

        private static int Schema(string[] args, TextWriter output, TextWriter error)
        {
            string which = args.Length == 0 ? "report" : args[0];
            if (args.Length > 1) throw new UsageException("sr schema takes at most one argument: report or diagnostics.");
            switch (which)
            {
                case "report":
                    output.Write(ReportSchema.Text);
                    return ExitOk;
                case "diagnostics":
                    output.Write(DiagnosticsSchema);
                    return ExitOk;
                default:
                    throw new UsageException("Unknown schema '" + which + "': use report or diagnostics.");
            }
        }

        internal static string DiagnosticsSchema
        {
            get
            {
                using (Stream stream = typeof(Program).Assembly.GetManifestResourceStream("SimpleReports.Cli.diagnostics.schema.json")!)
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                    return reader.ReadToEnd();
            }
        }

        private sealed class UsageException : Exception
        {
            public UsageException(string message) : base(message) { }
        }
    }
}
