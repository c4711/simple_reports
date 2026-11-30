using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace Bakery.App.Views;

/// <summary>A page as it is shown: 96 units per inch, drawn sharper for the zoom.</summary>
public sealed record PreviewPage(BitmapSource Image, double Width, double Height);

public partial class PdfPreviewWindow : FluentWindow
{
    private const double Dpi = 192;

    private readonly ArchivedPdf _pdf;
    private readonly string? _printer;

    public PdfPreviewWindow(ArchivedPdf pdf, string title, string? printer)
    {
        _pdf = pdf;
        _printer = printer;
        InitializeComponent();
        Title = title;
        PrintButton.IsEnabled = printer != null;
        PrintButton.ToolTip = printer ?? "Windows hat keinen Standarddrucker";
        PageCount.Text = pdf.PageCount == 1 ? "1 Seite" : pdf.PageCount + " Seiten";
        Pages.ItemsSource = Enumerable.Range(0, pdf.PageCount).Select(i =>
        {
            (double width, double height) = pdf.PageSize(i);
            return new PreviewPage(pdf.Image(i, Dpi), width * 96, height * 96);
        }).ToList();
    }

    private void Try(Action action)
    {
        try
        {
            MessageBar.IsOpen = false;
            action();
        }
        catch (Exception ex) when (ex is RuleException or IOException or UnauthorizedAccessException)
        {
            MessageBar.Title = "Nicht möglich";
            MessageBar.Message = ex.Message;
            MessageBar.IsOpen = true;
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnPrint(object sender, RoutedEventArgs e)
    {
        if (_printer != null) Try(() => _pdf.Print(_printer));
    }

    private void OnPrintWithDialog(object sender, RoutedEventArgs e) => Try(() => _pdf.PrintWithDialog(new ReportOutput.WindowHandle(this)));

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "PDF-Dateien (*.pdf)|*.pdf", DefaultExt = "pdf", FileName = Title + ".pdf", Title = "Als PDF speichern" };
        if (dialog.ShowDialog(this) == true) Try(() => File.WriteAllBytes(dialog.FileName, _pdf.Content));
    }
}
