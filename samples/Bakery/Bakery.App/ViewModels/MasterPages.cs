using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bakery.App;

/// <summary>An entry of a payment term list.</summary>
public sealed record TermChoice(string Code, string Text)
{
    public override string ToString() => Text;

    /// <summary>The active terms, and the one a record already has.</summary>
    public static IReadOnlyList<TermChoice> List(BakeryData data, string current) =>
        data.PaymentTerms.Where(t => t.Active || t.Code == current).Select(t => new TermChoice(t.Code, t.Code + " – " + t.Description)).ToList();
}

// ---------------------------------------------------------------------- customers

public sealed partial class CustomerEditor : EditorViewModel
{
    private readonly CustomerDraft _saved;

    public CustomerEditor(CustomerDraft saved, bool isNew, IReadOnlyList<TermChoice> terms)
    {
        _saved = saved;
        IsNew = isNew;
        Terms = terms;
        (CustomerNo, Name, Street, PostalCode, City, Country, Email, Phone, PaymentTerm, _, Note) = saved;
        Loaded();
    }

    public IReadOnlyList<TermChoice> Terms { get; }

    [ObservableProperty]
    public partial string CustomerNo { get; set; }

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial string Street { get; set; }

    [ObservableProperty]
    public partial string PostalCode { get; set; }

    [ObservableProperty]
    public partial string City { get; set; }

    [ObservableProperty]
    public partial string Country { get; set; }

    [ObservableProperty]
    public partial string Email { get; set; }

    [ObservableProperty]
    public partial string Phone { get; set; }

    [ObservableProperty]
    public partial string PaymentTerm { get; set; }

    [ObservableProperty]
    public partial string Note { get; set; }

    public CustomerDraft Draft => new(CustomerNo, Name, Street, PostalCode, City, Country, Email, Phone, PaymentTerm ?? "", _saved.Active, Note);

    public override bool IsDirty => Draft != _saved;

    public override bool IsActive => _saved.Active;
}

public sealed class CustomersViewModel : MasterPageViewModel<Customer, CustomerEditor>
{
    public CustomersViewModel(AppHost host)
        : base(host) => Start();

    public override string Title => "Kunden";

    public override PageKind Kind => PageKind.Customers;

    public override string NewText => "Neuer Kunde";

    protected override IEnumerable<Customer> All => Data.Customers.OrderBy(c => c.CustomerNo);

    protected override object Key(Customer item) => item.CustomerNo;

    protected override object KeyOf(CustomerEditor editor) => int.Parse(editor.CustomerNo);

    protected override Customer? Find(object key) => Data.Customer((int)key);

    protected override MasterRow Row(Customer c, bool changed) => new(c.CustomerNo, c.CustomerNo.ToString(), c.Name, c.City, "", null, c.Active, changed);

    protected override CustomerEditor CreateEditor(Customer? c) => c == null
        ? new CustomerEditor(new CustomerDraft(Store.NextCustomerNo.ToString(), "", "", "", "", "DE", "", "", "", true, ""), true, TermChoice.List(Data, ""))
        : new CustomerEditor(CustomerDraft.From(c), false, TermChoice.List(Data, c.PaymentTerm));

    protected override FieldErrors Save(CustomerEditor editor, Customer? original) => Store.SaveCustomer(editor.Draft, original);

    protected override void Delete(Customer item) => Store.Delete(item);

    protected override FieldErrors SetActive(Customer item, bool active) => Store.SaveCustomer(CustomerDraft.From(item) with { Active = active }, item);
}

// ---------------------------------------------------------------------- products

public sealed partial class ProductEditor : EditorViewModel
{
    private readonly ProductDraft _saved;

    public ProductEditor(ProductDraft saved, bool isNew, IReadOnlyList<string> categories, IReadOnlyList<string> units)
    {
        _saved = saved;
        IsNew = isNew;
        Categories = categories;
        Units = units;
        (ProductNo, Name, Category, Unit, UnitPrice, VatRate, _, Description) = saved;
        Loaded();
    }

    public IReadOnlyList<string> Categories { get; }

    public IReadOnlyList<string> Units { get; }

    public IReadOnlyList<string> VatRates { get; } = Calculation.VatRates.Select(r => r.ToString()).ToList();

    [ObservableProperty]
    public partial string ProductNo { get; set; }

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial string Category { get; set; }

    [ObservableProperty]
    public partial string Unit { get; set; }

    [ObservableProperty]
    public partial string UnitPrice { get; set; }

    [ObservableProperty]
    public partial string VatRate { get; set; }

    [ObservableProperty]
    public partial string Description { get; set; }

    public ProductDraft Draft => new(ProductNo, Name, Category ?? "", Unit ?? "", UnitPrice, VatRate ?? "", _saved.Active, Description);

    public override bool IsDirty => Draft != _saved;

    public override bool IsActive => _saved.Active;
}

public sealed class ProductsViewModel : MasterPageViewModel<Product, ProductEditor>
{
    public ProductsViewModel(AppHost host)
        : base(host)
    {
        View.GroupDescriptions.Add(new PropertyGroupDescription(nameof(MasterRow.Group)));
        Start();
    }

    public override string Title => "Artikel";

    public override PageKind Kind => PageKind.Products;

    public override string NewText => "Neuer Artikel";

    protected override IEnumerable<Product> All => Data.Products.OrderBy(p => Category(p.Category)).ThenBy(p => p.ProductNo);

    /// <summary>The categories in the order of their first product number.</summary>
    private int Category(string category) => Data.Products.Where(p => p.Category == category).Min(p => p.ProductNo);

    protected override object Key(Product item) => item.ProductNo;

    protected override object KeyOf(ProductEditor editor) => int.Parse(editor.ProductNo);

    protected override Product? Find(object key) => Data.Product((int)key);

    protected override MasterRow Row(Product p, bool changed) =>
        new(p.ProductNo, p.ProductNo.ToString(), p.Name, p.Unit, Texts.Money(p.UnitPrice) + "  ·  " + p.VatRate + " %", p.Category, p.Active, changed);

    protected override ProductEditor CreateEditor(Product? p)
    {
        List<string> categories = Data.Products.Select(x => x.Category).Distinct().ToList(), units = Data.Products.Select(x => x.Unit).Distinct().ToList();
        return p == null
            ? new ProductEditor(new ProductDraft(Store.NextProductNo.ToString(), "", "", "Stück", "", "7", true, ""), true, categories, units)
            : new ProductEditor(ProductDraft.From(p), false, categories, units);
    }

    protected override FieldErrors Save(ProductEditor editor, Product? original) => Store.SaveProduct(editor.Draft, original);

    protected override void Delete(Product item) => Store.Delete(item);

    protected override FieldErrors SetActive(Product item, bool active) => Store.SaveProduct(ProductDraft.From(item) with { Active = active }, item);
}

// ---------------------------------------------------------------------- payment terms

public sealed partial class PaymentTermEditor : EditorViewModel
{
    private readonly PaymentTermDraft _saved;
    private readonly DateOnly _today;

    public PaymentTermEditor(PaymentTermDraft saved, bool isNew, DateOnly today)
    {
        _saved = saved;
        _today = today;
        IsNew = isNew;
        (Code, Description, NetDays, DiscountPercent, DiscountDays, _) = saved;
        Loaded();
    }

    [ObservableProperty]
    public partial string Code { get; set; }

    [ObservableProperty]
    public partial string Description { get; set; }

    [ObservableProperty]
    public partial string NetDays { get; set; }

    [ObservableProperty]
    public partial string DiscountPercent { get; set; }

    [ObservableProperty]
    public partial string DiscountDays { get; set; }

    public PaymentTermDraft Draft => new(Code, Description, NetDays, DiscountPercent, DiscountDays, _saved.Active);

    public override bool IsDirty => Draft != _saved;

    public override bool IsActive => _saved.Active;

    /// <summary>The text as it will stand on an invoice of 100 € dated today.</summary>
    public string Preview
    {
        get
        {
            if (!Texts.TryWhole(NetDays, out int net) || net is < 0 or > 365 || !Texts.TryDecimal(DiscountPercent, out decimal percent) || !Texts.TryWhole(DiscountDays, out int days)
                || days is < 0 or > 365)
                return "";
            var term = new PaymentTerm(Code, Description, net, percent, days, true);
            return Texts.Payment(Description, Calculation.DueDate(_today, term), Calculation.DiscountDate(_today, term), percent, 100m);
        }
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(Description) or nameof(NetDays) or nameof(DiscountPercent) or nameof(DiscountDays)) OnPropertyChanged(nameof(Preview));
    }
}

public sealed class PaymentTermsViewModel : MasterPageViewModel<PaymentTerm, PaymentTermEditor>
{
    public PaymentTermsViewModel(AppHost host)
        : base(host) => Start();

    public override string Title => "Zahlungsbedingungen";

    public override PageKind Kind => PageKind.PaymentTerms;

    public override string NewText => "Neue Zahlungsbedingung";

    protected override IEnumerable<PaymentTerm> All => Data.PaymentTerms;

    protected override object Key(PaymentTerm item) => item.Code;

    protected override object KeyOf(PaymentTermEditor editor) => editor.Code.Trim();

    protected override PaymentTerm? Find(object key) => Data.PaymentTerm((string)key);

    protected override MasterRow Row(PaymentTerm t, bool changed) => new(t.Code, t.Code, t.Description, t.NetDays + " Tage", "", null, t.Active, changed);

    protected override PaymentTermEditor CreateEditor(PaymentTerm? t) => new(
        t == null ? new PaymentTermDraft("", "", "14", "0", "0", true) : PaymentTermDraft.From(t), t == null, Host.Clock.Today());

    protected override FieldErrors Save(PaymentTermEditor editor, PaymentTerm? original) => Store.SavePaymentTerm(editor.Draft, original);

    protected override void Delete(PaymentTerm item) => Store.Delete(item);

    protected override FieldErrors SetActive(PaymentTerm item, bool active) => Store.SavePaymentTerm(PaymentTermDraft.From(item) with { Active = active }, item);
}
