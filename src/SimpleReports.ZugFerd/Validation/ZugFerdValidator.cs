using System;
using System.Collections.Generic;
using System.Globalization;
using SimpleReports.Diagnostics;

namespace SimpleReports.ZugFerd
{
    /// <summary>
    /// Pre-flight validator for <see cref="ZugFerdInvoice"/> covering EN 16931, Factur-X / ZUGFeRD profiles,
    /// XRechnung 3.0 CIUS rules, arithmetic consistency, and optional visual total cross-check (EI-Q13, AD48).
    /// </summary>
    public static class ZugFerdValidator
    {
        private static readonly string[] ValidTypeCodes = { "380", "381", "384", "389", "751", "875", "876", "877" };
        private static readonly string[] ValidTaxCategories = { "S", "Z", "E", "AE", "K", "G", "O" };
        private static readonly string[] ExemptionReasonRequiredCategories = { "E", "O", "AE", "K", "G" };

        /// <summary>Validates <paramref name="invoice"/> and returns all diagnostics deterministically.</summary>
        public static Diagnostic[] Validate(ZugFerdInvoice invoice)
        {
            return ValidateCore(invoice, null);
        }

        /// <summary>
        /// Validates <paramref name="invoice"/> and verifies that its computed <see cref="ZugFerdTotals.GrandTotalAmount"/>
        /// equals <paramref name="expectedGrandTotal"/> exactly (even a 0.01 mismatch reports <c>SR6071</c>).
        /// </summary>
        public static Diagnostic[] Validate(ZugFerdInvoice invoice, decimal expectedGrandTotal)
        {
            return ValidateCore(invoice, expectedGrandTotal);
        }

        private static Diagnostic[] ValidateCore(ZugFerdInvoice? invoice, decimal? expectedGrandTotal)
        {
            var bag = new DiagnosticBag();
            if (invoice == null)
            {
                bag.Error(DiagnosticCodes.InvoiceNull, "Invoice must not be null.", SourceLocation.None);
                return ToArray(bag);
            }

            ValidateHeader(invoice, bag);
            ValidateParties(invoice, bag);
            ValidateProfileSpecific(invoice, bag);
            ValidateLinesOrBasicWL(invoice, bag);
            ValidateDocumentAllowancesCharges(invoice, bag);
            ValidateNotes(invoice, bag);
            ValidatePaymentMeans(invoice, bag);
            ValidatePrecedingInvoice(invoice, bag);

            try
            {
                ZugFerdTotals totals = ZugFerdTotals.Calculate(invoice);
                if (expectedGrandTotal.HasValue && totals.GrandTotalAmount != expectedGrandTotal.Value)
                {
                    bag.Error(
                        DiagnosticCodes.GrandTotalMismatch,
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "Computed invoice grand total ({0:0.00}) does not match expected printed grand total ({1:0.00}).",
                            totals.GrandTotalAmount,
                            expectedGrandTotal.Value),
                        SourceLocation.None);
                }
            }
            catch (OverflowException)
            {
                bag.Error(
                    DiagnosticCodes.GrandTotalMismatch,
                    "Invoice monetary totals overflow decimal range.",
                    SourceLocation.None);
            }

            return ToArray(bag);
        }

        private static void ValidateHeader(ZugFerdInvoice invoice, DiagnosticBag bag)
        {
            if (string.IsNullOrWhiteSpace(invoice.InvoiceNumber))
            {
                bag.Error(DiagnosticCodes.MissingInvoiceNumber, "InvoiceNumber (BT-1) must not be empty.", SourceLocation.None);
            }

            if (invoice.IssueDate == default(DateTime) || invoice.IssueDate.Year < 1900 || invoice.IssueDate.Year > 9999)
            {
                bag.Error(DiagnosticCodes.InvalidIssueDate, "IssueDate (BT-2) must be a valid calendar date.", SourceLocation.None);
            }

            string typeCode = (invoice.TypeCode ?? string.Empty).Trim();
            if (!ContainsOrdinal(ValidTypeCodes, typeCode))
            {
                bag.Error(
                    DiagnosticCodes.InvalidInvoiceTypeCode,
                    "TypeCode (BT-3) '" + typeCode + "' is not a supported EN 16931 invoice type code (expected e.g. 380, 381, 389).",
                    SourceLocation.None);
            }

            string currency = (invoice.CurrencyCode ?? string.Empty).Trim();
            if (!IsAsciiUpperLetters(currency, 3))
            {
                bag.Error(
                    DiagnosticCodes.InvalidCurrencyCode,
                    "CurrencyCode (BT-5) '" + currency + "' must be a 3-letter ISO 4217 code (e.g. EUR).",
                    SourceLocation.None);
            }

            if (invoice.BillingPeriodStart.HasValue && invoice.BillingPeriodEnd.HasValue
                && invoice.BillingPeriodEnd.Value.Date < invoice.BillingPeriodStart.Value.Date)
            {
                bag.Error(
                    DiagnosticCodes.InvalidBillingPeriod,
                    "BillingPeriodEnd (BT-74) must not be earlier than BillingPeriodStart (BT-73).",
                    SourceLocation.None);
            }
        }

        private static void ValidateParties(ZugFerdInvoice invoice, DiagnosticBag bag)
        {
            if (invoice.Seller == null)
            {
                bag.Error(DiagnosticCodes.MissingSeller, "Seller (BG-4) must not be null.", SourceLocation.None);
            }
            else
            {
                ValidateParty(invoice.Seller, "Seller", bag);
                if (string.IsNullOrWhiteSpace(invoice.Seller.VatId) && string.IsNullOrWhiteSpace(invoice.Seller.TaxNumber))
                {
                    bag.Error(
                        DiagnosticCodes.MissingSellerTaxIdentifier,
                        "Seller must specify at least a VatId (BT-31) or TaxNumber (BT-32).",
                        SourceLocation.None);
                }
            }

            if (invoice.Buyer == null)
            {
                bag.Error(DiagnosticCodes.MissingBuyer, "Buyer (BG-7) must not be null.", SourceLocation.None);
            }
            else
            {
                ValidateParty(invoice.Buyer, "Buyer", bag);
            }
        }

        private static void ValidateParty(ZugFerdParty party, string role, DiagnosticBag bag)
        {
            if (string.IsNullOrWhiteSpace(party.Name))
            {
                bag.Error(DiagnosticCodes.MissingPartyName, role + ".Name must not be empty.", SourceLocation.None);
            }

            string country = (party.CountryCode ?? string.Empty).Trim();
            if (!IsAsciiUpperLetters(country, 2))
            {
                bag.Error(
                    DiagnosticCodes.InvalidCountryCode,
                    role + ".CountryCode '" + country + "' must be a 2-letter ISO 3166-1 alpha-2 code (e.g. DE).",
                    SourceLocation.None);
            }
        }

        private static void ValidateProfileSpecific(ZugFerdInvoice invoice, DiagnosticBag bag)
        {
            if (invoice.Profile != ZugFerdProfile.XRechnung)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(invoice.BuyerReference))
            {
                bag.Error(
                    DiagnosticCodes.MissingBuyerReference,
                    "XRechnung 3.0 requires a non-empty BuyerReference / Leitweg-ID (BT-10, BR-DE-15).",
                    SourceLocation.None);
            }

            if (invoice.Seller != null)
            {
                if (string.IsNullOrWhiteSpace(invoice.Seller.ContactName)
                    || string.IsNullOrWhiteSpace(invoice.Seller.ContactPhone)
                    || string.IsNullOrWhiteSpace(invoice.Seller.ContactEmail))
                {
                    bag.Error(
                        DiagnosticCodes.MissingSellerContact,
                        "XRechnung 3.0 requires Seller ContactName (BT-41), ContactPhone (BT-42), and ContactEmail (BT-43).",
                        SourceLocation.None);
                }

                if (string.IsNullOrWhiteSpace(invoice.Seller.ElectronicAddress)
                    || string.IsNullOrWhiteSpace(invoice.Seller.ElectronicAddressScheme))
                {
                    bag.Error(
                        DiagnosticCodes.MissingElectronicAddress,
                        "XRechnung 3.0 requires Seller ElectronicAddress and ElectronicAddressScheme (BT-34).",
                        SourceLocation.None);
                }
            }

            if (invoice.Buyer != null)
            {
                if (string.IsNullOrWhiteSpace(invoice.Buyer.ElectronicAddress)
                    || string.IsNullOrWhiteSpace(invoice.Buyer.ElectronicAddressScheme))
                {
                    bag.Error(
                        DiagnosticCodes.MissingElectronicAddress,
                        "XRechnung 3.0 requires Buyer ElectronicAddress and ElectronicAddressScheme (BT-49).",
                        SourceLocation.None);
                }
            }

            bool hasPaymentMeans = invoice.PaymentMeans != null && !string.IsNullOrWhiteSpace(invoice.PaymentMeans.TypeCode);
            bool hasPaymentTerms = invoice.PaymentTerms != null
                && (!string.IsNullOrWhiteSpace(invoice.PaymentTerms.Description) || invoice.PaymentTerms.DueDate.HasValue);
            if (!hasPaymentMeans && !hasPaymentTerms)
            {
                bag.Error(
                    DiagnosticCodes.MissingPaymentInstructions,
                    "XRechnung 3.0 requires PaymentMeans (BG-16) or PaymentTerms (BT-20 / BT-9).",
                    SourceLocation.None);
            }
        }

        private static void ValidateLinesOrBasicWL(ZugFerdInvoice invoice, DiagnosticBag bag)
        {
            ZugFerdLine[] lines = invoice.Lines ?? Array.Empty<ZugFerdLine>();

            if (invoice.Profile == ZugFerdProfile.BasicWL)
            {
                if (lines.Length > 0)
                {
                    bag.Error(
                        DiagnosticCodes.LinesNotAllowedInProfile,
                        "Profile BasicWL does not allow invoice line items; use Basic, En16931, or XRechnung.",
                        SourceLocation.None);
                }

                ZugFerdTaxBreakdown[] breakdown = invoice.TaxBreakdown ?? Array.Empty<ZugFerdTaxBreakdown>();
                if (breakdown.Length == 0)
                {
                    bag.Error(
                        DiagnosticCodes.NoInvoiceLines,
                        "Profile BasicWL requires at least one TaxBreakdown entry (BG-23).",
                        SourceLocation.None);
                }
                else
                {
                    for (int i = 0; i < breakdown.Length; i++)
                    {
                        ZugFerdTaxBreakdown entry = breakdown[i];
                        string prefix = "TaxBreakdown[" + i.ToString(CultureInfo.InvariantCulture) + "]";
                        if (entry == null)
                        {
                            bag.Error(DiagnosticCodes.InvalidTaxCategory, prefix + " must not be null.", SourceLocation.None);
                            continue;
                        }
                        ValidateTax(prefix, entry.TaxCategoryCode, entry.TaxRatePercent, entry.TaxExemptionReason, entry.TaxExemptionReasonCode, bag);
                    }
                }
                return;
            }

            if (lines.Length == 0)
            {
                bag.Error(
                    DiagnosticCodes.NoInvoiceLines,
                    "Invoice must contain at least one line item (BG-25).",
                    SourceLocation.None);
                return;
            }

            var seenLineIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < lines.Length; i++)
            {
                ZugFerdLine line = lines[i];
                string prefix = "Lines[" + i.ToString(CultureInfo.InvariantCulture) + "]";
                if (line == null)
                {
                    bag.Error(DiagnosticCodes.MissingLineId, prefix + " must not be null.", SourceLocation.None);
                    continue;
                }

                string lineId = (line.LineId ?? string.Empty).Trim();
                if (lineId.Length == 0)
                {
                    bag.Error(DiagnosticCodes.MissingLineId, prefix + ".LineId (BT-126) must not be empty.", SourceLocation.None);
                }
                else if (!seenLineIds.Add(lineId))
                {
                    bag.Error(DiagnosticCodes.MissingLineId, prefix + ".LineId '" + lineId + "' is duplicated.", SourceLocation.None);
                }

                if (string.IsNullOrWhiteSpace(line.ItemName))
                {
                    bag.Error(DiagnosticCodes.MissingItemName, prefix + ".ItemName (BT-153) must not be empty.", SourceLocation.None);
                }

                if (string.IsNullOrWhiteSpace(line.UnitCode))
                {
                    bag.Error(DiagnosticCodes.MissingUnitCode, prefix + ".UnitCode (BT-130) must not be empty.", SourceLocation.None);
                }

                if (line.NetUnitPrice < 0m)
                {
                    bag.Error(
                        DiagnosticCodes.InvalidNetUnitPrice,
                        prefix + ".NetUnitPrice (BT-146) must not be negative; use a negative Quantity for credit lines.",
                        SourceLocation.None);
                }

                ValidateTax(prefix, line.TaxCategoryCode, line.TaxRatePercent, line.TaxExemptionReason, line.TaxExemptionReasonCode, bag);

                ZugFerdAllowanceCharge[] lineACs = line.AllowancesCharges ?? Array.Empty<ZugFerdAllowanceCharge>();
                for (int j = 0; j < lineACs.Length; j++)
                {
                    ValidateAllowanceCharge(prefix + ".AllowancesCharges[" + j.ToString(CultureInfo.InvariantCulture) + "]", lineACs[j], isDocumentLevel: false, bag);
                }

                if (line.LineNetAmount.HasValue)
                {
                    try
                    {
                        decimal expected = ZugFerdTotals.CalculateLineNetAmount(line);
                        decimal actual = ZugFerdTotals.RoundMoney(line.LineNetAmount.Value);
                        if (actual != expected)
                        {
                            bag.Error(
                                DiagnosticCodes.LineNetAmountMismatch,
                                string.Format(
                                    CultureInfo.InvariantCulture,
                                    "{0}.LineNetAmount ({1:0.00}) does not match calculated net amount ({2:0.00}).",
                                    prefix,
                                    actual,
                                    expected),
                                SourceLocation.None);
                        }
                    }
                    catch (OverflowException)
                    {
                        bag.Error(
                            DiagnosticCodes.LineNetAmountMismatch,
                            prefix + " monetary calculation overflows decimal range.",
                            SourceLocation.None);
                    }
                }
            }
        }

        private static void ValidateDocumentAllowancesCharges(ZugFerdInvoice invoice, DiagnosticBag bag)
        {
            ZugFerdAllowanceCharge[] items = invoice.AllowancesCharges ?? Array.Empty<ZugFerdAllowanceCharge>();
            for (int i = 0; i < items.Length; i++)
            {
                ValidateAllowanceCharge("AllowancesCharges[" + i.ToString(CultureInfo.InvariantCulture) + "]", items[i], isDocumentLevel: true, bag);
            }
        }

        private static void ValidateAllowanceCharge(string prefix, ZugFerdAllowanceCharge? ac, bool isDocumentLevel, DiagnosticBag bag)
        {
            if (ac == null)
            {
                bag.Error(DiagnosticCodes.InvalidAllowanceCharge, prefix + " must not be null.", SourceLocation.None);
                return;
            }

            if (ac.Amount < 0m)
            {
                bag.Error(DiagnosticCodes.InvalidAllowanceCharge, prefix + ".Amount must not be negative (use IsCharge to distinguish allowance vs. charge).", SourceLocation.None);
            }

            if (string.IsNullOrWhiteSpace(ac.Reason) && string.IsNullOrWhiteSpace(ac.ReasonCode))
            {
                bag.Error(DiagnosticCodes.InvalidAllowanceCharge, prefix + " must specify Reason or ReasonCode.", SourceLocation.None);
            }

            if (isDocumentLevel)
            {
                ValidateTax(prefix, ac.TaxCategoryCode, ac.TaxRatePercent, ac.TaxExemptionReason, ac.TaxExemptionReasonCode, bag);
            }
        }

        private static void ValidateTax(
            string prefix,
            string? rawCategory,
            decimal rate,
            string? exemptionReason,
            string? exemptionReasonCode,
            DiagnosticBag bag)
        {
            string category = ZugFerdTotals.NormalizeCode(rawCategory);
            if (!ContainsOrdinal(ValidTaxCategories, category))
            {
                bag.Error(
                    DiagnosticCodes.InvalidTaxCategory,
                    prefix + ".TaxCategoryCode '" + category + "' is not valid (expected S, Z, E, AE, K, G, or O).",
                    SourceLocation.None);
                return;
            }

            if (category == "S")
            {
                if (rate <= 0m)
                {
                    bag.Error(
                        DiagnosticCodes.InvalidTaxRate,
                        prefix + ".TaxRatePercent must be greater than 0 for standard VAT category 'S'.",
                        SourceLocation.None);
                }
            }
            else
            {
                if (rate != 0m)
                {
                    bag.Error(
                        DiagnosticCodes.InvalidTaxRate,
                        prefix + ".TaxRatePercent must be 0 for VAT category '" + category + "'.",
                        SourceLocation.None);
                }
            }

            if (ContainsOrdinal(ExemptionReasonRequiredCategories, category)
                && string.IsNullOrWhiteSpace(exemptionReason)
                && string.IsNullOrWhiteSpace(exemptionReasonCode))
            {
                bag.Error(
                    DiagnosticCodes.MissingTaxExemptionReason,
                    prefix + " with VAT category '" + category + "' requires TaxExemptionReason (BT-120) or TaxExemptionReasonCode (BT-121).",
                    SourceLocation.None);
            }
        }

        private static void ValidateNotes(ZugFerdInvoice invoice, DiagnosticBag bag)
        {
            ZugFerdNote[] notes = invoice.Notes ?? Array.Empty<ZugFerdNote>();
            for (int i = 0; i < notes.Length; i++)
            {
                ZugFerdNote note = notes[i];
                if (note == null || string.IsNullOrWhiteSpace(note.Content))
                {
                    bag.Error(
                        DiagnosticCodes.InvalidNote,
                        "Notes[" + i.ToString(CultureInfo.InvariantCulture) + "].Content (BT-22) must not be empty.",
                        SourceLocation.None);
                }
            }
        }

        private static void ValidatePaymentMeans(ZugFerdInvoice invoice, DiagnosticBag bag)
        {
            ZugFerdPaymentMeans? pm = invoice.PaymentMeans;
            if (pm == null) return;

            string typeCode = (pm.TypeCode ?? string.Empty).Trim();
            if (typeCode.Length == 0)
            {
                bag.Error(DiagnosticCodes.InvalidPaymentMeansTypeCode, "PaymentMeans.TypeCode (BT-81) must not be empty.", SourceLocation.None);
                return;
            }

            if ((typeCode == "58" || typeCode == "59") && string.IsNullOrWhiteSpace(pm.Iban))
            {
                bag.Error(
                    DiagnosticCodes.MissingPaymentIban,
                    "PaymentMeans.Iban is required for SEPA payment type code '" + typeCode + "'.",
                    SourceLocation.None);
            }

            if (typeCode == "59"
                && (string.IsNullOrWhiteSpace(pm.CreditorReferenceId) || string.IsNullOrWhiteSpace(pm.MandateReference)))
            {
                bag.Error(
                    DiagnosticCodes.MissingDirectDebitMandate,
                    "PaymentMeans with SEPA direct debit (59) requires both CreditorReferenceId (BT-90) and MandateReference (BT-89).",
                    SourceLocation.None);
            }
        }

        private static void ValidatePrecedingInvoice(ZugFerdInvoice invoice, DiagnosticBag bag)
        {
            if (invoice.PrecedingInvoice != null && string.IsNullOrWhiteSpace(invoice.PrecedingInvoice.InvoiceNumber))
            {
                bag.Error(
                    DiagnosticCodes.InvalidPrecedingInvoice,
                    "PrecedingInvoice.InvoiceNumber (BT-25) must not be empty.",
                    SourceLocation.None);
            }
        }

        private static bool ContainsOrdinal(string[] list, string value)
        {
            for (int i = 0; i < list.Length; i++)
            {
                if (string.Equals(list[i], value, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private static bool IsAsciiUpperLetters(string value, int exactLength)
        {
            if (value.Length != exactLength) return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c < 'A' || c > 'Z') return false;
            }
            return true;
        }

        private static Diagnostic[] ToArray(DiagnosticBag bag)
        {
            var arr = new Diagnostic[bag.Items.Count];
            for (int i = 0; i < bag.Items.Count; i++) arr[i] = bag.Items[i];
            return arr;
        }
    }
}
