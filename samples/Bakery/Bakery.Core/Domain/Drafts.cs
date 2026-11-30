using System.Text.RegularExpressions;

namespace Bakery;

/// <summary>Validation messages by field name; empty when the record can be saved (BK-R05).</summary>
public sealed class FieldErrors : Dictionary<string, string>
{
    public void Require(string field, string value, string message)
    {
        if (string.IsNullOrWhiteSpace(value)) this[field] = message;
    }
}

/// <summary>The texts of the customer editor.</summary>
public sealed record CustomerDraft(string CustomerNo, string Name, string Street, string PostalCode, string City, string Country,
    string Email, string Phone, string PaymentTerm, bool Active, string Note)
{
    public static CustomerDraft From(Customer c) =>
        new(c.CustomerNo.ToString(), c.Name, c.Street, c.PostalCode, c.City, c.Country, c.Email, c.Phone, c.PaymentTerm, c.Active, c.Note);

    /// <param name="original">The record being changed; null for a new one.</param>
    public FieldErrors Validate(BakeryData data, Customer? original, out Customer? customer)
    {
        var errors = new FieldErrors();
        Keys.Number(errors, nameof(CustomerNo), CustomerNo, original?.CustomerNo, n => data.Customer(n) != null, out int no);
        errors.Require(nameof(Name), Name, "Bitte einen Namen eingeben.");
        errors.Require(nameof(Street), Street, "Bitte eine Straße eingeben.");
        errors.Require(nameof(PostalCode), PostalCode, "Bitte eine Postleitzahl eingeben.");
        errors.Require(nameof(City), City, "Bitte einen Ort eingeben.");
        if (!Regex.IsMatch(Country.Trim(), "^[A-Z]{2}$")) errors[nameof(Country)] = "Bitte den Ländercode mit zwei Großbuchstaben eingeben, z. B. DE.";
        if (Email.Trim().Length > 0 && !Regex.IsMatch(Email.Trim(), @"^[^@\s]+@[^@\s]+$")) errors[nameof(Email)] = "Das ist keine E-Mail-Adresse.";
        PaymentTerm? term = data.PaymentTerm(PaymentTerm);
        if (term == null) errors[nameof(PaymentTerm)] = "Bitte eine Zahlungsbedingung wählen.";
        else if (!term.Active && original?.PaymentTerm != term.Code) errors[nameof(PaymentTerm)] = "Diese Zahlungsbedingung ist deaktiviert.";

        customer = errors.Count > 0 ? null
            : new Customer(no, Name.Trim(), Street.Trim(), PostalCode.Trim(), City.Trim(), Country.Trim(), Email.Trim(), Phone.Trim(), PaymentTerm, Active, Note.Trim())
            { Extra = original?.Extra ?? ExtraColumns.None };
        return errors;
    }
}

public sealed record ProductDraft(string ProductNo, string Name, string Category, string Unit, string UnitPrice, string VatRate,
    bool Active, string Description)
{
    public static ProductDraft From(Product p) =>
        new(p.ProductNo.ToString(), p.Name, p.Category, p.Unit, p.UnitPrice.ToString("0.00", Texts.German), p.VatRate.ToString(), p.Active, p.Description);

    public FieldErrors Validate(BakeryData data, Product? original, out Product? product)
    {
        var errors = new FieldErrors();
        Keys.Number(errors, nameof(ProductNo), ProductNo, original?.ProductNo, n => data.Product(n) != null, out int no);
        errors.Require(nameof(Name), Name, "Bitte eine Bezeichnung eingeben.");
        errors.Require(nameof(Category), Category, "Bitte eine Kategorie eingeben.");
        errors.Require(nameof(Unit), Unit, "Bitte eine Einheit eingeben.");
        string? priceError = Keys.Price(UnitPrice, out decimal price);
        if (priceError != null) errors[nameof(UnitPrice)] = priceError;
        if (!Texts.TryWhole(VatRate, out int rate) || !Calculation.VatRates.Contains(rate)) errors[nameof(VatRate)] = "Bitte einen Steuersatz wählen (7 % oder 19 %).";

        product = errors.Count > 0 ? null
            : new Product(no, Name.Trim(), Category.Trim(), Unit.Trim(), price, rate, Active, Description.Trim()) { Extra = original?.Extra ?? ExtraColumns.None };
        return errors;
    }
}

public sealed record PaymentTermDraft(string Code, string Description, string NetDays, string DiscountPercent, string DiscountDays, bool Active)
{
    public static PaymentTermDraft From(PaymentTerm t) =>
        new(t.Code, t.Description, t.NetDays.ToString(), t.DiscountPercent.ToString("0.##", Texts.German), t.DiscountDays.ToString(), t.Active);

    public FieldErrors Validate(BakeryData data, PaymentTerm? original, out PaymentTerm? term)
    {
        var errors = new FieldErrors();
        string code = Code.Trim();
        if (original != null && code != original.Code) errors[nameof(Code)] = "Der Schlüssel kann nicht geändert werden.";
        else if (original == null && !Regex.IsMatch(code, "^[A-Z0-9]{1,10}$")) errors[nameof(Code)] = "Bitte 1 bis 10 Großbuchstaben oder Ziffern eingeben.";
        else if (original == null && data.PaymentTerm(code) != null) errors[nameof(Code)] = "Dieser Schlüssel ist schon vergeben.";
        errors.Require(nameof(Description), Description, "Bitte den Text für die Rechnung eingeben.");
        if (!Texts.TryWhole(NetDays, out int net) || net is < 0 or > 365) errors[nameof(NetDays)] = "Bitte 0 bis 365 Tage eingeben.";
        if (!Texts.TryDecimal(DiscountPercent, out decimal percent) || percent is < 0 or >= 100 || percent != Calculation.Cents(percent))
            errors[nameof(DiscountPercent)] = "Bitte 0 bis 99,99 Prozent eingeben.";
        if (!Texts.TryWhole(DiscountDays, out int days) || days < 0) errors[nameof(DiscountDays)] = "Bitte 0 oder mehr Tage eingeben.";
        else if (!errors.ContainsKey(nameof(NetDays)) && days > net) errors[nameof(DiscountDays)] = "Die Skontofrist darf nicht länger als das Zahlungsziel sein.";

        term = errors.Count > 0 ? null
            : new PaymentTerm(code, Description.Trim(), net, percent, days, Active) { Extra = original?.Extra ?? ExtraColumns.None };
        return errors;
    }
}

/// <summary>One line of the order page as typed.</summary>
public sealed record OrderLineDraft(int ProductNo, string Name, string Unit, string Quantity, string UnitPrice, int VatRate, bool PriceOverridden)
{
    public ExtraColumns Extra { get; init; } = ExtraColumns.None;

    public static OrderLineDraft From(OrderLine l) =>
        new(l.ProductNo, l.Name, l.Unit, l.Quantity.ToString(), l.UnitPrice.ToString("0.00", Texts.German), l.VatRate, l.PriceOverridden) { Extra = l.Extra };

    public static OrderLineDraft New(Product p) => new(p.ProductNo, p.Name, p.Unit, "1", p.UnitPrice.ToString("0.00", Texts.German), p.VatRate, false);

    public string? QuantityError => Texts.TryWhole(Quantity, out int q) && q is >= 1 and <= 999 ? null : "Menge: 1 bis 999";

    public string? PriceError => Keys.Price(UnitPrice, out _);

    /// <summary>The line; null while quantity or price cannot be read.</summary>
    public OrderLine? ToLine(string orderNo, int lineNo) =>
        QuantityError == null && Keys.Price(UnitPrice, out decimal price) == null && Texts.TryWhole(Quantity, out int q)
            ? new OrderLine(orderNo, lineNo, ProductNo, Name, Unit, q, price, VatRate, PriceOverridden) { Extra = Extra }
            : null;
}

/// <summary>The order page's content. In the state Draft everything counts, later only delivery date and note (§5).</summary>
public sealed record OrderDraft(int? CustomerNo, DateOnly? OrderDate, DateOnly? DeliveryDate, string PaymentTerm, string Note, IReadOnlyList<OrderLineDraft> Lines)
{
    public static OrderDraft New(DateOnly today) => new(null, today, today, "", "", []);

    public static OrderDraft From(Order o) =>
        new(o.CustomerNo, o.OrderDate, o.DeliveryDate, o.PaymentTerm, o.Note, o.Lines.Select(OrderLineDraft.From).ToList());

    /// <param name="original">The order being changed; null for a new one.</param>
    public FieldErrors Validate(BakeryData data, Order? original)
    {
        var errors = new FieldErrors();
        Customer? customer = CustomerNo is { } no ? data.Customer(no) : null;
        if (customer == null) errors[nameof(CustomerNo)] = "Bitte einen Kunden wählen.";
        else if (!customer.Active && original?.CustomerNo != customer.CustomerNo) errors[nameof(CustomerNo)] = "Dieser Kunde ist deaktiviert.";
        PaymentTerm? term = data.PaymentTerm(PaymentTerm);
        if (term == null) errors[nameof(PaymentTerm)] = "Bitte eine Zahlungsbedingung wählen.";
        else if (!term.Active && original?.PaymentTerm != term.Code) errors[nameof(PaymentTerm)] = "Diese Zahlungsbedingung ist deaktiviert.";
        if (OrderDate == null) errors[nameof(OrderDate)] = "Bitte das Bestelldatum eingeben.";
        if (DeliveryDate == null) errors[nameof(DeliveryDate)] = "Bitte das Lieferdatum eingeben.";
        else if (OrderDate is { } ordered && DeliveryDate < ordered) errors[nameof(DeliveryDate)] = "Das Lieferdatum liegt vor dem Bestelldatum.";
        if (Lines.Any(l => l.QuantityError != null || l.PriceError != null)) errors[nameof(Lines)] = "Bitte Menge und Preis der Positionen prüfen.";
        foreach (OrderLineDraft line in Lines)
        {
            // BK-R04: an inactive product cannot be added; a line the order already has stays.
            bool known = original != null && original.Lines.Any(l => l.ProductNo == line.ProductNo);
            if (!known && data.Product(line.ProductNo) is not { Active: true }) errors[nameof(Lines)] = "Der Artikel " + line.ProductNo + " ist deaktiviert.";
        }
        return errors;
    }
}

internal static class Keys
{
    /// <summary>A customer or product number: entered once, positive, not used yet (BK-R03).</summary>
    public static void Number(FieldErrors errors, string field, string text, int? original, Func<int, bool> exists, out int number)
    {
        if (!Texts.TryWhole(text, out number) || number is < 1 or > 99999999) errors[field] = "Bitte eine Nummer eingeben.";
        else if (original != null && number != original) errors[field] = "Die Nummer kann nicht geändert werden.";
        else if (original == null && exists(number)) errors[field] = "Diese Nummer ist schon vergeben.";
    }

    public static string? Price(string text, out decimal price)
    {
        if (!Texts.TryDecimal(text, out price)) return "Bitte einen Preis eingeben, z. B. 2,50.";
        if (price < 0) return "Der Preis darf nicht negativ sein.";
        if (price > 99999.99m) return "Der Preis ist zu hoch.";
        return price == Calculation.Cents(price) ? null : "Bitte höchstens zwei Nachkommastellen eingeben.";
    }
}
