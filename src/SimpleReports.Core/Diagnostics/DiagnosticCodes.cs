using System.Collections.Generic;

namespace SimpleReports.Diagnostics
{
    /// <summary>
    /// The catalogue of diagnostic codes (architecture §11). Codes are stable and never reused;
    /// a test checks that every code the engine emits is listed here.
    /// Ranges: SR1xxx definition, SR2xxx formulas, SR3xxx data, SR4xxx layout, fonts and images,
    /// SR5xxx output and printing, SR9xxx internal errors.
    /// </summary>
    public static class DiagnosticCodes
    {
        // ---------------------------------------------------------------- SR1xxx definition
        public const string SchemaViolation = "SR1001";
        public const string NotReadable = "SR1002";
        public const string DtdProhibited = "SR1003";
        public const string FileTooLarge = "SR1004";
        public const string UnknownStyle = "SR1010";
        public const string StyleCycle = "SR1011";
        public const string DuplicateName = "SR1020";
        public const string UnknownGroup = "SR1021";
        public const string InvalidPageSize = "SR1022";
        public const string InvalidToSection = "SR1023";
        public const string LinkFieldNotDeclared = "SR1024";
        public const string InvalidSubreportLink = "SR1025";
        public const string TextNotAllowed = "SR1026";
        public const string NestedSubreport = "SR1027";
        public const string SampleDataColumn = "SR1028";
        public const string UnknownField = "SR1101";
        public const string UnknownParameter = "SR1102";
        public const string UnknownFormula = "SR1103";
        public const string NoSuchParameter = "SR1104";
        public const string ParameterConversion = "SR1105";
        public const string SummaryGroupMissing = "SR1106";
        public const string UnknownRunningTotal = "SR1107";
        public const string ParameterWithoutValue = "SR1108";
        public const string OutsideSection = "SR1201";
        public const string Overlap = "SR1202";
        public const string BeyondPrintableWidth = "SR1203";
        public const string NotSupportedYet = "SR1901";
        public const string IgnoredYet = "SR1902";

        // ---------------------------------------------------------------- SR2xxx formulas
        public const string FormulaSyntax = "SR2001";
        public const string UnknownFunction = "SR2002";
        public const string WrongArguments = "SR2003";
        public const string TypeMismatch = "SR2101";
        public const string FormulaCycle = "SR2102";
        public const string SummaryOfPrintTimeFormula = "SR2103";
        public const string DataPhaseFormula = "SR2104";
        public const string UntranslatedFormula = "SR2201";
        public const string FormulaRuntime = "SR2501";

        // ---------------------------------------------------------------- SR3xxx data
        public const string SqlError = "SR3001";
        public const string NoTables = "SR3002";
        public const string InvalidLinks = "SR3003";
        public const string NoDataSource = "SR3004";
        public const string RowLimit = "SR3010";
        public const string MissingColumn = "SR3020";
        public const string DataConversion = "SR3021";
        public const string InvalidData = "SR3022";
        public const string ColumnType = "SR3023";
        public const string CsvFile = "SR3024";
        public const string CsvColumn = "SR3025";
        public const string InvalidIdentifier = "SR3101";

        // ---------------------------------------------------------------- SR4xxx layout, fonts, images
        public const string FontFallback = "SR4001";
        public const string FontNotFound = "SR4002";
        public const string MissingGlyph = "SR4003";
        public const string ImageOutsideBaseFolder = "SR4010";
        public const string ImageNotReadable = "SR4011";
        public const string PageCountNotStable = "SR4020";
        public const string BlockCut = "SR4030";

        // ---------------------------------------------------------------- SR5xxx output, printing
        public const string PrinterNotValid = "SR5001";
        public const string OutputNotWritable = "SR5002";
        public const string NoPages = "SR5003";
        public const string UnknownPageModelVersion = "SR5010";
        public const string InvalidPageModel = "SR5011";
        public const string PageModelFile = "SR5012";
        public const string ImageNotUsable = "SR5013";
        public const string ForeignFontResolver = "SR5020";
        public const string PrinterFontMismatch = "SR5030";
        public const string ReferencePdf = "SR5040";
        public const string InvalidAttachmentName = "SR5050";
        public const string EmptyAttachmentContent = "SR5051";
        public const string InvalidAttachmentMimeType = "SR5052";
        public const string InvalidFacturXXml = "SR5053";
        public const string FacturXProfileMismatch = "SR5054";
        public const string ConflictingPdfOptions = "SR5055";

        // ---------------------------------------------------------------- SR6xxx electronic invoices (ZUGFeRD / Factur-X / XRechnung)
        public const string InvoiceNull = "SR6001";
        public const string MissingInvoiceNumber = "SR6002";
        public const string InvalidIssueDate = "SR6003";
        public const string InvalidInvoiceTypeCode = "SR6004";
        public const string InvalidCurrencyCode = "SR6005";
        public const string MissingSeller = "SR6006";
        public const string MissingBuyer = "SR6007";
        public const string MissingPartyName = "SR6008";
        public const string InvalidCountryCode = "SR6009";
        public const string MissingSellerTaxIdentifier = "SR6010";
        public const string InvalidBillingPeriod = "SR6011";
        public const string MissingBuyerReference = "SR6020";
        public const string MissingSellerContact = "SR6021";
        public const string MissingElectronicAddress = "SR6022";
        public const string MissingPaymentInstructions = "SR6023";
        public const string LinesNotAllowedInProfile = "SR6024";
        public const string NoInvoiceLines = "SR6030";
        public const string MissingLineId = "SR6031";
        public const string MissingItemName = "SR6032";
        public const string MissingUnitCode = "SR6033";
        public const string InvalidNetUnitPrice = "SR6034";
        public const string InvalidTaxCategory = "SR6035";
        public const string InvalidTaxRate = "SR6036";
        public const string MissingTaxExemptionReason = "SR6037";
        public const string InvalidAllowanceCharge = "SR6038";
        public const string InvalidNote = "SR6039";
        public const string InvalidPaymentMeansTypeCode = "SR6050";
        public const string MissingPaymentIban = "SR6051";
        public const string MissingDirectDebitMandate = "SR6052";
        public const string InvalidPrecedingInvoice = "SR6053";
        public const string LineNetAmountMismatch = "SR6070";
        public const string GrandTotalMismatch = "SR6071";

        // ---------------------------------------------------------------- SR9xxx internal
        public const string Internal = "SR9000";

        /// <summary>A one-line description of every code, for documentation and tooling.</summary>
        public static readonly IReadOnlyDictionary<string, string> Descriptions = new Dictionary<string, string>
        {
            [SchemaViolation] = "The file does not follow the schema: unknown element or attribute, missing required attribute, invalid value.",
            [NotReadable] = "The report file does not exist or is not well-formed XML.",
            [DtdProhibited] = "The file contains a DTD or an entity declaration; they are not allowed (security).",
            [FileTooLarge] = "The file is larger than the size limit.",
            [UnknownStyle] = "An element or a style refers to a style that does not exist.",
            [StyleCycle] = "A style is based on itself, directly or through other styles.",
            [DuplicateName] = "Two items of the same kind have the same name.",
            [UnknownGroup] = "A section, summary or running total refers to a group that does not exist.",
            [InvalidPageSize] = "The page size is given both by name and by width/height, or width or height is missing or not positive.",
            [InvalidToSection] = "A spanning line or box refers to a section that does not exist or does not follow its own section.",
            [LinkFieldNotDeclared] = "A table link uses a field that is not declared in <Data>.",
            [InvalidSubreportLink] = "A subreport link refers to a parameter the subreport does not declare, or is not a plain field.",
            [TextNotAllowed] = "The element takes no text content.",
            [NestedSubreport] = "A subreport contains another subreport; Crystal allows one level.",
            [SampleDataColumn] = "A column of <SampleData> is not a field declared in <Data>; it is ignored.",
            [UnknownField] = "A formula refers to a field that is not declared in <Data>.",
            [UnknownParameter] = "A formula refers to a parameter that is not declared.",
            [UnknownFormula] = "A formula refers to a formula that is not declared.",
            [NoSuchParameter] = "A value was passed for a parameter the report does not have.",
            [ParameterConversion] = "A parameter value cannot be converted to the parameter's type.",
            [SummaryGroupMissing] = "A summary refers to a field or formula that no group is on.",
            [UnknownRunningTotal] = "A formula refers to a running total or summary {#name} that is not declared.",
            [ParameterWithoutValue] = "A parameter has no value and no default.",
            [OutsideSection] = "An element extends beyond the top or bottom of its section.",
            [Overlap] = "Two text elements overlap and neither is conditionally suppressed.",
            [BeyondPrintableWidth] = "An element extends beyond the printable width of the page.",
            [NotSupportedYet] = "The report uses a feature this engine version does not render yet.",
            [IgnoredYet] = "The report uses a feature this engine version ignores; the output may differ from Crystal.",
            [FormulaSyntax] = "A formula has a syntax error.",
            [UnknownFunction] = "A formula calls a function that is not in the function library.",
            [WrongArguments] = "A function is called with the wrong number or kind of arguments.",
            [TypeMismatch] = "A formula has the wrong type for its use.",
            [FormulaCycle] = "Formulas refer to each other in a cycle, or nest more than 64 deep.",
            [SummaryOfPrintTimeFormula] = "A summary is over a formula that uses page numbers, Previous/Next, running totals or another summary.",
            [DataPhaseFormula] = "The record selection, a group or a sort key uses a value that is only known later: a summary, a running total, Previous/Next or a page number.",
            [UntranslatedFormula] = "A formula is marked untranslated by the converter and must be rewritten.",
            [FormulaRuntime] = "A formula failed at runtime, e.g. division by zero.",
            [SqlError] = "The database cannot be reached, a table or column is missing, access is denied, the query timed out, or the database returned another error.",
            [NoTables] = "The report reads data but declares no tables.",
            [InvalidLinks] = "The table links do not connect all tables to the first one, or form a cycle.",
            [NoDataSource] = "The report reads data, but the engine has no data provider and the host set no data (SetData, SetSubreportData).",
            [RowLimit] = "The report reads more rows than the row limit.",
            [MissingColumn] = "Data supplied by the host (SetData, JSON, CSV, a registered table) has no column for a field the report uses, or no data is registered for a table.",
            [DataConversion] = "A value in data supplied by the host or in <SampleData> cannot be converted to the type the report declares for its field.",
            [InvalidData] = "JSON or CSV data (a data file or <SampleData>) is malformed or not shaped as rows.",
            [ColumnType] = "A database column has a type that does not fit the type the report declares for its field, or a link joins fields of different kinds in memory.",
            [CsvFile] = "The CSV file of a table does not exist or cannot be read.",
            [CsvColumn] = "The CSV file of a table has no column for a field the report uses.",
            [InvalidIdentifier] = "A table or field name is not a valid SQL identifier, or a table name is not a plain file name (CSV folder).",
            [FontFallback] = "A font is not installed; a metric-compatible fallback is used.",
            [FontNotFound] = "A font is not found and there is no fallback.",
            [MissingGlyph] = "A character is not in the element's font; it prints as the font's missing-glyph box.",
            [ImageOutsideBaseFolder] = "An image path is absolute, a UNC path, or leaves the report's folder.",
            [ImageNotReadable] = "An image file is missing, cannot be read, or is not a BMP, JPEG or PNG file.",
            [PageCountNotStable] = "The page count did not converge after three layout passes.",
            [BlockCut] = "An element with keepTogether is taller than the page body and is split across pages.",
            [PrinterNotValid] = "The printer does not exist or is not valid.",
            [OutputNotWritable] = "The output file cannot be written: the folder does not exist, access is denied, or the file is in use.",
            [NoPages] = "The report has no pages to write: it suppresses printing when there are no records (suppressIfNoRecords), and there are none.",
            [UnknownPageModelVersion] = "The Page Model has an unknown major version.",
            [InvalidPageModel] = "A Page Model JSON file is not valid: invalid JSON, a missing or unknown property, or a wrong value.",
            [PageModelFile] = "A font or image file of a Page Model is not found (for Page Model JSON: in the given folders), or its content differs from the hash.",
            [ImageNotUsable] = "An image file cannot be used in a PDF: it is damaged or of a type that is not supported.",
            [ForeignFontResolver] = "Another component set PDFsharp's global font resolver.",
            [PrinterFontMismatch] = "The printer's font does not match the Page Model's font file.",
            [ReferencePdf] = "The reference PDF of sr diff cannot be read.",
            [InvalidAttachmentName] = "An attachment file name is empty, contains path separators or control characters, or duplicates another attachment.",
            [EmptyAttachmentContent] = "An attachment payload is null or empty.",
            [InvalidAttachmentMimeType] = "An attachment MIME type is empty or not a valid type/subtype token.",
            [InvalidFacturXXml] = "A Factur-X XML payload is not well-formed XML, contains a DTD, or does not have a CrossIndustryInvoice root element.",
            [FacturXProfileMismatch] = "The Factur-X conformance level contradicts the XML guideline ID or is unrecognized when auto-detecting.",
            [ConflictingPdfOptions] = "PDF export options are inconsistent (for example Factur-X metadata with Standard conformance, missing attachment, or invalid UTC offset).",
            [InvoiceNull] = "The e-invoice object is null.",
            [MissingInvoiceNumber] = "The e-invoice number (BT-1) is empty.",
            [InvalidIssueDate] = "The e-invoice issue date (BT-2) is missing or invalid.",
            [InvalidInvoiceTypeCode] = "The e-invoice type code (BT-3) is empty or unsupported.",
            [InvalidCurrencyCode] = "The e-invoice currency code (BT-5) is not a valid 3-letter ISO 4217 code.",
            [MissingSeller] = "The e-invoice seller party (BG-4) is missing.",
            [MissingBuyer] = "The e-invoice buyer party (BG-7) is missing.",
            [MissingPartyName] = "An e-invoice party name (BT-27 or BT-44) is empty.",
            [InvalidCountryCode] = "An e-invoice party country code (BT-40 or BT-55) is not a valid 2-letter ISO 3166-1 alpha-2 code.",
            [MissingSellerTaxIdentifier] = "The e-invoice seller has neither a VAT ID (BT-31) nor a tax registration number (BT-32).",
            [InvalidBillingPeriod] = "The e-invoice billing period end date (BT-74) is earlier than the start date (BT-73).",
            [MissingBuyerReference] = "XRechnung requires a non-empty buyer reference / Leitweg-ID (BT-10).",
            [MissingSellerContact] = "XRechnung requires seller contact name, phone, and email (BG-6).",
            [MissingElectronicAddress] = "XRechnung requires an electronic address and scheme for both seller (BT-34) and buyer (BT-49).",
            [MissingPaymentInstructions] = "XRechnung requires payment means (BG-16) or payment terms (BT-20 / BT-9).",
            [LinesNotAllowedInProfile] = "The BASIC WL profile does not allow invoice line items.",
            [NoInvoiceLines] = "The e-invoice has no line items (at least one line is required for BASIC, EN 16931, and XRechnung).",
            [MissingLineId] = "An e-invoice line has an empty or duplicate line identifier (BT-126).",
            [MissingItemName] = "An e-invoice line has an empty item name (BT-153).",
            [MissingUnitCode] = "An e-invoice line has an empty unit of measure code (BT-130).",
            [InvalidNetUnitPrice] = "An e-invoice line has a negative net unit price (BT-146); use a negative quantity for credit lines.",
            [InvalidTaxCategory] = "An e-invoice line or allowance/charge has an unsupported VAT category code (expected S, Z, E, AE, K, G, or O).",
            [InvalidTaxRate] = "An e-invoice VAT rate percent is invalid for its VAT category (must be > 0 for S and 0 for Z, E, AE, K, G, O).",
            [MissingTaxExemptionReason] = "VAT categories E, O, AE, K, and G require a tax exemption reason (BT-120) or reason code (BT-121).",
            [InvalidAllowanceCharge] = "An e-invoice allowance or charge is null, has a negative amount, or is missing a reason.",
            [InvalidNote] = "An e-invoice note is null or has empty content (BT-22).",
            [InvalidPaymentMeansTypeCode] = "Payment means type code (BT-81) is empty.",
            [MissingPaymentIban] = "SEPA credit transfer (58) and SEPA direct debit (59) require an IBAN.",
            [MissingDirectDebitMandate] = "SEPA direct debit (59) requires both CreditorReferenceId (BT-90) and MandateReference (BT-89).",
            [InvalidPrecedingInvoice] = "Preceding invoice reference (BG-3) has an empty invoice number (BT-25).",
            [LineNetAmountMismatch] = "An e-invoice line's explicit LineNetAmount (BT-131) does not match its calculated net amount.",
            [GrandTotalMismatch] = "The computed e-invoice grand total (BT-112) does not match the expected printed grand total.",
            [Internal] = "Unexpected error: a bug in SimpleReports.",
        };
    }
}
