namespace Bakery;

/// <summary>The files of the data folder (§6.1, §6.2) and their mapping to <see cref="BakeryData"/>.</summary>
public static class DataFiles
{
    public const string InvoiceFolder = "invoices";

    public static readonly TableSchema<Customer> Customers = new("customers.csv",
        ["customer_no", "name", "street", "postal_code", "city", "country", "email", "phone", "payment_term", "active", "note"],
        r => new Customer(r.Whole("customer_no"), r.Required("name"), r.Text("street"), r.Text("postal_code"), r.Text("city"), r.Text("country"),
            r.Text("email"), r.Text("phone"), r.Text("payment_term"), r.Bool("active"), r.Text("note")) { Extra = r.Extra() },
        c => [c.CustomerNo, c.Name, c.Street, c.PostalCode, c.City, c.Country, c.Email, c.Phone, c.PaymentTerm, c.Active, c.Note],
        c => c.Extra, c => c.CustomerNo);

    public static readonly TableSchema<Product> Products = new("products.csv",
        ["product_no", "name", "category", "unit", "unit_price", "vat_rate", "active", "description"],
        r => new Product(r.Whole("product_no"), r.Required("name"), r.Text("category"), r.Text("unit"), r.Decimal("unit_price"), r.VatRate("vat_rate"),
            r.Bool("active"), r.Text("description")) { Extra = r.Extra() },
        p => [p.ProductNo, p.Name, p.Category, p.Unit, p.UnitPrice, p.VatRate, p.Active, p.Description],
        p => p.Extra, p => p.ProductNo);

    public static readonly TableSchema<PaymentTerm> PaymentTerms = new("payment_terms.csv",
        ["code", "description", "net_days", "discount_percent", "discount_days", "active"],
        r => new PaymentTerm(r.Required("code"), r.Required("description"), r.Whole("net_days"), r.Decimal("discount_percent"), r.Whole("discount_days"), r.Bool("active")) { Extra = r.Extra() },
        t => [t.Code, t.Description, t.NetDays, Percent(t.DiscountPercent), t.DiscountDays, t.Active],
        t => t.Extra, t => t.Code);

    public static readonly TableSchema<Order> Orders = new("orders.csv",
        ["order_no", "customer_no", "order_date", "delivery_date", "payment_term", "state", "note", "invoice_no", "created_at", "confirmed_at", "ready_at",
            "invoiced_at", "paid_at", "cancelled_at", "payment_date"],
        r => new Order(r.Required("order_no"), r.Whole("customer_no"), r.Date("order_date"), r.Date("delivery_date"), r.Text("payment_term"), r.State("state"),
            r.Text("note"), r.Text("invoice_no"), r.Time("created_at"), r.TimeOrNull("confirmed_at"), r.TimeOrNull("ready_at"), r.TimeOrNull("invoiced_at"),
            r.TimeOrNull("paid_at"), r.TimeOrNull("cancelled_at"), r.DateOrNull("payment_date")) { Extra = r.Extra() },
        o => [o.OrderNo, o.CustomerNo, o.OrderDate, o.DeliveryDate, o.PaymentTerm, o.State.ToString(), o.Note, o.InvoiceNo, o.CreatedAt, o.ConfirmedAt, o.ReadyAt,
            o.InvoicedAt, o.PaidAt, o.CancelledAt, o.PaymentDate],
        o => o.Extra, o => o.OrderNo);

    public static readonly TableSchema<OrderLine> OrderLines = new("order_lines.csv",
        ["order_no", "line_no", "product_no", "name", "unit", "quantity", "unit_price", "vat_rate", "price_overridden"],
        r => new OrderLine(r.Required("order_no"), r.Whole("line_no"), r.Whole("product_no"), r.Required("name"), r.Text("unit"), r.Whole("quantity"), r.Decimal("unit_price"),
            r.VatRate("vat_rate"), r.Bool("price_overridden")) { Extra = r.Extra() },
        l => [l.OrderNo, l.LineNo, l.ProductNo, l.Name, l.Unit, l.Quantity, l.UnitPrice, l.VatRate, l.PriceOverridden],
        l => l.Extra, l => (l.OrderNo, l.LineNo));

    public static readonly TableSchema<Invoice> Invoices = new("invoices.csv",
        ["invoice_no", "order_no", "invoice_date", "delivery_date", "due_date", "discount_date", "customer_no", "name", "street", "postal_code", "city", "country",
            "payment_term_text", "discount_percent", "net_total", "vat_total", "gross_total", "pdf_file"],
        r => new Invoice(r.Required("invoice_no"), r.Required("order_no"), r.Date("invoice_date"), r.Date("delivery_date"), r.Date("due_date"), r.DateOrNull("discount_date"),
            r.Whole("customer_no"), r.Required("name"), r.Text("street"), r.Text("postal_code"), r.Text("city"), r.Text("country"), r.Text("payment_term_text"),
            r.Decimal("discount_percent"), r.Decimal("net_total"), r.Decimal("vat_total"), r.Decimal("gross_total"), r.Text("pdf_file")) { Extra = r.Extra() },
        i => [i.InvoiceNo, i.OrderNo, i.InvoiceDate, i.DeliveryDate, i.DueDate, i.DiscountDate, i.CustomerNo, i.Name, i.Street, i.PostalCode, i.City, i.Country,
            i.PaymentTermText, Percent(i.DiscountPercent), i.NetTotal, i.VatTotal, i.GrossTotal, i.PdfFile],
        i => i.Extra, i => i.InvoiceNo);

    /// <summary>The files a data folder must have; a missing table is an error, not an empty table.</summary>
    public static IReadOnlyList<string> Names { get; } =
        [Customers.File, Products.File, PaymentTerms.File, Orders.File, OrderLines.File, Invoices.File, CompanyInfo.File];

    /// <summary>Percentages are written as short as they are (0, 2, 2.5), not with two decimals as amounts.</summary>
    private static string Percent(decimal value) => value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Reads everything that can be read; the problems of the rest are in <paramref name="errors"/>.</summary>
    public static BakeryData Read(Func<string, byte[]> read, List<DataFileException> errors)
    {
        TableContent<T> Table<T>(TableSchema<T> schema)
        {
            try
            {
                return schema.Read(Content(read, schema.File));
            }
            catch (DataFileException ex)
            {
                errors.Add(ex);
                return new TableContent<T>([], []);
            }
        }

        TableContent<Order> orders = Table(Orders);
        TableContent<OrderLine> lines = Table(OrderLines);
        ILookup<string, OrderLine> byOrder = lines.Items.ToLookup(l => l.OrderNo);
        HashSet<string> known = orders.Items.Select(o => o.OrderNo).ToHashSet();
        if (errors.All(e => e.File != Orders.File))
        {
            // A line without its order would be lost with the next save.
            OrderLine? orphan = lines.Items.FirstOrDefault(l => !known.Contains(l.OrderNo));
            if (orphan != null) errors.Add(new DataFileException(OrderLines.File, 0, "Den Auftrag „" + orphan.OrderNo + "“ der Position " + orphan.LineNo + " gibt es nicht."));
        }

        var company = new CompanyInfo();
        try
        {
            company = CompanyInfo.Read(Content(read, CompanyInfo.File));
        }
        catch (DataFileException ex)
        {
            errors.Add(ex);
        }

        return new BakeryData(Table(Customers), Table(Products), Table(PaymentTerms),
            orders with { Items = orders.Items.Select(o => o with { Lines = byOrder[o.OrderNo].OrderBy(l => l.LineNo).ToList() }).ToList() },
            lines.ExtraHeader, Table(Invoices), company);
    }

    private static byte[] Content(Func<string, byte[]> read, string file)
    {
        try
        {
            return read(file);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new DataFileException(file, 0, "Die Datei fehlt.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new DataFileException(file, 0, "Die Datei kann nicht gelesen werden. " + ex.Message);
        }
    }

    /// <summary>The files that differ between two states; all of them when <paramref name="before"/> is null.</summary>
    public static Dictionary<string, byte[]> Changes(BakeryData? before, BakeryData after)
    {
        var files = new Dictionary<string, byte[]>();
        if (before?.CustomerTable != after.CustomerTable) files[Customers.File] = Customers.Write(after.CustomerTable);
        if (before?.ProductTable != after.ProductTable) files[Products.File] = Products.Write(after.ProductTable);
        if (before?.PaymentTermTable != after.PaymentTermTable) files[PaymentTerms.File] = PaymentTerms.Write(after.PaymentTermTable);
        if (before?.OrderTable != after.OrderTable)
        {
            files[Orders.File] = Orders.Write(after.OrderTable);
            if (before == null || !before.Orders.SelectMany(o => o.Lines).SequenceEqual(after.Orders.SelectMany(o => o.Lines)))
                files[OrderLines.File] = OrderLines.Write(new TableContent<OrderLine>(after.Orders.SelectMany(o => o.Lines).ToList(), after.OrderLineExtraHeader));
        }
        if (before?.InvoiceTable != after.InvoiceTable) files[Invoices.File] = Invoices.Write(after.InvoiceTable);
        if (before?.Company != after.Company) files[CompanyInfo.File] = after.Company.Write();
        return files;
    }
}
