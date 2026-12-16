using System.Diagnostics;
using System.Drawing.Printing;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Bakery.App;
using SimpleReports;
using SimpleReports.Pdf;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using PageKind = Bakery.App.PageKind;

namespace Bakery.Tests;

/// <summary>Answers the pages' questions as the test says.</summary>
internal sealed class TestDialogs : IDialogs
{
    public bool Confirm { get; set; } = true;

    public UnsavedChoice Unsaved { get; set; } = UnsavedChoice.Cancel;

    public DateOnly? Date { get; set; }

    public string? File { get; set; }

    public List<string> Asked { get; } = [];

    public Task<bool> ConfirmAsync(string title, string text, string action)
    {
        Asked.Add(title + " " + text);
        return Task.FromResult(Confirm);
    }

    public Task<UnsavedChoice> AskUnsavedAsync(string page)
    {
        Asked.Add(page);
        return Task.FromResult(Unsaved);
    }

    public Task<DateOnly?> AskDateAsync(string title, string text, DateOnly initial) => Task.FromResult<DateOnly?>(Date ?? initial);

    public string? PickPdfFile(string name) => File;

    public string? PickFolder(string initial) => File;

    public string? PickImage() => File;

    public void OpenInExplorer(string folder) => Asked.Add(folder);
}

/// <summary>Records what would be shown and printed; renders each report, so its errors appear.</summary>
internal sealed class TestOutput : IReportOutput
{
    public List<string> Calls { get; } = [];

    public IReadOnlyList<string> Printers => ["Drucker A", "Drucker B"];

    public string? DefaultPrinter { get; set; } = "Drucker A";

    public bool IsValid(string printer) => Printers.Contains(printer);

    private void Add(string call, Report report)
    {
        report.RenderPdf(Stream.Null);
        Calls.Add(call + " " + report.Name);
    }

    public void Preview(Report report, string? printer) => Add("preview>" + printer, report);

    public void Preview(Report report, string? printer, PdfOptions? pdfOptions)
    {
        if (pdfOptions == null)
        {
            Add("preview>" + printer, report);
            return;
        }
        report.RenderPdf(Stream.Null, pdfOptions);
        Calls.Add("preview>" + printer + " " + report.Name);
    }

    public void Print(Report report, string printer) => Add("print>" + printer, report);

    public void PrintWithDialog(Report report) => Add("dialog", report);

    public void PreviewPdf(string file, string title, string? printer) => Calls.Add("preview>" + printer + " " + Path.GetFileName(file));

    public void PrintPdf(string file, string printer) => Calls.Add("print>" + printer + " " + Path.GetFileName(file));

    public void PrintPdfWithDialog(string file) => Calls.Add("dialog " + Path.GetFileName(file));
}

/// <summary>The application without its window, on a home folder of its own.</summary>
internal sealed class TestApp : IDisposable
{
    public TestApp()
    {
        Host = new AppHost(Home.File("home"), AppContext.BaseDirectory, Clock, Dialogs, Output);
        Main = new MainViewModel(Host);
        Main.StartAsync().GetAwaiter().GetResult();
        Assert.Null(Main.CurrentPage!.Message);
    }

    public TempFolder Home { get; } = new();

    public FixedClock Clock { get; } = new(Kit.Now);

    public TestDialogs Dialogs { get; } = new();

    public TestOutput Output { get; } = new();

    public AppHost Host { get; }

    public MainViewModel Main { get; }

    public T Show<T>(PageKind page)
        where T : PageViewModel
    {
        Main.ShowAsync(page).GetAwaiter().GetResult();
        return Assert.IsType<T>(Main.CurrentPage);
    }

    public OrderViewModel Order(string? orderNo)
    {
        Main.ShowOrderAsync(orderNo).GetAwaiter().GetResult();
        return Assert.IsType<OrderViewModel>(Main.CurrentPage);
    }

    public void Dispose()
    {
        Host.Dispose();
        Home.Dispose();
    }
}

/// <summary>The pages' view models: what the user can do, without windows.</summary>
public sealed class PageTests
{
    [Fact]
    public void TheFirstStartCreatesTheSampleDataWithItsArchive()
    {
        using var app = new TestApp();
        Assert.False(app.Host.Store.IsReadOnly);
        Assert.Equal(45, app.Host.Store.Data.Invoices.Count);
        Assert.Equal(45, Directory.GetFiles(app.Host.Store.Folder.PathOf("invoices"), "RE-*.pdf").Length);
        Assert.Contains(Kit.Lines(File.ReadAllBytes(app.Host.Store.Folder.PathOf(app.Host.Store.Data.Invoices[0].PdfFile))), l => l.Contains("Rechnung RE-2026-00001"));
        Assert.StartsWith("Beispieldaten", app.Main.BandText);
        Assert.NotEmpty(Assert.IsType<OverviewViewModel>(app.Main.CurrentPage).Payments);
    }

    [Fact]
    public async Task AnOrderGoesThroughItsWorkflow()
    {
        // Use cases 1 to 5 (§4).
        using var app = new TestApp();
        OrderViewModel page = app.Order(null);
        page.CustomerText = "wendling";
        page.CommitCustomerText();
        Assert.Equal("10014 Theresa Wendlinger, München", page.CustomerText);
        Assert.Equal("N30", page.PaymentTerm);
        page.ProductText = "velvet";
        Assert.True(page.CommitProductText());
        page.ProductText = "muffin";   // not one product
        Assert.False(page.CommitProductText());
        page.Add(app.Host.Store.Data.Product(1403)!);
        page.Add(app.Host.Store.Data.Product(1901)!);
        (page.Lines[0].Quantity, page.Lines[1].Quantity, page.Lines[2].Quantity) = ("12", "2", "3");
        Assert.Equal(("90,50 €", "7,24 €", "97,74 €"), (page.NetText, page.VatText, page.GrossText));
        Assert.True(page.HasUnsavedChanges);
        page.SaveCommand.Execute(null);
        Assert.Equal("Auftrag A-2026-00061", page.Heading);
        Assert.False(page.HasUnsavedChanges);

        page.Lines[0].UnitPrice = "3,50";
        Assert.True(page.Lines[0].PriceOverridden);
        page.Lines[0].UnitPrice = "3,60";
        Assert.False(page.Lines[0].PriceOverridden);
        Assert.False(page.HasUnsavedChanges);

        foreach (string text in new[] { "Auftrag bestätigen", "Als fertig melden" })
        {
            Assert.Equal(text, page.PrimaryText);
            await page.PrimaryCommand.ExecuteAsync(null);
        }
        Assert.Equal(OrderState.Ready, page.State);
        Assert.False(page.CanEditAll);

        app.Dialogs.Confirm = false;
        await page.PrimaryCommand.ExecuteAsync(null);
        Assert.Equal(OrderState.Ready, page.State);
        Assert.Contains("RE-2026-00046 über 97,74 €", app.Dialogs.Asked.Last());
        app.Dialogs.Confirm = true;
        await page.PrimaryCommand.ExecuteAsync(null);
        Assert.Equal(OrderState.Invoiced, page.State);
        Assert.Equal(["preview>Drucker A Rechnung"], app.Output.Calls);
        Assert.True(File.Exists(app.Host.Store.Folder.PathOf(@"invoices\RE-2026-00046.pdf")));

        // From now on the archived file (BK-R15).
        page.ShowArchivedInvoiceCommand.Execute(null);
        app.Main.PrintCommand.Execute(null);
        app.Main.PrintDialogCommand.Execute(null);
        Assert.Equal(["preview>Drucker A RE-2026-00046.pdf", "print>Drucker A RE-2026-00046.pdf", "dialog RE-2026-00046.pdf"], app.Output.Calls.Skip(1));
        await page.PrimaryCommand.ExecuteAsync(null);
        Assert.Equal(OrderState.Paid, page.State);
        Assert.False(page.ShowPrimary);
        Assert.Equal(Kit.Today, app.Host.Store.Data.Order("A-2026-00061")!.PaymentDate);
    }

    [Fact]
    public void ALostArchiveFileIsMadeAgainFromTheStoredData()
    {
        using var app = new TestApp();
        Invoice invoice = app.Host.Store.Data.Invoices[3];
        string file = app.Host.Store.Folder.PathOf(invoice.PdfFile);
        byte[] archived = File.ReadAllBytes(file);
        File.Delete(file);
        app.Order(invoice.OrderNo).PrintInvoiceCommand.Execute(null);
        Assert.Equal(["print>Drucker A " + invoice.InvoiceNo + ".pdf"], app.Output.Calls);
        Assert.Equal(archived, File.ReadAllBytes(file));
    }

    [Fact]
    public void AReportErrorIsAMessageOfThePage()
    {
        // BK-R23: codes and messages, no crash.
        using var app = new TestApp();
        ReportsViewModel page = app.Show<ReportsViewModel>(PageKind.Reports);
        File.WriteAllText(app.Host.Store.Folder.PathOf("orders.csv"), "broken\r\n1\r\n");
        page.Day = Kit.Today.AddDays(-1).ToDateTime(TimeOnly.MinValue);
        page.PreviewDayCommand.Execute(null);
        Assert.Equal("Bericht konnte nicht erstellt werden", page.Message!.Title);
        Assert.Contains("SR3025", page.Message.Text);
        Assert.Empty(app.Output.Calls);
    }

    [Fact]
    public void ReportsArePreviewedPrintedAndSaved()
    {
        using var app = new TestApp();
        ReportsViewModel page = app.Show<ReportsViewModel>(PageKind.Reports);
        page.InvoiceText = "RE-2026-00002";
        page.CommitInvoiceText();
        page.PreviewInvoiceCommand.Execute(null);
        page.PrintInvoiceCommand.Execute(null);
        page.PrintInvoiceWithDialogCommand.Execute(null);
        app.Host.SaveSettings(app.Host.Settings with { Printer = "Drucker B" });
        page.PreviewDayCommand.Execute(null);
        page.PrintDayCommand.Execute(null);
        page.PrintDayWithDialogCommand.Execute(null);
        Assert.Equal(["preview>Drucker A RE-2026-00002.pdf", "print>Drucker A RE-2026-00002.pdf", "dialog RE-2026-00002.pdf",
            "preview>Drucker B Tagesumsatz", "print>Drucker B Tagesumsatz", "dialog Tagesumsatz"], app.Output.Calls);

        app.Dialogs.File = app.Home.File("a.pdf");
        page.SaveInvoiceCommand.Execute(null);
        Assert.Equal(File.ReadAllBytes(app.Host.Store.Folder.PathOf(@"invoices\RE-2026-00002.pdf")), File.ReadAllBytes(app.Dialogs.File));
        app.Dialogs.File = app.Home.File("b.pdf");
        page.SaveDayCommand.Execute(null);
        Assert.Contains(Kit.Lines(File.ReadAllBytes(app.Dialogs.File)), l => l.Contains("Tagesumsatz Dienstag, 24.11.2026"));

        app.Output.DefaultPrinter = null;
        app.Host.SaveSettings(app.Host.Settings with { Printer = null });
        page.PrintDayCommand.Execute(null);
        Assert.Contains("Standarddrucker", page.Message!.Text);
    }

    [Fact]
    public async Task MasterDataKeepsChangesPerRecordAndAsksBeforeLeaving()
    {
        // BK-R02, BK-R05, BK-R07.
        using var app = new TestApp();
        CustomersViewModel page = app.Show<CustomersViewModel>(PageKind.Customers);
        page.Editor!.Name = "Erster";
        page.Selected = page.Rows[1];
        page.Editor!.City = "";
        page.Selected = page.Rows[0];
        Assert.Equal("Erster", page.Editor!.Name);
        Assert.True(page.Rows[0].IsChanged && page.Rows[1].IsChanged && !page.Rows[2].IsChanged);

        await app.Main.ShowAsync(PageKind.Products);
        Assert.Same(page, app.Main.CurrentPage);   // cancelled
        app.Dialogs.Unsaved = UnsavedChoice.Save;
        await app.Main.ShowAsync(PageKind.Products);
        Assert.Same(page, app.Main.CurrentPage);   // the second record cannot be saved
        Assert.Equal("Bitte einen Ort eingeben.", page.Editor!.Errors["City"]);
        Assert.Equal("Erster", app.Host.Store.Data.Customer(10001)!.Name);
        app.Dialogs.Unsaved = UnsavedChoice.Discard;
        app.Show<ProductsViewModel>(PageKind.Products);
        Assert.Equal("Köln", app.Host.Store.Data.Customer(10002)!.City);
    }

    [Fact]
    public async Task MasterDataIsCreatedSearchedDeactivatedAndDeleted()
    {
        using var app = new TestApp();
        ProductsViewModel page = app.Show<ProductsViewModel>(PageKind.Products);
        Assert.Equal(31, page.Rows.Count);
        page.ShowInactive = true;
        Assert.Equal(32, page.Rows.Count);
        page.Search = "donut himb";
        Assert.Equal("1305", Assert.Single(page.Rows).Number);
        page.Search = "";
        page.ShowInactive = false;

        page.AddCommand.Execute(null);
        Assert.True(page.Editor!.IsNew);
        (page.Editor.Name, page.Editor.Category, page.Editor.UnitPrice) = ("Papiertüte", "Zubehör", "0,2");
        page.SaveCommand.Execute(null);
        Assert.Equal((1905, 0.20m), (app.Host.Store.Data.Product(1905)!.ProductNo, app.Host.Store.Data.Product(1905)!.UnitPrice));
        Assert.Equal("1905", page.Selected!.Number);
        Assert.False(page.Editor!.IsNew);

        page.DeactivateCommand.Execute(null);
        Assert.False(app.Host.Store.Data.Product(1905)!.Active);
        Assert.Equal("Aktivieren", page.DeactivateText);
        await page.RemoveCommand.ExecuteAsync(null);
        Assert.Null(app.Host.Store.Data.Product(1905));

        page.Selected = page.Rows.First(r => app.Host.Store.Data.Orders.Any(o => o.Lines.Any(l => l.ProductNo == (int)r.Key)));
        await page.RemoveCommand.ExecuteAsync(null);
        Assert.Contains("nur deaktiviert", page.Message!.Text);
    }

    [Fact]
    public void APaymentTermShowsItsTextOnAnInvoiceOfToday()
    {
        using var app = new TestApp();
        PaymentTermsViewModel page = app.Show<PaymentTermsViewModel>(PageKind.PaymentTerms);
        page.Selected = page.Rows.Single(r => r.Number == "S2N30");
        Assert.Equal("Innerhalb von 10 Tagen 2 % Skonto, 30 Tage netto, fällig am 24.12.2026.\nBei Zahlung bis 04.12.2026 abzüglich 2 % Skonto (2,00 €): 98,00 €.", page.Editor!.Preview);
        page.Editor.NetDays = "x";
        Assert.Equal("", page.Editor.Preview);
    }

    [Fact]
    public void OrdersAreFilteredByStateDateAndText()
    {
        using var app = new TestApp();
        OrdersViewModel page = app.Show<OrdersViewModel>(PageKind.Orders);
        int all = page.Rows.Count;
        Assert.Equal(all, new[] { "Offen", "Berechnet", "Bezahlt", "Storniert" }.Sum(f =>
        {
            page.Filter = f;
            return page.Rows.Count;
        }));
        page.Filter = "Alle";
        page.Search = "wendlinger";
        Assert.All(page.Rows, r => Assert.Equal("Theresa Wendlinger", r.Customer));
        page.Search = "RE-2026-00007";
        Assert.Single(page.Rows);
        page.Search = "";
        page.From = page.To = new DateTime(2026, 11, 10);
        Assert.Equal(5, page.Rows.Count);
    }

    [Fact]
    public async Task SettingsChangeCompanyPrinterFolderAndReset()
    {
        using var app = new TestApp();
        SettingsViewModel page = app.Show<SettingsViewModel>(PageKind.Settings);
        Assert.False(page.HasUnsavedChanges);
        page.Name = "";
        page.SaveCommand.Execute(null);
        Assert.NotEqual("", page.Errors["Name"]);
        page.Name = "Kringel & Krümel";
        app.Dialogs.File = Path.Combine(Kit.Root, "samples", "features", "images", "check.bmp");
        page.ChooseLogoCommand.Execute(null);
        Assert.True(page.HasUnsavedChanges);
        page.SaveCommand.Execute(null);
        Assert.Equal(("Kringel & Krümel", "logo.bmp"), (app.Host.Store.Data.Company.Name, app.Host.Store.Data.Company.Logo));
        Assert.True(File.Exists(app.Host.Store.Folder.PathOf("logo.bmp")));
        app.Dialogs.File = Path.Combine(Kit.Root, "LICENSE");
        page.ChooseLogoCommand.Execute(null);
        Assert.Contains("kein Bild", page.Message!.Text);

        page.Printer = "Drucker B";
        Assert.Equal("Drucker B", app.Host.Printer);
        Assert.Equal("", page.PrinterError);

        await page.ResetCommand.ExecuteAsync(null);
        Assert.Equal("Krümel & Kringel GmbH", page.Name);
        Assert.False(app.Main.IsBusy || app.Host.Store.IsReadOnly);

        app.Dialogs.File = app.Home.File("other");
        Directory.CreateDirectory(app.Dialogs.File);
        await page.ChooseFolderCommand.ExecuteAsync(null);
        Assert.Equal(app.Dialogs.File, app.Host.Store.Folder.FullPath);
        Assert.Equal(45, app.Host.Store.Data.Invoices.Count);
        Assert.EndsWith("other", app.Main.BandText);
    }

    [Fact]
    public async Task AReadOnlyInstanceChangesNothing()
    {
        // BK-R35.
        using var app = new TestApp();
        using var second = new AppHost(app.Host.Home, AppContext.BaseDirectory, app.Clock, app.Dialogs, app.Output);
        var main = new MainViewModel(second);
        await main.StartAsync();
        Assert.True(main.IsReadOnly);
        Assert.StartsWith("Schreibgeschützt", main.BandText);
        await main.ShowAsync(PageKind.Customers);
        var page = (CustomersViewModel)main.CurrentPage!;
        Assert.False(page.CanSave || page.CanDelete || page.AddCommand.CanExecute(null) || page.HasUnsavedChanges);
        Invoice invoice = second.Store.Data.Invoices[0];
        await main.ShowOrderAsync(invoice.OrderNo);
        var order = (OrderViewModel)main.CurrentPage!;
        Assert.True(order.ShowInvoice && !order.ShowPrimary && !order.ShowSave);
    }
}

/// <summary>The window and the pages in XAML, on a thread of their own: they load, bind and are ready for UI tests (§8.1).</summary>
public sealed class ViewTests
{
    /// <summary>One WPF application per process.</summary>
    private static readonly Lazy<Dispatcher> Ui = new(() =>
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = Texts.German;
            // Not Bakery.App.App: its start would open the data of this user. The resources are those of App.xaml.
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            application.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ThemesDictionary { Theme = ApplicationTheme.Light });
            application.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ControlsDictionary());
            application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Bakery;component/Views/Styles.xaml") });
            FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage("de-DE")));
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.Result;
    });

    private sealed class BindingErrors : TraceListener
    {
        public List<string> Messages { get; } = [];

        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message) => Messages.Add(message ?? "");
    }

    private static void Pump(DispatcherPriority priority = DispatcherPriority.ContextIdle) => Dispatcher.CurrentDispatcher.Invoke(() => { }, priority);

    private static IEnumerable<DependencyObject> Tree(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (DependencyObject inside in Tree(child)) yield return inside;
        }
    }

    /// <summary>A control of our XAML, not a part of another control's template.</summary>
    private static bool IsOwnControl(DependencyObject element) =>
        element is FrameworkElement { TemplatedParent: null or ContentPresenter } and (ButtonBase or System.Windows.Controls.TextBox or Selector or DatePicker or AutoSuggestBox or Slider)
        && element is not TabItem;

    [Theory]
    [InlineData(ApplicationTheme.Light)]
    [InlineData(ApplicationTheme.Dark)]
    public void EveryPageLoadsWithoutBindingErrorsAndItsControlsHaveAutomationIds(ApplicationTheme theme)
    {
        using var app = new TestApp();
        Ui.Value.Invoke(() =>
        {
            var errors = new BindingErrors();
            PresentationTraceSources.Refresh();
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
            PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            // Outside the screen: nothing flashes and nothing takes the focus.
            var window = new Bakery.App.Views.MainWindow(app.Main) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0 };
            window.Show();
            SystemThemeWatcher.UnWatch(window);
            ApplicationThemeManager.Apply(theme, WindowBackdropType.None);
            try
            {
                var pages = new List<(string Name, Action Show)>();
                foreach (PageKind kind in Enum.GetValues<PageKind>()) pages.Add((kind.ToString(), () => _ = app.Main.ShowAsync(kind)));
                foreach (OrderState state in Enum.GetValues<OrderState>())
                    pages.Add(("Order" + state, () => _ = app.Main.ShowOrderAsync(app.Host.Store.Data.Orders.First(o => o.State == state).OrderNo)));
                pages.Add(("OrderNew", () => _ = app.Main.ShowOrderAsync(null)));
                foreach ((string name, Action show) in pages)
                {
                    show();
                    Pump();
                    Shot(window, theme + "-" + name);
                    string[] missing = Tree(window).Where(IsOwnControl).Where(e => ((FrameworkElement)e).IsVisible && AutomationProperties.GetAutomationId(e).Length == 0)
                        .Select(e => e.GetType().Name + " " + (e as ContentControl)?.Content).ToArray();
                    Assert.True(missing.Length == 0, name + ": " + string.Join(", ", missing));
                    // A path that does not exist; WPF-UI's templates also look for ancestors before they are in the tree.
                    string[] own = errors.Messages.Where(m => m.Contains("path error")).Distinct().ToArray();
                    Assert.True(own.Length == 0, name + ": " + string.Join("\n", own));
                }
            }
            finally
            {
                PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);
                window.Close();
            }
        });
    }

    [Fact]
    public void ThePreviewOfAnArchivedInvoiceShowsItsPages()
    {
        using var app = new TestApp();
        Invoice invoice = app.Host.Store.Data.Invoices.First(i => app.Host.Store.Data.Order(i.OrderNo)!.Lines.Count > 30);
        Ui.Value.Invoke(() =>
        {
            var pdf = new ArchivedPdf(app.Host.Store.Folder.PathOf(invoice.PdfFile));
            var window = new Bakery.App.Views.PdfPreviewWindow(pdf, invoice.InvoiceNo, null) { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0 };
            window.Show();
            Pump();
            Shot(window, "PdfPreview");
            Assert.Equal(pdf.PageCount, window.Pages.Items.Count);
            Assert.False(window.PrintButton.IsEnabled);
            window.Close();
        });
    }

    /// <summary>With SR_BAKERY_SHOTS set to a folder, each page is also saved as an image, to look at both themes.</summary>
    private static void Shot(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("SR_BAKERY_SHOTS") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream file = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }
}

/// <summary>Reprints of archived invoices (BK-R15).</summary>
public sealed class ArchivedPdfTests
{
    private const string PdfPrinter = "Microsoft Print to PDF";

    [Fact]
    public void PagesAreDrawnInTheSizeOfThePaper()
    {
        using var f = new ReportFixture();
        using var folder = new TempFolder();
        string file = folder.File("a.pdf");
        File.WriteAllBytes(file, f.Pdf(f.Data.Invoices[0]));
        var pdf = new ArchivedPdf(file);
        Assert.Equal(1, pdf.PageCount);
        Assert.Equal((8.27, 11.69), (Math.Round(pdf.PageSize(0).Width, 2), Math.Round(pdf.PageSize(0).Height, 2)));
        BitmapSource image = pdf.Image(0, 100);
        Assert.InRange(image.PixelWidth, 826, 828);
        var pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
        new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, image.PixelWidth * 4, 0);
        Assert.InRange(pixels.Count(b => b < 64), 1000, pixels.Length / 4);   // there is something on the page
        File.Delete(file);   // not kept open

        File.WriteAllText(folder.File("b.pdf"), "no pdf");
        Assert.Throws<RuleException>(() => new ArchivedPdf(folder.File("b.pdf")));
        Assert.Throws<RuleException>(() => new ArchivedPdf(folder.File("missing.pdf")));
        Assert.Throws<RuleException>(() => pdf.Print("SimpleReports no such printer"));
    }

    [Fact]
    [Trait("Category", "Print")]
    public void AReprintHasThePagesOfTheArchivedFile()
    {
        Assert.True(PrinterSettings.InstalledPrinters.Cast<string>().Contains(PdfPrinter), PdfPrinter + " is not installed.");
        using var f = new ReportFixture();
        using var folder = new TempFolder();
        File.WriteAllBytes(folder.File("a.pdf"), f.Pdf(f.Data.Invoices.First(i => f.Data.Order(i.OrderNo)!.Lines.Count > 30)));
        string printed = folder.File("printed.pdf");
        var pdf = new ArchivedPdf(folder.File("a.pdf"));
        pdf.Print(PdfPrinter, printed);

        ArchivedPdf? result = null;
        for (int i = 0; i < 300 && result == null; i++)
        {
            Thread.Sleep(100);
            try
            {
                result = new ArchivedPdf(printed);
            }
            catch (RuleException)
            {
                // Still being written.
            }
        }
        Assert.NotNull(result);
        Assert.Equal(pdf.PageCount, result!.PageCount);
        Assert.Equal((8.27, 11.69), (Math.Round(result.PageSize(0).Width, 2), Math.Round(result.PageSize(0).Height, 2)));
    }
}
