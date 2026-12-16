using System;
using System.Collections.Generic;

namespace SimpleReports.ZugFerd
{
    /// <summary>One VAT breakdown group (BG-23) in an electronic invoice.</summary>
    public sealed class ZugFerdTaxBreakdown
    {
        /// <summary>Creates an empty tax breakdown entry (useful for BASIC WL manual breakdown).</summary>
        public ZugFerdTaxBreakdown()
        {
        }

        /// <summary>Creates a tax breakdown entry with all fields populated.</summary>
        public ZugFerdTaxBreakdown(
            string taxCategoryCode,
            decimal taxRatePercent,
            decimal basisAmount,
            decimal taxAmount,
            string? taxExemptionReason,
            string? taxExemptionReasonCode)
        {
            TaxCategoryCode = taxCategoryCode ?? string.Empty;
            TaxRatePercent = taxRatePercent;
            BasisAmount = basisAmount;
            TaxAmount = taxAmount;
            TaxExemptionReason = taxExemptionReason;
            TaxExemptionReasonCode = taxExemptionReasonCode;
        }

        /// <summary>VAT category code (BT-118: S, Z, E, AE, K, G, O).</summary>
        public string TaxCategoryCode { get; set; } = "S";

        /// <summary>VAT rate percentage (BT-119).</summary>
        public decimal TaxRatePercent { get; set; }

        /// <summary>Taxable basis amount for this category/rate (BT-116).</summary>
        public decimal BasisAmount { get; set; }

        /// <summary>Calculated VAT amount for this category/rate (BT-117).</summary>
        public decimal TaxAmount { get; set; }

        /// <summary>VAT exemption reason text (BT-120).</summary>
        public string? TaxExemptionReason { get; set; }

        /// <summary>VAT exemption reason code (BT-121).</summary>
        public string? TaxExemptionReasonCode { get; set; }
    }

    /// <summary>
    /// Deterministically calculated invoice monetary totals (BG-22) and VAT breakdown (BG-23),
    /// using <see cref="MidpointRounding.AwayFromZero"/> to 2 decimal places.
    /// </summary>
    public sealed class ZugFerdTotals
    {
        private ZugFerdTotals(
            decimal lineTotalAmount,
            decimal allowanceTotalAmount,
            decimal chargeTotalAmount,
            decimal taxBasisTotalAmount,
            decimal taxTotalAmount,
            decimal grandTotalAmount,
            decimal prepaidAmount,
            decimal? roundingAmount,
            decimal duePayableAmount,
            ZugFerdTaxBreakdown[] taxBreakdown)
        {
            LineTotalAmount = lineTotalAmount;
            AllowanceTotalAmount = allowanceTotalAmount;
            ChargeTotalAmount = chargeTotalAmount;
            TaxBasisTotalAmount = taxBasisTotalAmount;
            TaxTotalAmount = taxTotalAmount;
            GrandTotalAmount = grandTotalAmount;
            PrepaidAmount = prepaidAmount;
            RoundingAmount = roundingAmount;
            DuePayableAmount = duePayableAmount;
            TaxBreakdown = taxBreakdown;
        }

        /// <summary>Sum of invoice line net amounts (BT-106).</summary>
        public decimal LineTotalAmount { get; }

        /// <summary>Sum of document-level allowances (BT-107).</summary>
        public decimal AllowanceTotalAmount { get; }

        /// <summary>Sum of document-level charges (BT-108).</summary>
        public decimal ChargeTotalAmount { get; }

        /// <summary>Invoice total amount without VAT (BT-109).</summary>
        public decimal TaxBasisTotalAmount { get; }

        /// <summary>Invoice total VAT amount (BT-110).</summary>
        public decimal TaxTotalAmount { get; }

        /// <summary>Invoice total amount with VAT (BT-112).</summary>
        public decimal GrandTotalAmount { get; }

        /// <summary>Paid amount (BT-113).</summary>
        public decimal PrepaidAmount { get; }

        /// <summary>Optional rounding amount (BT-114).</summary>
        public decimal? RoundingAmount { get; }

        /// <summary>Amount due for payment (BT-115).</summary>
        public decimal DuePayableAmount { get; }

        /// <summary>Deterministically sorted per-category/per-rate VAT breakdown (BG-23).</summary>
        public ZugFerdTaxBreakdown[] TaxBreakdown { get; }

        /// <summary>Rounds a monetary amount to 2 decimal places using half-away-from-zero.</summary>
        public static decimal RoundMoney(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

        /// <summary>Computes the EN 16931 line net amount (BT-131) for a single line item.</summary>
        public static decimal CalculateLineNetAmount(ZugFerdLine line)
        {
            if (line == null) throw new ArgumentNullException(nameof(line));

            decimal lineAllowances = 0m;
            decimal lineCharges = 0m;
            if (line.AllowancesCharges != null)
            {
                for (int i = 0; i < line.AllowancesCharges.Length; i++)
                {
                    ZugFerdAllowanceCharge ac = line.AllowancesCharges[i];
                    if (ac == null) continue;
                    decimal amt = RoundMoney(ac.Amount);
                    if (ac.IsCharge) lineCharges += amt;
                    else lineAllowances += amt;
                }
            }

            return RoundMoney((line.Quantity * line.NetUnitPrice) + lineCharges - lineAllowances);
        }

        /// <summary>Computes all EN 16931 monetary totals and VAT breakdown deterministically from <paramref name="invoice"/>.</summary>
        public static ZugFerdTotals Calculate(ZugFerdInvoice invoice)
        {
            if (invoice == null) throw new ArgumentNullException(nameof(invoice));

            decimal allowanceTotal = 0m;
            decimal chargeTotal = 0m;
            ZugFerdAllowanceCharge[] docAllowancesCharges = invoice.AllowancesCharges ?? Array.Empty<ZugFerdAllowanceCharge>();
            for (int i = 0; i < docAllowancesCharges.Length; i++)
            {
                ZugFerdAllowanceCharge ac = docAllowancesCharges[i];
                if (ac == null) continue;
                decimal amt = RoundMoney(ac.Amount);
                if (ac.IsCharge) chargeTotal += amt;
                else allowanceTotal += amt;
            }

            if (invoice.Profile == ZugFerdProfile.BasicWL)
            {
                return CalculateBasicWL(invoice, allowanceTotal, chargeTotal);
            }

            var buckets = new Dictionary<TaxBucketKey, TaxBucket>();
            decimal lineTotal = 0m;
            ZugFerdLine[] lines = invoice.Lines ?? Array.Empty<ZugFerdLine>();
            for (int i = 0; i < lines.Length; i++)
            {
                ZugFerdLine line = lines[i];
                if (line == null) continue;
                decimal lineNet = line.LineNetAmount.HasValue ? RoundMoney(line.LineNetAmount.Value) : CalculateLineNetAmount(line);
                lineTotal += lineNet;

                AddToBucket(
                    buckets,
                    NormalizeCode(line.TaxCategoryCode),
                    line.TaxRatePercent,
                    lineNet,
                    line.TaxExemptionReason,
                    line.TaxExemptionReasonCode);
            }

            for (int i = 0; i < docAllowancesCharges.Length; i++)
            {
                ZugFerdAllowanceCharge ac = docAllowancesCharges[i];
                if (ac == null) continue;
                decimal signed = ac.IsCharge ? RoundMoney(ac.Amount) : -RoundMoney(ac.Amount);
                AddToBucket(
                    buckets,
                    NormalizeCode(ac.TaxCategoryCode),
                    ac.TaxRatePercent,
                    signed,
                    ac.TaxExemptionReason,
                    ac.TaxExemptionReasonCode);
            }

            ZugFerdTaxBreakdown[] breakdown = BuildSortedBreakdown(buckets);
            decimal taxBasisTotal = RoundMoney(lineTotal - allowanceTotal + chargeTotal);
            decimal taxTotal = 0m;
            for (int i = 0; i < breakdown.Length; i++)
            {
                taxTotal += breakdown[i].TaxAmount;
            }
            taxTotal = RoundMoney(taxTotal);

            decimal grandTotal = RoundMoney(taxBasisTotal + taxTotal);
            decimal prepaid = RoundMoney(invoice.PrepaidAmount);
            decimal? rounding = invoice.RoundingAmount.HasValue ? RoundMoney(invoice.RoundingAmount.Value) : (decimal?)null;
            decimal duePayable = RoundMoney(grandTotal - prepaid + (rounding ?? 0m));

            return new ZugFerdTotals(
                RoundMoney(lineTotal),
                RoundMoney(allowanceTotal),
                RoundMoney(chargeTotal),
                taxBasisTotal,
                taxTotal,
                grandTotal,
                prepaid,
                rounding,
                duePayable,
                breakdown);
        }

        private static ZugFerdTotals CalculateBasicWL(ZugFerdInvoice invoice, decimal allowanceTotal, decimal chargeTotal)
        {
            var buckets = new Dictionary<TaxBucketKey, TaxBucket>();
            ZugFerdTaxBreakdown[] explicitEntries = invoice.TaxBreakdown ?? Array.Empty<ZugFerdTaxBreakdown>();
            for (int i = 0; i < explicitEntries.Length; i++)
            {
                ZugFerdTaxBreakdown entry = explicitEntries[i];
                if (entry == null) continue;
                AddToBucket(
                    buckets,
                    NormalizeCode(entry.TaxCategoryCode),
                    entry.TaxRatePercent,
                    RoundMoney(entry.BasisAmount),
                    entry.TaxExemptionReason,
                    entry.TaxExemptionReasonCode);
            }

            ZugFerdTaxBreakdown[] breakdown = BuildSortedBreakdown(buckets);
            decimal taxBasisTotal = 0m;
            decimal taxTotal = 0m;
            for (int i = 0; i < breakdown.Length; i++)
            {
                taxBasisTotal += breakdown[i].BasisAmount;
                taxTotal += breakdown[i].TaxAmount;
            }

            taxBasisTotal = RoundMoney(taxBasisTotal);
            taxTotal = RoundMoney(taxTotal);
            decimal lineTotal = RoundMoney(taxBasisTotal + allowanceTotal - chargeTotal);
            decimal grandTotal = RoundMoney(taxBasisTotal + taxTotal);
            decimal prepaid = RoundMoney(invoice.PrepaidAmount);
            decimal? rounding = invoice.RoundingAmount.HasValue ? RoundMoney(invoice.RoundingAmount.Value) : (decimal?)null;
            decimal duePayable = RoundMoney(grandTotal - prepaid + (rounding ?? 0m));

            return new ZugFerdTotals(
                lineTotal,
                RoundMoney(allowanceTotal),
                RoundMoney(chargeTotal),
                taxBasisTotal,
                taxTotal,
                grandTotal,
                prepaid,
                rounding,
                duePayable,
                breakdown);
        }

        private static void AddToBucket(
            Dictionary<TaxBucketKey, TaxBucket> buckets,
            string category,
            decimal rate,
            decimal basisDelta,
            string? exemptionReason,
            string? exemptionReasonCode)
        {
            string? reasonCode = TrimOrNull(exemptionReasonCode);
            string? reason = TrimOrNull(exemptionReason);
            var key = new TaxBucketKey(category, rate, reasonCode ?? string.Empty, reason ?? string.Empty);
            if (!buckets.TryGetValue(key, out TaxBucket? bucket))
            {
                bucket = new TaxBucket(category, rate, reason, reasonCode);
                buckets[key] = bucket;
            }
            bucket.BasisAmount += basisDelta;
        }

        private static ZugFerdTaxBreakdown[] BuildSortedBreakdown(Dictionary<TaxBucketKey, TaxBucket> buckets)
        {
            var keys = new List<TaxBucketKey>(buckets.Keys);
            keys.Sort(CompareBucketKeys);

            var result = new ZugFerdTaxBreakdown[keys.Count];
            for (int i = 0; i < keys.Count; i++)
            {
                TaxBucket b = buckets[keys[i]];
                decimal basis = RoundMoney(b.BasisAmount);
                decimal tax = RoundMoney(basis * b.Rate / 100m);
                result[i] = new ZugFerdTaxBreakdown(b.Category, b.Rate, basis, tax, b.ExemptionReason, b.ExemptionReasonCode);
            }
            return result;
        }

        private static int CompareBucketKeys(TaxBucketKey a, TaxBucketKey b)
        {
            int c = StringComparer.Ordinal.Compare(a.Category, b.Category);
            if (c != 0) return c;
            c = a.Rate.CompareTo(b.Rate);
            if (c != 0) return c;
            c = StringComparer.Ordinal.Compare(a.ExemptionReasonCode, b.ExemptionReasonCode);
            if (c != 0) return c;
            return StringComparer.Ordinal.Compare(a.ExemptionReason, b.ExemptionReason);
        }

        internal static string NormalizeCode(string? code) => (code ?? string.Empty).Trim().ToUpperInvariant();

        internal static string? TrimOrNull(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            return value!.Trim();
        }

        private readonly struct TaxBucketKey : IEquatable<TaxBucketKey>
        {
            public TaxBucketKey(string category, decimal rate, string exemptionReasonCode, string exemptionReason)
            {
                Category = category;
                Rate = rate;
                ExemptionReasonCode = exemptionReasonCode;
                ExemptionReason = exemptionReason;
            }

            public string Category { get; }
            public decimal Rate { get; }
            public string ExemptionReasonCode { get; }
            public string ExemptionReason { get; }

            public bool Equals(TaxBucketKey other) =>
                string.Equals(Category, other.Category, StringComparison.Ordinal)
                && Rate == other.Rate
                && string.Equals(ExemptionReasonCode, other.ExemptionReasonCode, StringComparison.Ordinal)
                && string.Equals(ExemptionReason, other.ExemptionReason, StringComparison.Ordinal);

            public override bool Equals(object? obj) => obj is TaxBucketKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = StringComparer.Ordinal.GetHashCode(Category);
                    h = (h * 397) ^ Rate.GetHashCode();
                    h = (h * 397) ^ StringComparer.Ordinal.GetHashCode(ExemptionReasonCode);
                    h = (h * 397) ^ StringComparer.Ordinal.GetHashCode(ExemptionReason);
                    return h;
                }
            }
        }

        private sealed class TaxBucket
        {
            public TaxBucket(string category, decimal rate, string? exemptionReason, string? exemptionReasonCode)
            {
                Category = category;
                Rate = rate;
                ExemptionReason = exemptionReason;
                ExemptionReasonCode = exemptionReasonCode;
            }

            public string Category { get; }
            public decimal Rate { get; }
            public string? ExemptionReason { get; }
            public string? ExemptionReasonCode { get; }
            public decimal BasisAmount { get; set; }
        }
    }
}
