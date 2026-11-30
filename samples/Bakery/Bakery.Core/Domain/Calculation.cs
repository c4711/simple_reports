namespace Bakery;

/// <summary>The VAT of one rate: net sum and tax.</summary>
public sealed record VatAmount(int Rate, decimal Net, decimal Vat);

public sealed record Totals(IReadOnlyList<VatAmount> Rates, decimal Net, decimal Vat, decimal Gross)
{
    public static readonly Totals Zero = new([], 0m, 0m, 0m);
}

/// <summary>The calculation rules of §7.3: decimal, commercial rounding, VAT rounded once per rate.</summary>
public static class Calculation
{
    /// <summary>The configured VAT rates (BK-R05). The reports have a line for each.</summary>
    public static readonly IReadOnlyList<int> VatRates = [7, 19];

    public static decimal Cents(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static decimal LineAmount(int quantity, decimal unitPrice) => Cents(quantity * unitPrice);

    public static Totals Totals(IEnumerable<OrderLine> lines)
    {
        List<VatAmount> rates = lines.GroupBy(l => l.VatRate).OrderBy(g => g.Key)
            .Select(g =>
            {
                decimal net = g.Sum(l => l.Amount);
                return new VatAmount(g.Key, net, Cents(net * g.Key / 100m));
            }).ToList();
        decimal netSum = rates.Sum(r => r.Net), vatSum = rates.Sum(r => r.Vat);
        return new Totals(rates, netSum, vatSum, netSum + vatSum);
    }

    public static DateOnly DueDate(DateOnly invoiceDate, PaymentTerm term) => invoiceDate.AddDays(term.NetDays);

    /// <summary>The last day of the discount; null for a term without discount.</summary>
    public static DateOnly? DiscountDate(DateOnly invoiceDate, PaymentTerm term) =>
        term.DiscountPercent > 0 ? invoiceDate.AddDays(term.DiscountDays) : null;

    public static decimal Discount(decimal gross, decimal percent) => Cents(gross * percent / 100m);
}
