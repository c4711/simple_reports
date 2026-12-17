using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using SimpleReports.Diagnostics;
using SimpleReports.Pdf;

namespace SimpleReports.ZugFerd
{
    /// <summary>
    /// Deterministic UN/CEFACT Cross Industry Invoice (CII D16B) XML writer and <see cref="PdfOptions"/> builder
    /// for ZUGFeRD / Factur-X (BASIC WL, BASIC, EN 16931) and XRechnung 3.0 (AD48, EI-Q13, EI-P3).
    /// </summary>
    public static class ZugFerdWriter
    {
        private const string NsRsm = "urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100";
        private const string NsRam = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";
        private const string NsQdt = "urn:un:unece:uncefact:data:standard:QualifiedDataType:100";
        private const string NsUdt = "urn:un:unece:uncefact:data:standard:UnqualifiedDataType:100";

        private const string GuidelineBasicWL = "urn:factur-x.eu:1p0:basicwl";
        private const string GuidelineBasic = "urn:cen.eu:en16931:2017#compliant#urn:factur-x.eu:1p0:basic";
        private const string GuidelineEn16931 = "urn:cen.eu:en16931:2017";
        private const string GuidelineXRechnung30 = "urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0";
        private const string BusinessProcessPeppol = "urn:fdc:peppol.eu:2017:poacc:billing:01:1.0";

        /// <summary>Validates <paramref name="invoice"/> and returns UTF-8 (no BOM) CII D16B XML bytes, throwing <see cref="ReportException"/> on error.</summary>
        public static byte[] WriteXml(ZugFerdInvoice invoice)
        {
            ZugFerdXmlResult result = TryWriteXmlCore(invoice, null);
            if (!result.Succeeded) throw new ReportException(result.Diagnostics);
            return result.XmlBytes;
        }

        /// <summary>Validates <paramref name="invoice"/> against <paramref name="expectedGrandTotal"/> and returns CII D16B XML bytes, throwing <see cref="ReportException"/> on error.</summary>
        public static byte[] WriteXml(ZugFerdInvoice invoice, decimal expectedGrandTotal)
        {
            ZugFerdXmlResult result = TryWriteXmlCore(invoice, expectedGrandTotal);
            if (!result.Succeeded) throw new ReportException(result.Diagnostics);
            return result.XmlBytes;
        }

        /// <summary>Non-throwing variant of <see cref="WriteXml(ZugFerdInvoice)"/>.</summary>
        public static ZugFerdXmlResult TryWriteXml(ZugFerdInvoice invoice) => TryWriteXmlCore(invoice, null);

        /// <summary>Non-throwing variant of <see cref="WriteXml(ZugFerdInvoice, decimal)"/>.</summary>
        public static ZugFerdXmlResult TryWriteXml(ZugFerdInvoice invoice, decimal expectedGrandTotal) => TryWriteXmlCore(invoice, expectedGrandTotal);

        /// <summary>
        /// Validates <paramref name="invoice"/> and builds PDF/A-3b <see cref="PdfOptions"/> with embedded <c>factur-x.xml</c>.
        /// Leaves <see cref="PdfOptions.CreationDate"/> at <c>default</c> so <c>Report.RenderPdf</c> stamps the report's prepared timestamp (EI-P3).
        /// </summary>
        public static PdfOptions ToPdfOptions(ZugFerdInvoice invoice) => ToPdfOptionsCore(invoice, default(DateTime), null);

        /// <summary>Validates <paramref name="invoice"/> and builds PDF/A-3b <see cref="PdfOptions"/> stamped with <paramref name="creationDate"/>.</summary>
        public static PdfOptions ToPdfOptions(ZugFerdInvoice invoice, DateTime creationDate) => ToPdfOptionsCore(invoice, creationDate, null);

        /// <summary>Validates <paramref name="invoice"/> against <paramref name="expectedGrandTotal"/> and builds PDF/A-3b <see cref="PdfOptions"/> (timestamp stamped by <c>Report</c>).</summary>
        public static PdfOptions ToPdfOptions(ZugFerdInvoice invoice, decimal expectedGrandTotal) => ToPdfOptionsCore(invoice, default(DateTime), expectedGrandTotal);

        /// <summary>Validates <paramref name="invoice"/> against <paramref name="expectedGrandTotal"/> and builds PDF/A-3b <see cref="PdfOptions"/> stamped with <paramref name="creationDate"/>.</summary>
        public static PdfOptions ToPdfOptions(ZugFerdInvoice invoice, DateTime creationDate, decimal expectedGrandTotal) => ToPdfOptionsCore(invoice, creationDate, expectedGrandTotal);

        /// <summary>Non-throwing variant of <see cref="ToPdfOptions(ZugFerdInvoice)"/>.</summary>
        public static ZugFerdPdfOptionsResult TryToPdfOptions(ZugFerdInvoice invoice) => TryToPdfOptionsCore(invoice, default(DateTime), null);

        /// <summary>Non-throwing variant of <see cref="ToPdfOptions(ZugFerdInvoice, DateTime)"/>.</summary>
        public static ZugFerdPdfOptionsResult TryToPdfOptions(ZugFerdInvoice invoice, DateTime creationDate) => TryToPdfOptionsCore(invoice, creationDate, null);

        /// <summary>Non-throwing variant of <see cref="ToPdfOptions(ZugFerdInvoice, decimal)"/>.</summary>
        public static ZugFerdPdfOptionsResult TryToPdfOptions(ZugFerdInvoice invoice, decimal expectedGrandTotal) => TryToPdfOptionsCore(invoice, default(DateTime), expectedGrandTotal);

        /// <summary>Non-throwing variant of <see cref="ToPdfOptions(ZugFerdInvoice, DateTime, decimal)"/>.</summary>
        public static ZugFerdPdfOptionsResult TryToPdfOptions(ZugFerdInvoice invoice, DateTime creationDate, decimal expectedGrandTotal) => TryToPdfOptionsCore(invoice, creationDate, expectedGrandTotal);

        private static PdfOptions ToPdfOptionsCore(ZugFerdInvoice invoice, DateTime creationDate, decimal? expectedGrandTotal)
        {
            ZugFerdPdfOptionsResult result = TryToPdfOptionsCore(invoice, creationDate, expectedGrandTotal);
            if (!result.Succeeded) throw new ReportException(result.Diagnostics);
            return result.PdfOptions!;
        }

        private static ZugFerdPdfOptionsResult TryToPdfOptionsCore(ZugFerdInvoice invoice, DateTime creationDate, decimal? expectedGrandTotal)
        {
            ZugFerdXmlResult xmlResult = TryWriteXmlCore(invoice, expectedGrandTotal);
            if (!xmlResult.Succeeded)
            {
                return new ZugFerdPdfOptionsResult(false, null, xmlResult.Diagnostics);
            }

            string conformanceLevel = GetFacturXConformanceLevel(invoice.Profile);
            PdfOptions options = PdfOptions.ForFacturX(creationDate, xmlResult.XmlBytes, conformanceLevel);
            return new ZugFerdPdfOptionsResult(true, options, Array.Empty<Diagnostic>());
        }

        private static ZugFerdXmlResult TryWriteXmlCore(ZugFerdInvoice invoice, decimal? expectedGrandTotal)
        {
            Diagnostic[] diagnostics = expectedGrandTotal.HasValue
                ? ZugFerdValidator.Validate(invoice, expectedGrandTotal.Value)
                : ZugFerdValidator.Validate(invoice);

            for (int i = 0; i < diagnostics.Length; i++)
            {
                if (diagnostics[i].Severity == DiagnosticSeverity.Error)
                {
                    return new ZugFerdXmlResult(false, Array.Empty<byte>(), diagnostics);
                }
            }

            byte[] bytes = Serialize(invoice);
            return new ZugFerdXmlResult(true, bytes, diagnostics);
        }

        private static byte[] Serialize(ZugFerdInvoice invoice)
        {
            ZugFerdTotals totals = ZugFerdTotals.Calculate(invoice);

            using (var ms = new MemoryStream())
            {
                var settings = new XmlWriterSettings
                {
                    Encoding = new UTF8Encoding(false),
                    Indent = true,
                    IndentChars = "  ",
                    NewLineChars = "\n",
                    NewLineHandling = NewLineHandling.Replace,
                };

                using (XmlWriter w = XmlWriter.Create(ms, settings))
                {
                    w.WriteStartDocument();
                    w.WriteStartElement("rsm", "CrossIndustryInvoice", NsRsm);
                    w.WriteAttributeString("xmlns", "ram", null, NsRam);
                    w.WriteAttributeString("xmlns", "qdt", null, NsQdt);
                    w.WriteAttributeString("xmlns", "udt", null, NsUdt);

                    WriteExchangedDocumentContext(w, invoice.Profile);
                    WriteExchangedDocument(w, invoice);
                    WriteSupplyChainTradeTransaction(w, invoice, totals);

                    w.WriteEndElement();
                    w.WriteEndDocument();
                }

                return ms.ToArray();
            }
        }

        private static void WriteExchangedDocumentContext(XmlWriter w, ZugFerdProfile profile)
        {
            w.WriteStartElement("rsm", "ExchangedDocumentContext", NsRsm);

            if (profile == ZugFerdProfile.XRechnung)
            {
                w.WriteStartElement("ram", "BusinessProcessSpecifiedDocumentContextParameter", NsRam);
                WriteRamElement(w, "ID", BusinessProcessPeppol);
                w.WriteEndElement();
            }

            w.WriteStartElement("ram", "GuidelineSpecifiedDocumentContextParameter", NsRam);
            WriteRamElement(w, "ID", GetGuidelineId(profile));
            w.WriteEndElement();

            w.WriteEndElement();
        }

        private static void WriteExchangedDocument(XmlWriter w, ZugFerdInvoice invoice)
        {
            w.WriteStartElement("rsm", "ExchangedDocument", NsRsm);
            WriteRamElement(w, "ID", invoice.InvoiceNumber.Trim());
            WriteRamElement(w, "TypeCode", invoice.TypeCode.Trim());

            w.WriteStartElement("ram", "IssueDateTime", NsRam);
            WriteUdtDate102(w, invoice.IssueDate);
            w.WriteEndElement();

            ZugFerdNote[] notes = invoice.Notes ?? Array.Empty<ZugFerdNote>();
            for (int i = 0; i < notes.Length; i++)
            {
                ZugFerdNote note = notes[i];
                w.WriteStartElement("ram", "IncludedNote", NsRam);
                WriteRamElement(w, "Content", note.Content.Trim());
                string? subject = ZugFerdTotals.TrimOrNull(note.SubjectCode);
                if (subject != null)
                {
                    WriteRamElement(w, "SubjectCode", subject);
                }
                w.WriteEndElement();
            }

            w.WriteEndElement();
        }

        private static void WriteSupplyChainTradeTransaction(XmlWriter w, ZugFerdInvoice invoice, ZugFerdTotals totals)
        {
            w.WriteStartElement("rsm", "SupplyChainTradeTransaction", NsRsm);

            if (invoice.Profile != ZugFerdProfile.BasicWL)
            {
                ZugFerdLine[] lines = invoice.Lines ?? Array.Empty<ZugFerdLine>();
                for (int i = 0; i < lines.Length; i++)
                {
                    WriteLineItem(w, lines[i], invoice.Profile);
                }
            }

            WriteHeaderTradeAgreement(w, invoice);
            WriteHeaderTradeDelivery(w, invoice);
            WriteHeaderTradeSettlement(w, invoice, totals);

            w.WriteEndElement();
        }

        private static void WriteLineItem(XmlWriter w, ZugFerdLine line, ZugFerdProfile profile)
        {
            bool isBasic = profile == ZugFerdProfile.Basic;
            w.WriteStartElement("ram", "IncludedSupplyChainTradeLineItem", NsRam);

            w.WriteStartElement("ram", "AssociatedDocumentLineDocument", NsRam);
            WriteRamElement(w, "LineID", line.LineId.Trim());
            w.WriteEndElement();

            w.WriteStartElement("ram", "SpecifiedTradeProduct", NsRam);
            if (!isBasic)
            {
                string? sellerId = ZugFerdTotals.TrimOrNull(line.SellerItemId);
                if (sellerId != null) WriteRamElement(w, "SellerAssignedID", sellerId);
            }
            WriteRamElement(w, "Name", line.ItemName.Trim());
            if (!isBasic)
            {
                string? desc = ZugFerdTotals.TrimOrNull(line.Description);
                if (desc != null) WriteRamElement(w, "Description", desc);
            }
            w.WriteEndElement();

            w.WriteStartElement("ram", "SpecifiedLineTradeAgreement", NsRam);
            w.WriteStartElement("ram", "NetPriceProductTradePrice", NsRam);
            WriteRamElement(w, "ChargeAmount", FormatPrice(line.NetUnitPrice));
            w.WriteEndElement();
            w.WriteEndElement();

            w.WriteStartElement("ram", "SpecifiedLineTradeDelivery", NsRam);
            w.WriteStartElement("ram", "BilledQuantity", NsRam);
            w.WriteAttributeString("unitCode", SanitizeXml(line.UnitCode.Trim()));
            w.WriteString(FormatQuantity(line.Quantity));
            w.WriteEndElement();
            w.WriteEndElement();

            w.WriteStartElement("ram", "SpecifiedLineTradeSettlement", NsRam);

            string cat = ZugFerdTotals.NormalizeCode(line.TaxCategoryCode);
            w.WriteStartElement("ram", "ApplicableTradeTax", NsRam);
            WriteRamElement(w, "TypeCode", "VAT");
            WriteRamElement(w, "CategoryCode", cat);
            if (cat != "O")
            {
                WriteRamElement(w, "RateApplicablePercent", FormatPercent(line.TaxRatePercent));
            }
            w.WriteEndElement();

            ZugFerdAllowanceCharge[] lineACs = line.AllowancesCharges ?? Array.Empty<ZugFerdAllowanceCharge>();
            for (int i = 0; i < lineACs.Length; i++)
            {
                WriteAllowanceCharge(w, lineACs[i], includeCategoryTax: false);
            }

            decimal lineNet = line.LineNetAmount.HasValue
                ? ZugFerdTotals.RoundMoney(line.LineNetAmount.Value)
                : ZugFerdTotals.CalculateLineNetAmount(line);
            w.WriteStartElement("ram", "SpecifiedTradeSettlementLineMonetarySummation", NsRam);
            WriteRamElement(w, "LineTotalAmount", FormatMoney(lineNet));
            w.WriteEndElement();

            w.WriteEndElement(); // SpecifiedLineTradeSettlement
            w.WriteEndElement(); // IncludedSupplyChainTradeLineItem
        }

        private static void WriteHeaderTradeAgreement(XmlWriter w, ZugFerdInvoice invoice)
        {
            w.WriteStartElement("ram", "ApplicableHeaderTradeAgreement", NsRam);

            string? buyerRef = ZugFerdTotals.TrimOrNull(invoice.BuyerReference);
            if (buyerRef != null)
            {
                WriteRamElement(w, "BuyerReference", buyerRef);
            }

            WriteTradeParty(w, "SellerTradeParty", invoice.Seller!, isSeller: true, invoice.Profile);
            WriteTradeParty(w, "BuyerTradeParty", invoice.Buyer!, isSeller: false, invoice.Profile);

            w.WriteEndElement();
        }

        private static void WriteTradeParty(XmlWriter w, string elementName, ZugFerdParty party, bool isSeller, ZugFerdProfile profile)
        {
            bool allowContact = isSeller && (profile == ZugFerdProfile.En16931 || profile == ZugFerdProfile.XRechnung);
            w.WriteStartElement("ram", elementName, NsRam);

            string? partyId = ZugFerdTotals.TrimOrNull(party.PartyId);
            if (partyId != null)
            {
                WriteRamElement(w, "ID", partyId);
            }

            WriteRamElement(w, "Name", party.Name.Trim());

            if (allowContact)
            {
                string? contactName = ZugFerdTotals.TrimOrNull(party.ContactName);
                string? contactPhone = ZugFerdTotals.TrimOrNull(party.ContactPhone);
                string? contactEmail = ZugFerdTotals.TrimOrNull(party.ContactEmail);
                if (contactName != null || contactPhone != null || contactEmail != null)
                {
                    w.WriteStartElement("ram", "DefinedTradeContact", NsRam);
                    if (contactName != null) WriteRamElement(w, "PersonName", contactName);
                    if (contactPhone != null)
                    {
                        w.WriteStartElement("ram", "TelephoneUniversalCommunication", NsRam);
                        WriteRamElement(w, "CompleteNumber", contactPhone);
                        w.WriteEndElement();
                    }
                    if (contactEmail != null)
                    {
                        w.WriteStartElement("ram", "EmailURIUniversalCommunication", NsRam);
                        WriteRamElement(w, "URIID", contactEmail);
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();
                }
            }

            w.WriteStartElement("ram", "PostalTradeAddress", NsRam);
            string? postal = ZugFerdTotals.TrimOrNull(party.PostalCode);
            string? street = ZugFerdTotals.TrimOrNull(party.Street);
            string? additional = ZugFerdTotals.TrimOrNull(party.AdditionalAddress);
            string? city = ZugFerdTotals.TrimOrNull(party.City);
            if (postal != null) WriteRamElement(w, "PostcodeCode", postal);
            if (street != null) WriteRamElement(w, "LineOne", street);
            if (additional != null) WriteRamElement(w, "LineTwo", additional);
            if (city != null) WriteRamElement(w, "CityName", city);
            WriteRamElement(w, "CountryID", party.CountryCode.Trim().ToUpperInvariant());
            w.WriteEndElement();

            string? elecAddr = ZugFerdTotals.TrimOrNull(party.ElectronicAddress);
            string? elecScheme = ZugFerdTotals.TrimOrNull(party.ElectronicAddressScheme);
            if (elecAddr != null && elecScheme != null)
            {
                w.WriteStartElement("ram", "URIUniversalCommunication", NsRam);
                w.WriteStartElement("ram", "URIID", NsRam);
                w.WriteAttributeString("schemeID", SanitizeXml(elecScheme));
                w.WriteString(SanitizeXml(elecAddr));
                w.WriteEndElement();
                w.WriteEndElement();
            }

            if (isSeller)
            {
                string? taxNumber = ZugFerdTotals.TrimOrNull(party.TaxNumber);
                if (taxNumber != null)
                {
                    WriteTaxRegistration(w, "FC", taxNumber);
                }
            }

            string? vatId = ZugFerdTotals.TrimOrNull(party.VatId);
            if (vatId != null)
            {
                WriteTaxRegistration(w, "VA", vatId);
            }

            w.WriteEndElement();
        }

        private static void WriteTaxRegistration(XmlWriter w, string schemeId, string id)
        {
            w.WriteStartElement("ram", "SpecifiedTaxRegistration", NsRam);
            w.WriteStartElement("ram", "ID", NsRam);
            w.WriteAttributeString("schemeID", SanitizeXml(schemeId));
            w.WriteString(SanitizeXml(id));
            w.WriteEndElement();
            w.WriteEndElement();
        }

        private static void WriteHeaderTradeDelivery(XmlWriter w, ZugFerdInvoice invoice)
        {
            w.WriteStartElement("ram", "ApplicableHeaderTradeDelivery", NsRam);
            if (invoice.DeliveryDate.HasValue)
            {
                w.WriteStartElement("ram", "ActualDeliverySupplyChainEvent", NsRam);
                w.WriteStartElement("ram", "OccurrenceDateTime", NsRam);
                WriteUdtDate102(w, invoice.DeliveryDate.Value);
                w.WriteEndElement();
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }

        private static void WriteHeaderTradeSettlement(XmlWriter w, ZugFerdInvoice invoice, ZugFerdTotals totals)
        {
            w.WriteStartElement("ram", "ApplicableHeaderTradeSettlement", NsRam);

            ZugFerdPaymentMeans? pm = invoice.PaymentMeans;
            if (pm != null)
            {
                string? creditorRef = ZugFerdTotals.TrimOrNull(pm.CreditorReferenceId);
                if (creditorRef != null) WriteRamElement(w, "CreditorReferenceID", creditorRef);

                string? paymentRef = ZugFerdTotals.TrimOrNull(pm.PaymentReference);
                if (paymentRef != null) WriteRamElement(w, "PaymentReference", paymentRef);
            }

            string currency = invoice.CurrencyCode.Trim().ToUpperInvariant();
            WriteRamElement(w, "InvoiceCurrencyCode", currency);

            if (pm != null)
            {
                WritePaymentMeans(w, pm, invoice.Profile);
            }

            for (int i = 0; i < totals.TaxBreakdown.Length; i++)
            {
                WriteApplicableTradeTax(w, totals.TaxBreakdown[i]);
            }

            if (invoice.BillingPeriodStart.HasValue || invoice.BillingPeriodEnd.HasValue)
            {
                w.WriteStartElement("ram", "BillingSpecifiedPeriod", NsRam);
                if (invoice.BillingPeriodStart.HasValue)
                {
                    w.WriteStartElement("ram", "StartDateTime", NsRam);
                    WriteUdtDate102(w, invoice.BillingPeriodStart.Value);
                    w.WriteEndElement();
                }
                if (invoice.BillingPeriodEnd.HasValue)
                {
                    w.WriteStartElement("ram", "EndDateTime", NsRam);
                    WriteUdtDate102(w, invoice.BillingPeriodEnd.Value);
                    w.WriteEndElement();
                }
                w.WriteEndElement();
            }

            ZugFerdAllowanceCharge[] docACs = invoice.AllowancesCharges ?? Array.Empty<ZugFerdAllowanceCharge>();
            for (int i = 0; i < docACs.Length; i++)
            {
                WriteAllowanceCharge(w, docACs[i], includeCategoryTax: true);
            }

            string? mandateRef = pm != null ? ZugFerdTotals.TrimOrNull(pm.MandateReference) : null;
            ZugFerdPaymentTerms? pt = invoice.PaymentTerms;
            string? ptDesc = pt != null ? ZugFerdTotals.TrimOrNull(pt.Description) : null;
            DateTime? ptDue = pt != null ? pt.DueDate : null;
            if (ptDesc != null || ptDue.HasValue || mandateRef != null)
            {
                w.WriteStartElement("ram", "SpecifiedTradePaymentTerms", NsRam);
                if (ptDesc != null) WriteRamElement(w, "Description", ptDesc);
                if (ptDue.HasValue)
                {
                    w.WriteStartElement("ram", "DueDateDateTime", NsRam);
                    WriteUdtDate102(w, ptDue.Value);
                    w.WriteEndElement();
                }
                if (mandateRef != null) WriteRamElement(w, "DirectDebitMandateID", mandateRef);
                w.WriteEndElement();
            }

            w.WriteStartElement("ram", "SpecifiedTradeSettlementHeaderMonetarySummation", NsRam);
            WriteRamElement(w, "LineTotalAmount", FormatMoney(totals.LineTotalAmount));
            if (totals.ChargeTotalAmount != 0m)
            {
                WriteRamElement(w, "ChargeTotalAmount", FormatMoney(totals.ChargeTotalAmount));
            }
            if (totals.AllowanceTotalAmount != 0m)
            {
                WriteRamElement(w, "AllowanceTotalAmount", FormatMoney(totals.AllowanceTotalAmount));
            }
            WriteRamElement(w, "TaxBasisTotalAmount", FormatMoney(totals.TaxBasisTotalAmount));

            w.WriteStartElement("ram", "TaxTotalAmount", NsRam);
            w.WriteAttributeString("currencyID", currency);
            w.WriteString(FormatMoney(totals.TaxTotalAmount));
            w.WriteEndElement();

            if (totals.RoundingAmount.HasValue && invoice.Profile != ZugFerdProfile.Basic && invoice.Profile != ZugFerdProfile.BasicWL)
            {
                WriteRamElement(w, "RoundingAmount", FormatMoney(totals.RoundingAmount.Value));
            }
            WriteRamElement(w, "GrandTotalAmount", FormatMoney(totals.GrandTotalAmount));
            if (totals.PrepaidAmount != 0m)
            {
                WriteRamElement(w, "TotalPrepaidAmount", FormatMoney(totals.PrepaidAmount));
            }
            WriteRamElement(w, "DuePayableAmount", FormatMoney(totals.DuePayableAmount));
            w.WriteEndElement(); // SpecifiedTradeSettlementHeaderMonetarySummation

            if (invoice.PrecedingInvoice != null)
            {
                w.WriteStartElement("ram", "InvoiceReferencedDocument", NsRam);
                WriteRamElement(w, "IssuerAssignedID", invoice.PrecedingInvoice.InvoiceNumber.Trim());
                if (invoice.PrecedingInvoice.IssueDate.HasValue)
                {
                    w.WriteStartElement("ram", "FormattedIssueDateTime", NsRam);
                    WriteQdtDate102(w, invoice.PrecedingInvoice.IssueDate.Value);
                    w.WriteEndElement();
                }
                w.WriteEndElement();
            }

            w.WriteEndElement(); // ApplicableHeaderTradeSettlement
        }

        private static void WritePaymentMeans(XmlWriter w, ZugFerdPaymentMeans pm, ZugFerdProfile profile)
        {
            string typeCode = pm.TypeCode.Trim();
            string? iban = ZugFerdTotals.TrimOrNull(pm.Iban);
            string? bic = ZugFerdTotals.TrimOrNull(pm.Bic);
            string? accountName = ZugFerdTotals.TrimOrNull(pm.AccountName);
            bool allowAccountDetails = profile == ZugFerdProfile.En16931 || profile == ZugFerdProfile.XRechnung;

            w.WriteStartElement("ram", "SpecifiedTradeSettlementPaymentMeans", NsRam);
            WriteRamElement(w, "TypeCode", typeCode);

            if (typeCode == "59")
            {
                if (iban != null)
                {
                    w.WriteStartElement("ram", "PayerPartyDebtorFinancialAccount", NsRam);
                    WriteRamElement(w, "IBANID", iban);
                    w.WriteEndElement();
                }
            }
            else if (iban != null)
            {
                w.WriteStartElement("ram", "PayeePartyCreditorFinancialAccount", NsRam);
                WriteRamElement(w, "IBANID", iban);
                if (allowAccountDetails && accountName != null)
                {
                    WriteRamElement(w, "AccountName", accountName);
                }
                w.WriteEndElement();

                if (allowAccountDetails && bic != null)
                {
                    w.WriteStartElement("ram", "PayeeSpecifiedCreditorFinancialInstitution", NsRam);
                    WriteRamElement(w, "BICID", bic);
                    w.WriteEndElement();
                }
            }

            w.WriteEndElement();
        }

        private static void WriteApplicableTradeTax(XmlWriter w, ZugFerdTaxBreakdown tb)
        {
            w.WriteStartElement("ram", "ApplicableTradeTax", NsRam);
            WriteRamElement(w, "CalculatedAmount", FormatMoney(tb.TaxAmount));
            WriteRamElement(w, "TypeCode", "VAT");
            string? reason = ZugFerdTotals.TrimOrNull(tb.TaxExemptionReason);
            if (reason != null) WriteRamElement(w, "ExemptionReason", reason);
            WriteRamElement(w, "BasisAmount", FormatMoney(tb.BasisAmount));
            WriteRamElement(w, "CategoryCode", tb.TaxCategoryCode);
            string? reasonCode = ZugFerdTotals.TrimOrNull(tb.TaxExemptionReasonCode);
            if (reasonCode != null) WriteRamElement(w, "ExemptionReasonCode", reasonCode);
            if (tb.TaxCategoryCode != "O")
            {
                WriteRamElement(w, "RateApplicablePercent", FormatPercent(tb.TaxRatePercent));
            }
            w.WriteEndElement();
        }

        private static void WriteAllowanceCharge(XmlWriter w, ZugFerdAllowanceCharge ac, bool includeCategoryTax)
        {
            w.WriteStartElement("ram", "SpecifiedTradeAllowanceCharge", NsRam);

            w.WriteStartElement("ram", "ChargeIndicator", NsRam);
            w.WriteElementString("udt", "Indicator", NsUdt, ac.IsCharge ? "true" : "false");
            w.WriteEndElement();

            if (ac.Percent.HasValue)
            {
                WriteRamElement(w, "CalculationPercent", FormatPercent(ac.Percent.Value));
            }
            if (ac.BaseAmount.HasValue)
            {
                WriteRamElement(w, "BasisAmount", FormatMoney(ZugFerdTotals.RoundMoney(ac.BaseAmount.Value)));
            }
            WriteRamElement(w, "ActualAmount", FormatMoney(ZugFerdTotals.RoundMoney(ac.Amount)));

            string? reasonCode = ZugFerdTotals.TrimOrNull(ac.ReasonCode);
            if (reasonCode != null) WriteRamElement(w, "ReasonCode", reasonCode);

            string? reason = ZugFerdTotals.TrimOrNull(ac.Reason);
            if (reason != null) WriteRamElement(w, "Reason", reason);

            if (includeCategoryTax)
            {
                string cat = ZugFerdTotals.NormalizeCode(ac.TaxCategoryCode);
                w.WriteStartElement("ram", "CategoryTradeTax", NsRam);
                WriteRamElement(w, "TypeCode", "VAT");
                WriteRamElement(w, "CategoryCode", cat);
                if (cat != "O")
                {
                    WriteRamElement(w, "RateApplicablePercent", FormatPercent(ac.TaxRatePercent));
                }
                w.WriteEndElement();
            }

            w.WriteEndElement();
        }

        private static void WriteRamElement(XmlWriter w, string localName, string value)
        {
            w.WriteElementString("ram", localName, NsRam, SanitizeXml(value));
        }

        private static string SanitizeXml(string value)
        {
            if (string.IsNullOrEmpty(value)) return value;
            StringBuilder? sb = null;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c >= 0xD800 && c <= 0xDBFF)
                {
                    if (i + 1 < value.Length && value[i + 1] >= 0xDC00 && value[i + 1] <= 0xDFFF)
                    {
                        if (sb != null) { sb.Append(c); sb.Append(value[i + 1]); }
                        i++;
                        continue;
                    }
                    if (sb == null) { sb = new StringBuilder(value.Length); sb.Append(value, 0, i); }
                    continue;
                }
                if ((c >= 0xDC00 && c <= 0xDFFF)
                    || (c < 0x20 && c != '\t' && c != '\n' && c != '\r')
                    || c == 0xFFFE || c == 0xFFFF)
                {
                    if (sb == null) { sb = new StringBuilder(value.Length); sb.Append(value, 0, i); }
                    continue;
                }
                if (sb != null) sb.Append(c);
            }
            return sb == null ? value : sb.ToString();
        }

        private static void WriteUdtDate102(XmlWriter w, DateTime date)
        {
            w.WriteStartElement("udt", "DateTimeString", NsUdt);
            w.WriteAttributeString("format", "102");
            w.WriteString(date.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
            w.WriteEndElement();
        }

        private static void WriteQdtDate102(XmlWriter w, DateTime date)
        {
            w.WriteStartElement("qdt", "DateTimeString", NsQdt);
            w.WriteAttributeString("format", "102");
            w.WriteString(date.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
            w.WriteEndElement();
        }

        private static string GetGuidelineId(ZugFerdProfile profile)
        {
            switch (profile)
            {
                case ZugFerdProfile.BasicWL: return GuidelineBasicWL;
                case ZugFerdProfile.Basic: return GuidelineBasic;
                case ZugFerdProfile.En16931: return GuidelineEn16931;
                case ZugFerdProfile.XRechnung: return GuidelineXRechnung30;
                default: return GuidelineEn16931;
            }
        }

        private static string GetFacturXConformanceLevel(ZugFerdProfile profile)
        {
            switch (profile)
            {
                case ZugFerdProfile.BasicWL: return "BASIC WL";
                case ZugFerdProfile.Basic: return "BASIC";
                case ZugFerdProfile.En16931: return "EN 16931";
                case ZugFerdProfile.XRechnung: return "XRECHNUNG";
                default: return "EN 16931";
            }
        }

        private static string FormatMoney(decimal value) =>
            value.ToString("0.00", CultureInfo.InvariantCulture);

        private static string FormatPercent(decimal value) =>
            TrimDecimal(value, minDecimals: 2, maxDecimals: 2);

        private static string FormatPrice(decimal value) =>
            TrimDecimal(value, minDecimals: 2, maxDecimals: 4);

        private static string FormatQuantity(decimal value) =>
            TrimDecimal(value, minDecimals: 0, maxDecimals: 4);

        private static string TrimDecimal(decimal value, int minDecimals, int maxDecimals)
        {
            decimal rounded = decimal.Round(value, maxDecimals, MidpointRounding.AwayFromZero);
            string fmt = maxDecimals == 0 ? "0" : "0." + new string('0', maxDecimals);
            string s = rounded.ToString(fmt, CultureInfo.InvariantCulture);
            if (maxDecimals == 0) return s;

            int dot = s.IndexOf('.');
            if (dot < 0) return s;

            int end = s.Length - 1;
            int minEnd = minDecimals == 0 ? dot - 1 : dot + minDecimals;
            while (end > minEnd && s[end] == '0')
            {
                end--;
            }
            if (end == dot) end--;
            return s.Substring(0, end + 1);
        }
    }
}
