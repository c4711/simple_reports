using System;
using System.Diagnostics;
using System.Text;
using SimpleReports.ZugFerd;

namespace SimpleReports.Fuzz
{
    /// <summary>
    /// Fuzzer for WP29 <see cref="ZugFerdValidator"/> and <see cref="ZugFerdWriter"/> (<c>TryWriteXml</c> / <c>TryToPdfOptions</c>).
    /// Contract: arbitrary invoice object graphs (nulls, extreme decimals, control chars, invalid codes, all profiles)
    /// must only succeed or return <c>SR6xxx</c> diagnostics; never throw an unhandled exception.
    /// </summary>
    internal static class ZugFerdFuzzer
    {
        private static readonly string?[] Strings =
        {
            null, "", "   ", "RE-2026-1", "DE", "EUR", "380", "381", "999", "S", "Z", "E", "AE", "K", "G", "O", "X",
            "58", "59", "30", "DE89370400440532013000", "C62", "HUR", "VATEX-EU-O",
            "Text with <xml> & \"quotes\" 'apos' ]]> \n newline",
            "Control\x00char", "Bell\x07Tab\tCR\rLF\n", "\x1Funitsep", "Ümläute € ß",
            "LoneHigh\uD800End", "LoneLow\uDC00End", "ValidPair\uD83D\uDE00Ok",
        };

        private static readonly decimal[] Decimals =
        {
            0m, 1m, -1m, 0.00001m, 0.005m, 0.01m, 19m, 7m, 100.125m, 999999.99m, -999999.99m,
            1_000_000_000_000m, -1_000_000_000_000m,
            decimal.MaxValue / 2m, decimal.MinValue / 2m,
            decimal.MaxValue, decimal.MinValue,
        };

        private static readonly DateTime[] Dates =
        {
            default(DateTime),
            DateTime.MinValue,
            DateTime.MaxValue,
            new DateTime(1899, 12, 31),
            new DateTime(2026, 12, 16),
            new DateTime(2026, 12, 31),
        };

        public static long Run(TimeSpan duration, ulong seed, out string? failure)
        {
            var rng = new SplitMix64(seed);
            var sw = Stopwatch.StartNew();
            long iterations = 0;

            while (sw.Elapsed < duration)
            {
                iterations++;
                ZugFerdInvoice? inv = rng.NextBool(5) ? null : GenerateInvoice(ref rng);
                bool withExpectedTotal = rng.NextBool(30);
                decimal expectedTotal = rng.Pick(Decimals);

                try
                {
                    ZugFerdXmlResult xml = withExpectedTotal
                        ? ZugFerdWriter.TryWriteXml(inv!, expectedTotal)
                        : ZugFerdWriter.TryWriteXml(inv!);

                    if (xml.Succeeded && rng.NextBool(50))
                    {
                        ZugFerdWriter.TryToPdfOptions(inv!);
                    }
                }
                catch (Exception ex)
                {
                    string summary = Describe(inv, withExpectedTotal, expectedTotal);
                    string path = FuzzSupport.WriteCrashArtifact("zugferd", seed, iterations, summary, ex);
                    failure = $"ZugFerdFuzzer crashed at iteration {iterations} (seed=0x{seed:X16}): {ex.GetType().Name}: {ex.Message}. Saved to {path}";
                    return iterations;
                }
            }

            failure = null;
            return iterations;
        }

        private static ZugFerdInvoice GenerateInvoice(ref SplitMix64 rng)
        {
            int lineCount = rng.NextInt(0, 5);
            var lines = new ZugFerdLine[lineCount];
            for (int i = 0; i < lineCount; i++)
            {
                if (rng.NextBool(10)) { lines[i] = null!; continue; }
                lines[i] = new ZugFerdLine
                {
                    LineId = rng.NextBool(75) ? (i + 1).ToString() : (rng.Pick(Strings) ?? ""),
                    ItemName = rng.Pick(Strings) ?? "",
                    Description = rng.Pick(Strings),
                    SellerItemId = rng.Pick(Strings),
                    Quantity = rng.Pick(Decimals),
                    UnitCode = rng.NextBool(75) ? "C62" : (rng.Pick(Strings) ?? ""),
                    NetUnitPrice = rng.Pick(Decimals),
                    LineNetAmount = rng.NextBool(40) ? rng.Pick(Decimals) : (decimal?)null,
                    TaxCategoryCode = rng.NextBool(75) ? rng.Pick(new[] { "S", "Z", "E", "O", "AE", "K", "G" }) : (rng.Pick(Strings) ?? ""),
                    TaxRatePercent = rng.Pick(Decimals),
                    TaxExemptionReason = rng.Pick(Strings),
                    TaxExemptionReasonCode = rng.Pick(Strings),
                    AllowancesCharges = GenerateAllowancesCharges(ref rng, rng.NextInt(0, 3)),
                };
            }

            return new ZugFerdInvoice
            {
                InvoiceNumber = rng.NextBool(75) ? "RE-2026-0001" : (rng.Pick(Strings) ?? ""),
                IssueDate = rng.NextBool(75) ? new DateTime(2026, 12, 16) : rng.Pick(Dates),
                TypeCode = rng.NextBool(75) ? rng.Pick(new[] { "380", "381", "389" }) : (rng.Pick(Strings) ?? ""),
                CurrencyCode = rng.NextBool(75) ? "EUR" : (rng.Pick(Strings) ?? ""),
                BuyerReference = rng.Pick(Strings),
                Profile = (ZugFerdProfile)rng.NextInt(4),
                Seller = rng.NextBool(10) ? null : GenerateParty(ref rng),
                Buyer = rng.NextBool(10) ? null : GenerateParty(ref rng),
                DeliveryDate = rng.NextBool(40) ? rng.Pick(Dates) : (DateTime?)null,
                BillingPeriodStart = rng.NextBool(30) ? rng.Pick(Dates) : (DateTime?)null,
                BillingPeriodEnd = rng.NextBool(30) ? rng.Pick(Dates) : (DateTime?)null,
                PrecedingInvoice = rng.NextBool(25) ? new ZugFerdPrecedingInvoice { InvoiceNumber = rng.Pick(Strings) ?? "", IssueDate = rng.NextBool() ? rng.Pick(Dates) : (DateTime?)null } : null,
                PaymentMeans = rng.NextBool(50) ? new ZugFerdPaymentMeans
                {
                    TypeCode = rng.Pick(Strings) ?? "",
                    Iban = rng.Pick(Strings),
                    Bic = rng.Pick(Strings),
                    AccountName = rng.Pick(Strings),
                    CreditorReferenceId = rng.Pick(Strings),
                    MandateReference = rng.Pick(Strings),
                    PaymentReference = rng.Pick(Strings),
                } : null,
                PaymentTerms = rng.NextBool(50) ? new ZugFerdPaymentTerms
                {
                    Description = rng.Pick(Strings),
                    DueDate = rng.NextBool() ? rng.Pick(Dates) : (DateTime?)null,
                } : null,
                Lines = rng.NextBool(5) ? null! : lines,
                AllowancesCharges = GenerateAllowancesCharges(ref rng, rng.NextInt(0, 3)),
                Notes = rng.NextBool(40) ? new[] { new ZugFerdNote { Content = rng.Pick(Strings) ?? "", SubjectCode = rng.Pick(Strings) } } : Array.Empty<ZugFerdNote>(),
                TaxBreakdown = rng.NextBool(30) ? new[]
                {
                    new ZugFerdTaxBreakdown(
                        rng.Pick(Strings) ?? "",
                        rng.Pick(Decimals),
                        rng.Pick(Decimals),
                        rng.Pick(Decimals),
                        rng.Pick(Strings),
                        rng.Pick(Strings)),
                } : Array.Empty<ZugFerdTaxBreakdown>(),
                PrepaidAmount = rng.NextBool(30) ? rng.Pick(Decimals) : 0m,
                RoundingAmount = rng.NextBool(20) ? rng.Pick(Decimals) : (decimal?)null,
            };
        }

        private static ZugFerdParty GenerateParty(ref SplitMix64 rng) => new ZugFerdParty
        {
            PartyId = rng.Pick(Strings),
            Name = rng.NextBool(75) ? "Muster GmbH" : (rng.Pick(Strings) ?? ""),
            Street = rng.Pick(Strings),
            AdditionalAddress = rng.Pick(Strings),
            PostalCode = rng.Pick(Strings),
            City = rng.Pick(Strings),
            CountryCode = rng.NextBool(75) ? "DE" : (rng.Pick(Strings) ?? ""),
            VatId = rng.Pick(Strings),
            TaxNumber = rng.Pick(Strings),
            ElectronicAddress = rng.Pick(Strings),
            ElectronicAddressScheme = rng.Pick(Strings),
            ContactName = rng.Pick(Strings),
            ContactPhone = rng.Pick(Strings),
            ContactEmail = rng.Pick(Strings),
        };

        private static ZugFerdAllowanceCharge[] GenerateAllowancesCharges(ref SplitMix64 rng, int count)
        {
            if (count == 0) return Array.Empty<ZugFerdAllowanceCharge>();
            var arr = new ZugFerdAllowanceCharge[count];
            for (int i = 0; i < count; i++)
            {
                if (rng.NextBool(10)) { arr[i] = null!; continue; }
                arr[i] = new ZugFerdAllowanceCharge
                {
                    IsCharge = rng.NextBool(),
                    Amount = rng.Pick(Decimals),
                    BaseAmount = rng.NextBool(30) ? rng.Pick(Decimals) : (decimal?)null,
                    Percent = rng.NextBool(30) ? rng.Pick(Decimals) : (decimal?)null,
                    Reason = rng.Pick(Strings),
                    ReasonCode = rng.Pick(Strings),
                    TaxCategoryCode = rng.Pick(Strings),
                    TaxRatePercent = rng.Pick(Decimals),
                    TaxExemptionReason = rng.Pick(Strings),
                    TaxExemptionReasonCode = rng.Pick(Strings),
                };
            }
            return arr;
        }

        private static string Describe(ZugFerdInvoice? inv, bool withExpected, decimal expected)
        {
            if (inv == null) return "<null invoice>";
            var sb = new StringBuilder();
            sb.AppendLine($"Profile={inv.Profile} No={inv.InvoiceNumber} Type={inv.TypeCode} Cur={inv.CurrencyCode} Lines={inv.Lines?.Length}");
            sb.AppendLine($"WithExpected={withExpected} Expected={expected} Prepaid={inv.PrepaidAmount} Rounding={inv.RoundingAmount}");
            return sb.ToString();
        }
    }
}
