using System.ComponentModel;
using System.Drawing.Printing;
using System.Windows.Media.Imaging;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

namespace Bakery.App;

/// <summary>
/// An issued invoice as it was archived (BK-R15). SimpleReports renders reports, not PDF files, so a reprint draws the pages
/// with Windows' own PDF renderer: the printout shows the archived file, whatever happened to the report or the data since.
/// </summary>
public sealed class ArchivedPdf
{
    private const double DipsPerInch = 96;
    private const int PrintDpi = 600;

    private readonly PdfDocument _document;
    private readonly string _name;

    /// <summary>The file's content.</summary>
    public byte[] Content { get; }

    public ArchivedPdf(string file)
    {
        _name = Path.GetFileNameWithoutExtension(file);
        try
        {
            // From memory: the file stays free, and the window's thread does not wait for itself.
            byte[] content = Content = File.ReadAllBytes(file);
            _document = Task.Run(async () =>
            {
                using var stream = new InMemoryRandomAccessStream();
                using var writer = new DataWriter(stream);
                writer.WriteBytes(content);
                await writer.StoreAsync();
                writer.DetachStream();
                return await PdfDocument.LoadFromStreamAsync(stream.CloneStream());
            }).GetAwaiter().GetResult();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new RuleException("Die archivierte Rechnung kann nicht gelesen werden: " + ex.Message);
        }
        catch (Exception ex) when (ex.HResult < 0 && ex is not OutOfMemoryException)
        {
            throw new RuleException("Die Datei " + file + " ist keine lesbare PDF-Datei.");
        }
    }

    public int PageCount => (int)_document.PageCount;

    /// <summary>The width and height of a page in inches.</summary>
    public (double Width, double Height) PageSize(int index)
    {
        using PdfPage page = _document.GetPage((uint)index);
        return (page.Size.Width / DipsPerInch, page.Size.Height / DipsPerInch);
    }

    /// <summary>A page as an image file (PNG) of the given resolution.</summary>
    public MemoryStream Render(int index, double dpi) =>
        Task.Run(async () =>
        {
            using PdfPage page = _document.GetPage((uint)index);
            using var stream = new InMemoryRandomAccessStream();
            await page.RenderToStreamAsync(stream, new PdfPageRenderOptions
            {
                DestinationWidth = (uint)Math.Round(page.Size.Width / DipsPerInch * dpi),
                DestinationHeight = (uint)Math.Round(page.Size.Height / DipsPerInch * dpi),
            });
            var memory = new MemoryStream();
            stream.Seek(0);
            await stream.AsStreamForRead().CopyToAsync(memory);
            memory.Position = 0;
            return memory;
        }).GetAwaiter().GetResult();

    public BitmapSource Image(int index, double dpi)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = Render(index, dpi);
        image.EndInit();
        image.Freeze();
        return image;
    }

    /// <summary>Prints one copy, one-sided, without a dialog.</summary>
    /// <param name="printToFile">The printer writes into this file (tests).</param>
    public void Print(string printer, string? printToFile = null)
    {
        using PrintDocument document = Document();
        document.PrinterSettings.PrinterName = printer;
        if (printer.Trim().Length == 0 || !document.PrinterSettings.IsValid) throw new RuleException("Der Drucker „" + printer + "“ ist nicht installiert oder nicht erreichbar.");
        document.PrinterSettings.Duplex = Duplex.Simplex;
        if (printToFile != null)
        {
            document.PrinterSettings.PrintToFile = true;
            document.PrinterSettings.PrintFileName = printToFile;
        }
        Run(document);
    }

    /// <summary>Opens the Windows print dialog and prints when the user confirms.</summary>
    public void PrintWithDialog(System.Windows.Forms.IWin32Window owner)
    {
        using PrintDocument document = Document();
        using var dialog = new System.Windows.Forms.PrintDialog { Document = document, UseEXDialog = true, AllowSomePages = true };
        document.PrinterSettings.MinimumPage = document.PrinterSettings.FromPage = 1;
        document.PrinterSettings.MaximumPage = document.PrinterSettings.ToPage = PageCount;
        if (dialog.ShowDialog(owner) == System.Windows.Forms.DialogResult.OK) Run(document);
    }

    private static void Run(PrintDocument document)
    {
        try
        {
            document.Print();
        }
        catch (Exception ex) when (ex is InvalidPrinterException or Win32Exception)
        {
            throw new RuleException("Drucken auf „" + document.PrinterSettings.PrinterName + "“ ist fehlgeschlagen: " + ex.Message);
        }
    }

    private PrintDocument Document()
    {
        int index = 0, last = PageCount - 1;
        var document = new PrintDocument { DocumentName = _name, PrintController = new StandardPrintController() };
        document.BeginPrint += (_, _) =>
        {
            bool some = document.PrinterSettings.PrintRange == PrintRange.SomePages;
            index = some ? Math.Clamp(document.PrinterSettings.FromPage, 1, PageCount) - 1 : 0;
            last = some ? Math.Clamp(document.PrinterSettings.ToPage, index + 1, PageCount) - 1 : PageCount - 1;
        };
        document.QueryPageSettings += (_, e) =>
        {
            (double width, double height) = PageSize(index);
            int w = (int)Math.Round(Math.Min(width, height) * 100), h = (int)Math.Round(Math.Max(width, height) * 100);
            e.PageSettings.Landscape = width > height;
            // A paper of the printer within 1 mm, else a paper of the page's size.
            e.PageSettings.PaperSize = e.PageSettings.PrinterSettings.PaperSizes.Cast<PaperSize>().FirstOrDefault(p => Math.Abs(p.Width - w) <= 4 && Math.Abs(p.Height - h) <= 4)
                ?? new PaperSize("Page", w, h);
        };
        document.PrintPage += (_, e) =>
        {
            (double width, double height) = PageSize(index);
            using MemoryStream png = Render(index, PrintDpi);
            using System.Drawing.Image image = System.Drawing.Image.FromStream(png);
            // The origin of a printer's page is its printable area; the PDF's is the corner of the paper.
            e.Graphics!.TranslateTransform(-e.PageSettings.HardMarginX, -e.PageSettings.HardMarginY);
            e.Graphics.DrawImage(image, 0, 0, (float)(width * 100), (float)(height * 100));
            e.HasMorePages = index++ < last;
        };
        return document;
    }
}
