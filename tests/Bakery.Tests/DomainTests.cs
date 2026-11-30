namespace Bakery.Tests;

/// <summary>T-BK-02: the workflow of §5.</summary>
public sealed class WorkflowTests
{
    /// <summary>The table of §5: what each state allows.</summary>
    private static readonly Dictionary<OrderState, OrderAction[]> Allowed = new()
    {
        [OrderState.Draft] = [OrderAction.Save, OrderAction.Confirm, OrderAction.Cancel, OrderAction.Delete],
        [OrderState.Confirmed] = [OrderAction.Save, OrderAction.MarkReady, OrderAction.BackToDraft, OrderAction.Cancel],
        [OrderState.Ready] = [OrderAction.Save, OrderAction.CreateInvoice, OrderAction.Cancel],
        [OrderState.Invoiced] = [OrderAction.PrintInvoice, OrderAction.RecordPayment],
        [OrderState.Paid] = [OrderAction.PrintInvoice],
        [OrderState.Cancelled] = [],
    };

    public static TheoryData<OrderState, OrderAction> All()
    {
        var all = new TheoryData<OrderState, OrderAction>();
        foreach (OrderState state in Enum.GetValues<OrderState>())
            foreach (OrderAction action in Enum.GetValues<OrderAction>())
                if (action != OrderAction.PrintInvoice) all.Add(state, action);
        return all;
    }

    [Theory]
    [MemberData(nameof(All))]
    public void EveryTransitionIsAllowedOrRefused(OrderState state, OrderAction action)
    {
        using var sample = new SampleStore();
        Order order = sample.Data.Orders.First(o => o.State == state && o.Lines.Count > 0 && (state != OrderState.Draft || o.ConfirmedAt == null));
        void Run()
        {
            switch (action)
            {
                case OrderAction.Save: Assert.Empty(sample.Store.SaveOrder(OrderDraft.From(order) with { Note = "geändert" }, order, out _)); break;
                case OrderAction.Confirm: sample.Store.Confirm(order); break;
                case OrderAction.BackToDraft: sample.Store.BackToDraft(order); break;
                case OrderAction.MarkReady: sample.Store.MarkReady(order); break;
                case OrderAction.CreateInvoice: sample.Store.CreateInvoice(order, Kit.NoPdf); break;
                case OrderAction.RecordPayment: sample.Store.RecordPayment(order, Kit.Today); break;
                case OrderAction.Cancel: sample.Store.Cancel(order); break;
                case OrderAction.Delete: sample.Store.Delete(order); break;
                default: throw new ArgumentOutOfRangeException(nameof(action));
            }
        }

        bool allowed = Allowed[state].Contains(action);
        Assert.Equal(allowed, Workflow.Allows(order, action));
        if (!allowed)
        {
            BakeryData before = sample.Data;
            Assert.Throws<RuleException>(Run);
            Assert.Same(before, sample.Data);
            return;
        }
        Run();
        Order? after = sample.Data.Order(order.OrderNo);
        (OrderState? expected, DateTime? stamp) = action switch
        {
            OrderAction.Save => (state, null),
            OrderAction.Confirm => (OrderState.Confirmed, after!.ConfirmedAt),
            OrderAction.BackToDraft => (OrderState.Draft, null),
            OrderAction.MarkReady => (OrderState.Ready, after!.ReadyAt),
            OrderAction.CreateInvoice => (OrderState.Invoiced, after!.InvoicedAt),
            OrderAction.RecordPayment => (OrderState.Paid, after!.PaidAt),
            OrderAction.Cancel => (OrderState.Cancelled, after!.CancelledAt),
            _ => ((OrderState?)null, (DateTime?)null),
        };
        Assert.Equal(expected, after?.State);
        if (action is not (OrderAction.Save or OrderAction.BackToDraft or OrderAction.Delete)) Assert.Equal(Kit.Now, stamp);
        // What is on disk is what is in memory.
        sample.Store.Dispose();
        using BakeryStore reopened = BakeryStore.Open(sample.Folder.FullPath, sample.Clock);
        Assert.Equal(after?.State, reopened.Data.Order(order.OrderNo)?.State);
    }

    [Fact]
    public void ADraftThatWasConfirmedOnceCannotBeDeleted()
    {
        using var sample = new SampleStore();
        Order order = sample.NewDraft();
        Assert.True(Workflow.Allows(order, OrderAction.Delete));
        order = sample.Store.BackToDraft(sample.Store.Confirm(order));
        Assert.Equal(OrderState.Draft, order.State);
        Assert.False(Workflow.Allows(order, OrderAction.Delete));
        Assert.Throws<RuleException>(() => sample.Store.Delete(order));
        sample.Store.Cancel(order);
    }

    [Fact]
    public void ConfirmNeedsLinesAnActiveCustomerAndAnActivePaymentTerm()
    {
        using var sample = new SampleStore();
        var empty = OrderDraft.New(Kit.Today) with { CustomerNo = 10001, PaymentTerm = "N30" };
        Assert.Empty(sample.Store.SaveOrder(empty, null, out Order? order));
        Assert.Contains("Positionen", Assert.Throws<RuleException>(() => sample.Store.Confirm(order!)).Message);

        Order draft = sample.NewDraft(10002);
        Customer customer = sample.Data.Customer(10002)!;
        Assert.Empty(sample.Store.SaveCustomer(CustomerDraft.From(customer) with { Active = false }, customer));
        Assert.Contains("Kunde", Assert.Throws<RuleException>(() => sample.Store.Confirm(draft)).Message);

        Order draft2 = sample.NewDraft(10006);
        PaymentTerm term = sample.Data.PaymentTerm("S2N30")!;
        Assert.Empty(sample.Store.SavePaymentTerm(PaymentTermDraft.From(term) with { Active = false }, term));
        Assert.Contains("Zahlungsbedingung", Assert.Throws<RuleException>(() => sample.Store.Confirm(draft2)).Message);
    }

    [Fact]
    public void OnlyWhatTheStateAllowsIsSaved()
    {
        using var sample = new SampleStore();
        Order order = sample.Store.Confirm(sample.NewDraft());
        OrderDraft draft = OrderDraft.From(order) with { CustomerNo = 10002, DeliveryDate = Kit.Today.AddDays(2), Note = "später", Lines = [] };
        Assert.Empty(sample.Store.SaveOrder(draft, order, out Order? saved));
        Assert.Equal((10001, Kit.Today.AddDays(2), "später", 1), (saved!.CustomerNo, saved.DeliveryDate, saved.Note, saved.Lines.Count));

        Order ready = sample.Store.MarkReady(saved);
        Assert.Empty(sample.Store.SaveOrder(OrderDraft.From(ready) with { DeliveryDate = Kit.Today.AddDays(5), Note = "fertig" }, ready, out saved));
        Assert.Equal((Kit.Today.AddDays(2), "fertig"), (saved!.DeliveryDate, saved.Note));
    }

    [Fact]
    public void APaymentDateLiesBetweenTheInvoiceAndToday()
    {
        using var sample = new SampleStore();
        Order order = sample.Any(OrderState.Invoiced);
        Invoice invoice = sample.Data.Invoice(order.InvoiceNo)!;
        Assert.Throws<RuleException>(() => sample.Store.RecordPayment(order, invoice.InvoiceDate.AddDays(-1)));
        Assert.Throws<RuleException>(() => sample.Store.RecordPayment(order, Kit.Today.AddDays(1)));
        Assert.Equal(invoice.InvoiceDate, sample.Store.RecordPayment(order, invoice.InvoiceDate).PaymentDate);
    }
}

/// <summary>T-BK-03: the calculation rules of §7.3.</summary>
public sealed class CalculationTests
{
    private static OrderLine Line(int quantity, decimal price, int rate) => new("A", 1, 1, "x", "Stück", quantity, price, rate, false);

    [Fact]
    public void TheExampleOfTheSpecification()
    {
        Totals t = Calculation.Totals([Line(12, 3.60m, 7), Line(2, 19.90m, 7), Line(3, 2.50m, 19)]);
        Assert.Equal((90.50m, 7.24m, 97.74m), (t.Net, t.Vat, t.Gross));
        Assert.Equal([new VatAmount(7, 83.00m, 5.81m), new VatAmount(19, 7.50m, 1.43m)], t.Rates);
        Assert.Equal(1.95m, Calculation.Discount(t.Gross, 2));
    }

    [Fact]
    public void VatIsRoundedOncePerRateHalfAwayFromZero()
    {
        // Per line it would be 3 × 0.02 = 0.06 (0.0154 rounded up); on the sum 0.66 × 7 % = 0.0462 → 0.05.
        Assert.Equal(0.05m, Calculation.Totals([Line(1, 0.22m, 7), Line(1, 0.22m, 7), Line(1, 0.22m, 7)]).Vat);
        Assert.Equal(0.04m, Calculation.Totals([Line(1, 0.50m, 7)]).Vat);     // 0.035
        Assert.Equal(1.43m, Calculation.Totals([Line(3, 2.50m, 19)]).Vat);    // 1.425
        Assert.Equal((0m, 0m, 0m), (Totals.Zero.Net, Calculation.Totals([]).Vat, Calculation.Totals([]).Gross));
        Assert.Equal(0.05m, Calculation.Discount(2.25m, 2));                  // 0.045
    }

    [Theory]
    [InlineData("2026-11-24", 30, "2026-12-24")]
    [InlineData("2026-12-20", 14, "2027-01-03")]
    [InlineData("2027-01-31", 30, "2027-03-02")]
    [InlineData("2028-01-31", 30, "2028-03-01")]
    [InlineData("2026-11-24", 0, "2026-11-24")]
    public void DueDatesCrossMonthsAndYears(string date, int days, string due)
    {
        var term = new PaymentTerm("X", "x", days, 2, days, true);
        Assert.Equal(DateOnly.Parse(due), Calculation.DueDate(DateOnly.Parse(date), term));
        Assert.Equal(DateOnly.Parse(due), Calculation.DiscountDate(DateOnly.Parse(date), term));
        Assert.Null(Calculation.DiscountDate(DateOnly.Parse(date), term with { DiscountPercent = 0 }));
    }

    [Fact]
    public void ThePaymentTextNamesTheDueDateAndTheDiscount()
    {
        var day = new DateOnly(2026, 11, 24);
        Assert.Equal("Zahlbar innerhalb von 30 Tagen ohne Abzug, fällig am 24.12.2026.", Texts.Payment("Zahlbar innerhalb von 30 Tagen ohne Abzug", day.AddDays(30), null, 0, 97.74m));
        Assert.Equal("X, fällig am 24.12.2026.\nBei Zahlung bis 04.12.2026 abzüglich 2 % Skonto (1,95 €): 95,79 €.", Texts.Payment("X", day.AddDays(30), day.AddDays(10), 2, 97.74m));
    }

    [Theory]
    [InlineData("2,5", "2.5")]
    [InlineData(" 2.50 ", "2.5")]
    [InlineData("1234", "1234")]
    [InlineData("1.234,50", null)]
    [InlineData("zwei", null)]
    [InlineData("", null)]
    public void PricesAreReadInGermanNotation(string text, string? expected)
    {
        Assert.Equal(expected != null, Texts.TryDecimal(text, out decimal value));
        if (expected != null) Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), value);
    }
}

/// <summary>T-BK-04: order and invoice numbers.</summary>
public sealed class NumberTests
{
    [Fact]
    public void NumbersHaveNoGapsAndStartAgainInANewYear()
    {
        using var sample = new SampleStore();
        int next = sample.Data.Company.NextInvoiceNumber(2026);
        Assert.Equal(sample.Data.Invoices.Count + 1, next);
        foreach (int expected in new[] { next, next + 1 })
        {
            Order ready = sample.Store.MarkReady(sample.Store.Confirm(sample.NewDraft()));
            Assert.Equal((CompanyInfo.InvoiceNumber(2026, expected), ready.Totals.Gross), sample.Store.PreviewInvoice(ready));
            Assert.Equal("RE-2026-" + expected.ToString("00000"), sample.Store.CreateInvoice(ready, Kit.NoPdf).InvoiceNo);
        }

        // Ordered in the old year, invoiced in the new one.
        sample.Clock.Now = new DateTime(2026, 12, 31, 10, 0, 0);
        Order old = sample.NewDraft();
        Assert.StartsWith("A-2026-", old.OrderNo);
        sample.Clock.Now = new DateTime(2027, 1, 2, 10, 0, 0);
        Assert.Equal("RE-2027-00001", sample.Store.CreateInvoice(sample.Store.MarkReady(sample.Store.Confirm(old)), Kit.NoPdf).InvoiceNo);
        Assert.Equal("A-2027-00001", sample.NewDraft().OrderNo);
        Assert.Equal(next + 2, sample.Data.Company.NextInvoiceNumber(2026));
    }

    [Fact]
    public void TheCounterIsWrittenWithTheRecord()
    {
        using var sample = new SampleStore();
        Order order = sample.NewDraft();
        sample.Store.Dispose();
        using BakeryStore reopened = BakeryStore.Open(sample.Folder.FullPath, sample.Clock);
        Assert.NotNull(reopened.Data.Order(order.OrderNo));
        Assert.Equal(int.Parse(order.OrderNo[^5..]) + 1, reopened.Data.Company.NextOrderNumber(2026));
    }

    [Fact]
    public void AnOrderThatIsNotSavedAndAnInvoiceThatDoesNotRenderTakeNoNumber()
    {
        using var sample = new SampleStore();
        int orders = sample.Data.Company.NextOrderNumber(2026), invoices = sample.Data.Company.NextInvoiceNumber(2026);
        Assert.NotEmpty(sample.Store.SaveOrder(OrderDraft.New(Kit.Today), null, out Order? none));
        Assert.Null(none);
        Order ready = sample.Any(OrderState.Ready);
        Assert.Throws<InvalidOperationException>(() => sample.Store.CreateInvoice(ready, (_, _) => throw new InvalidOperationException("render")));
        using (new FileStream(sample.Folder.File("company.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.ThrowsAny<Exception>(() => sample.NewDraft());
        Assert.Equal((orders, invoices), (sample.Data.Company.NextOrderNumber(2026), sample.Data.Company.NextInvoiceNumber(2026)));
        Assert.Equal(OrderState.Ready, sample.Data.Order(ready.OrderNo)!.State);
        Assert.Equal(CompanyInfo.OrderNumber(2026, orders), sample.NewDraft().OrderNo);
    }

    [Fact]
    public void TheInvoiceIsStoredWithItsCopiesAndTheArchivedPdf()
    {
        using var sample = new SampleStore();
        Order ready = sample.Store.MarkReady(sample.Store.Confirm(sample.NewDraft(10006)));   // S2N30
        Invoice invoice = sample.Store.CreateInvoice(ready, (next, i) =>
        {
            // The renderer sees the files as they will be.
            Assert.NotNull(next.Invoice(i.InvoiceNo));
            return [4, 5, 6];
        });
        Assert.Equal([4, 5, 6], File.ReadAllBytes(sample.Folder.File(invoice.PdfFile)));
        Assert.Equal((Kit.Today, Kit.Today.AddDays(30), Kit.Today.AddDays(10)), (invoice.InvoiceDate, invoice.DueDate, invoice.DiscountDate!.Value));
        Assert.Equal(("Franziska Straub", "Sahnehaubenplatz 1", 2m, 22m, 1.54m, 23.54m), (invoice.Name, invoice.Street, invoice.DiscountPercent, invoice.NetTotal, invoice.VatTotal, invoice.GrossTotal));
        Assert.Equal(invoice.InvoiceNo, sample.Data.Order(ready.OrderNo)!.InvoiceNo);
        Assert.Throws<RuleException>(() => sample.Store.RestorePdf(invoice, [1]));   // an issued invoice does not change
    }
}

/// <summary>T-BK-05: the rules of the master data, BK-R03 … BK-R06.</summary>
public sealed class MasterDataTests
{
    [Fact]
    public void KeysAreProposedEnteredOnceAndUnique()
    {
        using var sample = new SampleStore();
        Assert.Equal(10024, sample.Store.NextCustomerNo);
        Customer customer = sample.Data.Customer(10001)!;
        CustomerDraft draft = CustomerDraft.From(customer);
        Assert.Contains("CustomerNo", sample.Store.SaveCustomer(draft with { CustomerNo = "10099" }, customer).Keys);
        Assert.Contains("CustomerNo", sample.Store.SaveCustomer(draft with { CustomerNo = "10002" }, null).Keys);
        Assert.Empty(sample.Store.SaveCustomer(draft with { CustomerNo = "10024", Name = "Neu" }, null));
        Assert.Equal("Neu", sample.Data.Customer(10024)!.Name);

        Product product = sample.Data.Product(1101)!;
        Assert.Contains("ProductNo", sample.Store.SaveProduct(ProductDraft.From(product) with { ProductNo = "1102" }, product).Keys);
        PaymentTerm term = sample.Data.PaymentTerm("N30")!;
        Assert.Contains("Code", sample.Store.SavePaymentTerm(PaymentTermDraft.From(term) with { Code = "N31" }, term).Keys);
        Assert.Contains("Code", sample.Store.SavePaymentTerm(PaymentTermDraft.From(term), null).Keys);
        Assert.Contains("Code", sample.Store.SavePaymentTerm(PaymentTermDraft.From(term) with { Code = "n 31" }, null).Keys);
    }

    [Fact]
    public void ARecordThatIsUsedCanOnlyBeDeactivated()
    {
        using var sample = new SampleStore();
        Order order = sample.Data.Orders[0];
        Customer customer = sample.Data.Customer(order.CustomerNo)!;
        Product product = sample.Data.Product(order.Lines[0].ProductNo)!;
        PaymentTerm term = sample.Data.PaymentTerm(order.PaymentTerm)!;
        Assert.Throws<RuleException>(() => sample.Store.Delete(customer));
        Assert.Throws<RuleException>(() => sample.Store.Delete(product));
        Assert.Throws<RuleException>(() => sample.Store.Delete(term));

        Assert.Empty(sample.Store.SaveProduct(ProductDraft.From(product) with { Active = false }, product));
        Assert.False(sample.Data.Product(product.ProductNo)!.Active);

        // Not used: deleted.
        Assert.Empty(sample.Store.SaveProduct(new ProductDraft("1999", "Papiertüte", "Zubehör", "Stück", "0,20", "19", true, ""), null));
        sample.Store.Delete(sample.Data.Product(1999)!);
        Assert.Null(sample.Data.Product(1999));
        Assert.DoesNotContain("Papiertüte", sample.Folder.Text("products.csv"));
    }

    [Fact]
    public void AnInactiveRecordCannotBeChosenForANewOrderButStaysInAnOldOne()
    {
        using var sample = new SampleStore();
        Order old = sample.NewDraft(10003, 1105);
        Customer customer = sample.Data.Customer(10003)!;
        Product product = sample.Data.Product(1105)!;
        Assert.Empty(sample.Store.SaveCustomer(CustomerDraft.From(customer) with { Active = false }, customer));
        Assert.Empty(sample.Store.SaveProduct(ProductDraft.From(product) with { Active = false }, product));

        var draft = OrderDraft.New(Kit.Today) with { CustomerNo = 10003, PaymentTerm = "SOFORT", Lines = [OrderLineDraft.New(sample.Data.Product(1904)!)] };
        FieldErrors errors = sample.Store.SaveOrder(draft, null, out _);
        Assert.Contains("CustomerNo", errors.Keys);
        Assert.Contains("1904", errors["Lines"]);
        Assert.Empty(sample.Store.SaveOrder(OrderDraft.From(old) with { Note = "x" }, old, out _));
    }

    [Fact]
    public void ChangesToTheMasterDataDoNotChangeOrdersAndInvoices()
    {
        using var sample = new SampleStore();
        Order open = sample.NewDraft(10001, 1101);
        Order invoiced = sample.Any(OrderState.Invoiced);
        Invoice invoice = sample.Data.Invoice(invoiced.InvoiceNo)!;
        string[] files = ["orders.csv", "order_lines.csv", "invoices.csv"];
        List<string> before = files.Select(sample.Folder.Text).ToList();

        foreach (Product p in sample.Data.Products.ToList())
            Assert.Empty(sample.Store.SaveProduct(ProductDraft.From(p) with { Name = "X " + p.Name, UnitPrice = "99,00", VatRate = "19", Unit = "kg" }, p));
        foreach (Customer c in sample.Data.Customers.ToList())
            Assert.Empty(sample.Store.SaveCustomer(CustomerDraft.From(c) with { Name = "X", Street = "Y" }, c));
        foreach (PaymentTerm t in sample.Data.PaymentTerms.ToList())
            Assert.Empty(sample.Store.SavePaymentTerm(PaymentTermDraft.From(t) with { Description = "Z", NetDays = "99" }, t));

        Assert.Equal(before, files.Select(sample.Folder.Text));
        Assert.Equal("Blaubeer-Muffin", sample.Data.Order(open.OrderNo)!.Lines[0].Name);
        Assert.Equal(invoice, sample.Data.Invoice(invoice.InvoiceNo));
    }

    [Theory]
    [InlineData("", "2,50", "7", "Name")]
    [InlineData("x", "-1", "7", "UnitPrice")]
    [InlineData("x", "2,505", "7", "UnitPrice")]
    [InlineData("x", "abc", "7", "UnitPrice")]
    [InlineData("x", "2,50", "16", "VatRate")]
    public void AProductWithAnErrorIsNotSaved(string name, string price, string rate, string field)
    {
        using var sample = new SampleStore();
        BakeryData before = sample.Data;
        FieldErrors errors = sample.Store.SaveProduct(new ProductDraft("1999", name, "Muffin", "Stück", price, rate, true, ""), null);
        Assert.Equal([field], errors.Keys);
        Assert.Same(before, sample.Data);
    }

    [Theory]
    [InlineData("-1", "0", "0", "NetDays")]
    [InlineData("14", "0", "15", "DiscountDays")]
    [InlineData("14", "100", "0", "DiscountPercent")]
    [InlineData("14", "x", "0", "DiscountPercent")]
    public void APaymentTermWithAnErrorIsNotSaved(string net, string percent, string days, string field)
    {
        using var sample = new SampleStore();
        Assert.Equal([field], sample.Store.SavePaymentTerm(new PaymentTermDraft("NEU", "x", net, percent, days, true), null).Keys);
    }

    [Fact]
    public void ACustomerNeedsItsAddressAndAKnownPaymentTerm()
    {
        using var sample = new SampleStore();
        FieldErrors errors = sample.Store.SaveCustomer(new CustomerDraft("x", " ", "", "", "", "de", "kein", "", "N99", true, ""), null);
        Assert.Equal(["City", "Country", "CustomerNo", "Email", "Name", "PaymentTerm", "PostalCode", "Street"], errors.Keys.Order());
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("1", true)]
    [InlineData("999", true)]
    [InlineData("1000", false)]
    [InlineData("1,5", false)]
    public void AQuantityIsAWholeNumberFrom1To999(string quantity, bool ok)
    {
        using var sample = new SampleStore();
        OrderLineDraft line = OrderLineDraft.New(sample.Data.Product(1101)!) with { Quantity = quantity };
        Assert.Equal(ok, line.QuantityError == null);
        Assert.Equal(ok, line.ToLine("A", 1) != null);
    }
}

/// <summary>§10.4: what the generated orders must contain.</summary>
public sealed class SampleDataTests
{
    [Theory]
    [InlineData("2026-11-24")]
    [InlineData("2027-01-05")]   // the ten working days cross the year
    [InlineData("2026-11-29")]   // a Sunday
    public void TheGeneratedOrdersShowEverything(string date)
    {
        DateOnly today = DateOnly.Parse(date);
        BakeryData data = SampleData.Create(Kit.SampleFolder, today);
        Assert.InRange(data.Orders.Count, 55, 65);
        Assert.Equal(Enum.GetValues<OrderState>(), data.Orders.Select(o => o.State).Distinct().Order());
        Assert.Equal(data.Customers.Count, data.Orders.Select(o => o.CustomerNo).Distinct().Count());
        Assert.All(data.Orders, o => Assert.True(o.Lines.Count is >= 1 and <= 8 or > 30));
        Assert.Equal(2, data.Orders.Count(o => o.Lines.Count > 30 && o.InvoiceNo.Length > 0));
        Assert.Contains(data.Orders.SelectMany(o => o.Lines), l => l.PriceOverridden);
        Assert.All(data.Orders, o => Assert.True(o.OrderDate < today));
        Assert.All(data.Orders.SelectMany(o => o.Lines), l => Assert.True(data.Product(l.ProductNo)!.Active));
        Assert.Contains(data.Orders, o => o.State == OrderState.Draft && o.Note.Length >= 0);

        var perDay = data.Invoices.GroupBy(i => i.InvoiceDate).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(9, perDay.Count);
        Assert.All(perDay.Values, n => Assert.Equal(5, n));
        Assert.All(perDay.Keys, d => Assert.True(d < today && d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)));

        // Numbers without gaps, in the order of the dates, per year.
        foreach (IGrouping<int, Invoice> year in data.Invoices.GroupBy(i => i.InvoiceDate.Year))
        {
            Assert.Equal(Enumerable.Range(1, year.Count()).Select(n => CompanyInfo.InvoiceNumber(year.Key, n)), year.OrderBy(i => i.InvoiceDate).Select(i => i.InvoiceNo));
            Assert.Equal(year.Count() + 1, data.Company.NextInvoiceNumber(year.Key));
        }
        foreach (IGrouping<int, Order> year in data.Orders.GroupBy(o => o.OrderDate.Year))
            Assert.Equal(Enumerable.Range(1, year.Count()).Select(n => CompanyInfo.OrderNumber(year.Key, n)), year.OrderBy(o => o.OrderNo).Select(o => o.OrderNo));
        Assert.All(data.Orders, o => Assert.Equal(o.State is OrderState.Invoiced or OrderState.Paid, o.InvoiceNo.Length > 0));
        Assert.All(data.Orders.Where(o => o.State == OrderState.Paid), o => Assert.True(o.PaymentDate >= data.Invoice(o.InvoiceNo)!.InvoiceDate && o.PaymentDate < today));
    }

    [Fact]
    public void TheSameDateGivesTheSameFiles()
    {
        Dictionary<string, byte[]> a = DataFiles.Changes(null, SampleData.Create(Kit.SampleFolder, Kit.Today)), b = DataFiles.Changes(null, SampleData.Create(Kit.SampleFolder, Kit.Today));
        foreach (string file in DataFiles.Names) Assert.True(a[file].SequenceEqual(b[file]), file);
    }

    [Fact]
    public void ResetReplacesTheDataAndLeavesOtherFilesAlone()
    {
        using var sample = new SampleStore();
        sample.NewDraft();
        Invoice invoice = sample.Store.CreateInvoice(sample.Any(OrderState.Ready), Kit.NoPdf);
        File.WriteAllText(sample.Folder.File("Notizen.txt"), "meins");
        sample.Store.Dispose();
        SampleData.Reset(sample.Folder.FullPath, Kit.SampleFolder, Kit.Today, Kit.NoPdf);
        Assert.False(File.Exists(sample.Folder.File(invoice.PdfFile)));
        Assert.True(File.Exists(sample.Folder.File("Notizen.txt")));
        using BakeryStore store = BakeryStore.Open(sample.Folder.FullPath, sample.Clock);
        Assert.Equal(45, store.Data.Invoices.Count);
        Assert.All(store.Data.Invoices, i => Assert.True(File.Exists(sample.Folder.File(i.PdfFile))));
    }
}
