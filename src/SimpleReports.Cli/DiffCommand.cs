using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SimpleReports.Compare;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;
using SimpleReports.Pdf;

namespace SimpleReports.Cli
{
    /// <summary>
    /// <c>sr diff</c> (spec §8.3, AD35): compares a Crystal reference PDF with our layout on three levels and writes a JSON and
    /// an HTML report; <c>--batch</c> does it for every subfolder of a folder and writes a summary.
    /// <para>
    /// Ours is a Page Model file, a report (rendered with the options of <c>sr render</c>) or a PDF with its Page Model
    /// <c>&lt;name&gt;.pagemodel.json</c> next to it. The exit code is 1 when a comparison fails.
    /// </para>
    /// </summary>
    internal sealed class DiffCommand
    {
        public const string BatchReference = "crystal.pdf";

        /// <summary>Crystal printed nothing (AD46).</summary>
        public const string BatchEmptyReference = "crystal.empty.json";
        private static readonly string[] BatchOurs = { "ours.pagemodel.json", "ours.json" };

        private readonly RenderInputs _inputs = new RenderInputs("diff");
        private readonly List<string> _images = new List<string>();
        private readonly List<Diagnostic> _diagnostics = new List<Diagnostic>();
        private readonly List<string> _written = new List<string>();
        private readonly List<BatchEntry> _entries = new List<BatchEntry>();
        private CoverageResult? _coverage;
        private string? _reference, _out, _batch;
        private bool _pixels = true, _dpiGiven;
        private int _dpi = PageImages.DefaultDpi;

        public static int Run(string[] args, TextWriter output) => new DiffCommand().Execute(args, output);

        private int Execute(string[] args, TextWriter output)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (!args[i].StartsWith("--", StringComparison.Ordinal) && _reference == null)
                {
                    _reference = args[i];
                    continue;
                }
                if (_inputs.TryRead(args, ref i)) continue;
                switch (args[i])
                {
                    case "--out": _out = Program.Value(args, ref i); break;
                    case "--batch": _batch = Program.Value(args, ref i); break;
                    case "--images": _images.Add(Program.Value(args, ref i)); break;
                    case "--no-pixels": _pixels = false; break;
                    case "--dpi":
                        _dpi = PageImages.ParseDpi(Program.Value(args, ref i));
                        _dpiGiven = true;
                        break;
                    case "--help":
                        output.Write(Program.Usage);
                        return Program.ExitOk;
                    default: throw new UsageException("Unknown option '" + args[i] + "' for diff.");
                }
            }
            Check();

            if (_batch != null) Batch(_batch);
            else One(_reference!, _inputs.Report!);

            bool failed = _diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error) || _entries.Any(e => !e.Pass);
            if (_inputs.Format == "json") Program.WriteJson(output, "diff", Math.Max(1, _entries.Count), _diagnostics, _written, _entries, _coverage);
            else
            {
                foreach (BatchEntry entry in _entries)
                {
                    output.WriteLine(entry.Report != null ? entry.Report.Summary() : entry.Name + ": ERROR; " + entry.Error);
                    if (entry.Report != null)
                        foreach (string note in entry.Report.Notes) output.WriteLine("  Note: " + note);
                }
                if (_batch != null) output.WriteLine(_entries.Count(e => e.Pass) + " of " + _entries.Count + " pass.");
                foreach (string file in _batch != null ? _written.Where(f => Path.GetFileName(f).StartsWith("summary.", StringComparison.Ordinal)) : _written) output.WriteLine("Wrote " + file);
                if (_coverage != null) CoverageOutput.WriteText(output, _coverage);
                foreach (Diagnostic d in _diagnostics) output.WriteLine(d.ToString());
            }
            return failed ? Program.ExitReportErrors : Program.ExitOk;
        }

        private void Check()
        {
            if (_batch != null)
            {
                if (_reference != null || _inputs.Report != null) throw new UsageException("sr diff --batch takes a folder and no files.");
                if (_out != null) throw new UsageException("sr diff --batch writes into the batch folder; --out is for a single comparison.");
                if (!Directory.Exists(_batch)) throw new UsageException("Folder not found: " + _batch);
                _inputs.CheckWithoutReport();
            }
            else
            {
                if (_reference == null || _inputs.Report == null) throw new UsageException("sr diff needs a reference PDF and a Page Model, report or PDF of ours; or --batch <folder>.");
                if (!File.Exists(_reference)) throw new UsageException("Reference PDF not found: " + _reference);
                if (!File.Exists(_inputs.Report)) throw new UsageException("File not found: " + _inputs.Report);
                _inputs.Check();
            }
            if (_inputs.HasRenderOptions && (_batch != null || !IsReport(_inputs.Report!)))
                throw new UsageException("Data and render options of sr diff are for a report (.xml); a Page Model is compared as it is.");
            if (_dpiGiven && !_pixels) throw new UsageException("--dpi is the resolution of the pixel comparison, which --no-pixels leaves out.");
            foreach (string folder in _images)
                if (!Directory.Exists(folder)) throw new UsageException("Image folder not found: " + folder);
        }

        private static bool IsReport(string path) => path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase);

        // ------------------------------------------------------------------ one comparison

        private void One(string reference, string ours)
        {
            string stem;
            PageModelDocument? model;
            byte[]? pdf = null;
            string? note = null;
            if (IsReport(ours))
            {
                stem = RenderInputs.Stem(ours);
                RenderOutcome outcome = _inputs.Render(frames: false);
                _diagnostics.AddRange(outcome.Diagnostics);
                model = outcome.Result?.PageModel;
                _coverage = outcome.Result?.Coverage;
            }
            else
            {
                string file = ours;
                if (ours.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                {
                    file = Path.ChangeExtension(ours, null) + ".pagemodel.json";
                    if (!File.Exists(file)) throw new UsageException("A PDF of ours needs its Page Model " + file + " (sr dump-layout --out), or pass the report.");
                    pdf = File.ReadAllBytes(ours);
                }
                stem = ModelStem(file);
                model = ReadModel(file, _diagnostics, out note);
            }
            if (model == null) return;

            string folder = Path.GetFullPath(_out ?? Path.GetDirectoryName(stem)!);
            BatchEntry entry = Compare(Path.GetFileName(stem), reference, ours, model, pdf, note, Path.Combine(folder, Path.GetFileName(stem)), _diagnostics);
            if (entry.Report != null) _entries.Add(entry);
        }

        /// <summary>The full path of a Page Model file without <c>.pagemodel.json</c> or <c>.json</c>.</summary>
        private static string ModelStem(string file)
        {
            string stem = Path.ChangeExtension(Path.GetFullPath(file), null);
            return stem.EndsWith(".pagemodel", StringComparison.OrdinalIgnoreCase) ? Path.ChangeExtension(stem, null) : stem;
        }

        /// <summary>
        /// Reads a Page Model. Without all its font and image files it can still be compared by its text, but not drawn;
        /// then <paramref name="note"/> says so. Null when it cannot be read (in <paramref name="diagnostics"/>).
        /// </summary>
        private PageModelDocument? ReadModel(string file, List<Diagnostic> diagnostics, out string? note)
        {
            note = null;
            try
            {
                return PageModelJsonReader.ReadFile(file, _inputs.Fonts.Concat(_images));
            }
            catch (ReportException ex) when (ex.Diagnostics.All(d => d.Code == DiagnosticCodes.PageModelFile))
            {
                note = "No pixel comparison: " + string.Join(" ", ex.Diagnostics.Select(d => d.Message)) + " Pass the folders with --fonts and --images.";
                return PageModelJsonReader.Read(File.ReadAllText(file));
            }
            catch (ReportException ex)
            {
                diagnostics.AddRange(ex.Diagnostics);
                return null;
            }
        }

        /// <summary>Compares and writes <c>&lt;stem&gt;.diff.json</c> and <c>.diff.html</c>.</summary>
        private BatchEntry Compare(string name, string reference, string ours, PageModelDocument model, byte[]? pdf, string? note, string stem, List<Diagnostic> diagnostics)
        {
            DiffReport report;
            byte[] referenceBytes;
            try
            {
                referenceBytes = File.ReadAllBytes(reference);
                report = DiffReport.Compare(name, reference, referenceBytes, ours, model);
            }
            catch (Exception ex) when (ex is InvalidReferenceException || ex is IOException || ex is UnauthorizedAccessException)
            {
                return Failed(name, new Diagnostic(DiagnosticCodes.ReferencePdf, DiagnosticSeverity.Error, "Cannot read the reference PDF: " + ex.Message, new SourceLocation(reference, 0, 0)), diagnostics);
            }

            if (_pixels && (report.ReferencePages == 0 || report.OurPages == 0))
                report.Notes.Add("No pixel comparison: " + (report.ReferencePages == 0 ? "the reference" : "ours") + " has no pages.");
            else if (_pixels)
            {
                if (note != null && pdf == null) report.Notes.Add(note);
                else
                {
                    try
                    {
                        report.ComparePixels(referenceBytes, pdf ?? Draw(model), _dpi);
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        // Level 3 is informational: a page PDFium or the PDF writer cannot draw does not stop the comparison.
                        report.Notes.Add("No pixel comparison: " + ex.Message);
                    }
                }
            }

            if (!Program.TryWrite(stem + ".diff.json", path =>
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(stem)!);
                    Write(path, DiffOutput.Json(report));
                }, diagnostics)
                || !Program.TryWrite(stem + ".diff.html", path => Write(path, DiffOutput.Html(report)), diagnostics))
                return new BatchEntry(name, report, null, null);
            _written.Add(stem + ".diff.json");
            _written.Add(stem + ".diff.html");
            return new BatchEntry(name, report, stem + ".diff.html", null);
        }

        private static BatchEntry Failed(string name, Diagnostic error, List<Diagnostic> diagnostics)
        {
            diagnostics.Add(error);
            return new BatchEntry(name, null, null, error.Message);
        }

        private byte[] Draw(PageModelDocument model)
        {
            using (var stream = new MemoryStream())
            {
                PdfRenderer.Render(model, stream, new PdfOptions(_inputs.Now));
                return stream.ToArray();
            }
        }

        private static void Write(string path, string text) => File.WriteAllText(path, text, new UTF8Encoding(false));

        // ------------------------------------------------------------------ batch

        /// <summary>
        /// Every folder below <paramref name="root"/> (at any depth) with a reference or a Page Model of ours is one
        /// comparison; one of the two missing is an error, so that a render that failed does not go unnoticed.
        /// </summary>
        private void Batch(string root)
        {
            root = Path.GetFullPath(root);
            foreach (string folder in Directory.GetDirectories(root, "*", SearchOption.AllDirectories).OrderBy(d => d, StringComparer.Ordinal))
            {
                string pdfReference = Path.Combine(folder, BatchReference), emptyReference = Path.Combine(folder, BatchEmptyReference);
                string reference = File.Exists(emptyReference) ? emptyReference : pdfReference;
                string? ours = BatchOurs.Select(f => Path.Combine(folder, f)).FirstOrDefault(File.Exists);
                if (!File.Exists(reference) && ours == null) continue;
                string name = Path.GetRelativePath(root, folder).Replace('\\', '/');
                if (File.Exists(pdfReference) && File.Exists(emptyReference))
                {
                    _entries.Add(new BatchEntry(name, null, null, "Both " + BatchReference + " and " + BatchEmptyReference + " are there: remove the one of an older run."));
                    continue;
                }
                string? missing = !File.Exists(reference) ? BatchReference + " (or " + BatchEmptyReference + ")" : ours == null ? BatchOurs[0] : null;
                if (missing != null)
                {
                    _entries.Add(new BatchEntry(name, null, null, missing + " is missing."));
                    continue;
                }

                var diagnostics = new List<Diagnostic>();
                PageModelDocument? model = ReadModel(ours!, diagnostics, out string? note);
                BatchEntry entry;
                if (model == null) entry = new BatchEntry(name, null, null, string.Join(" ", diagnostics.Select(d => d.Message)));
                else
                {
                    entry = Compare(name, reference, ours!, model, null, note, ModelStem(ours!), diagnostics);
                    if (entry.Html != null) entry = entry with { Html = Path.GetRelativePath(root, entry.Html) };
                }
                _diagnostics.AddRange(diagnostics);
                _entries.Add(entry);
            }
            if (_entries.Count == 0) throw new UsageException("No subfolder of " + root + " holds " + BatchReference + " and " + BatchOurs[0] + ".");

            string title = "Diff summary " + Path.GetFileName(root);
            foreach ((string file, string text) in new[] { ("summary.html", DiffOutput.SummaryHtml(title, _entries)), ("summary.tsv", DiffOutput.SummaryTsv(_entries)) })
            {
                string path = Path.Combine(root, file);
                if (Program.TryWrite(path, p => Write(p, text), _diagnostics)) _written.Add(path);
            }
        }
    }
}
