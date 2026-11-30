using System.Text.Json;

namespace Bakery.App;

/// <summary><c>settings.json</c> in the application's home folder: what belongs to this user, not to the data.</summary>
public sealed record AppSettings
{
    /// <summary>The data folder; null for the default, <c>data</c> in the home folder.</summary>
    public string? DataFolder { get; init; }

    /// <summary>The printer for „Drucken“; null for the Windows default printer.</summary>
    public string? Printer { get; init; }
}

/// <summary>What the pages share: the open data, the reports, the settings and the windows' services.</summary>
public sealed class AppHost : IDisposable
{
    private readonly string _settingsFile;

    /// <param name="home">The folder of the settings and of the default data folder.</param>
    /// <param name="programFolder">Where <c>Reports</c> and <c>SampleData</c> lie.</param>
    public AppHost(string home, string programFolder, IClock clock, IDialogs dialogs, IReportOutput output)
    {
        Home = home;
        Clock = clock;
        Dialogs = dialogs;
        Output = output;
        ReportsFolder = Path.Combine(programFolder, "Reports");
        SampleFolder = Path.Combine(programFolder, "SampleData");
        _settingsFile = Path.Combine(home, "settings.json");
        Settings = LoadSettings();
        // Nothing is opened yet: the window shows first, and the first start creates the sample data.
        Store = BakeryStore.Open(Path.Combine(home, "not-opened"), clock);
        Reports = new ReportService(ReportsFolder, Store.Folder.FullPath, clock);
    }

    public string Home { get; }

    public IClock Clock { get; }

    public IDialogs Dialogs { get; }

    public IReportOutput Output { get; }

    public string ReportsFolder { get; }

    public string SampleFolder { get; }

    public AppSettings Settings { get; private set; }

    public BakeryStore Store { get; private set; }

    public ReportService Reports { get; private set; }

    /// <summary>Set by the main window's view model.</summary>
    public INavigator Navigator { get; set; } = null!;

    public string DefaultDataFolder => Path.Combine(Home, "data");

    public string DataFolder => Settings.DataFolder ?? DefaultDataFolder;

    /// <summary>The printer „Drucken“ uses; null when Windows has none.</summary>
    public string? Printer => Settings.Printer ?? Output.DefaultPrinter;

    /// <summary>After another data folder has been opened or the sample data has been reset.</summary>
    public event EventHandler? DataOpened;

    /// <summary>Opens the data folder of the settings; the first start creates the sample data (BK-R30).</summary>
    public async Task OpenAsync()
    {
        if (Settings.DataFolder == null && !HasData(DefaultDataFolder)) await CreateSampleDataAsync(DefaultDataFolder);
        Open(DataFolder);
    }

    /// <summary>Replaces the data by the sample data (BK-R31).</summary>
    public async Task ResetAsync()
    {
        if (!Store.HasLock && Store.LockHolder != null)
            throw new RuleException("Die Daten sind geöffnet von " + Store.LockHolder + ".");
        string folder = DataFolder;
        Store.Dispose();
        try
        {
            await CreateSampleDataAsync(folder);
        }
        finally
        {
            Open(folder);
        }
    }

    public async Task ChangeDataFolderAsync(string folder, bool createSampleData)
    {
        if (createSampleData) await CreateSampleDataAsync(folder);
        SaveSettings(Settings with { DataFolder = string.Equals(folder, DefaultDataFolder, StringComparison.OrdinalIgnoreCase) ? null : folder });
        Open(folder);
    }

    public static bool HasData(string folder) => DataFiles.Names.Any(n => File.Exists(Path.Combine(folder, n)));

    public void SaveSettings(AppSettings settings)
    {
        Directory.CreateDirectory(Home);
        File.WriteAllText(_settingsFile, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        Settings = settings;
    }

    private async Task CreateSampleDataAsync(string folder)
    {
        DateOnly today = Clock.Today();
        await Task.Run(() =>
        {
            using FolderLock? held = FolderLock.TryAcquire(folder, Clock, out LockHolder? holder);
            if (held == null) throw new RuleException(holder == null ? "In den Ordner kann nicht geschrieben werden." : "Die Daten sind geöffnet von " + holder + ".");
            using var reports = new ReportService(ReportsFolder, folder, Clock);
            // The letterhead's logo must be there before the first invoice is rendered.
            string logo = Path.Combine(SampleFolder, "logo.png");
            if (File.Exists(logo)) File.Copy(logo, Path.Combine(folder, "logo.png"), true);
            SampleData.Reset(folder, SampleFolder, today, reports.RenderInvoice);
        });
    }

    private void Open(string folder)
    {
        Store.Dispose();
        Reports.Dispose();
        Store = BakeryStore.Open(folder, Clock);
        Reports = new ReportService(ReportsFolder, folder, Clock);
        DataOpened?.Invoke(this, EventArgs.Empty);
    }

    private AppSettings LoadSettings()
    {
        try
        {
            return File.Exists(_settingsFile) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_settingsFile)) ?? new AppSettings() : new AppSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }

    public void Dispose()
    {
        Store.Dispose();
        Reports.Dispose();
    }
}

public enum PageKind
{
    Overview,
    Orders,
    Customers,
    Products,
    PaymentTerms,
    Reports,
    Settings,
}

/// <summary>Moves between the pages; asks about unsaved changes first (BK-R07).</summary>
public interface INavigator
{
    Task ShowAsync(PageKind page);

    /// <summary>The order page; null for a new order.</summary>
    Task ShowOrderAsync(string? orderNo);
}
