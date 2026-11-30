namespace Bakery;

/// <summary>
/// All data of the application at one moment, immutable: a change makes a new one, which takes the place of the old one
/// only after it has been written (BK-R33).
/// </summary>
public sealed record BakeryData(
    TableContent<Customer> CustomerTable,
    TableContent<Product> ProductTable,
    TableContent<PaymentTerm> PaymentTermTable,
    TableContent<Order> OrderTable,
    IReadOnlyList<string> OrderLineExtraHeader,
    TableContent<Invoice> InvoiceTable,
    CompanyInfo Company)
{
    public static readonly BakeryData Empty = new(new([], []), new([], []), new([], []), new([], []), [], new([], []), new CompanyInfo());

    private readonly Lazy<Index> _index = new(() => new Index(CustomerTable, ProductTable, PaymentTermTable, OrderTable, InvoiceTable));

    /// <summary>The copy constructor of <c>with</c>: the index belongs to the content, so a copy gets its own.</summary>
    private BakeryData(BakeryData other)
    {
        CustomerTable = other.CustomerTable;
        ProductTable = other.ProductTable;
        PaymentTermTable = other.PaymentTermTable;
        OrderTable = other.OrderTable;
        OrderLineExtraHeader = other.OrderLineExtraHeader;
        InvoiceTable = other.InvoiceTable;
        Company = other.Company;
        _index = new Lazy<Index>(() => new Index(CustomerTable, ProductTable, PaymentTermTable, OrderTable, InvoiceTable));
    }

    public IReadOnlyList<Customer> Customers => CustomerTable.Items;

    public IReadOnlyList<Product> Products => ProductTable.Items;

    public IReadOnlyList<PaymentTerm> PaymentTerms => PaymentTermTable.Items;

    public IReadOnlyList<Order> Orders => OrderTable.Items;

    public IReadOnlyList<Invoice> Invoices => InvoiceTable.Items;

    public Customer? Customer(int customerNo) => _index.Value.Customers.GetValueOrDefault(customerNo);

    public Product? Product(int productNo) => _index.Value.Products.GetValueOrDefault(productNo);

    public PaymentTerm? PaymentTerm(string code) => _index.Value.Terms.GetValueOrDefault(code);

    public Order? Order(string orderNo) => _index.Value.Orders.GetValueOrDefault(orderNo);

    public Invoice? Invoice(string invoiceNo) => _index.Value.Invoices.GetValueOrDefault(invoiceNo);

    public BakeryData With(Customer customer) => this with { CustomerTable = Put(CustomerTable, customer, c => c.CustomerNo) };

    public BakeryData With(Product product) => this with { ProductTable = Put(ProductTable, product, p => p.ProductNo) };

    public BakeryData With(PaymentTerm term) => this with { PaymentTermTable = Put(PaymentTermTable, term, t => t.Code) };

    public BakeryData With(Order order) => this with { OrderTable = Put(OrderTable, order, o => o.OrderNo) };

    public BakeryData With(Invoice invoice) => this with { InvoiceTable = Put(InvoiceTable, invoice, i => i.InvoiceNo) };

    private static TableContent<T> Put<T>(TableContent<T> table, T item, Func<T, object> key)
    {
        List<T> items = [.. table.Items];
        int at = items.FindIndex(i => key(i).Equals(key(item)));
        if (at < 0) items.Add(item);
        else items[at] = item;
        return table with { Items = items };
    }

    private sealed class Index(TableContent<Customer> customers, TableContent<Product> products, TableContent<PaymentTerm> terms,
        TableContent<Order> orders, TableContent<Invoice> invoices)
    {
        public Dictionary<int, Customer> Customers { get; } = customers.Items.ToDictionary(c => c.CustomerNo);

        public Dictionary<int, Product> Products { get; } = products.Items.ToDictionary(p => p.ProductNo);

        public Dictionary<string, PaymentTerm> Terms { get; } = terms.Items.ToDictionary(t => t.Code);

        public Dictionary<string, Order> Orders { get; } = orders.Items.ToDictionary(o => o.OrderNo);

        public Dictionary<string, Invoice> Invoices { get; } = invoices.Items.ToDictionary(i => i.InvoiceNo);
    }
}
