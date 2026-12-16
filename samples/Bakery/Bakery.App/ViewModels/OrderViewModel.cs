using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimpleReports;

namespace Bakery.App;

/// <summary>An entry of a search box: the text is what is searched and shown.</summary>
public sealed record Choice<T>(T Value, string Text)
{
    public override string ToString() => Text;
}

public static class Choices
{
    public static IReadOnlyList<Choice<Customer>> Customers(BakeryData data, int? current) =>
        data.Customers.Where(c => c.Active || c.CustomerNo == current).OrderBy(c => c.CustomerNo).Select(c => new Choice<Customer>(c, Text(c))).ToList();

    public static IReadOnlyList<Choice<Product>> Products(BakeryData data) =>
        data.Products.Where(p => p.Active).OrderBy(p => p.ProductNo).Select(p => new Choice<Product>(p, p.ProductNo + " " + p.Name)).ToList();

    public static IReadOnlyList<Choice<Invoice>> Invoices(BakeryData data) =>
        data.Invoices.OrderByDescending(i => i.InvoiceNo, StringComparer.Ordinal).Select(i => new Choice<Invoice>(i, Text(i))).ToList();

    public static string Text(Customer c) => c.CustomerNo + " " + c.Name + ", " + c.City;

    public static string Text(Invoice i) => i.InvoiceNo + " " + i.Name + ", " + Texts.Money(i.GrossTotal);

    /// <summary>The entry a typed text means: the exact text, else the only one that has all its words.</summary>
    public static T? Find<T>(IEnumerable<Choice<T>> choices, string text)
        where T : class
    {
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return null;
        List<Choice<T>> found = choices.Where(c => words.All(w => c.Text.Contains(w, StringComparison.CurrentCultureIgnoreCase))).ToList();
        return found.FirstOrDefault(c => c.Text == text)?.Value ?? (found.Count == 1 ? found[0].Value : null);
    }
}

/// <summary>A state in the stepper of the order page.</summary>
public sealed record StepViewModel(string Name, bool IsDone, bool IsCurrent, bool IsFirst);

/// <summary>One line of the order page.</summary>
public sealed partial class OrderLineViewModel : ObservableObject
{
    private readonly OrderLineDraft _draft;
    private readonly Action _changed;
    private readonly string _priceWhenAdded;

    public OrderLineViewModel(OrderLineDraft draft, Product? product, bool canEdit, Action changed, Action<OrderLineViewModel> remove)
    {
        _draft = draft;
        _changed = changed;
        // The price before an overwrite: the product's, as far as it is still known.
        _priceWhenAdded = draft.PriceOverridden ? product?.UnitPrice.ToString("0.00", Texts.German) ?? "" : draft.UnitPrice;
        CanEdit = canEdit;
        Quantity = draft.Quantity;
        UnitPrice = draft.UnitPrice;
        RemoveCommand = new RelayCommand(() => remove(this), () => canEdit);
    }

    public bool CanEdit { get; }

    public IRelayCommand RemoveCommand { get; }

    public string ProductNo => _draft.ProductNo.ToString();

    public string Name => _draft.Name;

    public string Unit => _draft.Unit;

    public string VatRate => _draft.VatRate + " %";

    [ObservableProperty]
    public partial int Number { get; set; }

    [ObservableProperty]
    public partial string Quantity { get; set; }

    [ObservableProperty]
    public partial string UnitPrice { get; set; }

    /// <summary>The price is not the product's (BK-R12); the line shows it.</summary>
    public bool PriceOverridden =>
        Texts.TryDecimal(UnitPrice, out decimal price) && Texts.TryDecimal(_priceWhenAdded, out decimal original) ? price != original : _draft.PriceOverridden;

    public OrderLineDraft Draft => _draft with { Quantity = Quantity.Trim(), UnitPrice = UnitPrice.Trim(), PriceOverridden = PriceOverridden };

    public string Amount => Draft.ToLine("", Number) is { } line ? Texts.Amount(line.Amount) : "–";

    public string Error => Draft.QuantityError ?? Draft.PriceError ?? "";

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is not (nameof(Quantity) or nameof(UnitPrice)) || _changed == null) return;
        OnPropertyChanged(nameof(Amount));
        OnPropertyChanged(nameof(Error));
        OnPropertyChanged(nameof(PriceOverridden));
        _changed();
    }
}

/// <summary>The order page: an order through its workflow (§5, BK-R11 … BK-R17).</summary>
public sealed partial class OrderViewModel : PageViewModel
{
    private Order? _order;
    private OrderDraft _saved = null!;
    private bool _loading;

    public OrderViewModel(AppHost host, string? orderNo)
        : base(host)
    {
        _order = orderNo == null ? null : Data.Order(orderNo);
        Load();
    }

    public override string Title => "Aufträge";

    public override PageKind Kind => PageKind.Orders;

    /// <summary>The heading of the page.</summary>
    public string Heading => _order == null ? "Neuer Auftrag" : "Auftrag " + _order.OrderNo;

    public OrderState State => _order?.State ?? OrderState.Draft;

    public string StateName => Texts.StateName(State);

    public bool IsCancelled => State == OrderState.Cancelled;

    public bool CanEditAll => CanEdit && Workflow.CanEditAll(State);

    public bool CanEditDelivery => CanEdit && Workflow.CanEditDeliveryDate(State);

    public bool CanEditNote => CanEdit && Workflow.CanEditNote(State);

    public IReadOnlyList<StepViewModel> Steps =>
        Workflow.Steps.Select((s, i) => new StepViewModel(Texts.StateName(s), !IsCancelled && s < State, s == State, i == 0)).ToList();

    // ------------------------------------------------------------------ content

    public IReadOnlyList<Choice<Customer>> Customers { get; private set; } = [];

    public IReadOnlyList<Choice<Product>> Products { get; private set; } = [];

    public IReadOnlyList<TermChoice> Terms { get; private set; } = [];

    public ObservableCollection<OrderLineViewModel> Lines { get; } = [];

    [ObservableProperty]
    public partial string CustomerText { get; set; } = "";

    [ObservableProperty]
    public partial Customer? Customer { get; set; }

    [ObservableProperty]
    public partial DateTime? OrderDate { get; set; }

    [ObservableProperty]
    public partial DateTime? DeliveryDate { get; set; }

    [ObservableProperty]
    public partial string PaymentTerm { get; set; } = "";

    [ObservableProperty]
    public partial string Note { get; set; } = "";

    [ObservableProperty]
    public partial string ProductText { get; set; } = "";

    [ObservableProperty]
    public partial ErrorTexts Errors { get; set; } = new();

    public string CustomerAddress => Customer == null ? "" : Customer.Street + ", " + Customer.PostalCode + " " + Customer.City;

    private Totals CurrentTotals => Calculation.Totals(Lines.Select(l => l.Draft.ToLine("", l.Number)).OfType<OrderLine>());

    /// <summary>Net and VAT per rate (BK-R13).</summary>
    public IReadOnlyList<string> RateTexts =>
        CurrentTotals.Rates.Select(r => "Netto " + r.Rate + " %: " + Texts.Money(r.Net) + "  ·  USt " + r.Rate + " %: " + Texts.Money(r.Vat)).ToList();

    public string NetText => Texts.Money(CurrentTotals.Net);

    public string VatText => Texts.Money(CurrentTotals.Vat);

    public string GrossText => Texts.Money(CurrentTotals.Gross);

    public string InvoiceText => _order != null && Data.Invoice(_order.InvoiceNo) is { } i
        ? "Rechnung " + i.InvoiceNo + " vom " + Texts.Date(i.InvoiceDate) + ", fällig am " + Texts.Date(i.DueDate)
            + (_order.PaymentDate is { } paid ? ", bezahlt am " + Texts.Date(paid) : "")
        : "";

    private OrderDraft Draft => new(Customer?.CustomerNo, Date(OrderDate), Date(DeliveryDate), PaymentTerm ?? "", Note, Lines.Select(l => l.Draft).ToList());

    private static DateOnly? Date(DateTime? date) => date is { } d ? DateOnly.FromDateTime(d) : null;

    public override bool HasUnsavedChanges
    {
        get
        {
            if (!CanEditNote) return false;
            OrderDraft draft = Draft;
            return draft with { Lines = _saved.Lines } != _saved || !draft.Lines.SequenceEqual(_saved.Lines);
        }
    }

    private void Load()
    {
        _loading = true;
        OrderDraft draft = _order == null ? OrderDraft.New(Host.Clock.Today()) : OrderDraft.From(_order);
        Customers = Choices.Customers(Data, draft.CustomerNo);
        Products = Choices.Products(Data);
        Terms = TermChoice.List(Data, draft.PaymentTerm);
        Customer = draft.CustomerNo is { } no ? Data.Customer(no) : null;
        // An invoiced order shows the address of its invoice, whatever the customer's is today (BK-R06).
        if (_order != null && Data.Invoice(_order.InvoiceNo) is { } i)
            Customer = new Customer(i.CustomerNo, i.Name, i.Street, i.PostalCode, i.City, i.Country, "", "", draft.PaymentTerm, true, "");
        CustomerText = Customer == null ? "" : Choices.Text(Customer);
        OrderDate = draft.OrderDate?.ToDateTime(TimeOnly.MinValue);
        DeliveryDate = draft.DeliveryDate?.ToDateTime(TimeOnly.MinValue);
        PaymentTerm = draft.PaymentTerm;
        Note = draft.Note;
        Errors = new ErrorTexts();
        Lines.Clear();
        foreach (OrderLineDraft line in draft.Lines) Lines.Add(Line(line));
        Renumber();
        _saved = Draft;
        _loading = false;
        OnPropertyChanged("");   // everything
        Refresh();
    }

    private OrderLineViewModel Line(OrderLineDraft draft) => new(draft, Data.Product(draft.ProductNo), CanEditAll, Refresh, line =>
    {
        Lines.Remove(line);
        Renumber();
        Refresh();
    });

    private void Renumber()
    {
        for (int i = 0; i < Lines.Count; i++) Lines[i].Number = i + 1;
    }

    partial void OnCustomerChanged(Customer? value)
    {
        // The default payment term is the customer's (BK-R10).
        if (!_loading && value != null && Terms.Any(t => t.Code == value.PaymentTerm)) PaymentTerm = value.PaymentTerm;
        OnPropertyChanged(nameof(CustomerAddress));
        Refresh();
    }

    partial void OnOrderDateChanged(DateTime? value) => Refresh();

    partial void OnDeliveryDateChanged(DateTime? value) => Refresh();

    partial void OnPaymentTermChanged(string value) => Refresh();

    partial void OnNoteChanged(string value) => Refresh();

    /// <summary>The customer chosen in the list.</summary>
    public void Choose(Customer customer)
    {
        Customer = customer;
        CustomerText = Choices.Text(customer);
    }

    /// <summary>The typed text becomes a customer, or the text of the customer chosen before.</summary>
    public void CommitCustomerText()
    {
        if (Choices.Find(Customers, CustomerText) is { } found) Choose(found);
        else CustomerText = Customer == null ? "" : Choices.Text(Customer);
    }

    public void Add(Product product)
    {
        if (!CanEditAll) return;
        Lines.Add(Line(OrderLineDraft.New(product)));
        Renumber();
        Refresh();
    }

    /// <summary>Adds the product the typed text means, if it means one.</summary>
    public bool CommitProductText()
    {
        if (Choices.Find(Products, ProductText) is not { } product) return false;
        Add(product);
        return true;
    }

    private void Refresh()
    {
        if (_loading) return;
        OnPropertyChanged(nameof(RateTexts));
        OnPropertyChanged(nameof(NetText));
        OnPropertyChanged(nameof(VatText));
        OnPropertyChanged(nameof(GrossText));
        OnPropertyChanged(nameof(HasUnsavedChanges));
        SaveCommand.NotifyCanExecuteChanged();
        DiscardCommand.NotifyCanExecuteChanged();
    }

    // ------------------------------------------------------------------ actions (§5)

    /// <summary>A new order has nothing to act on but itself: it can be saved and confirmed.</summary>
    private bool Allows(OrderAction action) =>
        CanEdit && (_order == null ? action is OrderAction.Save or OrderAction.Confirm : Workflow.Allows(_order, action));

    public bool ShowSave => Allows(OrderAction.Save);

    public bool ShowBackToDraft => Allows(OrderAction.BackToDraft);

    public bool ShowCancel => Allows(OrderAction.Cancel);

    public bool ShowDelete => Allows(OrderAction.Delete);

    /// <summary>„Rechnung anzeigen“ and „Rechnung drucken“, also when the data are read-only.</summary>
    public bool ShowInvoice => _order?.InvoiceNo.Length > 0;

    public bool ShowPrimary => Workflow.Primary(State) is { } action && Allows(action);

    public string PrimaryText => Workflow.Primary(State) is { } action ? Workflow.ActionName(action) : "";

    public override IRelayCommand? New => NewOrderCommand;

    public override IRelayCommand? SaveShortcut => SaveCommand;

    public override IRelayCommand? PrintShortcut => ShowInvoice ? PrintInvoiceCommand : null;

    public override IRelayCommand? PrintDialogShortcut => ShowInvoice ? PrintInvoiceWithDialogCommand : null;

    [RelayCommand]
    private Task Back() => Host.Navigator.ShowAsync(PageKind.Orders);

    [RelayCommand]
    private Task NewOrder() => Host.Navigator.ShowOrderAsync(null);

    private bool CanSave => ShowSave && (HasUnsavedChanges || _order == null);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (SaveAll()) ShowSuccess("Auftrag " + _order!.OrderNo + " gespeichert");
    }

    public override bool SaveAll()
    {
        FieldErrors? errors = null;
        Order? saved = null;
        if (!Try("Nicht gespeichert", () => errors = Store.SaveOrder(Draft, _order, out saved))) return false;
        if (errors!.Count > 0)
        {
            Errors = new ErrorTexts(errors);
            ShowError("Nicht gespeichert", "Bitte die markierten Felder prüfen.");
            return false;
        }
        _order = saved;
        Load();
        return true;
    }

    private bool CanDiscard => ShowSave && HasUnsavedChanges;

    [RelayCommand(CanExecute = nameof(CanDiscard))]
    private void Discard()
    {
        Message = null;
        Load();
    }

    [RelayCommand]
    private Task Primary() => Workflow.Primary(State) switch
    {
        OrderAction.Confirm => ChangeAsync(Store.Confirm, "bestätigt"),
        OrderAction.MarkReady => ChangeAsync(Store.MarkReady, "fertig gemeldet"),
        OrderAction.CreateInvoice => CreateInvoiceAsync(),
        OrderAction.RecordPayment => RecordPaymentAsync(),
        _ => Task.CompletedTask,
    };

    [RelayCommand]
    private Task BackToDraft() => ChangeAsync(Store.BackToDraft, "ist wieder ein Entwurf");

    [RelayCommand]
    private async Task CancelOrder()
    {
        if (await Host.Dialogs.ConfirmAsync("Auftrag stornieren?", "Der Auftrag " + _order!.OrderNo + " bleibt als storniert erhalten. Das kann nicht rückgängig gemacht werden.", "Stornieren"))
            await ChangeAsync(Store.Cancel, "storniert");
    }

    [RelayCommand]
    private async Task DeleteOrder()
    {
        if (!await Host.Dialogs.ConfirmAsync("Auftrag löschen?", "Der Entwurf " + _order!.OrderNo + " wird gelöscht. Das kann nicht rückgängig gemacht werden.", "Löschen")) return;
        if (!Try("Nicht gelöscht", () => Store.Delete(_order))) return;
        _saved = Draft;   // nothing left to save
        await Host.Navigator.ShowAsync(PageKind.Orders);
    }

    /// <summary>A change of state; what is typed is saved first.</summary>
    private Task ChangeAsync(Func<Order, Order> change, string done)
    {
        if (SaveChanges() && Try("Nicht möglich", () => _order = change(_order!)))
        {
            Load();
            ShowSuccess("Auftrag " + _order!.OrderNo + " " + done);
        }
        return Task.CompletedTask;
    }

    private bool SaveChanges() => _order != null && !HasUnsavedChanges || SaveAll();

    private async Task CreateInvoiceAsync()
    {
        if (!SaveChanges()) return;
        (string invoiceNo, decimal gross) = Store.PreviewInvoice(_order!);
        if (!await Host.Dialogs.ConfirmAsync("Rechnung erstellen?",
            "Rechnung " + invoiceNo + " über " + Texts.Money(gross) + " für " + Customer!.Name + ". Die Nummer kann nicht zurückgenommen werden.", "Rechnung erstellen")) return;
        Invoice? invoice = null;
        if (!Try("Rechnung nicht erstellt", () => invoice = Store.CreateInvoice(_order!, Host.Reports.RenderInvoice))) return;
        _order = Data.Order(_order!.OrderNo);
        Load();
        ShowSuccess("Rechnung " + invoice!.InvoiceNo + " erstellt", "Archiviert als " + invoice.PdfFile + ".");
        PageMessage? message = Message;
        if (Try("Vorschau nicht möglich", () => Host.Output.Preview(Host.Reports.Invoice(Data, invoice), Host.Printer, Host.Reports.InvoicePdfOptions(Data, invoice)))) Message = message;
    }

    private async Task RecordPaymentAsync()
    {
        Invoice invoice = Data.Invoice(_order!.InvoiceNo)!;
        DateOnly? date = await Host.Dialogs.AskDateAsync("Zahlung erfassen", "Zahlungseingang für " + invoice.InvoiceNo + " über " + Texts.Money(invoice.GrossTotal) + ":", Host.Clock.Today());
        if (date is { } day) await ChangeAsync(o => Store.RecordPayment(o, day), "bezahlt");
    }

    [RelayCommand]
    private void ShowArchivedInvoice() => new ArchivedInvoice(Host, _order!.InvoiceNo, a => Try("Rechnung kann nicht angezeigt werden", a)).Preview();

    [RelayCommand]
    private void ExportZugFerd()
    {
        Invoice? invoice = _order != null ? Data.Invoice(_order.InvoiceNo) : null;
        if (invoice == null) return;
        string? target = Host.Dialogs.PickPdfFile(invoice.InvoiceNo + "_zugferd.pdf");
        if (string.IsNullOrEmpty(target)) return;
        if (Try("ZUGFeRD-Export fehlgeschlagen", () => File.WriteAllBytes(target, Host.Reports.RenderInvoiceZugFerd(Data, invoice))))
            ShowSuccess("ZUGFeRD-PDF gespeichert", Path.GetFileName(target));
    }

    [RelayCommand]
    private void PrintInvoice() => new ArchivedInvoice(Host, _order!.InvoiceNo, a => Try("Rechnung kann nicht gedruckt werden", a)).Print();

    [RelayCommand]
    private void PrintInvoiceWithDialog() => new ArchivedInvoice(Host, _order!.InvoiceNo, a => Try("Rechnung kann nicht gedruckt werden", a)).PrintWithDialog();
}

/// <summary>The outputs of an issued invoice; all of them use the archived PDF (BK-R15).</summary>
public sealed class ArchivedInvoice(AppHost host, string invoiceNo, Func<Action, bool> run)
{
    public void Preview() => run(() => host.Output.PreviewPdf(FilePath(), invoiceNo, host.Printer));

    public void Print() => run(() => host.Output.PrintPdf(FilePath(), host.Printer ?? throw new RuleException("Windows hat keinen Standarddrucker. Bitte in den Einstellungen einen Drucker wählen.")));

    public void PrintWithDialog() => run(() => host.Output.PrintPdfWithDialog(FilePath()));

    public void Save(string target) => run(() => File.Copy(FilePath(), target, true));

    /// <summary>The archived PDF. When it is missing, it is made again from the stored data, which never change either.</summary>
    private string FilePath()
    {
        Invoice invoice = host.Store.Data.Invoice(invoiceNo) ?? throw new RuleException("Die Rechnung " + invoiceNo + " gibt es nicht.");
        string path = host.Store.Folder.PathOf(invoice.PdfFile);
        if (File.Exists(path)) return path;
        if (host.Store.IsReadOnly) throw new RuleException("Die archivierte Rechnung " + invoice.PdfFile + " fehlt.");
        using var pdf = new MemoryStream();
        Report report = host.Reports.Invoice(host.Store.Data, invoice);
        report.RenderPdf(pdf);
        host.Store.RestorePdf(invoice, pdf.ToArray());
        return path;
    }
}
