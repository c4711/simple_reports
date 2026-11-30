using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bakery.App;

/// <summary>A row of an order list; clicking it opens the order.</summary>
public sealed record OrderRow(string OrderNo, string Delivery, string Customer, OrderState State, string StateName, string Gross, string Extra, bool IsWarning, IRelayCommand Open)
{
    public override string ToString() => OrderNo + " " + Customer + " " + StateName;

    public static OrderRow From(AppHost host, Order order, string extra = "", bool warning = false) => new(
        order.OrderNo, Texts.Date(order.DeliveryDate), host.Store.Data.Customer(order.CustomerNo)?.Name ?? order.CustomerNo.ToString(), order.State, Texts.StateName(order.State),
        Texts.Money(order.Totals.Gross), extra, warning, new AsyncRelayCommand(() => host.Navigator.ShowOrderAsync(order.OrderNo)));
}

/// <summary>The start page: what is to do today (§8.2).</summary>
public sealed partial class OverviewViewModel(AppHost host) : PageViewModel(host)
{
    private const int Shown = 8;

    public override string Title => "Übersicht";

    public override PageKind Kind => PageKind.Overview;

    public override IRelayCommand? New => NewOrderCommand;

    private DateOnly Today => Host.Clock.Today();

    public string TodayText => Host.Clock.Now.ToString("dddd, d. MMMM yyyy", Texts.German);

    public IReadOnlyList<OrderRow> Deliveries { get; } = host.Store.Data.Orders
        .Where(o => o.State is OrderState.Draft or OrderState.Confirmed or OrderState.Ready && o.DeliveryDate <= host.Clock.Today())
        .OrderBy(o => o.DeliveryDate).ThenBy(o => o.OrderNo)
        .Select(o => OrderRow.From(host, o, o.DeliveryDate < host.Clock.Today() ? "seit " + Texts.Date(o.DeliveryDate) : "heute", o.DeliveryDate < host.Clock.Today())).ToList();

    public bool HasNoDeliveries => Deliveries.Count == 0;

    public string OpenOrders => string.Join("  ·  ", new[] { OrderState.Draft, OrderState.Confirmed, OrderState.Ready }
        .Select(s => Texts.StateName(s) + " " + Data.Orders.Count(o => o.State == s)));

    public string Revenue
    {
        get
        {
            List<Invoice> today = Data.Invoices.Where(i => i.InvoiceDate == Today).ToList();
            return today.Count == 0 ? "Heute noch keine Rechnungen"
                : (today.Count == 1 ? "1 Rechnung" : today.Count + " Rechnungen") + ", Umsatz " + Texts.Money(today.Sum(i => i.GrossTotal));
        }
    }

    private static IEnumerable<(Order Order, Invoice Invoice)> Unpaid(BakeryData data) =>
        data.Orders.Where(o => o.State == OrderState.Invoiced).Select(o => (o, data.Invoice(o.InvoiceNo)!)).Where(x => x.Item2 != null).OrderBy(x => x.Item2.DueDate).ThenBy(x => x.o.OrderNo);

    public IReadOnlyList<OrderRow> Payments { get; } = Unpaid(host.Store.Data).Take(Shown)
        .Select(x => OrderRow.From(host, x.Order, (x.Invoice.DueDate < host.Clock.Today() ? "überfällig seit " : "fällig am ") + Texts.Date(x.Invoice.DueDate), x.Invoice.DueDate < host.Clock.Today())).ToList();

    public string PaymentsText
    {
        get
        {
            List<(Order Order, Invoice Invoice)> unpaid = Unpaid(Data).ToList();
            if (unpaid.Count == 0) return "Alle Rechnungen sind bezahlt";
            int overdue = unpaid.Count(x => x.Invoice.DueDate < Today);
            return unpaid.Count + " offen, " + Texts.Money(unpaid.Sum(x => x.Invoice.GrossTotal)) + (overdue > 0 ? " – davon " + overdue + " überfällig" : "")
                + (unpaid.Count > Shown ? " (die ersten " + Shown + ")" : "");
        }
    }

    public IReadOnlyList<OrderRow> Recent { get; } = host.Store.Data.Orders.OrderByDescending(o => o.ChangedAt).ThenByDescending(o => o.OrderNo).Take(5)
        .Select(o => OrderRow.From(host, o, o.ChangedAt.ToString("dd.MM.yyyy HH:mm", Texts.German))).ToList();

    [RelayCommand]
    private Task NewOrder() => Host.Navigator.ShowOrderAsync(null);

    [RelayCommand]
    private void DailyRevenue() => Try("Vorschau nicht möglich", () => Host.Output.Preview(Host.Reports.DailyRevenue(Data, Today), Host.Printer));
}

/// <summary>The list of orders with its filters (BK-R18).</summary>
public sealed partial class OrdersViewModel(AppHost host) : PageViewModel(host)
{
    public override string Title => "Aufträge";

    public override PageKind Kind => PageKind.Orders;

    public override IRelayCommand? New => NewOrderCommand;

    /// <summary>Alle, Offen, Berechnet, Bezahlt, Storniert.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Rows), nameof(CountText))]
    public partial string Filter { get; set; } = "Alle";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Rows), nameof(CountText))]
    public partial DateTime? From { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Rows), nameof(CountText))]
    public partial DateTime? To { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Rows), nameof(CountText))]
    public partial string Search { get; set; } = "";

    public IReadOnlyList<OrderRow> Rows => Data.Orders.Where(Matches).OrderByDescending(o => o.OrderNo, StringComparer.Ordinal).Select(o => OrderRow.From(Host, o)).ToList();

    public string CountText => Rows.Count == 1 ? "1 Auftrag" : Rows.Count + " Aufträge";

    private bool Matches(Order order)
    {
        bool state = Filter switch
        {
            "Offen" => order.State is OrderState.Draft or OrderState.Confirmed or OrderState.Ready,
            "Berechnet" => order.State == OrderState.Invoiced,
            "Bezahlt" => order.State == OrderState.Paid,
            "Storniert" => order.State == OrderState.Cancelled,
            _ => true,
        };
        if (!state) return false;
        if (From is { } from && order.DeliveryDate < DateOnly.FromDateTime(from)) return false;
        if (To is { } to && order.DeliveryDate > DateOnly.FromDateTime(to)) return false;
        string text = order.OrderNo + " " + order.InvoiceNo + " " + order.CustomerNo + " " + Data.Customer(order.CustomerNo)?.Name;
        return Search.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => text.Contains(w, StringComparison.CurrentCultureIgnoreCase));
    }

    [RelayCommand]
    private Task NewOrder() => Host.Navigator.ShowOrderAsync(null);

    [RelayCommand]
    private void ClearDates()
    {
        From = null;
        To = null;
    }
}

/// <summary>The two reports (BK-R20 … BK-R22). An issued invoice is always the archived PDF.</summary>
public sealed partial class ReportsViewModel : PageViewModel
{
    public ReportsViewModel(AppHost host)
        : base(host)
    {
        Invoices = Choices.Invoices(Data);
        if (Invoices.Count > 0) Choose(Invoices[0].Value);
        Day = host.Clock.Now.Date;
    }

    public override string Title => "Berichte";

    public override PageKind Kind => PageKind.Reports;

    /// <summary>Ctrl+P prints the report whose card was used last.</summary>
    public override IRelayCommand? PrintShortcut => LastWasInvoice ? PrintInvoiceCommand : PrintDayCommand;

    public override IRelayCommand? PrintDialogShortcut => LastWasInvoice ? PrintInvoiceWithDialogCommand : PrintDayWithDialogCommand;

    /// <summary>Set by the view when the focus enters a card.</summary>
    public bool LastWasInvoice { get; set; }

    public IReadOnlyList<Choice<Invoice>> Invoices { get; }

    [ObservableProperty]
    public partial string InvoiceText { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewInvoiceCommand), nameof(PrintInvoiceCommand), nameof(PrintInvoiceWithDialogCommand), nameof(SaveInvoiceCommand))]
    public partial Invoice? Invoice { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewDayCommand), nameof(PrintDayCommand), nameof(PrintDayWithDialogCommand), nameof(SaveDayCommand))]
    public partial DateTime? Day { get; set; }

    public string PrinterText => Host.Printer == null ? "Kein Drucker gewählt" : "Drucker: " + Host.Printer;

    private bool HasInvoice => Invoice != null;

    private bool HasDay => Day != null;

    public void Choose(Invoice invoice)
    {
        Invoice = invoice;
        InvoiceText = Choices.Text(invoice);
    }

    public void CommitInvoiceText()
    {
        if (Choices.Find(Invoices, InvoiceText) is { } found) Choose(found);
        else InvoiceText = Invoice == null ? "" : Choices.Text(Invoice);
    }

    private ArchivedInvoice Archived => new(Host, Invoice!.InvoiceNo, a => Try("Rechnung kann nicht ausgegeben werden", a));

    [RelayCommand(CanExecute = nameof(HasInvoice))]
    private void PreviewInvoice() => Archived.Preview();

    [RelayCommand(CanExecute = nameof(HasInvoice))]
    private void PrintInvoice() => Archived.Print();

    [RelayCommand(CanExecute = nameof(HasInvoice))]
    private void PrintInvoiceWithDialog() => Archived.PrintWithDialog();

    [RelayCommand(CanExecute = nameof(HasInvoice))]
    private void SaveInvoice()
    {
        if (Host.Dialogs.PickPdfFile(Invoice!.InvoiceNo + ".pdf") is not { } file) return;
        Archived.Save(file);
        if (Message == null) ShowSuccess("Gespeichert", file);
    }

    private SimpleReports.Report Revenue => Host.Reports.DailyRevenue(Data, DateOnly.FromDateTime(Day!.Value));

    [RelayCommand(CanExecute = nameof(HasDay))]
    private void PreviewDay() => Try("Vorschau nicht möglich", () => Host.Output.Preview(Revenue, Host.Printer));

    [RelayCommand(CanExecute = nameof(HasDay))]
    private void PrintDay() => Try("Drucken nicht möglich", () =>
        Host.Output.Print(Revenue, Host.Printer ?? throw new RuleException("Windows hat keinen Standarddrucker. Bitte in den Einstellungen einen Drucker wählen.")));

    [RelayCommand(CanExecute = nameof(HasDay))]
    private void PrintDayWithDialog() => Try("Drucken nicht möglich", () => Host.Output.PrintWithDialog(Revenue));

    [RelayCommand(CanExecute = nameof(HasDay))]
    private void SaveDay()
    {
        if (Host.Dialogs.PickPdfFile("Tagesumsatz " + Day!.Value.ToString("yyyy-MM-dd") + ".pdf") is not { } file) return;
        if (Try("Nicht gespeichert", () => Revenue.RenderPdf(file))) ShowSuccess("Gespeichert", file);
    }
}
