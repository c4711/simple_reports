using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Expressions;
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

        private const string Usage =
@"sr - the SimpleReports command line

Usage:
  sr validate <report.xml>... [--format text|json] [--culture <name>] [--fonts <folder>]...
      Checks reports without data: schema, names and references, layout rules,
      every formula, fonts, and features this engine version cannot render yet.
      --culture  culture for formula checks; default: the report's culture, else de-DE
      --fonts    font folder, searched in order; default: the Windows fonts folder
  sr schema [report|diagnostics]
      Prints the report XSD (default) or the JSON schema of --format json output.
  sr functions [<name>...] [--format text|json]
      Lists the formula language: functions with signatures and examples, special
      fields, operators and syntax. With names, only those functions.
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
