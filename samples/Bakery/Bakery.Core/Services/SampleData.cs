namespace Bakery;

/// <summary>
/// The sample data (§10): the master data of the sample folder and generated orders of the ten working days before a date.
/// The same date gives the same data.
/// </summary>
public static class SampleData
{
    private const int WorkingDays = 10;
    private const int InvoicesPerDay = 5;

    /// <summary>The day without invoices and the first lines of the two invoices longer than a page.</summary>
    private const int DayWithoutInvoices = 6;
    private static readonly int[] LongOrders = [12, 31];

    private static readonly OrderState[] OpenStates =
    [
        OrderState.Confirmed, OrderState.Ready, OrderState.Draft, OrderState.Confirmed, OrderState.Cancelled, OrderState.Ready, OrderState.Draft,
        OrderState.Confirmed, OrderState.Ready, OrderState.Cancelled, OrderState.Draft, OrderState.Confirmed, OrderState.Ready, OrderState.Cancelled, OrderState.Draft,
    ];

    private static readonly string[] Notes =
        ["Bitte bis 10 Uhr liefern", "Geburtstag, Kerzen beilegen", "Abholung durch Kollegen", "Anlieferung über den Hof"];

    /// <summary>Master data and company of <paramref name="sampleFolder"/> with generated orders before <paramref name="today"/>.</summary>
    public static BakeryData Create(string sampleFolder, DateOnly today)
    {
        var folder = new DataFolder(sampleFolder);
        BakeryData data = BakeryData.Empty with
        {
            CustomerTable = DataFiles.Customers.Read(folder.Read(DataFiles.Customers.File)),
            ProductTable = DataFiles.Products.Read(folder.Read(DataFiles.Products.File)),
            PaymentTermTable = DataFiles.PaymentTerms.Read(folder.Read(DataFiles.PaymentTerms.File)),
            Company = CompanyInfo.Read(folder.Read(CompanyInfo.File)),
        };
        return new Generator(data, today).Run();
    }

    /// <summary>
    /// Replaces the content of a data folder with the sample data (BK-R30, BK-R31): the files of the application, the logo and
    /// the archived invoices; other files in the folder stay.
    /// </summary>
    /// <param name="render">Renders the PDF of each invoice for the archive; called from several threads.</param>
    public static void Reset(string dataFolder, string sampleFolder, DateOnly today, Func<BakeryData, Invoice, byte[]> render)
    {
        BakeryData data = Create(sampleFolder, today);
        Dictionary<string, byte[]> files = DataFiles.Changes(null, data);
        if (data.Company.Logo.Length > 0) files[data.Company.Logo] = new DataFolder(sampleFolder).Read(data.Company.Logo);
        // The engine is thread-safe, so the archive is rendered on all processors.
        foreach ((string file, byte[] pdf) in data.Invoices.AsParallel().Select(i => (i.PdfFile, render(data, i)))) files[file] = pdf;

        var folder = new DataFolder(dataFolder);
        folder.Write(files);
        // Archived invoices of the old data; the new ones have just been written.
        string archive = folder.PathOf(DataFiles.InvoiceFolder);
        foreach (string file in Directory.GetFiles(archive, "RE-*.pdf"))
            if (!files.ContainsKey(DataFiles.InvoiceFolder + "\\" + Path.GetFileName(file))) File.Delete(file);
    }

    private sealed class Generator(BakeryData data, DateOnly today)
    {
        private readonly BakeryData _master = data;
        private readonly List<Customer> _customers = data.Customers.Where(c => c.Active).ToList();
        private readonly List<Product> _products = data.Products.Where(p => p.Active).ToList();
        private BakeryData _data = data;
        private uint _state = 20261124;

        public BakeryData Run()
        {
            List<DateOnly> days = Days();
            // Invoiced orders, then open ones: what is planned for each order, in the order of the order dates.
            var plans = new List<(DateOnly Ordered, DateOnly Delivered, OrderState State)>();
            for (int i = 0; i < WorkingDays * InvoicesPerDay; i++)
            {
                int day = i / InvoicesPerDay;
                if (day == DayWithoutInvoices) continue;
                // Ordered up to two working days before the delivery, which is also the invoice date.
                int ordered = Math.Max(0, day - i % 3);
                // The older the invoice, the more likely it is paid.
                plans.Add((days[ordered], days[day], i % 5 == 4 || day >= 8 ? OrderState.Invoiced : OrderState.Paid));
            }
            for (int i = 0; i < OpenStates.Length; i++)
            {
                DateOnly ordered = days[WorkingDays - 1 - i % 4];
                DateOnly delivery = OpenStates[i] == OrderState.Ready ? today : WorkingDay(today.AddDays(i % 4));
                plans.Add((ordered, delivery, OpenStates[i]));
            }

            var orders = new List<Order>();
            int index = 0;
            foreach ((DateOnly ordered, DateOnly delivered, OrderState state) in plans.Select((p, i) => (p, i)).OrderBy(x => x.p.Ordered).ThenBy(x => x.i).Select(x => x.p))
                orders.Add(Create(index++, ordered, delivered, state));

            // Invoices get their numbers in the order of their dates.
            foreach (Order order in orders.Where(o => o.State is OrderState.Invoiced or OrderState.Paid).OrderBy(o => o.DeliveryDate).ThenBy(o => o.OrderNo, StringComparer.Ordinal).ToList())
            {
                DateTime at = order.DeliveryDate.ToDateTime(new TimeOnly(15, Next(60)));
                Order ready = order with { State = OrderState.Ready };
                _data = BakeryStore.AddInvoice(_data.With(ready), ready, order.DeliveryDate, at, out Invoice invoice);
                if (order.State == OrderState.Paid)
                {
                    DateOnly last = today.AddDays(-1);
                    DateOnly paid = order.DeliveryDate.AddDays(Next(5));
                    if (paid > last) paid = last;
                    _data = _data.With(_data.Order(order.OrderNo)! with { State = OrderState.Paid, PaymentDate = paid, PaidAt = paid.ToDateTime(new TimeOnly(17, Next(60))) });
                }
            }
            // One more save puts the orders in the order of their numbers, however they were added.
            return _data with { OrderTable = _data.OrderTable with { Items = _data.Orders.OrderBy(o => o.OrderNo, StringComparer.Ordinal).ToList() } };
        }

        private Order Create(int index, DateOnly ordered, DateOnly delivery, OrderState state)
        {
            _data = _data with { Company = _data.Company.TakeOrderNumber(ordered.Year, out string orderNo) };
            // Every customer once in their order, then at random.
            Customer customer = index < _customers.Count ? _customers[index] : _customers[Next(_customers.Count)];
            DateTime created = ordered.ToDateTime(new TimeOnly(8 + index % 5, Next(60)));
            bool confirmed = state != OrderState.Draft && (state != OrderState.Cancelled || index % 2 == 0);
            bool ready = state is OrderState.Ready or OrderState.Invoiced or OrderState.Paid;
            DateOnly lastDay = today.AddDays(-1);
            // Orders to deliver today were packed on the last working day before.
            DateOnly readyDay = delivery > lastDay ? WorkingDayBefore(today) : delivery;
            var order = new Order(orderNo, customer.CustomerNo, ordered, delivery, customer.PaymentTerm, state,
                index % 7 == 3 ? Notes[Next(Notes.Length)] : "", "", created,
                confirmed ? created.AddMinutes(30) : null,
                ready ? readyDay.ToDateTime(new TimeOnly(14, Next(60))) : null,
                null, null,
                state == OrderState.Cancelled ? created.AddHours(2) : null, null)
            {
                Lines = Lines(orderNo, LongOrders.Contains(index) && ready ? 36 + 9 * Array.IndexOf(LongOrders, index) : 1 + Next(8)),
            };
            _data = _data.With(order);
            return order;
        }

        private List<OrderLine> Lines(string orderNo, int count)
        {
            var lines = new List<OrderLine>();
            int start = Next(_products.Count);
            for (int i = 0; i < count; i++)
            {
                // Steps of 7 through the list: different products as long as there are any (31 active ones).
                Product product = _master.Product(_products[(start + i * 7) % _products.Count].ProductNo)!;
                bool overridden = Next(12) == 0;
                decimal price = overridden ? Calculation.Cents(product.UnitPrice * 0.9m) : product.UnitPrice;
                int quantity = product.Category switch
                {
                    "Box" => 1 + Next(4),
                    "Zubehör" => 1 + Next(5),
                    _ => 6 * (1 + Next(6)) + (Next(3) == 0 ? Next(5) : 0),
                };
                lines.Add(new OrderLine(orderNo, i + 1, product.ProductNo, product.Name, product.Unit, quantity, price, product.VatRate, overridden));
            }
            return lines;
        }

        private List<DateOnly> Days()
        {
            var days = new List<DateOnly>();
            for (DateOnly day = WorkingDayBefore(today); days.Count < WorkingDays; day = WorkingDayBefore(day)) days.Insert(0, day);
            return days;
        }

        private static DateOnly WorkingDayBefore(DateOnly day)
        {
            do day = day.AddDays(-1);
            while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
            return day;
        }

        private static DateOnly WorkingDay(DateOnly day)
        {
            while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) day = day.AddDays(1);
            return day;
        }

        /// <summary>Xorshift with a fixed seed: the same numbers on every runtime.</summary>
        private int Next(int exclusiveMaximum)
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return (int)(_state % (uint)exclusiveMaximum);
        }
    }
}
