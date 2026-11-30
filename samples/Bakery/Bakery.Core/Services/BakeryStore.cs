namespace Bakery;

/// <summary>
/// The application's data and everything that changes it. Each change is checked, written as a whole and only then becomes
/// <see cref="Data"/>; a write that fails leaves the old state and takes no number (§6.3). Rules that are broken are
/// <see cref="RuleException"/>s, files that cannot be written are <see cref="IOException"/>s.
/// </summary>
public sealed class BakeryStore : IDisposable
{
    private readonly FolderLock? _lock;

    private BakeryStore(DataFolder folder, IClock clock, FolderLock? folderLock, BakeryData data, string? readOnlyReason, LockHolder? holder)
    {
        Folder = folder;
        Clock = clock;
        _lock = folderLock;
        Data = data;
        ReadOnlyReason = readOnlyReason;
        LockHolder = holder;
    }

    public DataFolder Folder { get; }

    public IClock Clock { get; }

    public BakeryData Data { get; private set; }

    /// <summary>Why nothing can be changed (BK-R33, BK-R35), in German; null when the data can be changed.</summary>
    public string? ReadOnlyReason { get; }

    public bool IsReadOnly => ReadOnlyReason != null;

    /// <summary>This instance holds the folder's lock; it may write unless a file cannot be read.</summary>
    public bool HasLock => _lock != null;

    /// <summary>The instance that may write: this one, or the one that holds the lock.</summary>
    public LockHolder? LockHolder { get; }

    /// <summary>After each change of <see cref="Data"/>.</summary>
    public event EventHandler? Changed;

    /// <summary>Opens a data folder; never fails for its content, but is read-only then.</summary>
    public static BakeryStore Open(string path, IClock clock)
    {
        var folder = new DataFolder(path);
        FolderLock? folderLock = null;
        LockHolder? holder = null;
        string? reason = null;
        if (!Directory.Exists(folder.FullPath))
        {
            reason = "Den Datenordner gibt es nicht.";
        }
        else
        {
            folderLock = FolderLock.TryAcquire(folder.FullPath, clock, out holder);
            if (folderLock != null) holder = folderLock.Holder;
            else reason = holder != null ? "Die Daten sind schon geöffnet von " + holder + "." : "In den Datenordner kann nicht geschrieben werden.";
        }

        BakeryData data = BakeryData.Empty;
        var errors = new List<DataFileException>();
        if (Directory.Exists(folder.FullPath))
        {
            if (folderLock != null)
            {
                try
                {
                    folder.Recover();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
                {
                    errors.Add(new DataFileException(".commit", 0, "Das letzte Speichern konnte nicht abgeschlossen werden. " + ex.Message));
                }
            }
            data = DataFiles.Read(folder.Read, errors);
        }
        // A file that cannot be read would be overwritten with what was understood of it: nothing is written then.
        if (errors.Count > 0) reason = string.Join(" ", errors.Select(e => e.Message));
        return new BakeryStore(folder, clock, folderLock, data, reason, holder);
    }

    public void Dispose() => _lock?.Dispose();

    // ------------------------------------------------------------------ master data

    public int NextCustomerNo => Data.Customers.Count == 0 ? 10001 : Data.Customers.Max(c => c.CustomerNo) + 1;

    public int NextProductNo => Data.Products.Count == 0 ? 1101 : Data.Products.Max(p => p.ProductNo) + 1;

    public FieldErrors SaveCustomer(CustomerDraft draft, Customer? original)
    {
        FieldErrors errors = draft.Validate(Data, original, out Customer? customer);
        if (customer != null) Commit(Data.With(customer));
        return errors;
    }

    public FieldErrors SaveProduct(ProductDraft draft, Product? original)
    {
        FieldErrors errors = draft.Validate(Data, original, out Product? product);
        if (product != null) Commit(Data.With(product));
        return errors;
    }

    public FieldErrors SavePaymentTerm(PaymentTermDraft draft, PaymentTerm? original)
    {
        FieldErrors errors = draft.Validate(Data, original, out PaymentTerm? term);
        if (term != null) Commit(Data.With(term));
        return errors;
    }

    public bool IsUsed(Customer customer) => Data.Orders.Any(o => o.CustomerNo == customer.CustomerNo) || Data.Invoices.Any(i => i.CustomerNo == customer.CustomerNo);

    public bool IsUsed(Product product) => Data.Orders.Any(o => o.Lines.Any(l => l.ProductNo == product.ProductNo));

    /// <summary>A payment term is used by orders and as the default of customers.</summary>
    public bool IsUsed(PaymentTerm term) => Data.Orders.Any(o => o.PaymentTerm == term.Code) || Data.Customers.Any(c => c.PaymentTerm == term.Code);

    public void Delete(Customer customer)
    {
        if (IsUsed(customer)) throw new RuleException("Der Kunde " + customer.CustomerNo + " hat Aufträge und kann nur deaktiviert werden.");
        Commit(Data with { CustomerTable = Data.CustomerTable with { Items = Data.Customers.Where(c => c.CustomerNo != customer.CustomerNo).ToList() } });
    }

    public void Delete(Product product)
    {
        if (IsUsed(product)) throw new RuleException("Der Artikel " + product.ProductNo + " steht in Aufträgen und kann nur deaktiviert werden.");
        Commit(Data with { ProductTable = Data.ProductTable with { Items = Data.Products.Where(p => p.ProductNo != product.ProductNo).ToList() } });
    }

    public void Delete(PaymentTerm term)
    {
        if (IsUsed(term)) throw new RuleException("Die Zahlungsbedingung " + term.Code + " wird verwendet und kann nur deaktiviert werden.");
        Commit(Data with { PaymentTermTable = Data.PaymentTermTable with { Items = Data.PaymentTerms.Where(t => t.Code != term.Code).ToList() } });
    }

    /// <param name="logoContent">A new logo, written in the same save as the company data; null keeps the logo.</param>
    public void SaveCompany(CompanyInfo company, byte[]? logoContent = null)
    {
        var files = new Dictionary<string, byte[]>();
        if (logoContent != null) files[company.Logo] = logoContent;
        Commit(Data with { Company = company }, files);
    }

    // ------------------------------------------------------------------ orders

    /// <summary>Saves the order page. A new order takes the next number of its order date's year.</summary>
    /// <param name="original">The order being changed; null for a new one.</param>
    /// <returns>The messages by field, and the saved order when there are none.</returns>
    public FieldErrors SaveOrder(OrderDraft draft, Order? original, out Order? saved)
    {
        saved = null;
        Order? current = original == null ? null : Current(original);
        if (current != null && !Workflow.Allows(current, OrderAction.Save)) throw Refused(current, OrderAction.Save);

        // After Draft only the delivery date (Confirmed) and the note (Confirmed, Ready) can change.
        if (current != null && !Workflow.CanEditAll(current.State))
            draft = OrderDraft.From(current) with
            {
                DeliveryDate = Workflow.CanEditDeliveryDate(current.State) ? draft.DeliveryDate : current.DeliveryDate,
                Note = draft.Note,
            };
        FieldErrors errors = draft.Validate(Data, current);
        if (errors.Count > 0) return errors;

        CompanyInfo company = Data.Company;
        Order order = current ?? new Order("", 0, default, default, "", OrderState.Draft, "", "", Clock.Timestamp(), null, null, null, null, null, null);
        if (current == null)
        {
            company = company.TakeOrderNumber(draft.OrderDate!.Value.Year, out string orderNo);
            order = order with { OrderNo = orderNo };
        }
        order = order with
        {
            CustomerNo = draft.CustomerNo!.Value,
            OrderDate = draft.OrderDate!.Value,
            DeliveryDate = draft.DeliveryDate!.Value,
            PaymentTerm = draft.PaymentTerm,
            Note = draft.Note.Trim(),
            Lines = draft.Lines.Select((l, i) => l.ToLine(order.OrderNo, i + 1)!).ToList(),
        };
        Commit((Data with { Company = company }).With(order));
        saved = order;
        return errors;
    }

    public Order Confirm(Order order)
    {
        order = Check(order, OrderAction.Confirm);
        if (order.Lines.Count == 0) throw new RuleException("Der Auftrag hat keine Positionen.");
        if (Data.Customer(order.CustomerNo) is not { Active: true }) throw new RuleException("Der Kunde des Auftrags ist deaktiviert.");
        if (Data.PaymentTerm(order.PaymentTerm) is not { Active: true }) throw new RuleException("Die Zahlungsbedingung des Auftrags ist deaktiviert.");
        return Put(order with { State = OrderState.Confirmed, ConfirmedAt = Clock.Timestamp() });
    }

    public Order BackToDraft(Order order) => Put(Check(order, OrderAction.BackToDraft) with { State = OrderState.Draft });

    public Order MarkReady(Order order) => Put(Check(order, OrderAction.MarkReady) with { State = OrderState.Ready, ReadyAt = Clock.Timestamp() });

    public Order Cancel(Order order) => Put(Check(order, OrderAction.Cancel) with { State = OrderState.Cancelled, CancelledAt = Clock.Timestamp() });

    public void Delete(Order order)
    {
        order = Check(order, OrderAction.Delete);
        Commit(Data with { OrderTable = Data.OrderTable with { Items = Data.Orders.Where(o => o.OrderNo != order.OrderNo).ToList() } });
    }

    public Order RecordPayment(Order order, DateOnly date)
    {
        order = Check(order, OrderAction.RecordPayment);
        if (Data.Invoice(order.InvoiceNo) is { } invoice && date < invoice.InvoiceDate) throw new RuleException("Das Zahlungsdatum liegt vor dem Rechnungsdatum.");
        if (date > Clock.Today()) throw new RuleException("Das Zahlungsdatum liegt in der Zukunft.");
        return Put(order with { State = OrderState.Paid, PaidAt = Clock.Timestamp(), PaymentDate = date });
    }

    /// <summary>The number and the total of the invoice <see cref="CreateInvoice"/> would create now, for its confirmation (BK-R14).</summary>
    public (string InvoiceNo, decimal Gross) PreviewInvoice(Order order)
    {
        Data.Company.TakeInvoiceNumber(Clock.Today().Year, out string invoiceNo);
        return (invoiceNo, Current(order).Totals.Gross);
    }

    /// <summary>
    /// Creates the invoice of a ready order dated today (BK-R14). <paramref name="render"/> gets the files as they will be and
    /// returns the PDF, so number, order, invoice and archived PDF are written in one save, or nothing is.
    /// </summary>
    public Invoice CreateInvoice(Order order, Func<BakeryData, Invoice, byte[]> render)
    {
        CheckWritable();
        order = Check(order, OrderAction.CreateInvoice);
        BakeryData next = AddInvoice(Data, order, Clock.Today(), Clock.Timestamp(), out Invoice invoice);
        byte[] pdf = render(next, invoice);
        Commit(next, new Dictionary<string, byte[]> { [invoice.PdfFile] = pdf });
        return invoice;
    }

    /// <summary>Writes an archived PDF that is missing (only then: an issued invoice never changes).</summary>
    public void RestorePdf(Invoice invoice, byte[] pdf)
    {
        CheckWritable();
        if (File.Exists(Folder.PathOf(invoice.PdfFile))) throw new RuleException("Die Rechnung ist schon archiviert.");
        Folder.Write(new Dictionary<string, byte[]> { [invoice.PdfFile] = pdf });
    }

    /// <summary>The invoice of an order with the next number of the year, and the order as invoiced.</summary>
    internal static BakeryData AddInvoice(BakeryData data, Order order, DateOnly date, DateTime at, out Invoice invoice)
    {
        Customer customer = data.Customer(order.CustomerNo) ?? throw new RuleException("Den Kunden " + order.CustomerNo + " gibt es nicht.");
        PaymentTerm term = data.PaymentTerm(order.PaymentTerm) ?? throw new RuleException("Die Zahlungsbedingung " + order.PaymentTerm + " gibt es nicht.");
        CompanyInfo company = data.Company.TakeInvoiceNumber(date.Year, out string invoiceNo);
        Totals totals = order.Totals;
        invoice = new Invoice(invoiceNo, order.OrderNo, date, order.DeliveryDate, Calculation.DueDate(date, term), Calculation.DiscountDate(date, term),
            customer.CustomerNo, customer.Name, customer.Street, customer.PostalCode, customer.City, customer.Country,
            term.Description, term.DiscountPercent, totals.Net, totals.Vat, totals.Gross, DataFiles.InvoiceFolder + "\\" + invoiceNo + ".pdf");
        return (data with { Company = company }).With(invoice).With(order with { State = OrderState.Invoiced, InvoiceNo = invoiceNo, InvoicedAt = at });
    }

    // ------------------------------------------------------------------ internals

    /// <summary>The order as it is now; the page may hold an older one.</summary>
    private Order Current(Order order) => Data.Order(order.OrderNo) ?? throw new RuleException("Den Auftrag " + order.OrderNo + " gibt es nicht mehr.");

    private Order Check(Order order, OrderAction action)
    {
        order = Current(order);
        return Workflow.Allows(order, action) ? order : throw Refused(order, action);
    }

    private static RuleException Refused(Order order, OrderAction action) =>
        new("„" + Workflow.ActionName(action) + "“ ist für den Auftrag " + order.OrderNo + " im Status „" + Texts.StateName(order.State) + "“ nicht möglich.");

    private Order Put(Order order)
    {
        Commit(Data.With(order));
        return order;
    }

    private void CheckWritable()
    {
        if (ReadOnlyReason != null) throw new RuleException("Die Daten sind schreibgeschützt: " + ReadOnlyReason);
    }

    private void Commit(BakeryData next, Dictionary<string, byte[]>? files = null)
    {
        CheckWritable();
        Dictionary<string, byte[]> changes = DataFiles.Changes(Data, next);
        foreach (KeyValuePair<string, byte[]> file in files ?? []) changes[file.Key] = file.Value;
        Folder.Write(changes);
        Data = next;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
