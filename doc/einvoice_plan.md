# SimpleReports – Electronic Invoices Implementation Plan (B1 & B2)

Status: **v1.2 (All Phases Complete — WP28 & WP29 Done)** (2026-12-16) · Based on: [einvoice_spec.md](einvoice_spec.md) v1.0 (Decided), [feature_description.md](feature_description.md) v1.21, [architecture.md](architecture.md) v1.32, [test_plan.md](test_plan.md) v0.35, [K1b check report](checks/K1b_pdfa3.md), [WP28 check report](checks/WP28_pdfa3.md), [WP29 check report](checks/WP29_zugferd.md)

Changes in v1.2 (2026-12-16): Marked **Phase 2 – WP29 (B2)** as **✅ Done** ([checks/WP29_zugferd.md](checks/WP29_zugferd.md)): shipped optional zero-dependency `SimpleReports.ZugFerd`, registered `SR6001`–`SR6071` in `DiagnosticCodes.cs`, integrated ZUGFeRD / Factur-X EN 16931 export in `samples/Bakery` (`EI-P4`), added `HostSmoke.VB` x86 B2 smoke, and verified all 9 XML scenarios + hybrid PDF + Bakery invoice against official CII D16B XSD, Mustangproject 2.27.0 Schematron, and veraPDF 1.30.4 `3b` in `.\build.ps1 -Pack -RequireEInvoice`.

Changes in v1.1 (2026-12-16): Marked **Phase 0** (Items 2.1–2.3) and **Phase 1 – WP28 (B1)** as **✅ Done** (merged into `main`, commit `93ecaba`, [checks/WP28_pdfa3.md](checks/WP28_pdfa3.md)). Recorded two as-built probe adjustments in WP28: switched from Elle Stone's ICC profile (CC-BY-SA-3.0) to CC0 1.0 `sRGB-v2-micro.icc` (456 bytes, `Compact-ICC-Profiles`), and added `image.Interpolate = false` alongside page `/Group` transparency to satisfy ISO 19005-3 clause `6.2.8-3` across RGBA PNG, RGB PNG, JPEG, and BMP. **Phase 2 – WP29 (B2)** remains pending.

Changes in v1.0 (2026-12-15): Folded in all 5 owner decisions (`EI-P1`–`EI-P5`): `SR6001`–`SR6099` live in `DiagnosticCodes.cs` (`EI-P1`), Phase 0 + `WP28` (B1) run next before `WP22`/`WP23` with `WP29` (B2) placement decided after `WP28` (`EI-P2`), parameterless `PdfOptions()` and no-`DateTime` `ForFacturX`/`ToPdfOptions` overloads default to `Report`'s `_preparedNow` (`EI-P3`), `WP29` includes ZUGFeRD / Factur-X invoice export in `samples/Bakery` (`EI-P4`), and dev-only Java validators are configured via git-ignored `local/einvoice.json` + env-var overrides (`EI-P5`). Ready for Phase 0 execution.

This plan turns [einvoice_spec.md](einvoice_spec.md) (Backlog **B1** and **B2**) into concrete, verifiable work packages. Per owner decisions `EI-Q8` (delivery order) and `EI-P2` (scheduling), **Phase 0** and **B1** (PDF/A-3b container with embedded XML, `WP28`, ~2–3 days) run next before `WP22`/`WP23`, followed by **B2** (programmatic ZUGFeRD / Factur-X EN 16931 and XRechnung 3.0 generation plus `samples/Bakery` export, `WP29`, ~5.5–8 days; whether `WP29` runs before or after `WP23` is decided after `WP28`). Normative documentation updates (`feature_description.md`, `architecture.md`, `test_plan.md`, `implementation_plan.md`, `backlog.md`) are placed in **Phase 0** so contracts, diagnostic codes, package boundaries, and architecture tests are locked before code is written.

---

## 1. Phase Overview & Dependencies

| Phase / WP | Status | Scope | Key Deliverables | Depends on | Effort |
|---|---|---|---|---|---|
| **Phase 0** – Spec & Architecture Alignment | **✅ Done** (2026-12-16) | Promote B1 & B2 from backlog into the normative docs | `feature_description.md` v1.21, `architecture.md` v1.32, `test_plan.md` v0.35, `implementation_plan.md` v0.12→v0.13, `backlog.md` | – (`EI-P1`–`EI-P5` decided) | ~0.5 day |
| **Phase 1 – WP28** (B1: PDF/A-3b & Embedded XML) | **✅ Done** (2026-12-16, `main` `93ecaba`) | PDF/A-3b container, `/AF` attachments, XMP incremental update, facade & preview integration, CLI flags | `SimpleReports.Pdf`, `SimpleReports`, `SimpleReports.WinForms`, `SimpleReports.Cli`, `THIRD-PARTY-NOTICES.md`, `T-EI-01`…`03`, `T-EI-06` (B1), [WP28_pdfa3.md](checks/WP28_pdfa3.md) | Phase 0 (ran before `WP22`/`WP23`, `EI-P2`) | ~2–3 days |
| **Phase 2 – WP29** (B2: ZUGFeRD / Factur-X & XRechnung 3.0) | **✅ Done** (2026-12-16) | New optional `SimpleReports.ZugFerd` package (model, validator, CII D16B writer) + `samples/Bakery` ZUGFeRD export (`EI-P4`) | `SimpleReports.ZugFerd`, `SimpleReports.ZugFerd.Tests`, `samples/Bakery`, `T-EI-04`…`06`, [WP29_zugferd.md](checks/WP29_zugferd.md) | WP28 (ran before `WP22`/`WP23`) | ~5.5–8 days |

All work preserves SimpleReports' core invariants (`CLAUDE.md` §1):
- **Core isolation (`AD2`):** `SimpleReports.Core` layout and `PageModel` carry no e-invoice concepts and zero third-party dependencies.
- **Determinism (`G5`, `AD24`, `src/BannedSymbols.txt`):** Identical inputs produce byte-identical PDFs within each runtime and identical PDFs after stream decompression across `net48` and `net10.0`.
- **Pure managed `AnyCPU` (`T-HOST-02`):** Zero native binaries in shipped NuGet packages (`tools/check-packages.ps1`).
- **VB.NET-friendly public API (`architecture.md` §10):** Arrays instead of `IReadOnlyList<T>`, no generics in public types, no `ref struct`, no extension methods, no optional-parameter-only overloads, no async-only members.
- **Frozen MIT PDFsharp (`AD23`):** `PDFsharp` stays pinned at **6.2.4**.

---

## 2. Phase 0 – Normative Documentation & Architecture Updates ✅ (Done 2026-12-16)

Completed as the opening commit of `wp28` (`032790c`, merged in `93ecaba`); passed `.\tools\check-corpus.ps1`.

### 2.1 `doc/feature_description.md` (v1.20 → v1.21) ✅
1. **§2 (Architecture overview):** Mention PDF/A-3b output with embedded associated files in `SimpleReports.Pdf` and the optional `SimpleReports.ZugFerd` package for structured EN 16931 / XRechnung 3.0 CII invoice generation.
2. **§5.1 (Host API):** Document the `Report.RenderPdf(..., PdfOptions)` / `TryRenderPdf(..., PdfOptions)` overloads, `PdfOptions.ForFacturX(...)`, `PreviewOptions.PdfOptions` (`EI-Q10`), and `ZugFerdWriter` throwing / `Try*` entry points (`EI-Q13`).
3. **§6 (Layout and rendering):** Add a short subsection on PDF/A-3b conformance (sRGB OutputIntent, embedded fonts, PNG transparency handling, associated files `/AF`, deterministic XMP metadata) and confirm that `AD46` 0-page behavior (`SR5003` / `TryRenderPdf` `PageCount = 0`) applies unchanged (`EI-Q14`).
4. **§11 (Phasing):** Place B1 (`WP28`) in Phase 2 before `WP22`/`WP23`, and B2 (`WP29`) as a follow-up (before or after `WP23`, decided after `WP28`, `EI-P2`).
5. **§13 (Decision log):** Add resolved decision **`Q44`** summarizing the accepted B1 & B2 scope and linking to [einvoice_spec.md](einvoice_spec.md) (`EI-Q1`–`EI-Q14`).
6. Add a `"Changes in v1.21"` header entry.

### 2.2 `doc/architecture.md` (v1.31 → v1.32) ✅
1. **§2 (Assemblies and packages):**
   - Update `SimpleReports.Pdf` description to include PDF/A-3b conformance, embedded associated files (`/AF`), bundled CC0 sRGB ICC profile, and `PdfOptions` / `PdfAttachment` / `FacturXMetadata`.
   - Add **`SimpleReports.ZugFerd`** (`netstandard2.0;net10.0`, optional NuGet package; allowed references: `SimpleReports.Core`, `SimpleReports.Pdf`; zero third-party dependencies; never references `WinForms` or `Data.SqlServer`).
2. **§9.1 (PDF – `SimpleReports.Pdf`):**
   - Document `PdfConformance` (`Standard`, `PdfA3b`), `PdfAttachment`, `FacturXMetadata`, `PdfOptions.UtcOffset` (default UTC `Z`, no `TimeZoneInfo.Local`), and `PdfOptions.ForFacturX(...)` profile auto-detection/cross-check (`EI-Q12`).
   - Document the bundled CC0 sRGB v2 ICC profile (`sRGB-elle-V2-srgbtrc.icc`) embedded resource and `/GTS_PDFA1` `OutputIntent` (`EI-Q1`).
   - Document PDF/A-3b PNG alpha handling (`/Group << /S /Transparency /CS /DeviceRGB >>` or alpha compositing, per probe result `EI-Q11`).
   - Expand `AD23`'s post-save layer contract with the PDF/A-3b XMP incremental update (including Factur-X `pdfaExtension:schemas` and deterministic `DocumentID`/`InstanceID` seeded from `PageModel` + attachment hashes).
3. **§9.2 (GDI+ – `SimpleReports.WinForms`):**
   - Document `PreviewOptions.PdfOptions` so "Save as PDF…" from the preview dialog produces byte-identical PDF/A-3b output (`T-GDI-04`, `EI-Q10`).
4. **§10 (Host API facade):**
   - Add the four `PdfOptions` overloads on `Report` (`RenderPdf` / `TryRenderPdf` to path and `Stream`) and document that `PdfOptions.CreationDate == default` (via parameterless `PdfOptions()` or no-`DateTime` `ForFacturX(...)` / `ToPdfOptions(...)`) stamps `_preparedNow` automatically (`EI-P3`).
5. **§11 (Diagnostics):**
   - Reserve **`SR5050`–`SR5059`** for PDF/A-3b & attachment errors (`SimpleReports.Pdf`) in `SimpleReports.Core/Diagnostics/DiagnosticCodes.cs`.
   - Reserve **`SR6001`–`SR6099`** for ZUGFeRD / EN 16931 / XRechnung validation errors (`SimpleReports.ZugFerd`) in `SimpleReports.Core/Diagnostics/DiagnosticCodes.cs` (`EI-P1`), automatically documented in `doc/reference.md`.
6. **§13.1 (CLI `sr`):**
   - Document `sr render` flags: `--pdfa3`, `--attach <file>`, `--facturx <xmlFile>`, `--facturx-profile <level>`.
7. **§14 (Repository layout and build):**
   - Add `src/SimpleReports.ZugFerd`, `tests/SimpleReports.ZugFerd.Tests`, `THIRD-PARTY-NOTICES.md`, and `build.ps1 -RequireEInvoice` (`Category=EInvoice`).
8. **§15 (Architecture decisions):**
   - Add **`AD47`** (B1 PDF/A-3b container in `SimpleReports.Pdf`: PDFsharp 6.2.4 + CC0 sRGB ICC + post-save XMP incremental update, `EI-Q1`/`EI-Q3`/`EI-Q9`/`EI-Q11`/`EI-Q12`).
   - Add **`AD48`** (B2 `SimpleReports.ZugFerd` optional package: in-house deterministic CII D16B writer over `XmlWriter`, EN 16931 + XRechnung 3.0, `Diagnostic[]` + `SR6xxx`, `EI-Q4`/`EI-Q5`/`EI-Q7`/`EI-Q13`/`EI-Q14`).
9. Add a `"Changes in v1.32"` header entry.

### 2.3 `doc/test_plan.md`, `doc/implementation_plan.md`, `doc/backlog.md` ✅
1. **`doc/test_plan.md` (v0.34 → v0.35):**
   - Add a new subsection **§4.13 Electronic Invoices (`T-EI-01`…`T-EI-06`)** matching [einvoice_spec.md](einvoice_spec.md) §5.
   - Document `Category=EInvoice` (dev-only optional validator suite using veraPDF + Mustang/KoSIT, enforceable via `build.ps1 -RequireEInvoice`, mirroring `Category=Sql` / `-RequireSql`) in §3 and §11.
2. **`doc/implementation_plan.md` (v0.11 → v0.12):**
   - Add **WP28 (B1)** next in §5 (Phase 2) and §7 (Next steps) before `WP22`/`WP23`, and list **WP29 (B2)** as the follow-up whose placement relative to `WP23` is decided after `WP28` (`EI-P2`).
   - Add risk **`RK27`** (external Java-based veraPDF / Mustang / KoSIT validator drift or unavailability on dev machines; mitigated by pure-C# XSD + unit tests in default `build.ps1` and pinned local validator versions).
3. **`doc/backlog.md`:**
   - Update status of **B1** and **B2** from `analysed` to **`accepted`** (referencing `WP28` and `WP29`).

---

## 3. Phase 1 – WP28: B1 – PDF/A-3b Container & Embedded XML ✅ (Done 2026-12-16)

Branch: `wp28` from `main` — completed and merged into `main` (`93ecaba`). Full report in [checks/WP28_pdfa3.md](checks/WP28_pdfa3.md).

**As-built notes:**
- **ICC profile (`EI-Q1`):** Upstream `ellelstone/elles_icc_profiles` licenses `sRGB-elle-V2-srgbtrc.icc` under CC-BY-SA-3.0 (Share-Alike), so `SimpleReports.Pdf` embeds **`sRGB-v2-micro.icc`** (456 bytes, **CC0 1.0 Universal**, `saucecontrol/Compact-ICC-Profiles`) instead, attributed in `THIRD-PARTY-NOTICES.md`.
- **Image probe (`EI-Q11`):** veraPDF `1.30.4` (`3b`) flagged ISO 19005-3 clause `6.2.8-3` (`/Interpolate true` default in PDFsharp 6.2.4); setting `image.Interpolate = false` alongside page `/Group << /Type /Group /S /Transparency /CS /DeviceRGB >>` passes `3b` with 0 failed rules across RGBA PNG, RGB PNG, JPEG, and BMP.
- **Verification:** `.\build.ps1 -Pack -RequireEInvoice` passed across `net48` and `net10.0` (4/4 veraPDF `3b` conformance tests each, `HostSmoke.VB` x86, `T-HOST-02` package scan, zero changes to `tests/det/samples.sha256`).

### Step 1.0 – ICC Profile Procurement & RGBA PNG Transparency Probe (`EI-Q1`, `EI-Q11`) ✅
1. Download the CC0 / public-domain **`sRGB-elle-V2-srgbtrc.icc`** (~3 KB, Elle Stone's `Compact-ICC-Profiles`) into `src/SimpleReports.Pdf/Resources/sRGB-elle-V2-srgbtrc.icc` and add attribution + license text to `THIRD-PARTY-NOTICES.md` at the repository root.
2. Verify `sRGB-elle-V2-srgbtrc.icc` and an **RGBA PNG** (with alpha transparency, plus RGB PNG, JPEG, and BMP) in a quick throw-away probe (extending `spikes/K1_pdfsharp/K1b.PdfA/`) against **veraPDF 1.30.4** (`flavour 3b`):
   - Confirm `sRGB-elle-V2-srgbtrc.icc` passes rule `6.2.4.3`.
   - Test emitting `/Group << /S /Transparency /CS /DeviceRGB >>` on every PDF/A-3b page via PDFsharp's `PdfPage.Elements` API.
   - If PDFsharp's `/SMask` still triggers any veraPDF `3b` rule (e.g. `6.4` or `6.2.10`), note the exact rule and switch to alpha-compositing RGBA PNGs onto white in `SimpleReports.Pdf` for PDF/A-3b mode.
3. Record probe findings for `doc/checks/WP28_pdfa3.md`.

### Step 1.1 – Diagnostics (`SR5050`–`SR5059`) ✅
Register stable codes in `src/SimpleReports.Core/Diagnostics/DiagnosticCodes.cs` (and descriptions in `DiagnosticCodes.Descriptions`):

| Code | Constant | Meaning |
|---|---|---|
| `SR5050` | `InvalidAttachmentName` | Attachment filename is empty, contains path separators (`/` or `\`), NUL, or control characters, or duplicates another attachment filename. |
| `SR5051` | `EmptyAttachmentContent` | Attachment payload is null or 0 bytes. |
| `SR5052` | `InvalidAttachmentMimeType` | Attachment MIME type is empty or not a valid `type/subtype` token. |
| `SR5053` | `InvalidFacturXXml` | Factur-X payload is not well-formed XML, contains a DTD (`DtdProcessing.Prohibit`), or does not have a `CrossIndustryInvoice` root element. |
| `SR5054` | `FacturXProfileMismatch` | Explicit `FacturX` conformance level contradicts the XML's `ram:GuidelineSpecifiedDocumentContextParameter/ram:ID`, or the profile URN is unrecognized when auto-detecting. |
| `SR5055` | `ConflictingPdfOptions` | `FacturX` metadata is set with `Conformance = Standard`, or `FacturX.FileName` is not present in `Attachments`, or `UtcOffset` is out of range (`±14h`). |

*(Codes `SR5056`–`SR5059` remain reserved for future B1/PDF/A-3b container errors.)*

### Step 1.2 – `SimpleReports.Pdf` Public Types & Container Writer ✅
1. **Public API (`src/SimpleReports.Pdf/PdfOptions.cs`, extracted from `PdfRenderer.cs`):**
   - `PdfConformance` (`Standard = 0`, `PdfA3b = 1`)
   - `PdfAttachmentRelationship` (`Alternative = 0`, `Data = 1`, `Source = 2`, `Supplement = 3`, `Unspecified = 4`)
   - `PdfAttachment` (immutable properties: `FileName`, `Content` [defensive copy or non-null], `MimeType`, `Relationship`, `Description`)
   - `FacturXMetadata` (immutable properties: `FileName`, `ConformanceLevel`, `Version`)
   - Extend `PdfOptions`:
     - Keep `PdfOptions(DateTime creationDate)` and add a parameterless `PdfOptions()` constructor (`CreationDate == default`, resolved to `_preparedNow` by `Report`, `EI-P3`).
     - Add `TimeSpan? UtcOffset { get; set; }`, `string? Author { get; set; }`, `PdfConformance Conformance { get; set; }`, `PdfAttachment[] Attachments { get; set; } = Array.Empty<PdfAttachment>()`, `FacturXMetadata? FacturX { get; set; }`.
     - Add static factories `ForFacturX(DateTime creationDate, string xmlPath, string? conformanceLevel = null)`, `ForFacturX(DateTime creationDate, byte[] xmlBytes, string? conformanceLevel = null)`, and no-`DateTime` overloads `ForFacturX(string xmlPath, string? conformanceLevel = null)` / `ForFacturX(byte[] xmlBytes, string? conformanceLevel = null)` (`EI-P3`).
2. **Factur-X XML inspection (`src/SimpleReports.Pdf/FacturXInspector.cs`, internal):**
   - Parse with `XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }`.
   - Verify root local name is `CrossIndustryInvoice` in namespace `urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100`.
   - Read `rsm:ExchangedDocumentContext/ram:GuidelineSpecifiedDocumentContextParameter/ram:ID` and map official URNs:
     - `urn:factur-x.eu:1p0:minimum` → `MINIMUM`
     - `urn:factur-x.eu:1p0:basicwl` → `BASIC WL`
     - `urn:cen.eu:en16931:2017#compliant#urn:factur-x.eu:1p0:basic` → `BASIC`
     - `urn:cen.eu:en16931:2017` → `EN 16931`
     - `urn:cen.eu:en16931:2017#conformant#urn:factur-x.eu:1p0:extended` → `EXTENDED`
     - `urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0` (and `xrechnung_2.x` / `#conformant#...` variants) → `XRECHNUNG`
   - If `conformanceLevel == null`, use the detected level (or `SR5054` if missing/unknown). If explicitly provided, verify exact match (else `SR5054`).
3. **Options validation (`PdfOptionsValidator`, internal):**
   - Validate all `PdfOptions` fields upfront before rendering so invalid options fail fast with `SR5050`–`SR5055` and write zero bytes to the output stream.
4. **PDF/A-3b rendering in `PdfRenderer.cs` & `PdfA3Writer.cs` (internal):**
   - **Invariant for `PdfConformance.Standard` with no attachments:** Keep the exact existing code path untouched so all committed golden PDFs (`tests/det/samples.sha256`) remain 100 % byte-identical.
   - **Deterministic seed hash:** When `Conformance == PdfA3b` or `Attachments.Length > 0`, compute `contentHash` over `PageModel` JSON + ordered attachments (filename, mimeType, relationship, description, content bytes) + `FacturXMetadata` so `/ID`, `xmpMM:DocumentID`, and `xmpMM:InstanceID` reflect both layout and payload deterministically (`G5`).
   - **Timestamps (`EI-Q12`):** Format `CreationDate` + `UtcOffset` deterministically (never calling `TimeZoneInfo.Local`):
     - PDF `/Info` & `/Params /ModDate`: `D:yyyyMMddHHmmssZ` (when `UtcOffset == null`) or `D:yyyyMMddHHmmss+HH'mm'` / `-HH'mm'`.
     - XMP `xmp:CreateDate` / `xmp:ModifyDate`: `yyyy-MM-ddTHH:mm:ssZ` or `yyyy-MM-ddTHH:mm:ss+HH:mm`.
   - **OutputIntent (`EI-Q1`):** Load `sRGB-elle-V2-srgbtrc.icc` from embedded assembly resource, write `/N 3` ICC stream and `/OutputIntents` array with `/S /GTS_PDFA1`, `/OutputConditionIdentifier (sRGB)`, `/Info (sRGB)`.
   - **Page transparency group (`EI-Q11`):** Apply the verified `/Group << /S /Transparency /CS /DeviceRGB >>` (or alpha compositing) from Step 1.0 to PDF/A-3b pages.
   - **Embedded files & `/AF`:** For each `PdfAttachment` (sorted deterministically or in caller order — preserve caller order for `/AF`, sorted by filename in `/Names /EmbeddedFiles` name tree as required by PDF spec §7.9.6):
     - Embed via PDFsharp public object API (`PdfDictionary` stream `/Type /EmbeddedFile`, `/Subtype` MIME name, `/Params << /Size N /ModDate (...) >>`; `/Type /Filespec`, `/F`, `/UF`, `/Desc`, `/EF << /F … /UF … >>`, `/AFRelationship /<Relationship>`), register in `/Names /EmbeddedFiles` and catalog `/AF`.
   - **Post-save incremental update (`PdfPostProcessor.AppendXmpUpdate`):**
     - Run existing `MakeDeterministic(bytes, contentHash)` first.
     - Locate the root catalog object number, previous `startxref` offset, `/Size`, and `/Info` + `/ID` entries from the saved trailer.
     - Build uncompressed UTF-8 XMP packet (`<?xpacket ...?>`) containing `pdfaid:part=3`, `pdfaid:conformance=B`, `dc:title`, `dc:creator` (if `Author` set), `xmp:CreatorTool` (`SimpleReports`), `xmp:CreateDate`, `xmp:ModifyDate`, `pdf:Producer` (matching `document.Info.Producer` exactly), `xmpMM:DocumentID`, `xmpMM:InstanceID`, and (when `FacturX != null`) the Factur-X 1.0 `pdfaExtension:schemas` block + `fx:DocumentType` (`INVOICE`), `fx:DocumentFileName`, `fx:Version`, `fx:ConformanceLevel`.
     - Append new XMP object (`N`), updated catalog object pointing `/Metadata N 0 R`, incremental `xref`, `trailer` with `/Prev`, and `%%EOF`.
5. **Embed ICC resource in `src/SimpleReports.Pdf/SimpleReports.Pdf.csproj`** (`<EmbeddedResource Include="Resources\sRGB-elle-V2-srgbtrc.icc" />`).

### Step 1.3 – Facade (`SimpleReports`) & Preview (`SimpleReports.WinForms`) ✅
1. **`src/SimpleReports/ReportEngine.cs`:**
   - Add four VB.NET-friendly overloads on `Report`:
     - `void RenderPdf(string path, PdfOptions options)`
     - `void RenderPdf(Stream stream, PdfOptions options)`
     - `PdfResult TryRenderPdf(string path, PdfOptions options)`
     - `PdfResult TryRenderPdf(Stream stream, PdfOptions options)`
   - Resolve `PdfOptions` with `_preparedNow` when `CreationDate == default` (`EI-P3`), validate options before writing/deleting files, and preserve `AD46` 0-page behavior (`SR5003` on `RenderPdf`; `PageCount = 0`, no file written on `TryRenderPdf`).
   - Update `ShowPreview(IWin32Window? owner, PreviewOptions options)` to pass `ResolvePdfOptions(options.PdfOptions)` instead of always constructing `new PdfOptions(_preparedNow)`.
2. **`src/SimpleReports.WinForms/PreviewOptions.cs`:**
   - Add `public PdfOptions? PdfOptions { get; set; }` (and copy it in `Clone()`). `SimpleReports.WinForms` already references `SimpleReports.Pdf` (`ArchitectureTests.cs:37`), so no new assembly edge is added.

### Step 1.4 – CLI (`SimpleReports.Cli`) & `doc/reference.md` ✅
1. **`src/SimpleReports.Cli/Program.cs` (`sr render`):**
   - Add flags:
     - `--pdfa3`: sets `Conformance = PdfConformance.PdfA3b`.
     - `--attach <file>` (repeatable): attaches arbitrary file (inferring MIME type for `.xml`, `.csv`, `.txt`, `.json`, else `application/octet-stream`; relationship `Supplement` unless `--facturx`).
     - `--facturx <xmlFile>`: enables PDF/A-3b and configures `PdfOptions.ForFacturX(...)` (optionally paired with `--facturx-profile <level>`).
   - Update `Usage` help text.
2. Regenerate `doc/reference.md`:
   ```powershell
   dotnet run --project src\SimpleReports.Cli -c Release -- reference --out doc\reference.md
   ```

### Step 1.5 – Tests, Build Gate & Closing WP28 ✅
1. **Unit, determinism & error tests (`tests/SimpleReports.Pdf.Tests`, `tests/SimpleReports.Tests`, `tests/SimpleReports.WinForms.Tests`, `tests/SimpleReports.Cli.Tests`):**
   - **`T-EI-02` (Determinism):** Repeated renders on `net48` and `net10.0` produce byte-identical PDF/A-3b files; cross-runtime comparison after stream decompression is byte-identical; no random UUIDs or wall-clock timestamps; changing attachment bytes changes `/ID` and `DocumentID`/`InstanceID`.
   - **`T-EI-03` (Error handling):** Every `SR5050`–`SR5055` code exercised via `RenderPdf` (throws `ReportException`, no partial output file) and `TryRenderPdf` (`Succeeded == false`, `Diagnostics` populated, no file created). Also verify `AD46` 0-page behavior with `PdfOptions`.
   - **Preview `T-GDI-04`:** `PreviewOptions.PdfOptions` produces byte-identical PDF/A-3b output via `SaveAsPdf` compared to `Report.RenderPdf(path, options)`.
   - **CLI tests:** `sr render --pdfa3 --facturx ...` produces a PDF with embedded `factur-x.xml` and XMP; invalid XML returns exit code `1` with `SR5053`.
   - **Existing golden PDFs (`T-DET-01`, `T-DET-02`, `T-PDF-01`…`05`):** Must pass with **zero changes** to `tests/det/samples.sha256`.
2. **External veraPDF suite (`T-EI-01`, `Category=EInvoice`):**
   - Add `tests/SimpleReports.Pdf.Tests/EInvoiceConformanceTests.cs` (`[Trait("Category", "EInvoice")]`): validates minimal, multi-page, RGBA PNG + RGB PNG + JPEG + BMP image reports, single `factur-x.xml`, and multi-attachment PDFs against **veraPDF** flavour `3b` (0 failed rules).
   - Update `build.ps1`: exclude `Category=EInvoice` from the default `dotnet test` pass and add a dedicated `E-Invoice (T-EI)` step that auto-detects validator paths from git-ignored `local/einvoice.json` (mirroring `local/crystalbridge.json`) with environment-variable overrides (`SR_VERAPDF`, `SR_MUSTANG_JAR`, `SR_JAVA_HOME`) (`EI-P5`), skipping with a warning when tools are absent or failing when `-RequireEInvoice` is passed.
3. **x86 VB.NET Host Smoke (`T-EI-06`, B1 part):**
   - Extend `tests/HostSmoke.VB/Program.vb` to render a PDF/A-3b invoice via `PdfOptions.ForFacturX(...)` and verify the output file contains `pdfaid:part` and `factur-x.xml`.
4. **Full gate & packaging:**
   - Run `.\build.ps1 -Pack -RequireEInvoice` (verify `T-HOST-02` pure managed `AnyCPU`, zero native binaries, all `net48` and `net10.0` suites green).
5. **Close WP28 (`CLAUDE.md` §3):**
   - Write `doc/checks/WP28_pdfa3.md` (RGBA PNG probe result, veraPDF `3b` results across all test cases, determinism hashes).
   - Update `doc/work_log.md`, `doc/implementation_plan.md` (mark WP28 ✅, update §6/§7), and merge `wp28` into `main` (`git merge --no-ff`).

---

## 4. Phase 2 – WP29: B2 – ZUGFeRD / Factur-X EN 16931 & XRechnung 3.0 ✅ (Done 2026-12-16)

Branch: `wp29` from `main` — completed and verified in [checks/WP29_zugferd.md](checks/WP29_zugferd.md).

**As-built notes:**
- **`BASIC WL` `LineTotalAmount`:** Mustangproject 2.27.0 (`FX-SCH-A-000189` / `BR-12`) requires `ram:LineTotalAmount` even in `BASIC WL`, so `ZugFerdWriter` always emits `ram:LineTotalAmount`.
- **Outside-scope VAT (`O`) & `BR-CO-26`:** Added `ZugFerdParty.PartyId` (`BT-29`/`BT-46`, emitted as `<ram:ID>`) so non-VAT-registered sellers (category `O`, no `VatId`) satisfy `BR-CO-26`, and omitted `RateApplicablePercent` for category `O` (`BR-O-05`/`BR-O-09`).
- **Verification:** `.\build.ps1 -Pack -RequireEInvoice` passed across `net48` and `net10.0` (10/10 `SimpleReports.ZugFerd.Tests` Mustang + veraPDF `3b` each, Bakery multi-VAT-rate invoice Mustang + veraPDF `3b`, `HostSmoke.VB` x86 B2 smoke, 8/8 `T-HOST-02` pure managed `AnyCPU` packages).

### Step 2.0 – Project Skeleton, Architecture Rules & Diagnostics
1. Create `src/SimpleReports.ZugFerd/SimpleReports.ZugFerd.csproj`:
   - `<TargetFrameworks>netstandard2.0;net10.0</TargetFrameworks>`, `<IsPackable>true</IsPackable>`.
   - References `SimpleReports.Core` and `SimpleReports.Pdf` only — **zero third-party NuGet dependencies** (`EI-Q5`).
   - Inherits `BannedSymbols.txt` analyzer from `Directory.Build.props`.
2. Create `tests/SimpleReports.ZugFerd.Tests/SimpleReports.ZugFerd.Tests.csproj` (`net48;net10.0`) and add both projects to `SimpleReports.sln`.
3. Update `tests/SimpleReports.Architecture.Tests/ArchitectureTests.cs`:
   - Add `SimpleReports.ZugFerd` to `Product` and `AssemblyRules` (`new[] { "SimpleReports.Core", "SimpleReports.Pdf" }`).
   - Verify `NoStaticMutableState` covers `SimpleReports.ZugFerd`.
4. Register **`SR6001`–`SR6099`** diagnostic codes in `src/SimpleReports.Core/Diagnostics/DiagnosticCodes.cs` (`EI-P1`), covering:
   - `SR6001`–`SR6019`: Missing/invalid mandatory header, party, address, tax ID, currency, date, and delivery/period fields.
   - `SR6020`–`SR6029`: Profile-specific & XRechnung 3.0 CIUS violations (e.g. missing `BuyerReference` / Leitweg-ID, missing seller electronic address or contact details, `BASIC WL` with lines).
   - `SR6030`–`SR6049`: Line item errors (empty lines, invalid unit code, invalid VAT category `S`/`Z`/`E`/`AE`/`K`/`G`/`O`, missing `TaxExemptionReason`/`TaxExemptionReasonCode` for `E`/`O`/`AE`/`K`/`G`, negative/invalid price).
   - `SR6050`–`SR6069`: Payment means / terms / preceding invoice (`BG-3`) errors (missing IBAN for SEPA `58`/`59`, missing CreditorReferenceId/MandateReference for direct debit `59`).
   - `SR6070`–`SR6089`: Arithmetic consistency errors (`BR-CO-10`…`BR-CO-16`: line net mismatch, allowance/charge total mismatch, tax basis/VAT/grand total mismatch, visual vs. XML `expectedGrandTotal` mismatch).

### Step 2.1 – VB.NET-Friendly Invoice Domain Model (`src/SimpleReports.ZugFerd/Model/`)
All public types follow `architecture.md` §10 (no generics in public signatures, arrays for collections, `decimal` for money/quantities, plain properties/constructors usable from VB.NET `net48`):

- `ZugFerdProfile` enum: `BasicWL = 0`, `Basic = 1`, `En16931 = 2`, `XRechnung = 3`.
- `ZugFerdInvoice`:
  - `InvoiceNumber` (BT-1), `IssueDate` (BT-2), `TypeCode` (BT-3, default `"380"`, also `"381"`, `"389"`), `CurrencyCode` (BT-5, default `"EUR"`), `BuyerReference` (BT-10), `Profile` (default `En16931`).
  - `Seller` (`ZugFerdParty`), `Buyer` (`ZugFerdParty`).
  - `DeliveryDate` (`DateTime?`, BT-72), `BillingPeriodStart` (`DateTime?`, BT-73), `BillingPeriodEnd` (`DateTime?`, BT-74).
  - `PrecedingInvoice` (`ZugFerdPrecedingInvoice?`, `BG-3`: `InvoiceNumber` BT-25 + `IssueDate` `DateTime?` BT-26, `EI-Q14`).
  - `PaymentMeans` (`ZugFerdPaymentMeans?`), `PaymentTerms` (`ZugFerdPaymentTerms?`: `Description` BT-20, `DueDate` `DateTime?` BT-9).
  - `Lines` (`ZugFerdLine[]`), `AllowancesCharges` (`ZugFerdAllowanceCharge[]`), `Notes` (`ZugFerdNote[]`: `Content` BT-22 + optional `SubjectCode` BT-21).
  - `PrepaidAmount` (`decimal`, BT-113, default `0m`), `RoundingAmount` (`decimal?`, BT-114).
- `ZugFerdParty`: `Name`, `Street`, `AdditionalAddress`, `PostalCode`, `City`, `CountryCode`, `VatId`, `TaxNumber`, `ElectronicAddress`, `ElectronicAddressScheme`, `ContactName`, `ContactPhone`, `ContactEmail`.
- `ZugFerdLine`: `LineId`, `ItemName`, `Description`, `SellerItemId`, `Quantity`, `UnitCode`, `NetUnitPrice`, `LineNetAmount` (`decimal?` — computed when `null`, verified when supplied), `AllowancesCharges` (`ZugFerdAllowanceCharge[]`, `EI-Q14`), `TaxCategoryCode`, `TaxRatePercent`, `TaxExemptionReason`, `TaxExemptionReasonCode`.
- `ZugFerdAllowanceCharge`: `IsCharge` (`bool`), `Amount` (`decimal`), `BaseAmount` (`decimal?`), `Percent` (`decimal?`), `Reason`, `ReasonCode`, `TaxCategoryCode` (document-level), `TaxRatePercent` (document-level), `TaxExemptionReason`, `TaxExemptionReasonCode`.
- `ZugFerdPaymentMeans`: `TypeCode`, `Iban`, `Bic`, `AccountName`, `CreditorReferenceId`, `MandateReference`, `PaymentReference`.
- `ZugFerdTotals` & `ZugFerdTaxBreakdown`:
  - `ZugFerdTotals.Calculate(ZugFerdInvoice)` computes `LineTotalAmount` (BT-106), `AllowanceTotalAmount` (BT-107), `ChargeTotalAmount` (BT-108), `TaxBasisTotalAmount` (BT-109), `TaxTotalAmount` (BT-110), `GrandTotalAmount` (BT-112), `DuePayableAmount` (BT-115), and `TaxBreakdown` (`ZugFerdTaxBreakdown[]`, sorted deterministically by `TaxCategoryCode`, `TaxRatePercent`, `TaxExemptionReasonCode`, `TaxExemptionReason`).
  - All monetary rounding uses `MidpointRounding.AwayFromZero` to 2 decimal places (`decimal.Round(v, 2, MidpointRounding.AwayFromZero)`).
- Result types (`EI-Q13`):
  - `ZugFerdXmlResult` (`bool Succeeded`, `byte[] XmlBytes`, `Diagnostic[] Diagnostics`).
  - `ZugFerdPdfOptionsResult` (`bool Succeeded`, `PdfOptions? PdfOptions`, `Diagnostic[] Diagnostics`).

### Step 2.2 – Pre-Flight Validator (`ZugFerdValidator`)
1. `Diagnostic[] ZugFerdValidator.Validate(ZugFerdInvoice invoice)`
2. `Diagnostic[] ZugFerdValidator.Validate(ZugFerdInvoice invoice, decimal expectedGrandTotal)`
3. Rules checked (returning all violations deterministically, not stopping at the first):
   - Header: non-empty `InvoiceNumber`, valid `IssueDate`, valid `TypeCode`, ISO 4217 3-letter `CurrencyCode`.
   - Parties: `Seller` and `Buyer` non-null, non-empty `Name`, ISO 3166-1 alpha-2 `CountryCode`; `Seller` has `VatId` or `TaxNumber` (for taxed lines).
   - Lines: `>= 1` line for `Basic`, `En16931`, `XRechnung`; non-empty `LineId`, `ItemName`, `UnitCode`; valid `TaxCategoryCode` (`S`, `Z`, `E`, `AE`, `K`, `G`, `O`); rate `0` required for non-`S` categories; mandatory `TaxExemptionReason` or `TaxExemptionReasonCode` for `E`, `O`, `AE`, `K`, `G` (EN 16931 `BR-E-10`, `BR-O-10`, `BR-AE-10`, `BR-K-10`, `BR-G-10`).
   - `XRechnung 3.0` CIUS (`BR-DE-1`…`BR-DE-21`): non-empty `BuyerReference` (BT-10), seller `ElectronicAddress` + scheme (BT-34), seller contact (`ContactName`, `ContactPhone`, `ContactEmail`), buyer `ElectronicAddress` + scheme (BT-49), payment means or payment terms present.
   - Payment means: `Iban` required for `58`/`59`; `CreditorReferenceId` + `MandateReference` required for `59`.
   - Arithmetic (`BR-CO-10`…`BR-CO-16`): explicit `LineNetAmount` matches `Round(Quantity * NetUnitPrice + lineCharges - lineAllowances, 2)`; `TaxBasisTotalAmount == LineTotalAmount - AllowanceTotalAmount + ChargeTotalAmount`; `GrandTotalAmount == TaxBasisTotalAmount + TaxTotalAmount`; `DuePayableAmount == GrandTotalAmount - PrepaidAmount + (RoundingAmount ?? 0)`.
   - Visual cross-check: `expectedGrandTotal == totals.GrandTotalAmount` (exact `decimal` match, `0.01` difference is an error).

### Step 2.3 – Deterministic CII D16B XML Writer (`ZugFerdWriter`)
1. Namespaces:
   - `rsm = urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100`
   - `ram = urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100`
   - `udt = urn:un:unece:uncefact:data:standard:UnqualifiedDataType:100`
   - `qdt = urn:un:unece:uncefact:data:standard:QualifiedDataType:100`
2. Exact UN/CEFACT CII D16B element ordering:
   - `rsm:ExchangedDocumentContext` (`ram:GuidelineSpecifiedDocumentContextParameter/ram:ID` per `ZugFerdProfile`; `ram:BusinessProcessSpecifiedDocumentContextParameter/ram:ID` for `XRechnung` `urn:fdc:peppol.eu:2017:poacc:billing:01:1.0` when appropriate)
   - `rsm:ExchangedDocument` (`ID`, `TypeCode`, `IssueDateTime` format `102`, `IncludedNote`)
   - `rsm:SupplyChainTradeTransaction`:
     - `ram:IncludedSupplyChainTradeLineItem` (each line: `AssociatedDocumentLineDocument`, `SpecifiedTradeProduct`, `SpecifiedLineTradeAgreement` with `NetPriceProductTradePrice`, `SpecifiedLineTradeDelivery` with `BilledQuantity` + `unitCode`, `SpecifiedLineTradeSettlement` with `ApplicableTradeTax`, line `SpecifiedTradeAllowanceCharge`, `SpecifiedTradeSettlementLineMonetarySummation`)
     - `ram:ApplicableHeaderTradeAgreement` (`BuyerReference`, `SellerTradeParty`, `BuyerTradeParty`)
     - `ram:ApplicableHeaderTradeDelivery` (`ActualDeliverySupplyChainEvent`)
     - `ram:ApplicableHeaderTradeSettlement` (`CreditorReferenceID`, `PaymentReference`, `InvoiceCurrencyCode`, `SpecifiedTradeSettlementPaymentMeans`, `ApplicableTradeTax` breakdown, `BillingSpecifiedPeriod`, document `SpecifiedTradeAllowanceCharge`, `SpecifiedTradePaymentTerms`, `SpecifiedTradeSettlementHeaderMonetarySummation`, `InvoiceReferencedDocument` for `BG-3`)
3. Public entry points (throwing and non-throwing):
   - `byte[] WriteXml(ZugFerdInvoice invoice)` / `ZugFerdXmlResult TryWriteXml(ZugFerdInvoice invoice)`
   - `PdfOptions ToPdfOptions(ZugFerdInvoice invoice, DateTime creationDate)` / `ZugFerdPdfOptionsResult TryToPdfOptions(ZugFerdInvoice invoice, DateTime creationDate)` plus no-`DateTime` overloads `ToPdfOptions(ZugFerdInvoice invoice)` / `TryToPdfOptions(ZugFerdInvoice invoice)` (`CreationDate == default`, stamped by `Report`, `EI-P3`) and optional `expectedGrandTotal` overloads.
   - Output encoding: UTF-8 without BOM (`new UTF8Encoding(false)`), `\n` line endings, `CultureInfo.InvariantCulture` everywhere.

### Step 2.4 – Bakery Sample Integration (`samples/Bakery`, `EI-P4`)
1. Reference `SimpleReports.ZugFerd` from `samples/Bakery/Bakery.App/Bakery.App.csproj`.
2. Map a Bakery invoice (seller bakery master data, customer party, invoice lines with 7 % / 19 % VAT rates, totals, SEPA payment terms) to a `ZugFerdInvoice` (`ZugFerdProfile.En16931`) with the printed invoice total passed to `expectedGrandTotal` cross-check.
3. Add a **"ZUGFeRD-PDF exportieren…"** export action in the Bakery invoice view (and wire `PreviewOptions.PdfOptions` on the invoice preview so "Als PDF speichern…" also writes the valid ZUGFeRD PDF/A-3b file).
4. Add automated coverage in `tests/Bakery.Tests` verifying that Bakery's ZUGFeRD export produces a valid PDF/A-3b file with embedded `factur-x.xml` matching the printed invoice grand total (and include it in the `Category=EInvoice` veraPDF + Mustang/KoSIT validation run).

### Step 2.5 – Tests, Validators, x86 Smoke & Closing WP29
1. **Pure-C# unit, XSD & determinism tests (`tests/SimpleReports.ZugFerd.Tests`, runs everywhere without Java):**
   - Bundle official UN/CEFACT CII D16B XSD files (test-only under `tests/SimpleReports.ZugFerd.Tests/Schemas/`, verifying redistribution license or keeping in `local/` if needed — note: UN/CEFACT CII D16B XSDs from Factur-X / ZUGFeRD release packages are freely redistributable; verify exact notice).
   - Test matrix (`T-EI-04` XSD part):
     1. Standard German B2B invoice (`EN 16931`, 19 % VAT, SEPA credit transfer `58`)
     2. Credit note (`TypeCode = 381`, `BG-3` `PrecedingInvoice`, negative/credit amounts)
     3. Multi-VAT-rate invoice (19 % `S` + 7 % `S` + 0 % `E` exempt with BT-120/BT-121 + 0 % `O` outside-scope voucher with BT-120)
     4. SEPA direct debit (`TypeCode = 59`, `CreditorReferenceId`, `MandateReference`)
     5. Document-level and line-level allowances & charges
     6. `BASIC` and `BASIC WL` profiles
     7. `XRechnung 3.0` standalone XML (with Leitweg-ID, electronic addresses, seller contact)
   - Validator error tests for `SR6001`–`SR6089` (including `expectedGrandTotal` off by `0.01`).
   - Determinism tests: identical XML bytes across repeated runs and across `net48` and `net10.0`.
2. **External Schematron & hybrid PDF tests (`T-EI-04` Schematron + `T-EI-05`, `Category=EInvoice`):**
   - Run **Mustangproject** / **KoSIT Validator** (with EN 16931 + XRechnung 3.0 Schematron rules) against all 7 test XMLs (`T-EI-04`: 0 errors).
   - Render a hybrid invoice PDF via `report.RenderPdf(path, ZugFerdWriter.ToPdfOptions(invoice, now))` and validate against **both** veraPDF `3b` **and** Mustang / KoSIT hybrid validation (`T-EI-05`: 0 errors).
3. **x86 VB.NET Host Smoke (`T-EI-06`, B2 part):**
   - Extend `tests/HostSmoke.VB/Program.vb` to construct a `ZugFerdInvoice` in VB.NET (`net48` x86), call `ZugFerdWriter.ToPdfOptions(...)`, and render a hybrid PDF/A-3b invoice via `Report.RenderPdf`.
4. **Full gate & packaging:**
   - Regenerate `doc/reference.md` (now including `SR6001`–`SR6099` from `DiagnosticCodes.cs`, `EI-P1`).
   - Run `.\build.ps1 -Pack -RequireEInvoice` (confirm `SimpleReports.ZugFerd.nupkg` passes `tools/check-packages.ps1` `T-HOST-02`, zero native binaries, all `net48` and `net10.0` suites green).
5. **Close WP29 (`CLAUDE.md` §3):**
   - Write `doc/checks/WP29_zugferd.md` (XSD + Mustang/KoSIT Schematron + veraPDF `3b` validation matrix).
   - Update `doc/work_log.md`, `doc/implementation_plan.md` (mark WP29 ✅, update §6/§7), and merge `wp29` into `main` (`git merge --no-ff`).

---

## 5. Open Questions (All Decided)

All specification questions (`EI-Q1`–`EI-Q14`) are decided in [einvoice_spec.md](einvoice_spec.md) §8, and all five implementation-planning questions (`EI-P1`–`EI-P5`) below are decided and folded into §§1–4.

### EI-P1 – Placement of `SR6001`–`SR6099` diagnostic codes (`DiagnosticCodes.cs` vs. `SimpleReports.ZugFerd`)
`einvoice_spec.md` `EI-Q13` decided on `Diagnostic[]` + `SR6001`–`SR6099` and left the registry location open (`"in SimpleReports.ZugFerd or DiagnosticCodes.cs"`). Today `SimpleReports.Core/Diagnostics/DiagnosticCodes.cs` already centralizes codes emitted by other packages (`SR5020` in `Pdf`, `SR5030` in `WinForms`, `SR5040` in `Compare`) so `sr reference` generates one complete code table in `doc/reference.md`.

- **(a) Register `SR6001`–`SR6099` in `SimpleReports.Core/Diagnostics/DiagnosticCodes.cs` (alongside `SR5050`–`SR5059`).** Single authoritative registry preventing accidental code reuse, and `sr reference` automatically documents every `SR6xxx` code in `doc/reference.md`. Adds only string constants/descriptions to Core (no logic or dependencies).
- **(b) Define a separate `ZugFerdDiagnosticCodes` class inside `SimpleReports.ZugFerd` only.** Keeps `SimpleReports.Core` completely untouched for B2, at the cost of splitting the diagnostic registry and omitting `SR6xxx` from `doc/reference.md`.

**Recommendation: (a)** — consistent with how `SR5020`/`SR5030`/`SR5040` already work, keeps `doc/reference.md` complete, and preserves Core's zero-dependency isolation.

**Decision:** Decided 2026-12-15: **(a)** (as recommended — folded into §2.2, §4 Step 2.0, and §4 Step 2.5).

---

### EI-P2 – Scheduling of WP28 (B1) & WP29 (B2) relative to WP22 (hardening) and WP23 (public release)
`EI-Q8` decided that B1 runs before B2, leaving open where `WP28` (B1) and `WP29` (B2) sit relative to `WP22` (hardening) and `WP23` (public v1.0 release) in `doc/implementation_plan.md` §5.

- **(a) Run Phase 0 + WP28 (B1) next (before WP22/WP23) so Host A can drop its virtual e-invoice printer immediately and B1 ships in v1.0; decide after WP28 whether WP29 (B2) runs before or after WP23.** Fast value delivery without delaying public release by a week.
- **(b) Run Phase 0 + WP28 (B1) + WP29 (B2) both before WP22/WP23.** Public v1.0 launches with full PDF/A-3b + ZUGFeRD / XRechnung 3.0 support, adding ~7–10 days before WP22/WP23.
- **(c) Run WP22 and WP23 first (public v1.0 release), then run Phase 0 + WP28 (B1) + WP29 (B2) as v1.1.** Shortest path to public v1.0, but defers replacing Host A's virtual e-invoice printer.

**Recommendation: (a)** — unblocks Host A's e-invoice workflow in ~2–3 days and keeps the v1.0 release schedule flexible.

**Decision:** Decided 2026-12-15: **(a)** (as recommended — folded into §1, §2.1, §2.3, and §4).

---

### EI-P3 – `PdfOptions.CreationDate` ergonomics on the `Report` facade (`Report.RenderPdf` / `PreviewOptions`)
`SimpleReports.Pdf.PdfOptions` currently requires `new PdfOptions(DateTime creationDate)`. When calling through `Report.RenderPdf(path, options)` or setting `PreviewOptions.PdfOptions`, the facade already holds `_preparedNow` (set from `RenderRequest.Now` / `Prepare`).

- **(a) Add a parameterless `PdfOptions()` constructor and no-`DateTime` overloads of `PdfOptions.ForFacturX(xmlPath[, conformanceLevel])` / `ForFacturX(xmlBytes[, conformanceLevel])` (and `ZugFerdWriter.ToPdfOptions(invoice)` in B2), where `CreationDate == default` instructs `Report` to stamp `_preparedNow` automatically.** Keeps VB.NET host calls to a single line (`report.RenderPdf(path, PdfOptions.ForFacturX(xmlPath))`) while `PdfRenderer.Render` itself still never reads `DateTime.Now` (requiring a non-default `CreationDate` when called directly).
- **(b) Require an explicit `DateTime creationDate` on every `PdfOptions` / `ForFacturX` / `ToPdfOptions` call.** Avoids a sentinel `default(DateTime)` value, at the cost of every host call passing a timestamp twice.

**Recommendation: (a)** — noticeably cleaner VB.NET ergonomics with zero loss of determinism (`G5`).

**Decision:** Decided 2026-12-15: **(a)** (as recommended — folded into §2.2, §3 Step 1.2–1.3, and §4 Step 2.3).

---

### EI-P4 – Bakery sample application (`samples/Bakery`) integration
The Bakery sample application already includes an invoice report.

- **(a) Keep WP28 and WP29 scoped to the product libraries, CLI, and `HostSmoke.VB` (do not modify `samples/Bakery` in WP28/WP29; optional follow-up later).** Keeps both WPs focused and fast to verify.
- **(b) Add a ZUGFeRD / Factur-X export option to `samples/Bakery` as part of WP29.** Provides a runnable end-to-end UI example of B2 in the repository, adding ~0.5–1 day to WP29.

**Recommendation: (a)** — keep WP28/WP29 focused on the libraries and automated conformance suites; a Bakery e-invoice demo can follow cleanly once WP29 is complete.

**Decision:** Decided 2026-12-15: **(b)** (folded into §1 and §4 Step 2.4).

---

### EI-P5 – Locating dev-only Java validators (`veraPDF` and `Mustang` / `KoSIT`) for `Category=EInvoice`
`EI-Q6` decided on an optional dev-only test category (`Category=EInvoice`, enforceable via `build.ps1 -RequireEInvoice`). On the dev PC, veraPDF 1.30.4 runs with a portable Java 21 runtime (`K1b_pdfa3.md`).

- **(a) Store local validator paths in a git-ignored `local/einvoice.json` (mirroring `local/crystalbridge.json`), with environment-variable overrides (`SR_VERAPDF`, `SR_MUSTANG_JAR`, `SR_JAVA_HOME`), auto-detected by `build.ps1` and `Category=EInvoice` tests.** Zero system `PATH` pollution, works cleanly with portable Java 21, and stays safely outside tracked files (`RK12`).
- **(b) Require `verapdf` and `mustang` / `kosit` executables on the system `PATH`.** Simpler lookup, but requires global machine setup and clashes with portable Java installations.

**Recommendation: (a)** — mirrors the proven `local/crystalbridge.json` pattern already used in this repository.

**Decision:** Decided 2026-12-15: **(a)** (as recommended — folded into §3 Step 1.5).
