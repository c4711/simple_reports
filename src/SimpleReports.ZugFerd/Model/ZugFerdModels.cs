using System;

namespace SimpleReports.ZugFerd
{
    /// <summary>Supported ZUGFeRD / Factur-X / XRechnung conformance profiles (AD48).</summary>
    public enum ZugFerdProfile
    {
        /// <summary>Factur-X / ZUGFeRD BASIC WL (without line items).</summary>
        BasicWL = 0,

        /// <summary>Factur-X / ZUGFeRD BASIC (with line items).</summary>
        Basic = 1,

        /// <summary>Factur-X / ZUGFeRD EN 16931 (COMFORT) — primary German/EU B2B profile.</summary>
        En16931 = 2,

        /// <summary>XRechnung 3.0 CIUS of EN 16931 (German B2G / public-sector profile).</summary>
        XRechnung = 3,
    }

    /// <summary>
    /// Structured electronic invoice document model for ZUGFeRD / Factur-X EN 16931 and XRechnung 3.0 (AD48).
    /// Plain VB.NET-friendly POCO with arrays for collections and <see cref="decimal"/> for all monetary values.
    /// </summary>
    public sealed class ZugFerdInvoice
    {
        /// <summary>Invoice number (BT-1).</summary>
        public string InvoiceNumber { get; set; } = string.Empty;

        /// <summary>Invoice issue date (BT-2, date part formatted as YYYYMMDD).</summary>
        public DateTime IssueDate { get; set; }

        /// <summary>Invoice type code (BT-3): 380 commercial invoice (default), 381 credit note, 389 self-billed invoice.</summary>
        public string TypeCode { get; set; } = "380";

        /// <summary>ISO 4217 3-letter invoice currency code (BT-5, default EUR).</summary>
        public string CurrencyCode { get; set; } = "EUR";

        /// <summary>Buyer reference / Leitweg-ID (BT-10; mandatory for XRechnung).</summary>
        public string? BuyerReference { get; set; }

        /// <summary>Target profile (default <see cref="ZugFerdProfile.En16931"/>).</summary>
        public ZugFerdProfile Profile { get; set; } = ZugFerdProfile.En16931;

        /// <summary>Seller party (BG-4).</summary>
        public ZugFerdParty? Seller { get; set; }

        /// <summary>Buyer party (BG-7).</summary>
        public ZugFerdParty? Buyer { get; set; }

        /// <summary>Actual delivery / supply date (BT-72).</summary>
        public DateTime? DeliveryDate { get; set; }

        /// <summary>Invoicing period start date (BT-73).</summary>
        public DateTime? BillingPeriodStart { get; set; }

        /// <summary>Invoicing period end date (BT-74).</summary>
        public DateTime? BillingPeriodEnd { get; set; }

        /// <summary>Preceding invoice reference (BG-3, typically used on credit notes).</summary>
        public ZugFerdPrecedingInvoice? PrecedingInvoice { get; set; }

        /// <summary>Payment instructions (BG-16).</summary>
        public ZugFerdPaymentMeans? PaymentMeans { get; set; }

        /// <summary>Payment terms description (BT-20) and due date (BT-9).</summary>
        public ZugFerdPaymentTerms? PaymentTerms { get; set; }

        /// <summary>Invoice line items (BG-25).</summary>
        public ZugFerdLine[] Lines { get; set; } = Array.Empty<ZugFerdLine>();

        /// <summary>Document-level allowances and charges (BG-20 / BG-21).</summary>
        public ZugFerdAllowanceCharge[] AllowancesCharges { get; set; } = Array.Empty<ZugFerdAllowanceCharge>();

        /// <summary>Free-text invoice notes (BG-1).</summary>
        public ZugFerdNote[] Notes { get; set; } = Array.Empty<ZugFerdNote>();

        /// <summary>
        /// Explicit VAT breakdown entries for <see cref="ZugFerdProfile.BasicWL"/> invoices (which carry no line items).
        /// Ignored for profiles with line items, where the breakdown is computed deterministically from lines and allowances/charges.
        /// </summary>
        public ZugFerdTaxBreakdown[] TaxBreakdown { get; set; } = Array.Empty<ZugFerdTaxBreakdown>();

        /// <summary>Amount already paid in advance (BT-113, default 0).</summary>
        public decimal PrepaidAmount { get; set; }

        /// <summary>Optional rounding amount added to the payable total (BT-114).</summary>
        public decimal? RoundingAmount { get; set; }
    }

    /// <summary>Seller or buyer party information (BG-4 / BG-7).</summary>
    public sealed class ZugFerdParty
    {
        /// <summary>Optional party identifier (BT-29 seller ID / BT-46 buyer ID; required for sellers without a VAT ID under BR-CO-26).</summary>
        public string? PartyId { get; set; }

        /// <summary>Party name (BT-27 / BT-44).</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Street address line 1 (BT-35 / BT-50).</summary>
        public string? Street { get; set; }

        /// <summary>Additional address line 2 (BT-36 / BT-51).</summary>
        public string? AdditionalAddress { get; set; }

        /// <summary>Postal code (BT-38 / BT-53).</summary>
        public string? PostalCode { get; set; }

        /// <summary>City (BT-37 / BT-52).</summary>
        public string? City { get; set; }

        /// <summary>ISO 3166-1 alpha-2 country code (BT-40 / BT-55, e.g. DE).</summary>
        public string CountryCode { get; set; } = string.Empty;

        /// <summary>VAT identifier with scheme VA (BT-31 / BT-48, e.g. DE123456789).</summary>
        public string? VatId { get; set; }

        /// <summary>Local tax registration number with scheme FC (BT-32, seller only).</summary>
        public string? TaxNumber { get; set; }

        /// <summary>Electronic address (BT-34 / BT-49, e.g. email address; required by XRechnung).</summary>
        public string? ElectronicAddress { get; set; }

        /// <summary>Electronic address scheme ID (e.g. EM for email, 0204 for Leitweg-ID).</summary>
        public string? ElectronicAddressScheme { get; set; }

        /// <summary>Contact person or department name (BT-41, required for seller in XRechnung).</summary>
        public string? ContactName { get; set; }

        /// <summary>Contact telephone number (BT-42, required for seller in XRechnung).</summary>
        public string? ContactPhone { get; set; }

        /// <summary>Contact email address (BT-43, required for seller in XRechnung).</summary>
        public string? ContactEmail { get; set; }
    }

    /// <summary>Invoice line item (BG-25).</summary>
    public sealed class ZugFerdLine
    {
        /// <summary>Line identifier (BT-126, e.g. "1").</summary>
        public string LineId { get; set; } = string.Empty;

        /// <summary>Item name (BT-153).</summary>
        public string ItemName { get; set; } = string.Empty;

        /// <summary>Optional item description (BT-154).</summary>
        public string? Description { get; set; }

        /// <summary>Optional seller item identifier / SKU (BT-155).</summary>
        public string? SellerItemId { get; set; }

        /// <summary>Invoiced quantity (BT-129).</summary>
        public decimal Quantity { get; set; }

        /// <summary>UN/ECE Recommendation 20 unit of measure code (BT-130, e.g. C62, H87, KGM, LTR, HUR).</summary>
        public string UnitCode { get; set; } = "C62";

        /// <summary>Item net unit price (BT-146, must be &gt;= 0).</summary>
        public decimal NetUnitPrice { get; set; }

        /// <summary>
        /// Optional explicit line net amount (BT-131). When null, computed deterministically as
        /// Round(Quantity * NetUnitPrice + lineCharges - lineAllowances, 2); when supplied, verified against the formula.
        /// </summary>
        public decimal? LineNetAmount { get; set; }

        /// <summary>Line-level allowances and charges (BG-27 / BG-28).</summary>
        public ZugFerdAllowanceCharge[] AllowancesCharges { get; set; } = Array.Empty<ZugFerdAllowanceCharge>();

        /// <summary>VAT category code (BT-151): S, Z, E, AE, K, G, or O.</summary>
        public string TaxCategoryCode { get; set; } = "S";

        /// <summary>VAT rate percentage (BT-152, e.g. 19 or 7 for S; 0 for Z/E/AE/K/G/O).</summary>
        public decimal TaxRatePercent { get; set; }

        /// <summary>VAT exemption reason text (BT-120; required for E, O, AE, K, G unless reason code is given).</summary>
        public string? TaxExemptionReason { get; set; }

        /// <summary>VAT exemption reason code (BT-121, e.g. VATEX-EU-AE, VATEX-EU-IC, VATEX-EU-G, VATEX-EU-O).</summary>
        public string? TaxExemptionReasonCode { get; set; }
    }

    /// <summary>Document-level (BG-20/BG-21) or line-level (BG-27/BG-28) allowance or charge.</summary>
    public sealed class ZugFerdAllowanceCharge
    {
        /// <summary>True for a charge (surcharge); false for an allowance (discount).</summary>
        public bool IsCharge { get; set; }

        /// <summary>Allowance or charge amount (positive; subtracted for allowances, added for charges).</summary>
        public decimal Amount { get; set; }

        /// <summary>Optional base amount on which <see cref="Percent"/> is applied.</summary>
        public decimal? BaseAmount { get; set; }

        /// <summary>Optional percentage.</summary>
        public decimal? Percent { get; set; }

        /// <summary>Reason text (BT-97 / BT-104 / BT-139 / BT-144).</summary>
        public string? Reason { get; set; }

        /// <summary>Optional UNTDID 5189 (allowance) or 7161 (charge) reason code.</summary>
        public string? ReasonCode { get; set; }

        /// <summary>Document-level VAT category code (BT-95 / BT-102: S, Z, E, AE, K, G, O). Unused on line-level entries.</summary>
        public string? TaxCategoryCode { get; set; }

        /// <summary>Document-level VAT rate percent (BT-96 / BT-103). Unused on line-level entries.</summary>
        public decimal TaxRatePercent { get; set; }

        /// <summary>Document-level VAT exemption reason text (BT-120) for 0 % categories E/O/AE/K/G.</summary>
        public string? TaxExemptionReason { get; set; }

        /// <summary>Document-level VAT exemption reason code (BT-121) for 0 % categories E/O/AE/K/G.</summary>
        public string? TaxExemptionReasonCode { get; set; }
    }

    /// <summary>Payment instructions (BG-16).</summary>
    public sealed class ZugFerdPaymentMeans
    {
        /// <summary>UNTDID 4461 payment means type code (BT-81, e.g. 58 SEPA credit transfer, 59 SEPA direct debit, 30 credit transfer).</summary>
        public string TypeCode { get; set; } = "58";

        /// <summary>Payee IBAN (BT-84 for credit transfer) or debited IBAN (BT-91 for direct debit).</summary>
        public string? Iban { get; set; }

        /// <summary>Optional payee BIC / SWIFT code (BT-86).</summary>
        public string? Bic { get; set; }

        /// <summary>Optional payment account name (BT-85).</summary>
        public string? AccountName { get; set; }

        /// <summary>SEPA creditor identifier (BT-90, required for direct debit 59).</summary>
        public string? CreditorReferenceId { get; set; }

        /// <summary>SEPA direct debit mandate reference (BT-89, required for direct debit 59).</summary>
        public string? MandateReference { get; set; }

        /// <summary>Remittance / payment reference (BT-83, Verwendungszweck).</summary>
        public string? PaymentReference { get; set; }
    }

    /// <summary>Payment terms (BT-20 description and/or BT-9 due date).</summary>
    public sealed class ZugFerdPaymentTerms
    {
        /// <summary>Human-readable payment terms description (BT-20).</summary>
        public string? Description { get; set; }

        /// <summary>Payment due date (BT-9).</summary>
        public DateTime? DueDate { get; set; }
    }

    /// <summary>Preceding invoice reference (BG-3).</summary>
    public sealed class ZugFerdPrecedingInvoice
    {
        /// <summary>Preceding invoice number (BT-25).</summary>
        public string InvoiceNumber { get; set; } = string.Empty;

        /// <summary>Optional preceding invoice issue date (BT-26).</summary>
        public DateTime? IssueDate { get; set; }
    }

    /// <summary>Free-text invoice note (BG-1).</summary>
    public sealed class ZugFerdNote
    {
        /// <summary>Note text (BT-22).</summary>
        public string Content { get; set; } = string.Empty;

        /// <summary>Optional UNTDID 4451 subject code (BT-21, e.g. REG, AAI, PMT).</summary>
        public string? SubjectCode { get; set; }
    }
}
