using System.Globalization;

namespace Bakery;

/// <summary>German number and date texts of the user interface and of the payment text.</summary>
public static class Texts
{
    public static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    public static string Money(decimal value) => value.ToString("#,##0.00", German) + " €";

    public static string Amount(decimal value) => value.ToString("#,##0.00", German);

    public static string Percent(decimal value) => value.ToString("0.##", German) + " %";

    public static string Date(DateOnly date) => date.ToString("dd.MM.yyyy", German);

    public static string StateName(OrderState state) => state switch
    {
        OrderState.Draft => "Entwurf",
        OrderState.Confirmed => "Bestätigt",
        OrderState.Ready => "Fertig",
        OrderState.Invoiced => "Berechnet",
        OrderState.Paid => "Bezahlt",
        _ => "Storniert",
    };

    /// <summary>A number in German notation without thousands separators ("2,20", also "2.20").</summary>
    public static bool TryDecimal(string text, out decimal value)
    {
        text = text.Trim();
        // One separator, either the German comma or the point of the files; "1.234,50" is refused instead of guessed.
        if (text.Count(c => c is ',' or '.') > 1)
        {
            value = 0;
            return false;
        }
        return decimal.TryParse(text.Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }

    public static bool TryWhole(string text, out int value) =>
        int.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);

    /// <summary>The payment and discount text of an invoice (§7.1), the report parameter <c>PaymentText</c>.</summary>
    public static string Payment(string termText, DateOnly dueDate, DateOnly? discountDate, decimal discountPercent, decimal gross)
    {
        string text = termText.TrimEnd('.', ' ') + ", fällig am " + Date(dueDate) + ".";
        if (discountDate is not { } until || discountPercent <= 0) return text;
        decimal discount = Calculation.Discount(gross, discountPercent);
        return text + "\nBei Zahlung bis " + Date(until) + " abzüglich " + Percent(discountPercent) + " Skonto (" + Money(discount) + "): " + Money(gross - discount) + ".";
    }

    public static string Payment(Invoice invoice) =>
        Payment(invoice.PaymentTermText, invoice.DueDate, invoice.DiscountDate, invoice.DiscountPercent, invoice.GrossTotal);
}
