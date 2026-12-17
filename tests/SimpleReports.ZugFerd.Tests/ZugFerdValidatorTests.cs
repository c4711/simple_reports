using System;
using System.Linq;
using SimpleReports.Diagnostics;
using Xunit;

namespace SimpleReports.ZugFerd.Tests
{
    /// <summary>Unit tests covering all SR6001–SR6071 validation diagnostics and throwing / Try* contracts.</summary>
    public sealed class ZugFerdValidatorTests
    {
        [Fact]
        public void NullInvoiceReturnsSR6001()
        {
            Diagnostic[] diags = ZugFerdValidator.Validate(null!);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.InvoiceNull);

            ReportException ex = Assert.Throws<ReportException>(() => ZugFerdWriter.WriteXml(null!));
            Assert.Contains(ex.Diagnostics, d => d.Code == DiagnosticCodes.InvoiceNull);

            ZugFerdXmlResult res = ZugFerdWriter.TryWriteXml(null!);
            Assert.False(res.Succeeded);
            Assert.Empty(res.XmlBytes);
            Assert.Contains(res.Diagnostics, d => d.Code == DiagnosticCodes.InvoiceNull);
        }

        [Fact]
        public void HeaderErrorsAreAllCollectedDeterministically()
        {
            ZugFerdInvoice inv = ZugFerdTestFixtures.StandardB2B();
            inv.InvoiceNumber = " ";
            inv.IssueDate = default(DateTime);
            inv.TypeCode = "999";
            inv.CurrencyCode = "EURO";
            inv.BillingPeriodStart = new DateTime(2026, 12, 20);
            inv.BillingPeriodEnd = new DateTime(2026, 12, 10);

            Diagnostic[] diags = ZugFerdValidator.Validate(inv);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.MissingInvoiceNumber);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.InvalidIssueDate);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.InvalidInvoiceTypeCode);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.InvalidCurrencyCode);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.InvalidBillingPeriod);
        }

        [Fact]
        public void PartyErrorsReturnSR6006ThroughSR6010()
        {
            ZugFerdInvoice missing = ZugFerdTestFixtures.StandardB2B();
            missing.Seller = null;
            missing.Buyer = null;
            Diagnostic[] d1 = ZugFerdValidator.Validate(missing);
            Assert.Contains(d1, d => d.Code == DiagnosticCodes.MissingSeller);
            Assert.Contains(d1, d => d.Code == DiagnosticCodes.MissingBuyer);

            ZugFerdInvoice bad = ZugFerdTestFixtures.StandardB2B();
            bad.Seller!.Name = "";
            bad.Seller.CountryCode = "DEU";
            bad.Seller.VatId = null;
            bad.Seller.TaxNumber = null;
            Diagnostic[] d2 = ZugFerdValidator.Validate(bad);
            Assert.Contains(d2, d => d.Code == DiagnosticCodes.MissingPartyName);
            Assert.Contains(d2, d => d.Code == DiagnosticCodes.InvalidCountryCode);
            Assert.Contains(d2, d => d.Code == DiagnosticCodes.MissingSellerTaxIdentifier);
        }

        [Fact]
        public void XRechnungCiusViolationsReturnSR6020ThroughSR6023()
        {
            ZugFerdInvoice inv = ZugFerdTestFixtures.StandardB2B();
            inv.Profile = ZugFerdProfile.XRechnung;
            inv.BuyerReference = null;
            inv.Seller!.ContactName = null;
            inv.Seller.ElectronicAddress = null;
            inv.Buyer!.ElectronicAddress = null;
            inv.PaymentMeans = null;
            inv.PaymentTerms = null;

            Diagnostic[] diags = ZugFerdValidator.Validate(inv);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.MissingBuyerReference);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.MissingSellerContact);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.MissingElectronicAddress);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.MissingPaymentInstructions);
        }

        [Fact]
        public void BasicWLWithLinesReturnsSR6024()
        {
            ZugFerdInvoice inv = ZugFerdTestFixtures.StandardB2B();
            inv.Profile = ZugFerdProfile.BasicWL;
            Diagnostic[] diags = ZugFerdValidator.Validate(inv);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.LinesNotAllowedInProfile);
        }

        [Fact]
        public void LineItemAndTaxErrorsReturnSR6030ThroughSR6039()
        {
            ZugFerdInvoice empty = ZugFerdTestFixtures.StandardB2B();
            empty.Lines = Array.Empty<ZugFerdLine>();
            Assert.Contains(ZugFerdValidator.Validate(empty), d => d.Code == DiagnosticCodes.NoInvoiceLines);

            ZugFerdInvoice bad = ZugFerdTestFixtures.StandardB2B();
            bad.Lines = new[]
            {
                new ZugFerdLine
                {
                    LineId = "",
                    ItemName = "",
                    UnitCode = "",
                    Quantity = 1m,
                    NetUnitPrice = -5m,
                    TaxCategoryCode = "X",
                    TaxRatePercent = 19m,
                },
                new ZugFerdLine
                {
                    LineId = "2",
                    ItemName = "Standard zero rate",
                    UnitCode = "C62",
                    Quantity = 1m,
                    NetUnitPrice = 10m,
                    TaxCategoryCode = "S",
                    TaxRatePercent = 0m,
                },
                new ZugFerdLine
                {
                    LineId = "2", // duplicate LineId
                    ItemName = "Exempt without reason",
                    UnitCode = "C62",
                    Quantity = 1m,
                    NetUnitPrice = 10m,
                    TaxCategoryCode = "E",
                    TaxRatePercent = 0m,
                },
            };
            bad.AllowancesCharges = new[]
            {
                new ZugFerdAllowanceCharge { IsCharge = false, Amount = -1m, Reason = "", TaxCategoryCode = "S", TaxRatePercent = 19m },
            };
            bad.Notes = new[] { new ZugFerdNote { Content = "   " } };

            Diagnostic[] diags = ZugFerdValidator.Validate(bad);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.MissingLineId);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.MissingItemName);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.MissingUnitCode);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.InvalidNetUnitPrice);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.InvalidTaxCategory);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.InvalidTaxRate);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.MissingTaxExemptionReason);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.InvalidAllowanceCharge);
            Assert.Contains(diags, d => d.Code == DiagnosticCodes.InvalidNote);
        }

        [Fact]
        public void PaymentMeansAndPrecedingInvoiceErrorsReturnSR6050ThroughSR6053()
        {
            ZugFerdInvoice badPmType = ZugFerdTestFixtures.StandardB2B();
            badPmType.PaymentMeans = new ZugFerdPaymentMeans { TypeCode = "" };
            badPmType.PrecedingInvoice = new ZugFerdPrecedingInvoice { InvoiceNumber = "" };
            Diagnostic[] d1 = ZugFerdValidator.Validate(badPmType);
            Assert.Contains(d1, d => d.Code == DiagnosticCodes.InvalidPaymentMeansTypeCode);
            Assert.Contains(d1, d => d.Code == DiagnosticCodes.InvalidPrecedingInvoice);

            ZugFerdInvoice badDirectDebit = ZugFerdTestFixtures.StandardB2B();
            badDirectDebit.PaymentMeans = new ZugFerdPaymentMeans { TypeCode = "59" };
            Diagnostic[] d2 = ZugFerdValidator.Validate(badDirectDebit);
            Assert.Contains(d2, d => d.Code == DiagnosticCodes.MissingPaymentIban);
            Assert.Contains(d2, d => d.Code == DiagnosticCodes.MissingDirectDebitMandate);
        }

        [Fact]
        public void ArithmeticMismatchByOneCentReturnsSR6070AndSR6071()
        {
            ZugFerdInvoice badLine = ZugFerdTestFixtures.StandardB2B();
            badLine.Lines[0].LineNetAmount = 1000.01m; // actual is 8 * 125 = 1000.00
            Assert.Contains(ZugFerdValidator.Validate(badLine), d => d.Code == DiagnosticCodes.LineNetAmountMismatch);

            ZugFerdInvoice ok = ZugFerdTestFixtures.StandardB2B(); // GrandTotal = 1190.00
            Diagnostic[] mismatch = ZugFerdValidator.Validate(ok, 1190.01m);
            Assert.Contains(mismatch, d => d.Code == DiagnosticCodes.GrandTotalMismatch);

            ZugFerdPdfOptionsResult tryPdf = ZugFerdWriter.TryToPdfOptions(ok, 1190.01m);
            Assert.False(tryPdf.Succeeded);
            Assert.Null(tryPdf.PdfOptions);
            Assert.Contains(tryPdf.Diagnostics, d => d.Code == DiagnosticCodes.GrandTotalMismatch);
        }

        [Fact]
        public void ExtremeDecimalOverflowAndControlCharactersDoNotThrowUnhandledExceptions()
        {
            ZugFerdInvoice overflow = ZugFerdTestFixtures.StandardB2B();
            overflow.Lines[0].Quantity = decimal.MaxValue;
            overflow.Lines[0].NetUnitPrice = decimal.MaxValue;
            ZugFerdXmlResult overflowRes = ZugFerdWriter.TryWriteXml(overflow);
            Assert.False(overflowRes.Succeeded);
            Assert.Contains(overflowRes.Diagnostics, d => d.Code == DiagnosticCodes.GrandTotalMismatch);

            ZugFerdInvoice ctrl = ZugFerdTestFixtures.StandardB2B();
            ctrl.Lines[0].ItemName = "Widget\u001FWith\u0000Control\u0007Chars";
            ZugFerdXmlResult ctrlRes = ZugFerdWriter.TryWriteXml(ctrl);
            Assert.True(ctrlRes.Succeeded);
            string xml = System.Text.Encoding.UTF8.GetString(ctrlRes.XmlBytes);
            Assert.Contains("WidgetWithControlChars", xml);
        }
    }
}
