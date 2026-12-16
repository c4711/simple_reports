using System.Drawing.Printing;
using System.Windows;
using System.Windows.Interop;
using SimpleReports;
using SimpleReports.Pdf;
using SimpleReports.WinForms;

namespace Bakery.App;

/// <summary>Preview and printing of reports and of archived invoices; tests record the calls.</summary>
public interface IReportOutput
{
    IReadOnlyList<string> Printers { get; }

    /// <summary>The Windows default printer; null when there is none.</summary>
    string? DefaultPrinter { get; }

    bool IsValid(string printer);

    /// <summary>The preview; its print button prints to <paramref name="printer"/> without a dialog (BK-R22).</summary>
    void Preview(Report report, string? printer);

    /// <summary>The preview with custom PDF save options (e.g. ZUGFeRD / Factur-X PDF/A-3b, EI-Q10 / EI-P4).</summary>
    void Preview(Report report, string? printer, PdfOptions? pdfOptions);

    /// <summary>Prints without a dialog.</summary>
    void Print(Report report, string printer);

    /// <summary>Opens the Windows print dialog.</summary>
    void PrintWithDialog(Report report);

    /// <summary>The preview of an archived invoice.</summary>
    void PreviewPdf(string file, string title, string? printer);

    void PrintPdf(string file, string printer);

    void PrintPdfWithDialog(string file);
}

/// <summary>The report's own preview and printing (SimpleReports), and <see cref="ArchivedPdf"/> for issued invoices.</summary>
public sealed class ReportOutput : IReportOutput
{
    public IReadOnlyList<string> Printers => PrinterSettings.InstalledPrinters.Cast<string>().Order(StringComparer.CurrentCultureIgnoreCase).ToList();

    public string? DefaultPrinter => new PrinterSettings() is { IsValid: true } settings ? settings.PrinterName : null;

    public bool IsValid(string printer) => new PrinterSettings { PrinterName = printer }.IsValid;

    public void Preview(Report report, string? printer) => Preview(report, printer, null);

    public void Preview(Report report, string? printer, PdfOptions? pdfOptions)
    {
        var options = new PreviewOptions
        {
            PrinterName = printer,
            PdfOptions = pdfOptions,
        };
        report.ShowPreview(Owner, options);
    }

    public void Print(Report report, string printer) => report.Print(printer);

    public void PrintWithDialog(Report report) => report.Print();

    public void PreviewPdf(string file, string title, string? printer)
    {
        var window = new Views.PdfPreviewWindow(new ArchivedPdf(file), title, printer) { Owner = Application.Current.MainWindow };
        window.ShowDialog();
    }

    public void PrintPdf(string file, string printer) => new ArchivedPdf(file).Print(printer);

    public void PrintPdfWithDialog(string file) => new ArchivedPdf(file).PrintWithDialog(Owner);

    internal static System.Windows.Forms.IWin32Window Owner => new WindowHandle(Application.Current.MainWindow!);

    internal sealed class WindowHandle(Window window) : System.Windows.Forms.IWin32Window
    {
        public IntPtr Handle { get; } = new WindowInteropHelper(window).Handle;
    }
}
