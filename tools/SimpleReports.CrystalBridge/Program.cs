using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using CrystalDecisions.Shared;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Processing;
using ReportDocument = CrystalDecisions.CrystalReports.Engine.ReportDocument;

namespace SimpleReports.CrystalBridge
{
    /// <summary>
    /// The Crystal side of the migration (spec §8, architecture §13.2). Needs the SAP Crystal runtime 13.0.39; dev PC only.
    /// Exit codes: 0 ok, 1 errors, 2 usage error.
    /// </summary>
    internal static class Program
    {
        private const string Usage = @"CrystalBridge: converts, renders and measures Crystal reports (dev PC only; output belongs into local/)

  CrystalBridge inventory [<folder>] [--out <folder>] [--list <file>]
      Counts the Crystal features the reports use: <out>/inventory.tsv. Keeps the dumps in <out>/dump.

  CrystalBridge extract <report.rpt | folder> --out <folder> [--list <file>] [--culture de-DE]
                        [--server <name> --database <name>] [--no-sql] [--no-pictures] [--dump <folder>]
      Writes <name>.report.xml, its pictures and <name>.conversion.json; a folder also gets summary.tsv.
      With a database the log warns about sort keys that are not unique (spec Q38), and a run without records sets
      suppressIfNoRecords where Crystal prints nothing (AD46).
      --no-sql: do not ask Crystal for its SQL (which connects to the report's own data source) for unenforced links.

  CrystalBridge render <report.rpt> --out <file.pdf> (--database <name> [--server <name>] | --data <file.tables.json>)
                       [--select <formula>] [--param name=value]... [--replace table=table]... [--culture de-DE]
      Prints through Crystal's print path to ""Microsoft Print to PDF"" (AD27), with every table redirected to the
      database, or with a snapshot bound by SetDataSource. When Crystal prints nothing (""Suppress Printing If No
      Records""), it writes <out without .pdf>.empty.json instead: crystal.empty.json for crystal.pdf.

  CrystalBridge export-data <report.rpt> --server <name> --database <name> --out <folder>
                            [--report <name.report.xml>] [--max-rows 100000]
      Writes <name>.tables.json for render --data. With the converted report also the joined rows for sr render:
      <name>.data.json and <name>.<subreport>.json.

  CrystalBridge eval-formulas <file.cases.json | folder> [--write] [--run <name>]... [--template <blank.rpt>]
      Lets Crystal evaluate the cases of the conformance suite and compares them with the file; --write stores
      Crystal's texts as expected. record.json lies next to the case files.

Defaults come from local/crystalbridge.json in the repository: corpus, out, template, server, database.
";

        [STAThread]
        private static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            try
            {
                if (args.Length == 0 || args[0] == "--help" || args[0] == "-h")
                {
                    Console.Write(Usage);
                    return args.Length == 0 ? 2 : 0;
                }
                var options = new Options(args.Skip(1));
                switch (args[0])
                {
                    case "inventory": return RunInventory(options);
                    case "extract": return RunExtract(options);
                    case "render": return RunRender(options);
                    case "export-data": return RunExportData(options);
                    case "eval-formulas": return RunEvalFormulas(options);
                    case "eval-run": return RunEvalWorker(options);
                    default: throw new UsageException("Unknown command '" + args[0] + "'.");
                }
            }
            catch (UsageException ex)
            {
                Console.Error.WriteLine(ex.Message + " Run CrystalBridge --help.");
                return 2;
            }
            catch (BridgeException ex)
            {
                Console.Error.WriteLine("error: " + ex.Message);
                return 1;
            }
            catch (ReportException ex)
            {
                foreach (Diagnostic d in ex.Diagnostics) Console.Error.WriteLine(d);
                return 1;
            }
        }

        // ------------------------------------------------------------------ inventory

        private static int RunInventory(Options o)
        {
            string root = o.Argument() ?? o.Setting("corpus") ?? throw new UsageException("inventory needs a folder (or corpus in local/crystalbridge.json).");
            string output = o.Value("--out") ?? o.Setting("out") ?? throw new UsageException("inventory needs --out.");
            string? list = o.Value("--list");
            o.Done();
            output = Path.Combine(output, "inventory");
            var inventory = new Inventory();
            int errors = 0;
            foreach (string rpt in Reports(root, list))
            {
                string name = Path.GetFileNameWithoutExtension(rpt), dump = Path.Combine(output, "dump", FolderName(root, rpt));
                try
                {
                    CrystalDump.Write(rpt, dump, sql: false);
                    inventory.Add(ReportDump.Load(dump, name), FolderName(root, rpt));
                }
                catch (Exception ex)
                {
                    errors++;
                    Console.Error.WriteLine(name + ": " + CrystalReport.FirstLine(ex.Message));
                }
            }
            string file = Path.Combine(output, "inventory.tsv");
            Directory.CreateDirectory(output);
            File.WriteAllText(file, inventory.ToText(), new UTF8Encoding(false));
            Console.WriteLine(inventory.Reports + " reports, " + errors + " errors: " + file);
            return errors == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------------ extract

        private static int RunExtract(Options o)
        {
            string source = o.Argument() ?? o.Setting("corpus") ?? throw new UsageException("extract needs a report or a folder.");
            string output = o.Value("--out") ?? throw new UsageException("extract needs --out.");
            string? list = o.Value("--list"), dumps = o.Value("--dump");
            CultureInfo culture = Culture(o.Value("--culture") ?? "de-DE");
            string? server = o.Value("--server"), database = o.Value("--database");
            bool sql = !o.Flag("--no-sql"), pictures = !o.Flag("--no-pictures");
            o.Done();
            if (database != null) server ??= o.Setting("server") ?? throw new UsageException("--database needs --server.");
            Database? keys = database == null ? null : new Database(server!, database);

            bool batch = Directory.Exists(source);
            if (!batch && !File.Exists(source)) throw new BridgeException("Not found: " + source);
            Directory.CreateDirectory(output);
            var processor = new ReportProcessor(new ProcessorOptions(new[] { Environment.GetFolderPath(Environment.SpecialFolder.Fonts) }));
            var summary = new StringBuilder("report\tresult\tunsupported\tuntranslated\tapproximated\twarnings\n");
            var items = new SortedDictionary<string, int>(StringComparer.Ordinal);
            int valid = 0, untranslated = 0, failed = 0;
            foreach (string rpt in batch ? Reports(source, list) : new[] { source })
            {
                string name = Path.GetFileNameWithoutExtension(rpt);
                string relative = batch ? FolderName(source, rpt) : name;
                string target = Path.Combine(output, Path.GetDirectoryName(relative) ?? "");
                string dumpFolder = Path.Combine(dumps ?? Path.Combine(output, "dump"), relative);
                try
                {
                    Directory.CreateDirectory(target);
                    CrystalDump.Write(rpt, dumpFolder, sql, server, database);
                    ReportDump dump = ReportDump.Load(dumpFolder, name);
                    var options = new ConversionOptions { Keys = keys, ExpectSql = sql };
                    if (database != null) options.PrintsWithoutRecords = CrystalReport.PrintsWithoutRecords(rpt, null, database);
                    if (pictures)
                        foreach (KeyValuePair<string, string> p in PictureExport.Write(rpt, dump, target, name)) options.Pictures.Add(p);
                    Conversion conversion = Converter.Convert(dump, name, options);
                    bool ok = ConversionCheck.Write(conversion, Path.Combine(target, name + ".report.xml"), processor, culture);
                    File.WriteAllText(Path.Combine(target, name + ".conversion.json"), conversion.Log.ToJson(name), new UTF8Encoding(false));

                    bool onlyUntranslated = conversion.Log.Validation.Where(d => d.Severity == DiagnosticSeverity.Error).All(d => d.Code == DiagnosticCodes.UntranslatedFormula);
                    string result = ok ? "valid" : onlyUntranslated ? "untranslated formulas" : "invalid";
                    if (ok) valid++;
                    else if (onlyUntranslated) untranslated++;
                    else failed++;
                    int Count(LogLevel level) => conversion.Log.Items.Count(i => i.Level == level);
                    summary.Append(relative).Append('\t').Append(result).Append('\t').Append(Count(LogLevel.Unsupported)).Append('\t').Append(Count(LogLevel.Untranslated))
                        .Append('\t').Append(Count(LogLevel.Approximated)).Append('\t').Append(Count(LogLevel.Warning)).Append('\n');
                    foreach (string item in conversion.Log.Items.Select(i => i.Level.ToString().ToLowerInvariant() + "\t" + i.Item).Distinct())
                        items[item] = items.TryGetValue(item, out int n) ? n + 1 : 1;
                    if (!batch)
                    {
                        Console.WriteLine(name + ": " + result);
                        foreach (LogItem i in conversion.Log.Items) Console.WriteLine("  " + i.Level.ToString().ToLowerInvariant() + "  " + i.Where + ": " + i.Item + (i.Detail.Length > 0 ? " (" + CrystalReport.FirstLine(i.Detail) + ")" : ""));
                    }
                }
                catch (Exception ex) when (batch && !(ex is BridgeException))
                {
                    failed++;
                    summary.Append(relative).Append("\tfailed: ").Append(CrystalReport.FirstLine(ex.Message).Replace('\t', ' ')).Append("\t\t\t\t\n");
                    Console.Error.WriteLine(name + ": " + ex);
                }
            }
            if (batch)
            {
                summary.Append("\nlevel\titem\treports\n");
                foreach (KeyValuePair<string, int> i in items) summary.Append(i.Key).Append('\t').Append(i.Value).Append('\n');
                File.WriteAllText(Path.Combine(output, "summary.tsv"), summary.ToString(), new UTF8Encoding(false));
                Console.WriteLine((valid + untranslated + failed) + " reports: " + valid + " valid, " + untranslated + " with untranslated formulas, " + failed + " failed");
                foreach (KeyValuePair<string, int> i in items) Console.WriteLine("  " + i.Value.ToString().PadLeft(4) + "  " + i.Key.Replace("\t", ": "));
            }
            return failed == 0 ? 0 : 1;
        }

        /// <summary>The reports below a folder, all or those named in the list file (one file name per line).</summary>
        private static IEnumerable<string> Reports(string root, string? list)
        {
            if (!Directory.Exists(root)) throw new BridgeException("Folder not found: " + root);
            IEnumerable<string> files = Directory.GetFiles(root, "*.rpt", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase);
            if (list == null) return files;
            if (!File.Exists(list)) throw new BridgeException("List not found: " + list);
            var names = new HashSet<string>(File.ReadAllLines(list, Encoding.UTF8).Select(l => Path.GetFileNameWithoutExtension(l.Trim())).Where(l => l.Length > 0), StringComparer.OrdinalIgnoreCase);
            List<string> found = files.Where(f => names.Remove(Path.GetFileNameWithoutExtension(f))).ToList();
            foreach (string missing in names) Console.Error.WriteLine("not found: " + missing);
            return found;
        }

        private static string FolderName(string root, string rpt)
        {
            string relative = Path.GetFullPath(rpt).Substring(Path.GetFullPath(root).TrimEnd('\\', '/').Length + 1);
            return relative.Substring(0, relative.Length - ".rpt".Length).TrimEnd();
        }

        // ------------------------------------------------------------------ render, export-data

        private static int RunRender(Options o)
        {
            string rpt = o.Argument() ?? throw new UsageException("render needs a report.");
            string pdf = o.Value("--out") ?? throw new UsageException("render needs --out.");
            string? database = o.Value("--database"), server = o.Value("--server"), data = o.Value("--data"), select = o.Value("--select");
            List<KeyValuePair<string, string>> parameters = o.Pairs("--param"), replacements = o.Pairs("--replace");
            CultureInfo culture = Culture(o.Value("--culture") ?? "de-DE");
            o.Done();
            if ((database == null) == (data == null)) throw new UsageException("render needs either --database or --data.");
            Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = culture;
            if (!File.Exists(rpt)) throw new BridgeException("Report not found: " + rpt);

            var watch = Stopwatch.StartNew();
            var doc = new ReportDocument();
            try
            {
                doc.Load(Path.GetFullPath(rpt), OpenReportMethod.OpenReportByTempCopy);
                // first: the redirect looks every table up, also one that only the replacement makes exist
                foreach (KeyValuePair<string, string> r in replacements) CrystalReport.ReplaceTable(doc, r.Key, r.Value);
                if (data != null) CrystalReport.Bind(doc, TableSnapshot.Read(File.ReadAllText(data, Encoding.UTF8)));
                else CrystalReport.Redirect(doc, server, database!);
                if (select != null) doc.RecordSelectionFormula = select;
                CrystalReport.SetParameters(doc, parameters);
                int pages = CrystalReport.Print(doc, pdf);
                if (pages == 0)
                {
                    // AD46: "Suppress Printing If No Records": the empty run is compared as 0 pages (sr diff).
                    string empty = Path.ChangeExtension(Path.GetFullPath(pdf), null) + ".empty.json";
                    File.WriteAllText(empty, "{ \"pages\": 0 }" + Environment.NewLine, new UTF8Encoding(false));
                    Console.WriteLine(empty + ": Crystal printed nothing");
                    return 0;
                }
                string old = Path.ChangeExtension(Path.GetFullPath(pdf), null) + ".empty.json";
                if (File.Exists(old)) File.Delete(old);
                Console.WriteLine(pdf + ": " + pages + " pages, " + watch.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s");
                return 0;
            }
            catch (Exception ex) when (ex.GetType().Namespace?.StartsWith("CrystalDecisions", StringComparison.Ordinal) == true || ex is System.Runtime.InteropServices.COMException)
            {
                throw new BridgeException("Crystal: " + CrystalReport.OneLine(ex.Message));
            }
            finally
            {
                CrystalDump.Close(doc);
            }
        }

        private static int RunExportData(Options o)
        {
            string rpt = o.Argument() ?? throw new UsageException("export-data needs a report.");
            string output = o.Value("--out") ?? throw new UsageException("export-data needs --out.");
            string database = o.Value("--database") ?? o.Setting("database") ?? throw new UsageException("export-data needs --database.");
            string server = o.Value("--server") ?? o.Setting("server") ?? throw new UsageException("export-data needs --server.");
            string? report = o.Value("--report");
            string rows = o.Value("--max-rows") ?? "100000";
            o.Done();
            if (!int.TryParse(rows, NumberStyles.None, CultureInfo.InvariantCulture, out int maxRows) || maxRows == 0 || maxRows == int.MaxValue) throw new UsageException("--max-rows must be a number.");

            string name = Path.GetFileNameWithoutExtension(rpt), dumpFolder = Path.Combine(Path.GetTempPath(), "crystalbridge_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(output);
            var source = new Database(server, database);
            try
            {
                CrystalDump.Write(rpt, dumpFolder, sql: false);
                ReportDump dump = ReportDump.Load(dumpFolder, name);
                string file = Path.Combine(output, name + ".tables.json");
                File.WriteAllText(file, TableSnapshot.Write(dump.Parts.Where(p => p.Database.All("Table").Any()).Select(p =>
                    new KeyValuePair<string, System.Data.DataSet>(p.Id == "main" ? TableSnapshot.Main : p.Name, source.Snapshot(p, maxRows)))), new UTF8Encoding(false));
                Console.WriteLine(file);
            }
            finally
            {
                if (Directory.Exists(dumpFolder)) Directory.Delete(dumpFolder, recursive: true);
            }
            if (report != null)
            {
                var processor = new ReportProcessor(new ProcessorOptions(new[] { Environment.GetFolderPath(Environment.SpecialFolder.Fonts) }));
                foreach (string file in source.WriteRows(processor.Load(report), output, name, maxRows)) Console.WriteLine(file);
            }
            return 0;
        }

        // ------------------------------------------------------------------ eval-formulas

        private static int RunEvalFormulas(Options o)
        {
            string source = o.Argument() ?? throw new UsageException("eval-formulas needs a case file or a folder.");
            string template = o.Value("--template") ?? o.Setting("template") ?? FindTemplate();
            List<string> runs = o.Values("--run");
            bool write = o.Flag("--write");
            o.Done();
            if (write && runs.Count > 0) throw new UsageException("--write needs all runs of a file; leave --run away.");
            string[] files = Directory.Exists(source) ? Directory.GetFiles(source, "*.cases.json").OrderBy(f => f, StringComparer.Ordinal).ToArray() : new[] { source };
            int differences = 0, total = 0, skipped = 0;
            foreach (string file in files)
            {
                if (!File.Exists(file)) throw new BridgeException("Not found: " + file);
                string record = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file))!, "record.json");
                ConformanceFile cases = ConformanceFile.Parse(File.ReadAllText(file, Encoding.UTF8));
                var byCase = cases.Cases.ToDictionary(c => c.Id, c => new Dictionary<string, string>(StringComparer.Ordinal));
                foreach (string run in cases.Runs.Where(r => runs.Count == 0 || runs.Contains(r)))
                    foreach (KeyValuePair<string, string> result in Worker(template, record, file, run))
                    {
                        byCase[result.Key][run] = result.Value;
                        total++;
                        if (cases.IsSkipped(result.Key, run))
                        {
                            skipped++;
                            continue;
                        }
                        if (cases.Matches(result.Key, run, result.Value)) continue;
                        differences++;
                        Console.WriteLine(Path.GetFileName(file) + " " + result.Key + " [" + run + "]: file '" + (cases.Expected(result.Key, run) ?? "(none)") + "', Crystal '" + result.Value + "'");
                    }
                if (!write) continue;
                // a skipped run keeps its text: it does not apply to the case
                foreach (ConformanceCase c in cases.Cases)
                {
                    foreach (string run in cases.Runs)
                        if (cases.IsSkipped(c.Id, run) && cases.Expected(c.Id, run) != null) byCase[c.Id][run] = cases.Expected(c.Id, run)!;
                    if (cases.Runs.Any(r => !cases.IsSkipped(c.Id, r) && !cases.Matches(c.Id, r, byCase[c.Id][r]))) cases.SetExpected(c.Id, byCase[c.Id]);
                }
                File.WriteAllText(file, cases.ToJson(), new UTF8Encoding(false));
            }
            Console.WriteLine(total + " results (" + skipped + " skipped), " + differences + " differences" + (write ? ", written" : ""));
            return differences == 0 || write ? 0 : 1;
        }

        private static Dictionary<string, string> Worker(string template, string record, string cases, string run)
        {
            string result = Path.Combine(Path.GetTempPath(), "crystalbridge_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var start = new ProcessStartInfo(typeof(Program).Assembly.Location,
                    "eval-run \"" + cases + "\" --template \"" + template + "\" --record \"" + record + "\" --run " + run + " --out \"" + result + "\"") { UseShellExecute = false };
                using (Process process = Process.Start(start)!)
                {
                    process.WaitForExit();
                    if (process.ExitCode != 0 || !File.Exists(result)) throw new BridgeException("Evaluating " + Path.GetFileName(cases) + " [" + run + "] failed.");
                }
                return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(result, Encoding.UTF8))!;
            }
            finally
            {
                if (File.Exists(result)) File.Delete(result);
            }
        }

        private static int RunEvalWorker(Options o)
        {
            ConformanceFile cases = ConformanceFile.Parse(File.ReadAllText(o.Argument()!, Encoding.UTF8));
            ConformanceRecord record = ConformanceRecord.Parse(File.ReadAllText(o.Value("--record")!, Encoding.UTF8));
            string run = o.Value("--run")!, output = o.Value("--out")!, template = o.Value("--template")!;
            if (!record.Runs.TryGetValue(run, out ConformanceRun? settings)) throw new UsageException("record.json has no run '" + run + "'.");
            string work = output + ".work";
            try
            {
                Dictionary<string, string> results = new FormulaEvaluator(template, record, settings, cases.Cases, work).Evaluate();
                File.WriteAllText(output, JsonSerializer.Serialize(results), new UTF8Encoding(false));
            }
            finally
            {
                if (Directory.Exists(work)) Directory.Delete(work, recursive: true);
            }
            return 0;
        }

        /// <summary>SAP's blank item template (K2): German first, as the results of the suite.</summary>
        private static string FindTemplate()
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"SAP BusinessObjects\Common7\IDE\ItemTemplates\CSharp\Reporting");
            foreach (string language in new[] { "1031", "1033" })
            {
                string file = Path.Combine(root, language, @"CrystalReport\CrystalReport.rpt");
                if (File.Exists(file)) return file;
            }
            throw new BridgeException("SAP's blank report template was not found; pass --template.");
        }

        private static CultureInfo Culture(string name)
        {
            if (!ReportReader.IsKnownCulture(name)) throw new UsageException("Unknown culture '" + name + "'.");
            return CultureInfo.GetCultureInfo(name);
        }
    }

    internal sealed class UsageException : Exception
    {
        public UsageException(string message) : base(message)
        {
        }
    }

    /// <summary>Command line options; what is left over in <see cref="Done"/> is an error.</summary>
    internal sealed class Options
    {
        private static readonly HashSet<string> Flags = new HashSet<string> { "--no-sql", "--no-pictures", "--write" };
        private readonly List<string> _arguments = new List<string>();
        private readonly List<KeyValuePair<string, string>> _options = new List<KeyValuePair<string, string>>();
        private Dictionary<string, string>? _settings;

        public Options(IEnumerable<string> args)
        {
            string[] a = args.ToArray();
            for (int i = 0; i < a.Length; i++)
            {
                if (!a[i].StartsWith("--", StringComparison.Ordinal)) _arguments.Add(a[i]);
                else if (Flags.Contains(a[i])) _options.Add(new KeyValuePair<string, string>(a[i], ""));
                else if (i + 1 < a.Length) _options.Add(new KeyValuePair<string, string>(a[i], a[++i]));
                else throw new UsageException(a[i] + " needs a value.");
            }
        }

        public string? Argument()
        {
            if (_arguments.Count == 0) return null;
            string first = _arguments[0];
            _arguments.RemoveAt(0);
            return first;
        }

        public string? Value(string name) => Values(name).LastOrDefault();

        public List<string> Values(string name)
        {
            List<string> values = _options.Where(o => o.Key == name).Select(o => o.Value).ToList();
            _options.RemoveAll(o => o.Key == name);
            return values;
        }

        public bool Flag(string name) => Values(name).Count > 0;

        public List<KeyValuePair<string, string>> Pairs(string name) => Values(name).Select(v =>
        {
            int equals = v.IndexOf('=');
            if (equals < 1) throw new UsageException(name + " needs name=value, not '" + v + "'.");
            return new KeyValuePair<string, string>(v.Substring(0, equals), v.Substring(equals + 1));
        }).ToList();

        public void Done()
        {
            if (_options.Count > 0) throw new UsageException("Unknown option " + _options[0].Key + ".");
            if (_arguments.Count > 0) throw new UsageException("Unexpected argument '" + _arguments[0] + "'.");
        }

        /// <summary>A default from local/crystalbridge.json of the repository this program was built in.</summary>
        public string? Setting(string name)
        {
            if (_settings == null)
            {
                _settings = new Dictionary<string, string>(StringComparer.Ordinal);
                string? dir = AppDomain.CurrentDomain.BaseDirectory;
                while (dir != null && !File.Exists(Path.Combine(dir, "SimpleReports.sln"))) dir = Path.GetDirectoryName(dir);
                string? file = dir == null ? null : Path.Combine(dir, "local", "crystalbridge.json");
                if (file != null && File.Exists(file))
                {
                    try
                    {
                        _settings = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file, Encoding.UTF8))!;
                    }
                    catch (JsonException ex)
                    {
                        throw new BridgeException(file + ": " + ex.Message);
                    }
                }
            }
            return _settings.TryGetValue(name, out string? value) ? value : null;
        }
    }
}
