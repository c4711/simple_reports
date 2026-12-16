using System.Globalization;
using SimpleReports.Pdf;
using SimpleReports.ZugFerd;

namespace Bakery;

/// <summary>
/// Maps a Bakery <see cref="Invoice"/> (with its <see cref="CompanyInfo"/> and <see cref="Order"/> lines)
/// to a ZUGFeRD / Factur-X EN 16931 <see cref="ZugFerdInvoice"/> (EI-P4).
/// </summary>
public static class ZugFerdExport
{
    public static ZugFerdInvoice ToZugFerdInvoice(BakeryData data, Invoice invoice)
    {
        Order order = data.Order(invoice.OrderNo)
            ?? throw new InvalidOperationException("Order " + invoice.OrderNo + " not found for invoice " + invoice.InvoiceNo + ".");

        CompanyInfo company = data.Company;
        var seller = new ZugFerdParty
        {
            Name = company.Name,
            Street = company.Street,
            PostalCode = company.PostalCode,
            City = company.City,
            CountryCode = "DE",
            VatId = string.IsNullOrWhiteSpace(company.VatId) ? null : company.VatId.Trim(),
            TaxNumber = string.IsNullOrWhiteSpace(company.TaxNumber) ? null : company.TaxNumber.Trim(),
        };

        string buyerCountry = string.IsNullOrWhiteSpace(invoice.Country) ? "DE" : invoice.Country.Trim().ToUpperInvariant();
        var buyer = new ZugFerdParty
        {
            Name = invoice.Name,
            Street = invoice.Street,
            PostalCode = invoice.PostalCode,
            City = invoice.City,
            CountryCode = buyerCountry,
        };

        var lines = new ZugFerdLine[order.Lines.Count];
        for (int i = 0; i < order.Lines.Count; i++)
        {
            OrderLine line = order.Lines[i];
            lines[i] = new ZugFerdLine
            {
                LineId = line.LineNo.ToString(CultureInfo.InvariantCulture),
                ItemName = line.Name,
                SellerItemId = line.ProductNo.ToString(CultureInfo.InvariantCulture),
                Quantity = line.Quantity,
                UnitCode = MapUnitCode(line.Unit),
                NetUnitPrice = line.UnitPrice,
                LineNetAmount = line.Amount,
                TaxCategoryCode = line.VatRate > 0 ? "S" : "Z",
                TaxRatePercent = line.VatRate,
            };
        }

        string iban = company.Iban.Replace(" ", "").Trim();
        string bic = company.Bic.Replace(" ", "").Trim();
        ZugFerdPaymentMeans? paymentMeans = iban.Length > 0
            ? new ZugFerdPaymentMeans
            {
                TypeCode = "58",
                Iban = iban,
                Bic = bic.Length > 0 ? bic : null,
                AccountName = company.Name,
                PaymentReference = invoice.InvoiceNo,
            }
            : null;

        return new ZugFerdInvoice
        {
            InvoiceNumber = invoice.InvoiceNo,
            IssueDate = invoice.InvoiceDate.ToDateTime(TimeOnly.MinValue),
            TypeCode = "380",
            CurrencyCode = "EUR",
            Profile = ZugFerdProfile.En16931,
            Seller = seller,
            Buyer = buyer,
            DeliveryDate = invoice.DeliveryDate.ToDateTime(TimeOnly.MinValue),
            PaymentMeans = paymentMeans,
            PaymentTerms = new ZugFerdPaymentTerms
            {
                Description = Texts.Payment(invoice),
                DueDate = invoice.DueDate.ToDateTime(TimeOnly.MinValue),
            },
            Lines = lines,
        };
    }

    public static PdfOptions ToPdfOptions(BakeryData data, Invoice invoice)
    {
        ZugFerdInvoice zugFerd = ToZugFerdInvoice(data, invoice);
        return ZugFerdWriter.ToPdfOptions(zugFerd, invoice.GrossTotal);
    }

    private static string MapUnitCode(string unit) => unit.Trim().ToLowerInvariant() switch
    {
        "stück" or "stk" or "stk." => "H87",
        "box" => "XBX",
        "packung" or "pkg" => "XPK",
        "kg" => "KGM",
        "g" => "GRM",
        "l" or "liter" => "LTR",
        _ => "C62",
    };
}
