using System;
using System.IO;

namespace SimpleReports.ZugFerd.Tests
{
    /// <summary>Shared synthetic invoice fixtures covering the 7 T-EI-04 scenarios.</summary>
    internal static class ZugFerdTestFixtures
    {
        public static string RepositoryRoot
        {
            get
            {
                string? dir = AppContext.BaseDirectory;
                while (dir != null && !File.Exists(Path.Combine(dir, "SimpleReports.sln")))
                {
                    dir = Path.GetDirectoryName(dir);
                }
                return dir ?? throw new InvalidOperationException("Repository root not found from " + AppContext.BaseDirectory);
            }
        }

        public static ZugFerdParty DefaultSeller() => new ZugFerdParty
        {
            Name = "Musterwerk GmbH",
            Street = "Industriestraße 42",
            PostalCode = "10115",
            City = "Berlin",
            CountryCode = "DE",
            VatId = "DE123456789",
            TaxNumber = "27/123/45678",
            ElectronicAddress = "rechnung@musterwerk.example",
            ElectronicAddressScheme = "EM",
            ContactName = "Anna Beispiel",
            ContactPhone = "+49 30 1234567",
            ContactEmail = "anna.beispiel@musterwerk.example",
        };

        public static ZugFerdParty DefaultBuyer() => new ZugFerdParty
        {
            Name = "Kunde Nord AG",
            Street = "Hafenplatz 7",
            PostalCode = "20457",
            City = "Hamburg",
            CountryCode = "DE",
            VatId = "DE987654321",
            ElectronicAddress = "einkauf@kunde-nord.example",
            ElectronicAddressScheme = "EM",
        };

        /// <summary>Scenario 1: Standard German B2B invoice (EN 16931, 19 % VAT, SEPA credit transfer 58).</summary>
        public static ZugFerdInvoice StandardB2B() => new ZugFerdInvoice
        {
            InvoiceNumber = "RE-2026-0001",
            IssueDate = new DateTime(2026, 12, 16),
            TypeCode = "380",
            CurrencyCode = "EUR",
            Profile = ZugFerdProfile.En16931,
            Seller = DefaultSeller(),
            Buyer = DefaultBuyer(),
            DeliveryDate = new DateTime(2026, 12, 15),
            PaymentMeans = new ZugFerdPaymentMeans
            {
                TypeCode = "58",
                Iban = "DE89370400440532013000",
                Bic = "COBADEFFXXX",
                AccountName = "Musterwerk GmbH",
                PaymentReference = "RE-2026-0001",
            },
            PaymentTerms = new ZugFerdPaymentTerms
            {
                Description = "Zahlbar innerhalb von 14 Tagen ohne Abzug.",
                DueDate = new DateTime(2026, 12, 30),
            },
            Lines = new[]
            {
                new ZugFerdLine
                {
                    LineId = "1",
                    ItemName = "Beratungsleistung",
                    Description = "Architektur-Review Reporting",
                    SellerItemId = "SRV-100",
                    Quantity = 8m,
                    UnitCode = "HUR",
                    NetUnitPrice = 125.00m,
                    TaxCategoryCode = "S",
                    TaxRatePercent = 19m,
                },
            },
        };

        /// <summary>Scenario 2: Credit note (TypeCode 381, BG-3 PrecedingInvoice).</summary>
        public static ZugFerdInvoice CreditNote() => new ZugFerdInvoice
        {
            InvoiceNumber = "GS-2026-0002",
            IssueDate = new DateTime(2026, 12, 16),
            TypeCode = "381",
            CurrencyCode = "EUR",
            Profile = ZugFerdProfile.En16931,
            Seller = DefaultSeller(),
            Buyer = DefaultBuyer(),
            PrecedingInvoice = new ZugFerdPrecedingInvoice
            {
                InvoiceNumber = "RE-2026-0001",
                IssueDate = new DateTime(2026, 12, 10),
            },
            PaymentMeans = new ZugFerdPaymentMeans
            {
                TypeCode = "58",
                Iban = "DE89370400440532013000",
            },
            Lines = new[]
            {
                new ZugFerdLine
                {
                    LineId = "1",
                    ItemName = "Gutschrift Beratungsleistung",
                    Quantity = 2m,
                    UnitCode = "HUR",
                    NetUnitPrice = 125.00m,
                    TaxCategoryCode = "S",
                    TaxRatePercent = 19m,
                },
            },
        };

        /// <summary>Scenario 3: Multi-VAT-rate invoice (19 % S + 7 % S + 0 % E exempt + 0 % O outside scope).</summary>
        public static ZugFerdInvoice MultiVatRates() => new ZugFerdInvoice
        {
            InvoiceNumber = "RE-2026-0003",
            IssueDate = new DateTime(2026, 12, 16),
            TypeCode = "380",
            CurrencyCode = "EUR",
            Profile = ZugFerdProfile.En16931,
            Seller = DefaultSeller(),
            Buyer = DefaultBuyer(),
            DeliveryDate = new DateTime(2026, 12, 16),
            PaymentTerms = new ZugFerdPaymentTerms { DueDate = new DateTime(2026, 12, 30) },
            Lines = new[]
            {
                new ZugFerdLine
                {
                    LineId = "1",
                    ItemName = "Geschenkverpackung",
                    Quantity = 2m,
                    UnitCode = "H87",
                    NetUnitPrice = 5.00m,
                    TaxCategoryCode = "S",
                    TaxRatePercent = 19m,
                },
                new ZugFerdLine
                {
                    LineId = "2",
                    ItemName = "Fachbuch Reporting",
                    Quantity = 1m,
                    UnitCode = "H87",
                    NetUnitPrice = 40.00m,
                    TaxCategoryCode = "S",
                    TaxRatePercent = 7m,
                },
                new ZugFerdLine
                {
                    LineId = "3",
                    ItemName = "Steuerbefreite Fortbildung",
                    Quantity = 1m,
                    UnitCode = "C62",
                    NetUnitPrice = 200.00m,
                    TaxCategoryCode = "E",
                    TaxRatePercent = 0m,
                    TaxExemptionReason = "Steuerfrei nach § 4 Nr. 21 UStG",
                },
                new ZugFerdLine
                {
                    LineId = "4",
                    ItemName = "Nullsteuersatz Photovoltaik",
                    Quantity = 1m,
                    UnitCode = "C62",
                    NetUnitPrice = 50.00m,
                    TaxCategoryCode = "Z",
                    TaxRatePercent = 0m,
                },
            },
        };

        /// <summary>Scenario 3b: Outside-scope VAT category O (Kleinunternehmer / non-VAT invoice, no Seller VatId per BR-O-02).</summary>
        public static ZugFerdInvoice OutsideScopeVatO()
        {
            ZugFerdParty seller = DefaultSeller();
            seller.VatId = null;
            seller.PartyId = "SELL-001";
            ZugFerdParty buyer = DefaultBuyer();
            buyer.VatId = null;

            return new ZugFerdInvoice
            {
                InvoiceNumber = "RE-2026-0003-O",
                IssueDate = new DateTime(2026, 12, 16),
                TypeCode = "380",
                CurrencyCode = "EUR",
                Profile = ZugFerdProfile.En16931,
                Seller = seller,
                Buyer = buyer,
                DeliveryDate = new DateTime(2026, 12, 16),
                PaymentTerms = new ZugFerdPaymentTerms { DueDate = new DateTime(2026, 12, 30) },
                Lines = new[]
                {
                    new ZugFerdLine
                    {
                        LineId = "1",
                        ItemName = "Mehrzweckgutschein",
                        Quantity = 1m,
                        UnitCode = "C62",
                        NetUnitPrice = 50.00m,
                        TaxCategoryCode = "O",
                        TaxRatePercent = 0m,
                        TaxExemptionReason = "Nicht steuerbarer Mehrzweckgutschein nach § 3 Abs. 15 UStG",
                        TaxExemptionReasonCode = "VATEX-EU-O",
                    },
                },
            };
        }

        /// <summary>Scenario 4: SEPA direct debit (TypeCode 59, CreditorReferenceId, MandateReference).</summary>
        public static ZugFerdInvoice SepaDirectDebit() => new ZugFerdInvoice
        {
            InvoiceNumber = "RE-2026-0004",
            IssueDate = new DateTime(2026, 12, 16),
            TypeCode = "380",
            CurrencyCode = "EUR",
            Profile = ZugFerdProfile.En16931,
            Seller = DefaultSeller(),
            Buyer = DefaultBuyer(),
            BillingPeriodStart = new DateTime(2026, 12, 1),
            BillingPeriodEnd = new DateTime(2026, 12, 31),
            PaymentMeans = new ZugFerdPaymentMeans
            {
                TypeCode = "59",
                Iban = "DE02120300000000202051",
                CreditorReferenceId = "DE98ZZZ09999999999",
                MandateReference = "MNDT-2026-0042",
                PaymentReference = "RE-2026-0004",
            },
            PaymentTerms = new ZugFerdPaymentTerms
            {
                Description = "Einzug per SEPA-Lastschrift zum Fälligkeitsdatum.",
                DueDate = new DateTime(2026, 12, 23),
            },
            Lines = new[]
            {
                new ZugFerdLine
                {
                    LineId = "1",
                    ItemName = "Wartungsvertrag Monatlich",
                    Quantity = 1m,
                    UnitCode = "MON",
                    NetUnitPrice = 299.00m,
                    TaxCategoryCode = "S",
                    TaxRatePercent = 19m,
                },
            },
        };

        /// <summary>Scenario 5: Document-level and line-level allowances & charges.</summary>
        public static ZugFerdInvoice AllowancesAndCharges() => new ZugFerdInvoice
        {
            InvoiceNumber = "RE-2026-0005",
            IssueDate = new DateTime(2026, 12, 16),
            TypeCode = "380",
            CurrencyCode = "EUR",
            Profile = ZugFerdProfile.En16931,
            Seller = DefaultSeller(),
            Buyer = DefaultBuyer(),
            DeliveryDate = new DateTime(2026, 12, 16),
            PaymentTerms = new ZugFerdPaymentTerms { DueDate = new DateTime(2026, 12, 30) },
            Notes = new[]
            {
                new ZugFerdNote { Content = "Vielen Dank für Ihren Auftrag.", SubjectCode = "AAI" },
            },
            Lines = new[]
            {
                new ZugFerdLine
                {
                    LineId = "1",
                    ItemName = "Druckerpapier A4 Karton",
                    Quantity = 10m,
                    UnitCode = "XBX",
                    NetUnitPrice = 25.00m,
                    TaxCategoryCode = "S",
                    TaxRatePercent = 19m,
                    AllowancesCharges = new[]
                    {
                        new ZugFerdAllowanceCharge
                        {
                            IsCharge = false,
                            Amount = 15.00m,
                            Reason = "Mengenrabatt",
                            ReasonCode = "95",
                        },
                    },
                },
            },
            AllowancesCharges = new[]
            {
                new ZugFerdAllowanceCharge
                {
                    IsCharge = false,
                    Amount = 10.00m,
                    Reason = "Treuerabatt",
                    ReasonCode = "95",
                    TaxCategoryCode = "S",
                    TaxRatePercent = 19m,
                },
                new ZugFerdAllowanceCharge
                {
                    IsCharge = true,
                    Amount = 12.50m,
                    Reason = "Versandkosten",
                    ReasonCode = "FC",
                    TaxCategoryCode = "S",
                    TaxRatePercent = 19m,
                },
            },
        };

        /// <summary>Scenario 6a: BASIC profile.</summary>
        public static ZugFerdInvoice BasicProfile()
        {
            ZugFerdInvoice inv = StandardB2B();
            inv.InvoiceNumber = "RE-2026-0006";
            inv.Profile = ZugFerdProfile.Basic;
            return inv;
        }

        /// <summary>Scenario 6b: BASIC WL profile (no line items).</summary>
        public static ZugFerdInvoice BasicWLProfile() => new ZugFerdInvoice
        {
            InvoiceNumber = "RE-2026-0006-WL",
            IssueDate = new DateTime(2026, 12, 16),
            TypeCode = "380",
            CurrencyCode = "EUR",
            Profile = ZugFerdProfile.BasicWL,
            Seller = DefaultSeller(),
            Buyer = DefaultBuyer(),
            DeliveryDate = new DateTime(2026, 12, 15),
            PaymentMeans = new ZugFerdPaymentMeans
            {
                TypeCode = "58",
                Iban = "DE89370400440532013000",
            },
            PaymentTerms = new ZugFerdPaymentTerms { DueDate = new DateTime(2026, 12, 30) },
            TaxBreakdown = new[]
            {
                new ZugFerdTaxBreakdown("S", 19m, 100.00m, 19.00m, null, null),
            },
        };

        /// <summary>Scenario 7: XRechnung 3.0 standalone XML (with Leitweg-ID, electronic addresses, seller contact).</summary>
        public static ZugFerdInvoice XRechnung30()
        {
            ZugFerdInvoice inv = StandardB2B();
            inv.InvoiceNumber = "XR-2026-0007";
            inv.Profile = ZugFerdProfile.XRechnung;
            inv.BuyerReference = "991-12345-67";
            return inv;
        }
    }
}
