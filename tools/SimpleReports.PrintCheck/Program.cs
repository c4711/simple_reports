// Manual print checks (test plan §6) through the product's print path, SimpleReports.WinForms (WP10):
//   sr-printcheck calibrate "<printer>" [--dry <out.pdf>]   M-01: the calibration page (crosshairs, rulers, a box, right-aligned
//                                                            and 7 pt text) on a real printer; --dry prints it to
//                                                            "Microsoft Print to PDF" into a file instead
//   sr-printcheck preview <pagemodel.json | calibrate>       M-02: the modal preview (zoom, pages, print, "Save as PDF")
//   sr-printcheck print <pagemodel.json> "<printer>" [--copies n] [--collate] [--duplex]
//                                                            M-03: copies, collation and duplex on a real printer
// A Page Model JSON comes from `sr dump-layout`; its fonts and images are looked up next to it, in the repository's /fonts
// and in the Windows fonts folder.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using SimpleReports.Diagnostics;
using SimpleReports.Fonts;
using SimpleReports.PageModel;
using SimpleReports.Pdf;
using SimpleReports.WinForms;

namespace SimpleReports.PrintCheck
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                if (args.Length >= 2 && args[0] == "calibrate")
                {
                    PageModelDocument model = Calibration.Build(args[1]);
                    int dry = Array.IndexOf(args, "--dry");
                    if (dry >= 0 && dry + 1 < args.Length)
                    {
                        PageModelPrinter.Print(model, "Microsoft Print to PDF", 1, false, false, Path.GetFullPath(args[dry + 1]));
                        Console.WriteLine("printed to " + args[dry + 1]);
                    }
                    else
                    {
                        PageModelPrinter.Print(model, args[1], 1, false, false);
                        Console.WriteLine("printed on " + args[1] + "; measure it with the form in local/m01.md");
                    }
                    return 0;
                }
                if (args.Length == 2 && args[0] == "preview")
                {
                    PageModelDocument model = args[1] == "calibrate" ? Calibration.Build("(preview)") : Read(args[1]);
                    PageModelPrinter.ShowPreview(model, new PdfOptions(DateTime.Now), true, null, CultureInfo.CurrentUICulture);
                    return 0;
                }
                if (args.Length >= 3 && args[0] == "print")
                {
                    int copiesAt = Array.IndexOf(args, "--copies");
                    int copies = copiesAt >= 0 ? int.Parse(args[copiesAt + 1], CultureInfo.InvariantCulture) : 1;
                    PageModelPrinter.Print(Read(args[1]), args[2], copies, args.Contains("--collate"), args.Contains("--duplex"));
                    Console.WriteLine("printed on " + args[2]);
                    return 0;
                }
                Console.Error.WriteLine("Usage: sr-printcheck calibrate \"<printer>\" [--dry <out.pdf>]");
                Console.Error.WriteLine("       sr-printcheck preview <pagemodel.json | calibrate>");
                Console.Error.WriteLine("       sr-printcheck print <pagemodel.json> \"<printer>\" [--copies n] [--collate] [--duplex]");
                return 1;
            }
            catch (ReportException ex)
            {
                foreach (Diagnostic d in ex.Diagnostics) Console.Error.WriteLine(d);
                return 2;
            }
        }

        private static PageModelDocument Read(string path) =>
            PageModelJsonReader.ReadFile(path, new[]
            {
                Path.GetDirectoryName(Path.GetFullPath(path))!, Calibration.FontFolder, Environment.GetFolderPath(Environment.SpecialFolder.Fonts),
            });
    }

    /// <summary>
    /// The M-01 calibration page as a Page Model (A4 portrait): crosshairs at 20/20, 190/20, 20/277, 190/277 and 105/148.5 mm,
    /// mm rulers along the top and the left edge, a 100 × 50 mm box at 55/180 mm, two right-aligned lines that must end
    /// at the line x = 190 mm, and 7 pt text in a font that is not installed (it must print as real text).
    /// </summary>
    internal static class Calibration
    {
        public static string FontFolder
        {
            get
            {
                string? dir = AppContext.BaseDirectory;
                while (dir != null && !File.Exists(Path.Combine(dir, "SimpleReports.sln"))) dir = Path.GetDirectoryName(dir);
                return Path.Combine(dir ?? AppContext.BaseDirectory, "fonts");
            }
        }

        private static double Pt(double mm) => mm * 72.0 / 25.4;

        public static PageModelDocument Build(string printer)
        {
            var fonts = new List<FontEntry>
            {
                Font("f1", "Liberation Sans", false, Path.Combine(FontFolder, "LiberationSans-Regular.ttf")),
                Font("f2", "Liberation Sans", true, Path.Combine(FontFolder, "LiberationSans-Bold.ttf")),
            };
            var metrics = fonts.ToDictionary(f => f.Id, f => FontMetrics.Load(f.Path, f.Index));
            var items = new List<PageItem>();

            void Line(double x1, double y1, double x2, double y2, double widthMm) =>
                items.Add(new LineItem(Pt(x1), Pt(y1), Pt(x2), Pt(y2), Pt(widthMm), "#000000", "solid", "calibration"));
            void Text(string font, double size, double xMm, double baselineMm, string text, bool rightAligned)
            {
                double width = metrics[font].Advances(text, size).Sum();
                double x = Pt(xMm) - (rightAligned ? width : 0);
                items.Add(new TextItem(x, Pt(baselineMm), font, size, "#000000", text, width, false, null, "calibration"));
            }

            foreach (var (x, y) in new[] { (20.0, 20.0), (190.0, 20.0), (20.0, 277.0), (190.0, 277.0), (105.0, 148.5) })
            {
                Line(x - 6, y, x + 6, y, 0.15);
                Line(x, y - 6, x, y + 6, 0.15);
                items.Add(new RectItem(Pt(x - 2), Pt(y - 2), Pt(4), Pt(4), "#000000", Pt(0.15), "solid", null, Pt(2), "calibration"));
            }
            for (int mm = 10; mm <= 200; mm++)
            {
                double len = mm % 10 == 0 ? 4 : mm % 5 == 0 ? 2.5 : 1.5;
                Line(mm, 10, mm, 10 + len, mm % 10 == 0 ? 0.3 : 0.15);
            }
            for (int mm = 30; mm <= 287; mm++)
            {
                double len = mm % 10 == 0 ? 4 : mm % 5 == 0 ? 2.5 : 1.5;
                Line(10, mm, 10 + len, mm, mm % 10 == 0 ? 0.3 : 0.15);
            }
            items.Add(new RectItem(Pt(55), Pt(180), Pt(100), Pt(50), "#000000", Pt(0.3), "solid", null, 0, "calibration"));
            Line(190, 55, 190, 95, 0.15);

            Text("f2", 12, 20, 32, "SimpleReports M-01 calibration page (A4), product print path (WP10)", false);
            Text("f1", 8, 20, 38, "Printer: " + printer, false);
            Text("f1", 8, 20, 42, "Crosshair centres: 20/20, 190/20, 20/277, 190/277, 105/148.5 mm from the left/top paper edge.", false);
            Text("f1", 8, 20, 46, "Box: 100 x 50 mm, top-left corner at 55/180 mm. Printed " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + ".", false);
            Text("f1", 12, 190, 62, "Right-aligned, must end at the line: 12.345,67 EUR", true);
            Text("f2", 14, 190, 72, "Liberation Sans Bold 14 pt: Summe 1.234,56", true);
            Text("f1", 7, 20, 82, "Liberation Sans 7 pt (private font, must be real text): Rechnung Nr. 4711 vom 01.01.2026", false);
            Text("f1", 8, 55, 177, "Box: 100 x 50 mm, top-left corner at 55/180 mm", false);
            for (int mm = 20; mm <= 200; mm += 20) Text("f1", 6, mm - 1.2, 17.5, mm.ToString(CultureInfo.InvariantCulture), false);
            for (int mm = 40; mm <= 280; mm += 20) Text("f1", 6, 15.5, mm + 0.8, mm.ToString(CultureInfo.InvariantCulture), false);

            return new PageModelDocument("M-01 calibration", fonts, new[] { new Page(1, 1, Pt(210), Pt(297), false, items) });
        }

        private static FontEntry Font(string id, string family, bool bold, string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Liberation font not found (run from the repository): " + path);
            using (SHA256 sha = SHA256.Create())
                return new FontEntry(id, family, bold, false, path, "sha256:" + BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant());
        }
    }
}
