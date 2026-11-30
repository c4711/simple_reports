using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimpleReports.Diagnostics;
using Wpf.Ui.Controls;

namespace Bakery.App;

/// <summary>The main window: the band, the current page and the way between the pages.</summary>
public sealed partial class MainViewModel : ObservableObject, INavigator
{
    private readonly AppHost _host;
    private bool _asking;

    public MainViewModel(AppHost host)
    {
        _host = host;
        host.Navigator = this;
        host.DataOpened += (_, _) =>
        {
            OnPropertyChanged(nameof(BandText));
            OnPropertyChanged(nameof(IsReadOnly));
        };
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WindowTitle))]
    public partial PageViewModel? CurrentPage { get; set; }

    /// <summary>What takes a moment (the first start, resetting the data); null when nothing does.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    public partial string? BusyText { get; set; }

    public bool IsBusy => BusyText != null;

    public string WindowTitle => CurrentPage == null ? "Krümel & Kringel" : "Krümel & Kringel – " + CurrentPage.Title;

    public bool IsReadOnly => _host.Store.IsReadOnly && !IsBusy;

    public string BandText => IsReadOnly ? "Schreibgeschützt – " + _host.Store.ReadOnlyReason : "Beispieldaten – " + _host.DataFolder;

    /// <summary>Opens the data and shows the overview.</summary>
    public async Task StartAsync()
    {
        BusyText = "Daten werden geöffnet …";
        string? problem = null;
        try
        {
            await _host.OpenAsync();
        }
        catch (Exception ex) when (ex is RuleException or DataFileException or ReportException or IOException or UnauthorizedAccessException)
        {
            problem = ex.Message;
        }
        finally
        {
            BusyText = null;
            OnPropertyChanged(nameof(BandText));
            OnPropertyChanged(nameof(IsReadOnly));
        }
        PageViewModel overview = Create(PageKind.Overview);
        if (problem != null) overview.Message = new PageMessage(InfoBarSeverity.Error, "Die Daten konnten nicht geöffnet werden", problem);
        CurrentPage = overview;
    }

    [RelayCommand]
    public async Task ShowAsync(PageKind page)
    {
        if (await MayLeaveAsync()) CurrentPage = Create(page);
    }

    public async Task ShowOrderAsync(string? orderNo)
    {
        if (await MayLeaveAsync()) CurrentPage = new OrderViewModel(_host, orderNo);
    }

    /// <summary>True when the current page has nothing to lose, or the user saved or discarded it (BK-R07).</summary>
    public async Task<bool> MayLeaveAsync()
    {
        if (IsBusy || _asking) return false;
        if (CurrentPage is not { HasUnsavedChanges: true } page) return true;
        _asking = true;
        try
        {
            return await _host.Dialogs.AskUnsavedAsync(page.Title) switch
            {
                UnsavedChoice.Save => page.SaveAll(),
                UnsavedChoice.Discard => true,
                _ => false,
            };
        }
        finally
        {
            _asking = false;
        }
    }

    [RelayCommand]
    private void New() => Run(CurrentPage?.New);

    [RelayCommand]
    private void Save() => Run(CurrentPage?.SaveShortcut);

    [RelayCommand]
    private void Print() => Run(CurrentPage?.PrintShortcut);

    [RelayCommand]
    private void PrintDialog() => Run(CurrentPage?.PrintDialogShortcut);

    private static void Run(IRelayCommand? command)
    {
        if (command != null && command.CanExecute(null)) command.Execute(null);
    }

    private PageViewModel Create(PageKind page) => page switch
    {
        PageKind.Orders => new OrdersViewModel(_host),
        PageKind.Customers => new CustomersViewModel(_host),
        PageKind.Products => new ProductsViewModel(_host),
        PageKind.PaymentTerms => new PaymentTermsViewModel(_host),
        PageKind.Reports => new ReportsViewModel(_host),
        PageKind.Settings => new SettingsViewModel(_host, text => BusyText = text),
        _ => new OverviewViewModel(_host),
    };
}
