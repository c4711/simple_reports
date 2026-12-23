# SimpleReports – Electronic Invoices Specification (B1 & B2)

Status: **v1.0 (Decided)** (2026-12-15) · Backlog items: [B1](backlog.md#b1--embed-xml-files-into-pdf-documents-for-electronic-invoices) and [B2](backlog.md#b2--generate-and-embed-a-valid-zugferd-file-through-the-api) · Based on: [feature_description.md](feature_description.md) v1.20, [architecture.md](architecture.md) v1.31, [K1b check report](checks/K1b_pdfa3.md)

**Since WP31 (2026-12-23):** an own PDF writer writes the PDF/A-3b files, with the same content (architecture AD49). What this document says about PDFsharp and its post-save update is history.

Changes in v1.0 (2026-12-15): Folded in all remaining owner decisions (`EI-Q9`…`EI-Q14`, all as recommended): B1 types extend `SimpleReports.Pdf.PdfOptions` (`EI-Q9`), preview `Save as PDF…` supports `PdfOptions` (`EI-Q10`), RGBA PNG transparency handled via PDF/A-3b `/Group` probe (`EI-Q11`), deterministic UTC `Z` / optional `UtcOffset` timestamps and `ForFacturX` profile auto-detection/cross-check (`EI-Q12`), `Diagnostic[]` + `SR5050`–`SR5059` / `SR6xxx` error contract (`EI-Q13`), and full 0 %-VAT exemption reasons, `BG-3` preceding invoice, line allowances/charges, and `AD46` 0-page behavior (`EI-Q14`). All 14 open questions (`EI-Q1`…`EI-Q14`) are decided; ready for `architecture.md` updates and implementation planning.

This document specifies **B1** (PDF/A-3b output with embedded XML / associated files) and **B2** (programmatic generation and embedding of valid ZUGFeRD / Factur-X EN 16931 and XRechnung 3.0 electronic invoices). **Delivery order (`EI-Q8`):** B1 is implemented first; B2 follows in a separate work package.

---

## 1. Goals & Non-Goals

### Goals
1. **Replace virtual e-invoice PDF printers (B1):** Allow hosts that already construct `factur-x.xml` (such as Host A's e-invoice workflow, K12) to call `SimpleReports` directly to produce a valid **PDF/A-3b** container with the XML embedded and properly associated, eliminating the virtual printer round-trip and file-race bugs.
2. **First-class ZUGFeRD / Factur-X generation (B2):** Provide a clean, strongly typed, VB.NET-friendly API to construct a valid **UN/CEFACT Cross Industry Invoice (CII)** XML document (`factur-x.xml`), verify its schema/business rules, and embed it into the rendered invoice PDF in one step.
3. **Preserve SimpleReports' core invariants:**
   - **Determinism (G5, AD24):** Identical inputs (`PageModel` + `RenderRequest.Now` + attachment/invoice data) produce byte-identical PDFs within each runtime (identical after stream decompression across `net48` and `net10.0`).
   - **Core isolation (AD2):** `SimpleReports.Core` remains dependency-free and knows nothing about PDF/A-3 or invoice semantics.
   - **Pure managed `AnyCPU` (T-HOST-02):** Zero native binaries in shipped packages; works in `net48` x86/x64 and `net10.0`.
   - **VB.NET-friendly public API (`architecture.md` §10):** No generics in public types (arrays instead of `IReadOnlyList<T>`), no `ref struct`, no extension methods, no optional-parameter-only overloads, no async-only members.
   - **Banned-API discipline (`src/BannedSymbols.txt`):** All timestamps, document IDs, and formatting derive from explicit inputs (`Now`, `Culture`, content hashes), never `DateTime.Now`, `Guid.NewGuid`, or `CultureInfo.CurrentCulture`.
   - **MIT-compatible licensing (AD23):** PDFsharp stays pinned at **6.2.4** (MIT); any new dependency or ICC profile must be MIT/Apache-2.0/BSD/CC0/public-domain compatible.

### Non-Goals
- Inferring invoice semantics (tax categories, line totals, payment means) automatically from arbitrary report visual elements.
- Reading/parsing incoming ZUGFeRD PDFs (write/produce only, unless decided otherwise).
- Digital PDF signatures (PAdES) or EDI formats other than CII (UBL / Peppol BIS is out of scope unless B2 expands).

---

## 2. Architecture & Package Boundaries

```mermaid
flowchart LR
    Host["Host Application (VB.NET net48 / C# net10.0)"]
    Facade["SimpleReports (Facade)"]
    Core["SimpleReports.Core (unchanged)"]
    Pdf["SimpleReports.Pdf (B1: PDF/A-3b + /AF + XMP)"]
    Zug["SimpleReports.ZugFerd (B2: Invoice model + CII writer)"]

    Host --> Facade
    Host -. optional B2 .-> Zug
    Facade --> Core
    Facade --> Pdf
    Pdf --> Core
    Zug --> Pdf
```

- **`SimpleReports.Core`:** Untouched. Layout and `PageModel` carry no e-invoice concepts.
- **`SimpleReports.Pdf` (B1, `EI-Q9`):** Owns `PdfConformance`, `PdfAttachmentRelationship`, `PdfAttachment`, `FacturXMetadata`, and extends the existing `SimpleReports.Pdf.PdfOptions` with PDF/A-3b conformance, embedded associated files (`/AF`, `AFRelationship`, MIME subtype, `/Params`), sRGB ICC `OutputIntent`, and deterministic XMP metadata written via the post-save incremental update already proven in [K1b_pdfa3.md](checks/K1b_pdfa3.md).
- **`SimpleReports` (Facade, B1, `EI-Q2`, `EI-Q9`, `EI-Q10`):** Accepts `SimpleReports.Pdf.PdfOptions` on `Report.RenderPdf` and `Report.TryRenderPdf` (and optionally via `PreviewOptions.PdfOptions` / `Report.PdfOptions` so preview "Save as PDF…" produces identical PDF/A-3b bytes, `T-GDI-04`).
- **`SimpleReports.ZugFerd` (B2, separate optional NuGet package):** Depends on `SimpleReports.Pdf` (and `SimpleReports.Core`), never on `WinForms` or `Data.SqlServer`. Holds the invoice domain model (`ZugFerdInvoice`, parties, addresses, line items, VAT breakdown, allowances/charges, payment terms), CII XML serializer, `Diagnostic[]` validator, and `ZugFerdWriter.ToPdfOptions(...)` returning `SimpleReports.Pdf.PdfOptions`. Hosts that only need B1 do not ship B2.

---

## 3. B1 Specification – PDF/A-3b & Embedded XML

### 3.1 PDF/A-3b Container Requirements (ISO 19005-3)
Proven against **veraPDF 1.30.4** (flavour `3b`) in [K1b_pdfa3.md](checks/K1b_pdfa3.md):

1. **Color space, OutputIntent & PNG transparency (`EI-Q1`, `EI-Q11`):**
   - Bundle a CC0 / public-domain **sRGB ICC v2 profile** (`sRGB-elle-V2-srgbtrc.icc`, ~3 KB, attribution in `THIRD-PARTY-NOTICES.md`) as an embedded resource in `SimpleReports.Pdf` and write it as a `/GTS_PDFA1` `OutputIntent` with `OutputConditionIdentifier = "sRGB"`, so `DeviceRGB` drawing operations satisfy veraPDF rule `6.2.4.3`.
   - **PNG alpha (`EI-Q11`):** Run an RGBA PNG probe against veraPDF `3b` at the start of B1; emit `/Group << /S /Transparency /CS /DeviceRGB >>` on PDF/A-3b pages via PDFsharp's `PdfPage.Elements` API (or composite alpha onto white if PDFsharp's `/SMask` still fails any veraPDF rule), verified in `T-EI-01`.
2. **Embedded file & Associated File (`/AF`) entries:**
   - Create an embedded file stream (`/Type /EmbeddedFile`) with:
     - `/Subtype` = MIME type as a PDF Name (e.g. `/text#2Fxml` for `text/xml` via PDFsharp `SetName("/Subtype", "/text/xml")`);
     - `/Params` dictionary containing `/Size` and deterministic `/ModDate` (derived from `PdfOptions.CreationDate` + `UtcOffset`, never wall-clock time).
   - Create a File Specification dictionary (`/Type /Filespec`) with `/F`, `/UF` (Unicode filename, e.g. `factur-x.xml`), `/Desc`, `/EF << /F … /UF … >>`, and `/AFRelationship` (`/Alternative`, `/Data`, `/Source`, `/Supplement`, or `/Unspecified`).
   - Register the filespec in both the document's `/Names /EmbeddedFiles` name tree and the catalog's `/AF` array.
3. **XMP Metadata & Timestamps (Post-Save Incremental Update, `EI-Q3`, `EI-Q12`):**
   - PDFsharp 6.2.4's `PdfDocument.PrepareForSave` unconditionally overwrites `/Metadata` with its own non-PDF/A XMP (`K1b_pdfa3.md`).
   - **Timestamps (`EI-Q12`):** In PDF/A-3b mode, `PdfOptions.CreationDate` is formatted as UTC (`Z`: `D:yyyyMMddHHmmssZ` in `/Info` and `yyyy-MM-ddTHH:mm:ssZ` in XMP) by default, or with an explicit caller-supplied `TimeSpan? UtcOffset` (e.g. `+01'00'` / `+01:00`). Never reads `TimeZoneInfo.Local`.
   - `SimpleReports.Pdf`'s post-save layer (AD23) appends a standard **PDF incremental update** (~60 lines) containing:
     - A new uncompressed XMP metadata stream with:
       - `pdfaid:part = 3`, `pdfaid:conformance = B`;
       - `dc:title`, `xmp:CreatorTool`, `xmp:CreateDate`, `xmp:ModifyDate`, `pdf:Producer` matching the PDF `/Info` dictionary exactly (veraPDF Info/XMP consistency);
       - Deterministic `xmpMM:DocumentID` and `xmpMM:InstanceID` derived from the Page Model + attachment content hash (AD23, G5);
       - For Factur-X / ZUGFeRD attachments: the mandatory **PDF/A Extension Schema** (`pdfaExtension:schemas`) declaring the `fx:` namespace (`urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#`) plus `fx:DocumentType = INVOICE`, `fx:DocumentFileName = factur-x.xml`, `fx:Version = 1.0`, and `fx:ConformanceLevel` (`MINIMUM`, `BASIC WL`, `BASIC`, `EN 16931`, `EXTENDED`, or `XRECHNUNG`).
     - A new catalog revision pointing `/Metadata` to the new XMP object, plus updated `xref` and `trailer`.
4. **Font embedding:** Already satisfied by `SimpleReports.Pdf` (all fonts embedded as TrueType subsets).

### 3.2 Public API (B1, VB.NET-friendly, `EI-Q9`, `EI-Q10`, `EI-Q12`)

```csharp
namespace SimpleReports.Pdf
{
    public enum PdfConformance { Standard = 0, PdfA3b = 1 }

    public enum PdfAttachmentRelationship { Alternative = 0, Data = 1, Source = 2, Supplement = 3, Unspecified = 4 }

    public sealed class PdfAttachment
    {
        public PdfAttachment(string fileName, byte[] content, string mimeType,
                             PdfAttachmentRelationship relationship, string description);
        public string FileName { get; }
        public byte[] Content { get; }
        public string MimeType { get; }
        public PdfAttachmentRelationship Relationship { get; }
        public string Description { get; }
    }

    public sealed class FacturXMetadata
    {
        public FacturXMetadata(string fileName, string conformanceLevel, string version);
        public string FileName { get; }           // e.g. "factur-x.xml"
        public string ConformanceLevel { get; }   // e.g. "EN 16931"
        public string Version { get; }            // e.g. "1.0"
    }

    public sealed class PdfOptions // extends existing SimpleReports.Pdf.PdfOptions
    {
        public PdfOptions(DateTime creationDate);
        public DateTime CreationDate { get; }
        public TimeSpan? UtcOffset { get; set; }  // null => Z (UTC) in PDF/A-3b (EI-Q12)
        public string? Title { get; set; }
        public string? Author { get; set; }
        public PdfConformance Conformance { get; set; }
        public PdfAttachment[] Attachments { get; set; }
        public FacturXMetadata? FacturX { get; set; }

        public static PdfOptions ForFacturX(DateTime creationDate, string xmlPath, string? conformanceLevel = null);
        public static PdfOptions ForFacturX(DateTime creationDate, byte[] xmlBytes, string? conformanceLevel = null);
    }
}
```

Facade overloads on `Report` (using `Report`'s `_preparedNow` when `PdfOptions.CreationDate` is default, or the caller's `PdfOptions`):
- `void RenderPdf(string path, PdfOptions options)`
- `void RenderPdf(Stream output, PdfOptions options)`
- `PdfResult TryRenderPdf(string path, PdfOptions options)`
- `PdfResult TryRenderPdf(Stream output, PdfOptions options)`
- **Preview integration (`EI-Q10`):** `PreviewOptions.PdfOptions` (optional) propagates `PdfOptions` to `PageModelPrinter.ShowPreview` so "Save as PDF…" writes byte-identical PDF/A-3b output (`T-GDI-04`).
- **0-page behavior (`AD46`, `EI-Q14`):** unchanged — `RenderPdf` throws `SR5003` (`NoPages`) and `TryRenderPdf` returns `PageCount = 0` without writing a file.

Convenience factory `PdfOptions.ForFacturX(...)` (`EI-Q12`):
- Sets `Conformance = PdfA3b`, attaches `factur-x.xml` with MIME `text/xml` and relationship `Alternative`, validates well-formed XML + `CrossIndustryInvoice` root element, and either auto-detects `conformanceLevel` from `ram:GuidelineSpecifiedDocumentContextParameter/ram:ID` (when `conformanceLevel == null`) or verifies that an explicitly supplied `conformanceLevel` matches the XML (raising a diagnostic on mismatch).

### 3.3 Diagnostics (B1, `EI-Q13`)
Register stable **`SR5050`–`SR5059`** codes in `DiagnosticCodes.cs` (never reusing codes):
- Invalid attachment filename (empty, path separators, NUL) or empty content.
- Invalid MIME type, malformed XML, missing `CrossIndustryInvoice` root, or `conformanceLevel` mismatch when attaching a Factur-X payload.
- Conflicting options (e.g. `FacturX` metadata set with `Conformance = Standard`, or `FacturX.FileName` not present in `Attachments`).

### 3.4 CLI Support (B1)
Optional CLI flags on `sr render`:
- `--pdfa3` (enables PDF/A-3b conformance)
- `--attach <file>` (and `--facturx <xmlFile> --facturx-profile <level>`) so `sr render` can produce and test PDF/A-3b e-invoices directly from the command line.

---

## 4. B2 Specification – ZUGFeRD / Factur-X Generation

### 4.1 Standards & Profiles
- **Standard:** ZUGFeRD 2.3 / Factur-X 1.0.07 (UN/CEFACT Cross Industry Invoice D16B, `urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100`), which is the current harmonized German/French standard compliant with **EN 16931-1** (mandatory for German B2B e-invoicing since 2025).
- **Target profiles (`EI-Q4`, `EI-Q7`):**
  - **EN 16931 (COMFORT)** — primary full B2B e-invoice profile (`urn:cen.eu:en16931:2017`), with `BASIC` / `BASIC WL` supported as subsets where needed.
  - **XRECHNUNG 3.0** — included in B2 (`ZugFerdProfile.XRechnung` in `ZugFerdWriter.WriteXml(invoice)`): CIUS of EN 16931 (`urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0`), adding `BuyerReference` / Leitweg-ID and seller electronic-address/contact validation over the same CII XML writer.
  - **EXTENDED** — out of scope unless a concrete consumer requests it later.

### 4.2 Structured Invoice Domain Model (`SimpleReports.ZugFerd`)
Plain, VB.NET-friendly immutable/POCO classes (no generics in public signatures; arrays for collections; `decimal` for all monetary amounts and quantities; `DateTime` date-only values formatted in `InvariantCulture` as `yyyyMMdd` with format code `102`):

| Class | Key Fields (EN 16931 BT mapping) |
|---|---|
| `ZugFerdInvoice` | `InvoiceNumber` (BT-1), `IssueDate` (BT-2), `TypeCode` (BT-3: `380` invoice / `381` credit note / `389` self-billed), `CurrencyCode` (BT-5, default `"EUR"`), `BuyerReference` (BT-10), `Profile`, `Seller`, `Buyer`, `DeliveryDate` / `BillingPeriod`, `PrecedingInvoice` (`BG-3`: number + optional issue date, `EI-Q14`), `PaymentMeans`, `PaymentTerms`, `Lines` (`ZugFerdLine[]`), `AllowancesCharges` (`ZugFerdAllowanceCharge[]`), `Notes` (`ZugFerdNote[]`) |
| `ZugFerdParty` | `Name` (BT-27/44), `Street`, `AdditionalAddress`, `PostalCode`, `City`, `CountryCode` (ISO 3166-1 alpha-2), `VatId` (BT-31/48), `TaxNumber` (BT-32), `ElectronicAddress` + scheme (BT-34/49, e.g. `EM` email), `ContactName`, `ContactPhone`, `ContactEmail` |
| `ZugFerdLine` | `LineId` (BT-126), `Description` / `ItemName` (BT-153), `SellerItemId` (BT-155), `Quantity` (BT-129), `UnitCode` (BT-130, UN/ECE Rec 20 e.g. `"C62"` piece, `"LTR"` litre, `"HUR"` hour), `NetUnitPrice` (BT-146), `LineNetAmount` (BT-131), `AllowancesCharges` (line-level `ZugFerdAllowanceCharge[]`, `EI-Q14`), `TaxCategoryCode` (BT-151: `"S"`, `"Z"`, `"E"`, `"AE"`, `"K"`, `"G"`, `"O"`, `EI-Q14`), `TaxRatePercent` (BT-152), `TaxExemptionReason` (BT-120), `TaxExemptionReasonCode` (BT-121) |
| `ZugFerdPaymentMeans` | `TypeCode` (BT-81: `30`/`58` SEPA credit transfer, `59` SEPA direct debit), `Iban` (BT-84/91), `Bic` (BT-86), `CreditorReferenceId` (BT-90), `MandateReference` (BT-89), `PaymentReference` (BT-83) |
| `ZugFerdTotals` | Computed deterministically from `Lines` + `AllowancesCharges` (or explicitly verified if supplied): `LineTotalAmount` (BT-106), `AllowanceTotalAmount` (BT-107), `ChargeTotalAmount` (BT-108), `TaxBasisTotalAmount` (BT-109), `TaxTotalAmount` (BT-110), `GrandTotalAmount` (BT-112), `DuePayableAmount` (BT-115), plus per-rate `ZugFerdTaxBreakdown[]` (carrying `TaxExemptionReason` / `TaxExemptionReasonCode` for `E`/`O`/`AE`/`K`/`G`) |

### 4.3 Built-in Pre-Flight Validation & Error Contract (`EI-Q13`)
Follows AD21 using `SimpleReports.Diagnostics.Diagnostic` and `ReportException` with a dedicated **`SR6001`–`SR6099`** code range:
- `Diagnostic[] ZugFerdValidator.Validate(ZugFerdInvoice invoice)` checks:
  1. **Mandatory EN 16931 / XRechnung 3.0 fields** (invoice number, issue date, seller/buyer name & address, VAT ID or tax number, currency, at least one line, unit codes, tax categories, mandatory `TaxExemptionReason` / `TaxExemptionReasonCode` for `E`/`O`, and `BuyerReference` + seller contact/electronic address for `XRechnung`).
  2. **Arithmetic consistency (BR-CO-10…BR-CO-16):** Every line's `NetUnitPrice × Quantity` ± line allowances/charges (rounded half-away-from-zero to 2 decimals) matches `LineNetAmount`, sum of lines ± document allowances/charges equals `TaxBasisTotalAmount`, per-rate VAT sums equal `TaxTotalAmount`, and `TaxBasisTotalAmount + TaxTotalAmount == GrandTotalAmount`.
  3. **Optional visual/XML total cross-check:** Overload taking the report's printed `decimal expectedGrandTotal` and reporting an `SR6xxx` error if `GrandTotalAmount` differs by even `0.01`.

### 4.4 Deterministic CII XML Writer (`EI-Q9`, `EI-Q13`)
- Writes UTF-8 (without BOM) using `XmlWriter` with invariant formatting (`CultureInfo.InvariantCulture`), deterministic element order per the CII D16B XSD, and zero wall-clock or random values.
- Throwing and non-throwing VB.NET-friendly entry points:
  1. `byte[] ZugFerdWriter.WriteXml(ZugFerdInvoice invoice)` / `ZugFerdXmlResult TryWriteXml(ZugFerdInvoice invoice)` — standalone CII XML (throws `ReportException` or returns `Succeeded` + `XmlBytes` + `Diagnostics`).
  2. `PdfOptions ZugFerdWriter.ToPdfOptions(ZugFerdInvoice invoice, DateTime creationDate)` / `ZugFerdPdfOptionsResult TryToPdfOptions(ZugFerdInvoice invoice, DateTime creationDate)` — produces `SimpleReports.Pdf.PdfOptions` (`Conformance = PdfA3b`, `factur-x.xml` attached, `FacturXMetadata` populated) ready to pass directly to `report.RenderPdf(path, options)`.

---

## 5. Testing & Acceptance Criteria

| Test ID | Scope | Pass Criterion |
|---|---|---|
| **T-EI-01** | B1 PDF/A-3b conformance | Generated PDFs (minimal, multi-page, with PNG/JPEG images, with embedded `factur-x.xml`) pass **veraPDF** flavour `3b` with 0 failed rules. |
| **T-EI-02** | B1 determinism | Byte-identical PDF/A-3b output across repeated runs on `net48` and `net10.0`; identical after stream decompression across runtimes (AD24, G5); zero random UUIDs or wall-clock dates. |
| **T-EI-03** | B1 error handling | Invalid attachment names, empty payloads, malformed XML, or conflicting `FacturX` options return stable `SR5xxx` diagnostics without partial output files. |
| **T-EI-04** | B2 CII XSD + EN 16931 Schematron | Generated XML for standard invoice, credit note, multi-VAT-rate invoice, SEPA direct debit, and allowances/charges passes official UN/CEFACT CII D16B XSD **and** EN 16931 Schematron rules (via Mustang / KoSIT validator in dev/CI tests) with 0 errors. |
| **T-EI-05** | B2 end-to-end hybrid PDF | `report.RenderPdf(path, ZugFerdWriter.ToPdfOptions(invoice))` passes both veraPDF `3b` **and** Mustang / KoSIT hybrid ZUGFeRD validation with 0 errors. |
| **T-EI-06** | Packaging & VB.NET x86 smoke | `tools/check-packages.ps1` (`T-HOST-02`, zero native binaries) and `HostSmoke.VB` (32-bit `net48` x86) exercise both B1 (`ForFacturX`) and B2 (`ZugFerdInvoice` → `RenderPdf`). |

---

## 6. Dependencies & Licensing
- **PDFsharp:** Remains pinned at **6.2.4** (MIT, AD23; confirmed by `EI-Q3` Option A; own minimal writer tracked as Backlog [B8](backlog.md#b8--replace-pdfsharp-624-with-an-own-minimal-pdfa-3b-writer)).
- **sRGB ICC profile (B1, `EI-Q1`):** CC0 / public-domain `sRGB-elle-V2-srgbtrc.icc` (~3 KB), bundled as an embedded resource in `SimpleReports.Pdf` with attribution in `THIRD-PARTY-NOTICES.md`.
- **CII XML generation (B2, `EI-Q5`):** In-house `SimpleReports.ZugFerd` writer over BCL `System.Xml.XmlWriter` — **zero third-party runtime dependencies**.
- **Validators (test-only, never shipped, `EI-Q6`):** Optional dev-only test category (`Category=EInvoice`, auto-detected like `CrystalBridge` and enforceable via `build.ps1 -RequireEInvoice`) using veraPDF + Mustangproject / KoSIT Validator + official EN 16931 Schematron rules; default `dotnet test` runs C# unit/XSD/determinism tests everywhere without requiring Java.

---

## 7. Delivery Order & Estimated Effort (`EI-Q8`)
1. **B1 first (`SimpleReports.Pdf` + `SimpleReports` facade + CLI + tests):** ~2–3 days (K1b already proved the post-save incremental update in ~60 lines); immediately replaces Host A's virtual e-invoice PDF printer.
2. **B2 in a follow-up work package (`SimpleReports.ZugFerd` model + EN 16931 & XRechnung 3.0 CII writer + validator + tests):** ~5–7 days total (~4–6 days EN 16931 + ~1 day XRechnung 3.0 CIUS).

---

## 8. Open Questions

Per `CLAUDE.md` §3, each question lists concrete options, a recommendation, and an empty **Decision** line for the owner.

### EI-Q1 – Freely redistributable sRGB ICC profile (B1)
K1b used Windows' system sRGB profile, which cannot be redistributed in an MIT-licensed NuGet package.

- **(a) Bundle `sRGB2014.icc` (ICC) or `Compact-ICC-Profiles` `sRGB-elle-V2-srgbtrc.icc` (CC0 / public domain, ~3 KB).** Verified against veraPDF `3b` in tests; zero license friction for MIT redistribution; tiny binary footprint.
- **(b) Use Ghostscript / ArgyllCMS `sRGB.icc` (GPL/AGPL or Apache-2.0 depending on source).** Requires careful license provenance check and is larger.
- **(c) Require the host to supply an ICC profile path/bytes at runtime.** Pushes a non-obvious PDF/A detail onto every caller and breaks drop-in usability.

**Recommendation: (a)** — bundle a CC0 / public-domain sRGB v2 profile (`sRGB-elle-V2-srgbtrc.icc`, ~3 KB) as an embedded resource in `SimpleReports.Pdf` with attribution in `THIRD-PARTY-NOTICES.md`, verified by veraPDF `3b`.

**Decision:** Decided 2026-12-15: **(a)** (as recommended — folded into §3.1 and §6).

---

### EI-Q2 – Attachment scope in B1: Factur-X XML only, or arbitrary attachments?
- **(a) General `PdfAttachment[]` + `PdfConformance.PdfA3b` as the low-level primitive, plus `PdfExportOptions.ForFacturX(...)` as a one-line convenience helper.** Supports Factur-X/ZUGFeRD directly while also allowing hosts to embed supplementary files (e.g. CSV/XML data sheets or terms) without changing the API later.
- **(b) Factur-X XML only (`EmbedFacturX(xmlPath, profile)`).** Narrower API surface, but cannot embed a second attachment or non-invoice XML without a breaking/redundant API later.

**Recommendation: (a)** — the PDF/A-3b `/AF` machinery is identical for 1 or N attachments (~10 extra lines), and `ForFacturX(...)` keeps the common call one line.

**Decision:** Decided 2026-12-15: **(a)** (as recommended — folded into §2 and §3.2).

---

### EI-Q3 – PDF/A-3b XMP workaround: incremental update vs. vendored PDFsharp 6.2.4 fork vs. own PDF writer (B1)
- **(a) Post-save incremental update in `SimpleReports.Pdf` (as proven in K1b).** ~60 lines, no forked dependency, keeps NuGet `PDFsharp 6.2.4` untouched, already passes veraPDF `3b`.
- **(b) Vendor and patch PDFsharp 6.2.4 source in the repository.** Cleaner single-xref PDF, but adds full PDFsharp source maintenance and build complexity.
- **(c) Replace PDFsharp with an own minimal PDF writer in `SimpleReports.Pdf`** reduced to the 4 primitives SimpleReports uses (`TextItem`, `LineItem`, `RectItem`, `ImageItem`, plus clipping, underline/strikeout, and native PDF/A-3b).

**Owner evaluation criterion (2026-12-15):** *"More than two days of specifying and coding (assuming coding is done by the agent and specifying with the agent's help) means Option A, otherwise Option C."*

**Brief evaluation of Option C (2026-12-15):**

| Component required for Option C (`netstandard2.0` + `net10.0`, zero third-party deps) | Scope & risk | Estimate (spec + code + test) |
|---|---|---:|
| 1. PDF container, xref, Flate streams, content streams (4 primitives, clip, dash, underline/strikeout) + native PDF/A-3b (`/AF`, `OutputIntent`, XMP) | Straightforward (~600 LOC) | ~0.5–1 day |
| 2. Pure-managed image decoding (no `System.Drawing` on `netstandard2.0`): PNG (filters 0–4, RGB/RGBA alpha compositing for PDF/A-3b, palette, grayscale, interlaced), JPEG SOF header parsing, BMP | Moderate (~450–600 LOC + edge cases) | ~0.5–1 day |
| 3. TrueType binary font subsetting (`T-PDF-02`): `glyf`/`loca` + composite glyph closure, `hmtx`/`head`/`hhea`/`maxp`/`OS/2`/`cmap`/`post`/`name` rebuild with checksums, TTC extraction, `Type0`/`CIDFontType2`/`ToUnicode` CMap/`W` widths array passing **veraPDF `3b`** + PDFium + Adobe Reader | **Main effort & risk driver** (~900–1,200 LOC; `TrueTypeFont.cs` currently reads metrics only, no binary subsetting) | ~1.5–2 days |
| 4. Golden PDF regeneration (`tests/det/samples.sha256`), `T-PDF-01`…`05`, `T-DET-01`…`04`, `T-PERF-02` (1,000-page speed), visual & veraPDF verification on `net48` + `net10.0` | Mandatory full regression gate | ~0.5 day |
| **Total Option C** | | **~3–4.5 days (> 2 days)** |
| **Compare Option A** (PDFsharp 6.2.4 + ~60-line post-save incremental update, already proven in K1b) | Zero font/image rewrite | **~1–2 days** |

**Result under the 2-day criterion: Option (a).** Option C exceeds the 2-day threshold (driven primarily by compliant TrueType binary subsetting + veraPDF font-width/CMap verification and pure-managed PNG/alpha decoding on `netstandard2.0`), whereas Option A is already proven against veraPDF `3b` in K1b and takes ~1–2 days. Option C is tracked separately as Backlog [B8](backlog.md#b8--replace-pdfsharp-624-with-an-own-minimal-pdfa-3b-writer) (referenced from [B5](backlog.md#b5--smaller-deployments-replace-dependencies-with-smaller-alternatives-or-own-code-reduced-to-what-is-used)).

**Decision:** Decided 2026-12-15: **(a)** confirmed (Option C tracked as Backlog B8).

---

### EI-Q4 – ZUGFeRD / Factur-X profiles supported in B2
- **(a) `EN 16931` (COMFORT) first, with `BASIC` / `BASIC WL` as natural subsets.** EN 16931 is the legal minimum for full German B2B e-invoices (UStG §14) and covers 99 % of SMB invoices; `MINIMUM` and `BASIC WL` do **not** qualify as valid B2B e-invoices.
- **(b) `EN 16931` + `EXTENDED` from day one.** Doubles the domain model and test matrix for fields most hosts never use.
- **(c) `MINIMUM` / `BASIC` only.** Insufficient for German B2B e-invoicing compliance.

**Recommendation: (a)** — target **ZUGFeRD 2.3 / Factur-X 1.0 `EN 16931`** as the primary profile (optionally emitting `BASIC` when requested). Add `EXTENDED` only when a concrete consumer needs it.

**Decision:** Decided 2026-12-15: **(a)** (as recommended — folded into §4.1).

---

### EI-Q5 – B2 CII XML writer: in-house vs. third-party library
- **(a) In-house `SimpleReports.ZugFerd` CII writer over `System.Xml.XmlWriter` (zero third-party dependencies).** Full control over VB.NET `net48` API shape (no generics), `BannedSymbols` determinism, MIT licensing, and exact EN 16931 mapping (~800–1,200 LOC).
- **(b) Wrap an existing .NET ZUGFeRD library (e.g. `ZUGFeRD-csharp`, Apache-2.0).** Faster initial delivery for `EXTENDED` fields, but adds a third-party runtime dependency with its own `net48` compatibility, culture/determinism behavior, and upgrade lifecycle.

**Recommendation: (a)** — an EN 16931 CII XML writer is straightforward, self-contained, 100 % deterministic, and keeps SimpleReports' zero-bloat, VB.NET-friendly dependency profile intact.

**Decision:** Decided 2026-12-15: **(a)** (as recommended — folded into §6).

---

### EI-Q6 – External validation tools in automated tests (veraPDF & Mustang / KoSIT)
- **(a) Dev-only optional test category (`Category=EInvoice` or auto-detected like `CrystalBridge` in `build.ps1`), using veraPDF + Mustangproject / KoSIT Validator.** Tests run automatically on machines where the Java-based validators are installed (and can be required via `-RequireEInvoice` in `build.ps1`), while normal `dotnet test` still runs C# unit/XSD/determinism tests everywhere without requiring Java.
- **(b) Require Java + veraPDF + KoSIT on every dev machine / CI runner.** Heavyweight prerequisite for open-source contributors.
- **(c) Pure C# XSD validation only (no veraPDF / no Schematron).** Cannot guarantee real PDF/A-3b or EN 16931 business-rule conformance.

**Recommendation: (a)** — mirrors how `CrystalBridge` and `-RequireSql` already work in `build.ps1`: lightweight default build for contributors, full veraPDF + EN 16931 Schematron gate on the dev PC and release checks.

**Decision:** Decided 2026-12-15: **(a)** (as recommended — folded into §6).

---

### EI-Q7 – Include standalone XRechnung 3.0 (pure XML, no PDF) in B2?
- **(a) Yes — support `ZugFerdProfile.XRechnung` in `ZugFerdWriter.WriteXml(invoice)` alongside `EN 16931`.** XRechnung 3.0 CII is a small CIUS delta over EN 16931 (customization ID + `BuyerReference` / Leitweg-ID + seller electronic address/contact validation, ~100 LOC) and is required for German public-sector (B2G) invoices.
- **(b) No — hybrid PDF/A-3b ZUGFeRD (`EN 16931`) only for now; add XRechnung later.** Smaller initial test surface.

**Recommendation: (a)** — the CII XML structure is shared; adding `XRechnung` mode to `WriteXml` costs very little and makes `SimpleReports.ZugFerd` immediately useful for both B2B and B2G in Germany.

**Decision:** Decided 2026-12-15: **(a)** (as recommended — folded into §4.1 and §7).

---

### EI-Q8 – Scheduling & delivery order (Phase 2 vs. post-v1)
- **(a) Implement B1 first (small, ~2–3 days, immediately useful to replace Host A's virtual e-invoice printer), and implement B2 in a follow-up work package (post-v1 or Phase 2 after WP22/WP23).** Delivers value quickly and keeps B1 decoupled from B2's domain model.
- **(b) Implement B1 and B2 together before public release (WP23).** Stronger headline feature for public launch, but adds ~1–2 weeks before WP23.
- **(c) Defer both B1 and B2 until after WP23 (public release).** Keeps the path to public release shortest.

**Recommendation: (a)** — B1 is small, already proven by K1b, and has a concrete host consumer today; B2 can follow cleanly once B1 is in place and EI-Q4–EI-Q7 are decided.

**Decision:** Decided 2026-12-15: **(a)** (as recommended — folded into §7).

---

### EI-Q9 – Package placement of B1 options & attachment types (`PdfOptions` vs. `PdfExportOptions`)
`SimpleReports.Pdf` already defines `SimpleReports.Pdf.PdfOptions(DateTime creationDate)`. In §2, `SimpleReports.ZugFerd` depends on `SimpleReports.Pdf` (not on the `SimpleReports` facade, which pulls in `WinForms` and `Data.SqlServer`). If the new B1 types (`PdfConformance`, `PdfAttachment`, `FacturXMetadata`) lived in the `SimpleReports` facade namespace, `SimpleReports.ZugFerd` could not return them without pulling in the whole facade.

- **(a) Place `PdfConformance`, `PdfAttachmentRelationship`, `PdfAttachment`, `FacturXMetadata`, and extend `SimpleReports.Pdf.PdfOptions` directly in `SimpleReports.Pdf` (adding a parameterless/factory constructor or `PdfExportOptions` in `SimpleReports.Pdf`), and use those exact types on `Report.RenderPdf` / `TryRenderPdf` in the `SimpleReports` facade.** Single set of types shared by `SimpleReports`, `SimpleReports.Pdf`, `SimpleReports.WinForms`, `SimpleReports.Cli`, and `SimpleReports.ZugFerd`; zero duplicate DTOs; `SimpleReports.ZugFerd` stays free of `WinForms`/`SqlServer`.
- **(b) Define duplicate facade DTOs in `SimpleReports` and map them to `SimpleReports.Pdf.PdfOptions`, and make `SimpleReports.ZugFerd` depend on `SimpleReports` (facade).** Avoids callers importing `SimpleReports.Pdf`, but forces `SimpleReports.ZugFerd` to transitively pull in `WinForms` and `Data.SqlServer` (violating lean packaging).

**Recommendation: (a)** — put the B1 types in `SimpleReports.Pdf` (extending `PdfOptions` with `Conformance`, `Attachments`, `FacturX`, `Author`, and `ForFacturX(...)` factories) and accept `PdfOptions` on `Report.RenderPdf` / `TryRenderPdf`. Matches how `ReportConnection` lives in `Data.SqlServer` and `PreviewOptions` lives in `WinForms` while being accepted by the facade.

**Decision:** Decided 2026-12-15: **(a)** (as recommended — folded into §2, §3.2, and §4.4).

---

### EI-Q10 – Preview dialog "Save as PDF…" (`ShowPreview`) with PDF/A-3b / attachments
`ReportEngine.ShowPreview(...)` currently passes `new PdfOptions(_preparedNow)` to `PageModelPrinter.ShowPreview` so "Save as PDF…" produces the exact same bytes as `RenderPdf` (`T-GDI-04`).

- **(a) Allow setting `PdfOptions` on `PreviewOptions` (or passing `PdfOptions` via a `Report.PdfOptions` property), so "Save as PDF…" from the preview dialog also produces a valid PDF/A-3b / ZUGFeRD file when configured.** Preserves `T-GDI-04` byte identity between preview save and `RenderPdf`.
- **(b) Keep B1 scoped to `RenderPdf` / `TryRenderPdf` only; preview "Save as PDF…" continues to write standard PDF.** Smaller change (touches zero WinForms code), at the cost of preview-saved PDFs not carrying the e-invoice attachment.

**Recommendation: (a)** — `PageModelPrinter.ShowPreview` already takes `PdfOptions` as a parameter (`ReportEngine.cs:456`), so adding an optional `PdfOptions?` on `PreviewOptions` (or a `Report.PdfOptions` property) is ~5 lines and preserves `T-GDI-04`.

**Decision:** Decided 2026-12-15: **(a)** (as recommended — folded into §2 and §3.2).

---

### EI-Q11 – PNG transparency / alpha channels in PDF/A-3b (ISO 19005-3 rule 6.4)
Check K1b tested a text-only synthetic report without images, whereas real invoice reports embed PNG logos, footers, and QR codes. In PDF/A-3b, an RGBA PNG with an `/SMask` violates veraPDF rule `6.4` unless the page declares a `/Group << /S /Transparency /CS /DeviceRGB >>` transparency group (or the alpha channel is flattened onto white). PDFsharp 6.2.4 does not add `/Group` automatically.

- **(a) Run a quick K1b-style probe with an RGBA PNG against veraPDF `3b` at the start of B1 implementation; set `/Group << /S /Transparency /CS /DeviceRGB >>` on every PDF/A-3b page via PDFsharp's public `PdfPage.Elements` API (or composite alpha onto white if PDFsharp's `/SMask` still fails any veraPDF rule).** Verifies real host images against veraPDF `3b` instead of guessing (`CLAUDE.md` §1.3).
- **(b) Reject PNGs with an alpha channel in PDF/A-3b mode with a diagnostic.** Breaks existing host reports that already have transparent PNG logos.

**Recommendation: (a)** — probe an RGBA PNG against veraPDF `3b` first (5-minute check) and emit `/Group << /S /Transparency /CS /DeviceRGB >>` on PDF/A-3b pages (verified in `T-EI-01`).

**Decision:** Decided 2026-12-15: **(a)** (as recommended — folded into §3.1).

---

### EI-Q12 – Deterministic PDF/A-3b timestamps (`CreationDate` timezone) & `ForFacturX` XML inspection
`PdfRenderer.cs:53` currently writes `/CreationDate` without a timezone (`D:yyyyMMddHHmmss`), whereas veraPDF `3b` (rule `6.7.3`) requires `/Info` dates and XMP `xmp:CreateDate` / `xmp:ModifyDate` to agree including timezone — and `BannedSymbols.txt` forbids `TimeZoneInfo.Local` / `ToLocalTime` / `ToUniversalTime` (G5 determinism). Also, `ForFacturX` takes an XML payload plus `conformanceLevel`.

- **(a) Treat `PdfOptions.CreationDate` as UTC (`Z`) by default in PDF/A-3b (`D:yyyyMMddHHmmssZ` + `yyyy-MM-ddTHH:mm:ssZ`), with an optional explicit `TimeSpan? UtcOffset` on `PdfOptions` for callers that want a fixed offset (e.g. `+01:00`). In `ForFacturX(xml, conformanceLevel)`, verify well-formed XML + `CrossIndustryInvoice` root element, and allow `conformanceLevel = null` to auto-detect the profile from `ram:GuidelineSpecifiedDocumentContextParameter/ram:ID` (erroring if an explicit level contradicts the XML).** 100 % deterministic, zero `TimeZoneInfo.Local`, and prevents XMP/XML profile mismatches.
- **(b) Always write `Z` (no `UtcOffset` property) and require the caller to always pass `conformanceLevel` without inspecting the XML.** Simpler, but allows silent XMP vs. XML profile mismatches that fail Mustang/KoSIT validation.

**Recommendation: (a)** — auto-detecting or cross-checking `conformanceLevel` against the CII `GuidelineSpecifiedDocumentContextParameter` is ~20 lines of `XDocument` and eliminates the #1 real-world Factur-X integration bug.

**Decision:** Decided 2026-12-15: **(a)** (as recommended — folded into §3.1 and §3.2).

---

### EI-Q13 – B2 validation & error-handling contract (`Diagnostic[]` + `SRxxxx` codes)
SimpleReports follows AD21 (structured `Diagnostic[]` with stable `SRxxxx` codes, plus throwing and `Try*` non-throwing methods).

- **(a) Define a dedicated `SR6xxx` range (e.g. `SR6001`–`SR6099` in `SimpleReports.ZugFerd` or `DiagnosticCodes.cs`) for e-invoice/ZUGFeRD validation; `ZugFerdValidator.Validate(invoice)` returns `Diagnostic[]`, `ZugFerdWriter.WriteXml` / `ToPdfOptions` throw `ReportException` on errors, and `TryWriteXml` / `TryToPdfOptions` return a VB.NET-friendly result object with `Succeeded` + `Diagnostics`.** Consistent with AD21 and `TryRenderPdf`.
- **(b) Use plain `ValidationException` / string error lists in `SimpleReports.ZugFerd`.** Inconsistent with the rest of SimpleReports.

**Recommendation: (a)** — reuse `SimpleReports.Diagnostics.Diagnostic` and `ReportException` (already in `SimpleReports.Core`) with stable `SR6xxx` codes (and `SR5050`–`SR5059` for B1 container errors in `SimpleReports.Pdf`).

**Decision:** Decided 2026-12-15: **(a)** (as recommended — folded into §3.3, §4.3, and §4.4).

---

### EI-Q14 – B2 EN 16931 domain-model completeness for real host invoices
Real host invoices include **0 % VAT** lines (e.g. prepaid vouchers / multi-purpose vouchers, which under EN 16931 require category `E` exempt or `O` outside scope of VAT **plus** mandatory `TaxExemptionReason` BT-120 / `TaxExemptionReasonCode` BT-121, or Schematron `BR-E-10`/`BR-O-10` fails), as well as **credit notes** (`TypeCode = 381`, often referencing a preceding invoice `BG-3`) and **discounts/surcharges**.

- **(a) Include in B2 v1: VAT categories `S`, `Z`, `E`, `AE`, `K`, `G`, `O` with `TaxExemptionReason` (BT-120) and `TaxExemptionReasonCode` (BT-121), `PrecedingInvoiceReference` (`BG-3`: invoice number + optional issue date), both document-level and line-level `AllowancesCharges`, and explicit `0`-page (`AD46`) behavior when `Report.RenderPdf` has 0 pages (existing `SR5003` / `TryRenderPdf` `PageCount = 0` without writing a file).** Covers Host A's real 0 %-VAT voucher invoices and credit notes out of the box without a v2 breaking change.
- **(b) Minimal `S`/`Z`/`E`/`AE` + document-level allowances only; add `O`/exemption reasons, `BG-3`, and line allowances later.** Risks failing EN 16931 Schematron on Host A's very first 0 %-VAT invoice.

**Recommendation: (a)** — those fields add ~15 lines to the model and ~40 lines to the CII writer, and prevent an immediate Schematron blocker on 0 %-VAT invoices.

**Decision:** Decided 2026-12-15: **(a)** (as recommended — folded into §3.2, §4.2, and §4.3).
