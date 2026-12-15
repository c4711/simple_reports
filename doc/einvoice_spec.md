# SimpleReports – Electronic Invoices Specification (B1 & B2)

Status: **Draft v0.2** (2026-12-15) · Backlog items: [B1](backlog.md#b1--embed-xml-files-into-pdf-documents-for-electronic-invoices) and [B2](backlog.md#b2--generate-and-embed-a-valid-zugferd-file-through-the-api) · Based on: [feature_description.md](feature_description.md) v1.20, [architecture.md](architecture.md) v1.31, [K1b check report](checks/K1b_pdfa3.md)

Changes in v0.2 (2026-12-15): Folded in owner decisions on `EI-Q1`, `EI-Q2`, `EI-Q4`, `EI-Q5`, `EI-Q6`, `EI-Q7`, and `EI-Q8` (all as recommended); added brief Option C (own PDF writer) evaluation under `EI-Q3` (concludes Option A under the 2-day effort criterion).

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
- **`SimpleReports.Pdf` (B1):** Extended with PDF/A-3b conformance, embedded associated files (`/AF`, `AFRelationship`, MIME subtype, `/Params`), sRGB ICC `OutputIntent`, and deterministic XMP metadata written via the post-save incremental update already proven in [K1b_pdfa3.md](checks/K1b_pdfa3.md).
- **`SimpleReports` (Facade, B1):** Exposes general `PdfExportOptions` / `PdfAttachment[]` + `PdfConformance.PdfA3b` (plus `PdfExportOptions.ForFacturX(...)` as a one-line convenience helper, **EI-Q2**) on `Report.RenderPdf` and `Report.TryRenderPdf`, so hosts can attach an existing `factur-x.xml` or arbitrary associated files without referencing `SimpleReports.Pdf` directly.
- **`SimpleReports.ZugFerd` (B2, separate optional NuGet package):** Holds the invoice domain model (`ZugFerdInvoice`, parties, addresses, line items, VAT breakdown, allowances/charges, payment terms), CII XML serializer, basic structural/arithmetic self-checks, and a helper to build a `PdfAttachment` / `PdfOptions` for `Report.RenderPdf`. Hosts that only need B1 do not ship B2.

---

## 3. B1 Specification – PDF/A-3b & Embedded XML

### 3.1 PDF/A-3b Container Requirements (ISO 19005-3)
Proven against **veraPDF 1.30.4** (flavour `3b`) in [K1b_pdfa3.md](checks/K1b_pdfa3.md):

1. **Color space & OutputIntent (`EI-Q1`):**
   - Bundle a CC0 / public-domain **sRGB ICC v2 profile** (`sRGB-elle-V2-srgbtrc.icc`, ~3 KB, attribution in `THIRD-PARTY-NOTICES.md`) as an embedded resource in `SimpleReports.Pdf` and write it as a `/GTS_PDFA1` `OutputIntent` with `OutputConditionIdentifier = "sRGB"`, so `DeviceRGB` drawing operations satisfy veraPDF rule `6.2.4.3`.
   - Ensure no transparency groups / alpha channels violate PDF/A-3b (PNG images with alpha must either be composited onto white or carry valid PDF/A-3b soft-mask handling verified by veraPDF).
2. **Embedded file & Associated File (`/AF`) entries:**
   - Create an embedded file stream (`/Type /EmbeddedFile`) with:
     - `/Subtype` = MIME type as a PDF Name (e.g. `/text#2Fxml` for `text/xml` via PDFsharp `SetName("/Subtype", "/text/xml")`);
     - `/Params` dictionary containing `/Size` and deterministic `/ModDate` (derived from `PdfOptions.Timestamp` / `RenderRequest.Now`, never wall-clock time).
   - Create a File Specification dictionary (`/Type /Filespec`) with `/F`, `/UF` (Unicode filename, e.g. `factur-x.xml`), `/Desc`, `/EF << /F … /UF … >>`, and `/AFRelationship` (`/Alternative`, `/Data`, `/Source`, `/Supplement`, or `/Unspecified`).
   - Register the filespec in both the document's `/Names /EmbeddedFiles` name tree and the catalog's `/AF` array.
3. **XMP Metadata (Post-Save Incremental Update):**
   - PDFsharp 6.2.4's `PdfDocument.PrepareForSave` unconditionally overwrites `/Metadata` with its own non-PDF/A XMP (`K1b_pdfa3.md`).
   - `SimpleReports.Pdf`'s post-save layer (AD23) appends a standard **PDF incremental update** (~60 lines) containing:
     - A new uncompressed XMP metadata stream with:
       - `pdfaid:part = 3`, `pdfaid:conformance = B`;
       - `dc:title`, `xmp:CreatorTool`, `xmp:CreateDate`, `xmp:ModifyDate`, `pdf:Producer` matching the PDF `/Info` dictionary exactly (veraPDF Info/XMP consistency);
       - Deterministic `xmpMM:DocumentID` and `xmpMM:InstanceID` derived from the Page Model + attachment content hash (AD23, G5);
       - For Factur-X / ZUGFeRD attachments: the mandatory **PDF/A Extension Schema** (`pdfaExtension:schemas`) declaring the `fx:` namespace (`urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#`) plus `fx:DocumentType = INVOICE`, `fx:DocumentFileName = factur-x.xml`, `fx:Version = 1.0`, and `fx:ConformanceLevel` (`MINIMUM`, `BASIC WL`, `BASIC`, `EN 16931`, `EXTENDED`, or `XRECHNUNG`).
     - A new catalog revision pointing `/Metadata` to the new XMP object, plus updated `xref` and `trailer`.
4. **Font embedding:** Already satisfied by `SimpleReports.Pdf` (all fonts embedded as TrueType subsets).

### 3.2 Public API Sketch (B1, VB.NET-friendly)

```csharp
namespace SimpleReports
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

    public sealed class PdfExportOptions
    {
        public PdfConformance Conformance { get; set; }
        public PdfAttachment[] Attachments { get; set; }
        public FacturXMetadata? FacturX { get; set; }
        public string? Title { get; set; }
        public string? Author { get; set; }
    }
}
```

Facade overloads on `Report`:
- `void RenderPdf(string path, PdfExportOptions options)`
- `void RenderPdf(Stream output, PdfExportOptions options)`
- `PdfResult TryRenderPdf(string path, PdfExportOptions options)`

Convenience factory for the common Factur-X / ZUGFeRD case:
- `PdfExportOptions.ForFacturX(string xmlPath, string conformanceLevel)` / `PdfExportOptions.ForFacturX(byte[] xmlBytes, string conformanceLevel)` — sets `Conformance = PdfA3b`, attaches `factur-x.xml` with MIME `text/xml` and relationship `Alternative`, and populates `FacturXMetadata`.

### 3.3 Diagnostics (B1)
Register stable `SR5xxx` codes in `DiagnosticCodes.cs` (never reusing codes):
- Invalid attachment filename (empty, path separators, NUL) or empty content.
- Invalid MIME type or non-well-formed XML when attaching a Factur-X payload.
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
| `ZugFerdInvoice` | `InvoiceNumber` (BT-1), `IssueDate` (BT-2), `TypeCode` (BT-3: `380` invoice / `381` credit note / `389` self-billed), `CurrencyCode` (BT-5, default `"EUR"`), `BuyerReference` (BT-10), `Profile`, `Seller`, `Buyer`, `DeliveryDate` / `BillingPeriod`, `PaymentMeans`, `PaymentTerms`, `Lines` (`ZugFerdLine[]`), `AllowancesCharges` (`ZugFerdAllowanceCharge[]`), `Notes` (`ZugFerdNote[]`) |
| `ZugFerdParty` | `Name` (BT-27/44), `Street`, `AdditionalAddress`, `PostalCode`, `City`, `CountryCode` (ISO 3166-1 alpha-2), `VatId` (BT-31/48), `TaxNumber` (BT-32), `ElectronicAddress` + scheme (BT-34/49, e.g. `EM` email), `ContactName`, `ContactPhone`, `ContactEmail` |
| `ZugFerdLine` | `LineId` (BT-126), `Description` / `ItemName` (BT-153), `SellerItemId` (BT-155), `Quantity` (BT-129), `UnitCode` (BT-130, UN/ECE Rec 20 e.g. `"C62"` piece, `"LTR"` litre, `"HUR"` hour), `NetUnitPrice` (BT-146), `LineNetAmount` (BT-131), `TaxCategoryCode` (BT-151: `"S"` standard, `"Z"` zero, `"E"` exempt, `"AE"` reverse charge), `TaxRatePercent` (BT-152) |
| `ZugFerdPaymentMeans` | `TypeCode` (BT-81: `30`/`58` SEPA credit transfer, `59` SEPA direct debit), `Iban` (BT-84/91), `Bic` (BT-86), `CreditorReferenceId` (BT-90), `MandateReference` (BT-89), `PaymentReference` (BT-83) |
| `ZugFerdTotals` | Computed deterministically from `Lines` + `AllowancesCharges` (or explicitly verified if supplied): `LineTotalAmount` (BT-106), `AllowanceTotalAmount` (BT-107), `ChargeTotalAmount` (BT-108), `TaxBasisTotalAmount` (BT-109), `TaxTotalAmount` (BT-110), `GrandTotalAmount` (BT-112), `DuePayableAmount` (BT-115), plus per-rate `ZugFerdTaxBreakdown[]` |

### 4.3 Built-in Pre-Flight Validation & Consistency
Before serializing XML, `ZugFerdValidator.Validate(ZugFerdInvoice)` checks:
1. **Mandatory EN 16931 fields** (invoice number, issue date, seller/buyer name & address, VAT ID or tax number, currency, at least one line, unit codes, tax categories).
2. **Arithmetic consistency (BR-CO-10…BR-CO-16):** Every line's `NetUnitPrice × Quantity` (rounded half-away-from-zero to 2 decimals) matches `LineNetAmount`, sum of lines ± document allowances/charges equals `TaxBasisTotalAmount`, per-rate VAT sums equal `TaxTotalAmount`, and `TaxBasisTotalAmount + TaxTotalAmount == GrandTotalAmount`.
3. **Optional visual/XML total cross-check:** Helper allowing the host to pass the invoice total printed by the report (or a `decimal` expected grand total) and fail with a diagnostic if the XML `GrandTotalAmount` differs by even `0.01` from the printed invoice.

### 4.4 Deterministic CII XML Writer
- Writes UTF-8 (without BOM) using `XmlWriter` with invariant formatting (`CultureInfo.InvariantCulture`), deterministic element order per the CII D16B XSD, and zero wall-clock or random values.
- Two output modes:
  1. `byte[] ZugFerdWriter.WriteXml(ZugFerdInvoice invoice)` — standalone CII XML (also usable for pure XRechnung without PDF).
  2. `PdfExportOptions ZugFerdWriter.ToPdfOptions(ZugFerdInvoice invoice)` — produces `PdfExportOptions` (`Conformance = PdfA3b`, `factur-x.xml` attached, `FacturXMetadata` populated) ready to pass directly to `report.RenderPdf(path, options)`.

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
