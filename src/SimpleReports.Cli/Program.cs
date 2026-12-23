using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using SimpleReports.Compare;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Expressions;
using SimpleReports.PageModel;
using SimpleReports.Pdf;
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
                    case "samples": return SamplesCommand.Run(rest, output);
                    case "reference": return Reference(rest, output, error);
                    case "render": return Render(rest, output, error);
                    case "dump-layout": return DumpLayout(rest, output, error);
                    case "diff": return DiffCommand.Run(rest, output);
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
  sr render <report.xml> [data and render options] [--out <file.pdf>]
            [--pdfa3] [--attach <file>]... [--facturx <xmlFile>] [--facturx-profile <level>]
            [--png] [--overlay] [--dpi <n>] [--pages <list>] [--format text|json]
      Renders a report to PDF (or PDF/A-3b), and with --png or --overlay to one PNG image per
      page, to look at the result.
      --out      the PDF; default: <name>.pdf next to <name>.report.xml
      --pdfa3    writes a PDF/A-3b (ISO 19005-3) document with sRGB OutputIntent and XMP
      --attach   embeds a file as a PDF /AF Supplement attachment (repeat for multiple files)
      --facturx  enables PDF/A-3b and embeds <xmlFile> as factur-x.xml with Factur-X XMP
      --facturx-profile  explicit Factur-X conformance level (default: auto-detected from XML)
      --png      also writes each page as <pdf name>-<page>.png
      --overlay  also writes <pdf name>-<page>.overlay.png: the page with the box
                 and name of every element (magenta) and section (dashed blue)
      --dpi      resolution of the images, 36 to 600; default 100
      --pages    the pages to write as images, e.g. 1-3,7; default: all
      Prints the files written and the diagnostics to standard output. A report
      without pages (suppressIfNoRecords and no records) writes no PDF and
      deletes the PDF and images of an earlier run.
  sr dump-layout <report.xml> [data and render options] [--out <file>]
                 [--format text|json]
      Renders a report and writes its Page Model (the positioned layout: every
      text line, line, box and image with its position in pt, JSON) to --out or
      to standard output.
      --format   of the diagnostics; the Page Model is always JSON
      Diagnostics go to standard output with --out, else to standard error.
  sr diff <reference.pdf> <ours> [--out <folder>] [--dpi <n>] [--no-pixels]
          [--fonts <folder>]... [--images <folder>]... [--format text|json]
  sr diff --batch <folder> [--dpi <n>] [--no-pixels] [--fonts <folder>]...
          [--images <folder>]... [--format text|json]
      Compares a reference PDF (Crystal, printed to a PDF printer) with our
      layout and writes <name>.diff.json and <name>.diff.html.
      <ours>     a Page Model (sr dump-layout), a report with the data and render
                 options below, or a PDF of ours with <name>.pagemodel.json
                 next to it
      Level 1: page counts and the sections of each page must be equal. Level 2:
      90 % of the text lines must start within 2 pt and one line of the
      reference. Content: every text must be there, and no other text. Lines of
      a paragraph broken differently are listed separately. Lines and boxes: both
      must draw the same lines, box edges and borders, within 3 pt. Level 3:
      pixels, for information only.
      --out        folder of the two files; default: next to <ours>
      --batch      compares every subfolder with crystal.pdf (or
                   crystal.empty.json) and ours.pagemodel.json (or ours.json),
                   writes ours.diff.json and
                   ours.diff.html there and summary.html and summary.tsv
      --dpi        resolution of the pixel level, 36 to 600; default 100
      --no-pixels  leaves out the pixel level
      --fonts      also finds the font files of a Page Model
      --images     finds the image files of a Page Model; default: its folder
      A reference crystal.empty.json (CrystalBridge render, when Crystal
      printed nothing) passes against a Page Model without pages.
      Exit code 0 when all levels pass, 1 when one fails.
  Data and render options of render, dump-layout and diff:
      --data     rows of the main report: a JSON array of objects or a CSV file
                 with a header line; properties and columns are named
                 alias.field, as in <Data>, e.g.
                 [{ ""inv.No"": 17, ""inv.Date"": ""2026-01-31"", ""inv.Paid"": true }]
                 Values in invariant notation: 1234.5, 2026-01-31,
                 2026-01-31T08:30:00, 08:30:00, true/false; JSON null for null.
                 Default: <name>.data.json or <name>.data.csv next to
                 <name>.report.xml, else the report's <SampleData>
      --subreport-data <name>=<file>  rows of a subreport by its name; default:
                 <name>.<subreport>.json or .csv next to the report, else the
                 subreport's <SampleData>
      --server <name> --database <name>  read the rows from SQL Server
                 (Windows authentication) instead of files and <SampleData>;
                 --data and --subreport-data still take precedence. Defaults
                 for a missing one: the environment variables SR_SERVER and
                 SR_DATABASE
      --param <name>=<value>  a parameter value, invariant format (12.5,
                 2026-01-31); repeat for more parameters
      --select <formula>  a record selection in place of the report's own, as the
                 host's RecordSelection; "" for none
      --replace <table>=<other table>  reads another table wherever the report
                 and its subreports read this one; repeat for more tables
      --coverage also lists how often each conditional formula and each part of
                 the record selections (split at `and`) was true, false and null,
                 to see whether the data exercises every branch. A color formula
                 counts as true when it gives a color. Each record counts once;
                 parts of the selection the database applies are counted on a
                 second read without them
      --now      print date and time, e.g. 2026-11-24T09:00:00; default: now
      --culture  default: the report's culture, else de-DE
      --fonts    font folder, searched in order; default: the Windows fonts folder
  sr schema [report|diagnostics]
      Prints the report XSD (default) or the JSON schema of --format json output.
  sr functions [<name>...] [--format text|json]
      Lists the formula language: functions with signatures and examples, special
      fields, operators and syntax. With names, only those functions.
  sr samples [--out <folder>]
      Writes the example reports, one per topic, with their data and images and a
      README.md that lists them; default folder: samples. A file that is already
      there with other content is kept and reported.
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

        internal static string Value(string[] args, ref int i)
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
        /// <param name="outputs">The files a command wrote (render, diff), or null.</param>
        /// <param name="comparisons">The results of diff, or null.</param>
        internal static void WriteJson(TextWriter output, string command, int files, IReadOnlyList<Diagnostic> diagnostics, IReadOnlyList<string>? outputs = null,
            IReadOnlyList<BatchEntry>? comparisons = null, CoverageResult? coverage = null)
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
                if (outputs != null)
                {
                    json.WriteStartArray("outputs");
                    foreach (string file in outputs) json.WriteStringValue(file);
                    json.WriteEndArray();
                }
                if (comparisons != null)
                {
                    json.WriteStartArray("comparisons");
                    foreach (BatchEntry c in comparisons)
                    {
                        json.WriteStartObject();
                        json.WriteString("name", c.Name);
                        json.WriteString("result", c.Report == null ? "error" : c.Pass ? "pass" : "fail");
                        json.WriteString("summary", c.Report?.Summary() ?? c.Error);
                        json.WriteEndObject();
                    }
                    json.WriteEndArray();
                }
                if (coverage != null) CoverageOutput.WriteJson(json, coverage);
                json.WriteEndObject();
            }
            output.WriteLine(Encoding.UTF8.GetString(buffer.ToArray()));
        }

        // ------------------------------------------------------------------ dump-layout

        private static int DumpLayout(string[] args, TextWriter output, TextWriter error)
        {
            var inputs = new RenderInputs("dump-layout");
            string? outFile = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (inputs.TryRead(args, ref i)) continue;
                switch (args[i])
                {
                    case "--out": outFile = Value(args, ref i); break;
                    case "--help":
                        output.Write(Usage);
                        return ExitOk;
                    default: throw new UsageException("Unknown option '" + args[i] + "' for dump-layout.");
                }
            }
            inputs.Check();

            TextWriter diagnosticsOut = outFile != null ? output : error;
            RenderOutcome outcome = inputs.Render(frames: false);
            List<Diagnostic> diagnostics = outcome.Diagnostics;
            bool failed = outcome.Result == null;
            if (!failed)
            {
                string json = PageModelJsonWriter.Write(outcome.Result!.PageModel!);
                if (outFile != null) failed = !TryWrite(outFile, path => File.WriteAllText(path, json, new UTF8Encoding(false)), diagnostics);
                else output.Write(json);
            }

            CoverageResult? coverage = outcome.Result?.Coverage;
            if (inputs.Format != "json" && coverage != null) CoverageOutput.WriteText(diagnosticsOut, coverage);
            if (inputs.Format == "json") WriteJson(diagnosticsOut, "dump-layout", 1, diagnostics, coverage: coverage);
            else if (diagnostics.Count > 0 || outFile != null) WriteText(diagnosticsOut, 1, diagnostics);
            return failed ? ExitReportErrors : ExitOk;
        }

        /// <summary>Writes a file; a file that cannot be written is SR5002 (an error) in <paramref name="diagnostics"/>.</summary>
        internal static bool TryWrite(string path, Action<string> write, List<Diagnostic> diagnostics)
        {
            try
            {
                write(path);
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is ArgumentException)
            {
                diagnostics.Add(new Diagnostic(DiagnosticCodes.OutputNotWritable, DiagnosticSeverity.Error, "Cannot write " + path + ": " + ex.Message, SourceLocation.None));
                return false;
            }
        }

        internal static KeyValuePair<string, string> Pair(string[] args, ref int i)
        {
            string option = args[i];
            string value = Value(args, ref i);
            int eq = value.IndexOf('=');
            if (eq <= 0) throw new UsageException(option + " needs name=value, not '" + value + "'.");
            return new KeyValuePair<string, string>(value.Substring(0, eq), value.Substring(eq + 1));
        }

        // ------------------------------------------------------------------ render

        private static int Render(string[] args, TextWriter output, TextWriter error)
        {
            var inputs = new RenderInputs("render");
            string? outFile = null;
            bool png = false, overlay = false, pdfA3 = false;
            var attachFiles = new List<string>();
            string? facturXFile = null;
            string? facturXProfile = null;
            int dpi = PageImages.DefaultDpi;
            SortedSet<int>? pages = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (inputs.TryRead(args, ref i)) continue;
                switch (args[i])
                {
                    case "--out": outFile = Value(args, ref i); break;
                    case "--pdfa3": pdfA3 = true; break;
                    case "--attach": attachFiles.Add(Value(args, ref i)); break;
                    case "--facturx": facturXFile = Value(args, ref i); break;
                    case "--facturx-profile": facturXProfile = Value(args, ref i); break;
                    case "--png": png = true; break;
                    case "--overlay": overlay = true; break;
                    case "--dpi": dpi = PageImages.ParseDpi(Value(args, ref i)); break;
                    case "--pages": pages = PageImages.ParsePages(Value(args, ref i)); break;
                    case "--help":
                        output.Write(Usage);
                        return ExitOk;
                    default: throw new UsageException("Unknown option '" + args[i] + "' for render.");
                }
            }
            inputs.Check();
            if (pages != null && !png && !overlay) throw new UsageException("--pages selects the pages written as images; use it with --png or --overlay.");
            if (facturXProfile != null && facturXFile == null) throw new UsageException("--facturx-profile requires --facturx <xmlFile>.");
            PdfOptions pdfOptions = BuildRenderPdfOptions(inputs.Now, pdfA3, attachFiles, facturXFile, facturXProfile);
            string pdfFile = Path.GetFullPath(outFile ?? RenderInputs.Stem(inputs.Report!) + ".pdf");

            RenderOutcome outcome = inputs.Render(frames: overlay);
            List<Diagnostic> diagnostics = outcome.Diagnostics;
            var written = new List<string>();
            var lines = new List<string>();
            if (outcome.Result != null && outcome.Result.PageModel!.Pages.Count == 0)
            {
                // AD46: suppressIfNoRecords and no records: no PDF and no images; those of an earlier run go.
                string folder = Path.GetDirectoryName(pdfFile)!, stem = Path.GetFileNameWithoutExtension(pdfFile);
                var stale = new Regex("^" + Regex.Escape(stem) + @"-\d+(\.overlay)?\.png$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                var deleted = new List<string>();
                foreach (string file in new[] { pdfFile }.Where(File.Exists).Concat(Directory.Exists(folder) ? Directory.GetFiles(folder, stem + "-*.png").Where(f => stale.IsMatch(Path.GetFileName(f))) : Enumerable.Empty<string>()))
                    if (TryWrite(file, File.Delete, diagnostics)) deleted.Add(file);
                lines.Add("No pages: " + Plural(outcome.Result.RowCount, "record") + ", and the report suppresses printing without records; no PDF written."
                    + (deleted.Count > 0 ? " Deleted the files of an earlier run: " + string.Join(", ", deleted.Select(Path.GetFileName)) + "." : ""));
            }
            else if (outcome.Result != null)
            {
                PageModelDocument model = outcome.Result.PageModel!;
                byte[]? pdf = null;
                try
                {
                    using (var stream = new MemoryStream())
                    {
                        PdfRenderer.Render(model, stream, pdfOptions);
                        pdf = stream.ToArray();
                    }
                }
                catch (ReportException ex)
                {
                    diagnostics.AddRange(ex.Diagnostics);
                }
                if (pdf != null && TryWrite(pdfFile, path => File.WriteAllBytes(path, pdf), diagnostics))
                {
                    written.Add(pdfFile);
                    lines.Add("Wrote " + pdfFile + ": " + Plural(model.Pages.Count, "page") + ", " + Plural(outcome.Result.RowCount, "record") + ".");
                    if (png || overlay) WriteImages(pdf, model, pdfFile, png, overlay, dpi, pages, written, lines, diagnostics);
                }
            }

            CoverageResult? coverage = outcome.Result?.Coverage;
            if (inputs.Format == "json") WriteJson(output, "render", 1, diagnostics, written, coverage: coverage);
            else
            {
                foreach (string line in lines) output.WriteLine(line);
                if (coverage != null) CoverageOutput.WriteText(output, coverage);
                WriteText(output, 1, diagnostics);
            }
            return outcome.Result == null || diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error) ? ExitReportErrors : ExitOk;
        }

        private static PdfOptions BuildRenderPdfOptions(DateTime now, bool pdfA3, List<string> attachFiles, string? facturXFile, string? facturXProfile)
        {
            if (facturXFile == null && !pdfA3 && attachFiles.Count == 0)
                return new PdfOptions(now);

            var attachments = new List<PdfAttachment>();
            PdfOptions options;
            if (facturXFile != null)
            {
                if (!File.Exists(facturXFile))
                    throw new UsageException("Factur-X XML file not found: " + facturXFile);
                options = PdfOptions.ForFacturX(now, facturXFile, facturXProfile);
                attachments.AddRange(options.Attachments);
            }
            else
            {
                options = new PdfOptions(now) { Conformance = pdfA3 ? PdfConformance.PdfA3b : PdfConformance.Standard };
            }

            foreach (string file in attachFiles)
            {
                if (!File.Exists(file))
                    throw new UsageException("Attachment file not found: " + file);
                string fileName = Path.GetFileName(file);
                byte[] content = File.ReadAllBytes(file);
                attachments.Add(new PdfAttachment(fileName, content, InferMimeType(fileName), PdfAttachmentRelationship.Supplement, fileName));
            }
            options.Attachments = attachments.ToArray();
            return options;
        }

        private static string InferMimeType(string fileName)
        {
            switch (Path.GetExtension(fileName).ToLowerInvariant())
            {
                case ".xml": return "text/xml";
                case ".csv": return "text/csv";
                case ".txt": return "text/plain";
                case ".json": return "application/json";
                default: return "application/octet-stream";
            }
        }

        /// <summary>
        /// The PNG images: <c>&lt;pdf name&gt;-&lt;page&gt;.png</c> and <c>.overlay.png</c>. Images of pages the PDF no
        /// longer has, left from an earlier render, are deleted, so that the folder shows this render only.
        /// </summary>
        private static void WriteImages(byte[] pdf, PageModelDocument model, string pdfFile, bool png, bool overlay, int dpi, SortedSet<int>? pages,
            List<string> written, List<string> lines, List<Diagnostic> diagnostics)
        {
            string folder = Path.GetDirectoryName(pdfFile)!;
            string stem = Path.GetFileNameWithoutExtension(pdfFile);
            string Image(int page, bool withOverlay) =>
                Path.Combine(folder, stem + "-" + page.ToString(CultureInfo.InvariantCulture) + (withOverlay ? ".overlay.png" : ".png"));

            var stale = new Regex("^" + Regex.Escape(stem) + @"-(\d+)(\.overlay)?\.png$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            foreach (string file in Directory.GetFiles(folder, stem + "-*.png"))
            {
                Match m = stale.Match(Path.GetFileName(file));
                if (m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n > model.Pages.Count)
                    TryWrite(file, File.Delete, diagnostics);
            }

            List<int> selected = Enumerable.Range(1, model.Pages.Count).Where(p => pages == null || pages.Contains(p)).ToList();
            if (pages != null && pages.Max > model.Pages.Count)
                lines.Add("Note: --pages asks for page " + pages.Max.ToString(CultureInfo.InvariantCulture) + ", but the report has " + Plural(model.Pages.Count, "page") + ".");
            var images = new List<string>();
            foreach (int page in selected)
            {
                using (SkiaSharp.SKBitmap bitmap = PdfRaster.Page(pdf, page - 1, dpi))
                {
                    if (png)
                    {
                        if (!TryWrite(Image(page, false), path => PdfRaster.SavePng(bitmap, path), diagnostics)) return;
                        images.Add(Image(page, false));
                    }
                    if (overlay)
                    {
                        PageImages.DrawOverlay(bitmap, model.Pages[page - 1]);
                        if (!TryWrite(Image(page, true), path => PdfRaster.SavePng(bitmap, path), diagnostics)) return;
                        images.Add(Image(page, true));
                    }
                }
            }
            written.AddRange(images);
            if (images.Count > 0)
                lines.Add("Wrote " + Plural(images.Count, "image") + " at " + dpi.ToString(CultureInfo.InvariantCulture) + " dpi: "
                    + string.Join(", ", images.Select(Path.GetFileName)) + " (in " + folder + ").");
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
    }
}
