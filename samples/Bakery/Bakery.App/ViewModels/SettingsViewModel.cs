using System.Reflection;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bakery.App;

/// <summary>Data folder, company data, printer, number counters, lock and versions (§8.2).</summary>
public sealed partial class SettingsViewModel : PageViewModel
{
    private const string DefaultPrinterText = "Windows-Standarddrucker";

    private readonly Action<string?> _busy;
    private byte[]? _newLogo;
    private string _logoFile = "";

    public SettingsViewModel(AppHost host, Action<string?> busy)
        : base(host)
    {
        _busy = busy;
        Printers = [DefaultPrinterText, .. host.Output.Printers];
        if (host.Settings.Printer is { } own && !Printers.Contains(own)) Printers = [.. Printers, own];
        Printer = host.Settings.Printer ?? DefaultPrinterText;
        Load();
    }

    public override string Title => "Einstellungen";

    public override PageKind Kind => PageKind.Settings;

    public override IRelayCommand? SaveShortcut => SaveCommand;

    // ------------------------------------------------------------------ company data

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial string Street { get; set; } = "";

    [ObservableProperty]
    public partial string PostalCode { get; set; } = "";

    [ObservableProperty]
    public partial string City { get; set; } = "";

    [ObservableProperty]
    public partial string TaxNumber { get; set; } = "";

    [ObservableProperty]
    public partial string VatId { get; set; } = "";

    [ObservableProperty]
    public partial string BankName { get; set; } = "";

    [ObservableProperty]
    public partial string Iban { get; set; } = "";

    [ObservableProperty]
    public partial string Bic { get; set; } = "";

    [ObservableProperty]
    public partial BitmapSource? Logo { get; set; }

    [ObservableProperty]
    public partial ErrorTexts Errors { get; set; } = new();

    private CompanyInfo Company => Data.Company with
    {
        Name = Name.Trim(),
        Street = Street.Trim(),
        PostalCode = PostalCode.Trim(),
        City = City.Trim(),
        TaxNumber = TaxNumber.Trim(),
        VatId = VatId.Trim(),
        BankName = BankName.Trim(),
        Iban = Iban.Trim(),
        Bic = Bic.Trim(),
        Logo = _logoFile,
    };

    public override bool HasUnsavedChanges => CanEdit && (Company != Data.Company || _newLogo != null);

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(Message) or nameof(Errors)) return;
        SaveCommand.NotifyCanExecuteChanged();
        DiscardCommand.NotifyCanExecuteChanged();
    }

    private bool CanSave => HasUnsavedChanges;

    private void Load()
    {
        CompanyInfo c = Data.Company;
        (Name, Street, PostalCode, City) = (c.Name, c.Street, c.PostalCode, c.City);
        (TaxNumber, VatId, BankName, Iban, Bic) = (c.TaxNumber, c.VatId, c.BankName, c.Iban, c.Bic);
        _logoFile = c.Logo;
        _newLogo = null;
        Errors = new ErrorTexts();
        Logo = null;
        if (_logoFile.Length > 0 && File.Exists(Store.Folder.PathOf(_logoFile))) TryLogo(File.ReadAllBytes(Store.Folder.PathOf(_logoFile)));
        OnPropertyChanged("");
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (SaveAll()) ShowSuccess("Firmendaten gespeichert");
    }

    public override bool SaveAll()
    {
        var errors = new FieldErrors();
        errors.Require(nameof(Name), Name, "Bitte den Firmennamen eingeben.");
        errors.Require(nameof(Street), Street, "Bitte die Straße eingeben.");
        errors.Require(nameof(PostalCode), PostalCode, "Bitte die Postleitzahl eingeben.");
        errors.Require(nameof(City), City, "Bitte den Ort eingeben.");
        if (TaxNumber.Trim().Length == 0 && VatId.Trim().Length == 0) errors[nameof(TaxNumber)] = "Bitte Steuernummer oder USt-IdNr. eingeben.";
        Errors = new ErrorTexts(errors);
        if (errors.Count > 0)
        {
            ShowError("Nicht gespeichert", "Bitte die markierten Felder prüfen.");
            return false;
        }
        if (!Try("Nicht gespeichert", () => Store.SaveCompany(Company, _newLogo))) return false;
        Load();
        return true;
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Discard()
    {
        Message = null;
        Load();
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void ChooseLogo()
    {
        if (Host.Dialogs.PickImage() is not { } file) return;
        Try("Logo nicht übernommen", () =>
        {
            byte[] content = File.ReadAllBytes(file);
            if (!TryLogo(content)) throw new RuleException("Die Datei ist kein Bild im Format PNG, JPEG oder BMP.");
            _newLogo = content;
            _logoFile = "logo" + Path.GetExtension(file).ToLowerInvariant();
            OnPropertyChanged(nameof(Logo));
        });
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void RemoveLogo()
    {
        Logo = null;
        _newLogo = null;
        _logoFile = "";
        OnPropertyChanged(nameof(Logo));
    }

    private bool TryLogo(byte[] content)
    {
        try
        {
            var decoder = BitmapDecoder.Create(new MemoryStream(content), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            if (decoder is not (PngBitmapDecoder or JpegBitmapDecoder or BmpBitmapDecoder)) return false;
            Logo = decoder.Frames[0];
            return true;
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException or IOException)
        {
            return false;
        }
    }

    // ------------------------------------------------------------------ data

    public string DataFolder => Host.DataFolder;

    public string LockText => Store.LockHolder == null ? "–" : Store.HasLock ? "Diese Anwendung (" + Store.LockHolder + ")" : Store.LockHolder.ToString();

    public string NextNumbers
    {
        get
        {
            int year = Host.Clock.Today().Year;
            return "Auftrag " + CompanyInfo.OrderNumber(year, Data.Company.NextOrderNumber(year)) + "  ·  Rechnung " + CompanyInfo.InvoiceNumber(year, Data.Company.NextInvoiceNumber(year));
        }
    }

    [RelayCommand]
    private void OpenFolder() => Try("Ordner kann nicht geöffnet werden", () =>
    {
        if (!Directory.Exists(DataFolder)) throw new RuleException("Den Ordner gibt es nicht.");
        Host.Dialogs.OpenInExplorer(DataFolder);
    });

    [RelayCommand]
    private async Task ChooseFolder()
    {
        if (Host.Dialogs.PickFolder(DataFolder) is not { } folder || string.Equals(folder, DataFolder, StringComparison.OrdinalIgnoreCase)) return;
        if (HasUnsavedChanges && !SaveAll()) return;
        bool create = !AppHost.HasData(folder);
        if (create && !await Host.Dialogs.ConfirmAsync("Beispieldaten anlegen?", "Der Ordner „" + folder + "“ enthält keine Daten. Sollen dort Beispieldaten angelegt werden?", "Anlegen")) return;
        await BusyAsync("Daten werden geöffnet …", "Ordner nicht geöffnet", () => Host.ChangeDataFolderAsync(folder, create), "Datenordner geöffnet");
    }

    [RelayCommand]
    private async Task Reset()
    {
        if (!await Host.Dialogs.ConfirmAsync("Beispieldaten zurücksetzen?",
            "Alle Kunden, Artikel, Aufträge und Rechnungen in „" + DataFolder + "“ werden durch die Beispieldaten ersetzt. Das kann nicht rückgängig gemacht werden.", "Zurücksetzen")) return;
        await BusyAsync("Beispieldaten werden angelegt …", "Nicht zurückgesetzt", Host.ResetAsync, "Beispieldaten zurückgesetzt");
    }

    private async Task BusyAsync(string busy, string failed, Func<Task> action, string done)
    {
        _busy(busy);
        bool ok;
        try
        {
            ok = await TryAsync(failed, action);
        }
        finally
        {
            _busy(null);
        }
        Load();
        if (ok) ShowSuccess(done);
    }

    // ------------------------------------------------------------------ printer, versions

    public IReadOnlyList<string> Printers { get; }

    [ObservableProperty]
    public partial string Printer { get; set; }

    public string PrinterError => Printer is { } p && p != DefaultPrinterText && !Host.Output.IsValid(p) ? "Dieser Drucker ist nicht installiert oder nicht erreichbar."
        : Printer == DefaultPrinterText && Host.Output.DefaultPrinter == null ? "Windows hat keinen Standarddrucker." : "";

    public string PrinterNote => Printer == DefaultPrinterText && Host.Output.DefaultPrinter is { } name ? "Zurzeit: " + name : "";

    partial void OnPrinterChanged(string value)
    {
        string? printer = value == DefaultPrinterText ? null : value;
        if (value != null && printer != Host.Settings.Printer) Try("Nicht gespeichert", () => Host.SaveSettings(Host.Settings with { Printer = printer }));
        OnPropertyChanged(nameof(PrinterError));
        OnPropertyChanged(nameof(PrinterNote));
    }

    public string Versions => "Krümel & Kringel " + Version(typeof(SettingsViewModel).Assembly) + "  ·  SimpleReports " + Version(typeof(SimpleReports.ReportEngine).Assembly);

    private static string Version(Assembly assembly) =>
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? assembly.GetName().Version?.ToString() ?? "";
}
