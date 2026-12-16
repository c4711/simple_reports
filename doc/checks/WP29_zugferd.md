# Check WP29 – ZUGFeRD / Factur-X EN 16931 & XRechnung 3.0 Validation Matrix

Status: **passed** · Date: 2026-12-16 · Work package: **WP29 (B2)** · Follows: [WP28_pdfa3.md](WP28_pdfa3.md)

## 1. Validators Used

- **Pure-C# CII D16B XSD (`SimpleReports.ZugFerd.Tests`):** Official Factur-X EN 16931 / UN/CEFACT CII D16B XSDs (`tests/SimpleReports.ZugFerd.Tests/Schemas/`, test-only, never shipped), run on both `net48` and `net10.0` in default `build.ps1`.
- **External Schematron & hybrid PDF (`Category=EInvoice`, `build.ps1 -RequireEInvoice`):**
  - **Mustangproject CLI `2.27.0`** (`Mustang-CLI-2.27.0.jar`, configured in git-ignored `local/einvoice.json` under `mustangJar`, running on portable Temurin JRE 21): validates UN/CEFACT CII D16B XSD, Factur-X profile Schematron (`BASIC WL`, `BASIC`, `EN 16931`), EN 16931 Schematron, XRechnung 3.0 Schematron, and hybrid PDF/A-3b + Factur-X XMP.
  - **veraPDF `1.30.4`** (flavour `3b`, configured in `local/einvoice.json` under `veraPdf`).

## 2. Schematron Findings Fixed During Verification

1. **`BASIC WL` `LineTotalAmount` (`FX-SCH-A-000189`, `BR-12`, `BR-CO-13`):** Factur-X `BASIC WL` requires `ram:LineTotalAmount` (BT-106) even though line items are absent; `ZugFerdWriter` now always emits `ram:LineTotalAmount`.
2. **Outside-scope VAT category `O` (`BR-O-02`, `BR-O-05`, `BR-O-09`, `BR-O-11`, `BR-O-12`, `BR-CO-26`):** EN 16931 forbids mixing category `O` ("Not subject to VAT") with other VAT categories on the same invoice, forbids `RateApplicablePercent` on category `O`, forbids Seller `VatId` on category `O`, and requires a seller identifier (`BT-29` `ram:ID`, `BT-30`, or `BT-31`). `ZugFerdWriter` omits `RateApplicablePercent` for category `O` and emits `<ram:ID>` from `ZugFerdParty.PartyId` (`BT-29`/`BT-46`) when supplied.

## 3. Validation Matrix (`T-EI-04`, `T-EI-05`, `T-EI-06`, `EI-P4`)

All tests passed on both `net48` and `net10.0` in `.\build.ps1 -Pack -RequireEInvoice` (183.3 s total):

| Test / Scenario | Profile | CII D16B XSD (C#) | Mustang 2.27.0 Schematron | veraPDF 1.30.4 `3b` |
|---|---|---|---|---|
| 1. Standard German B2B (`19 % S`, SEPA `58`) | `EN 16931` | **PASS** | **PASS** (0 errors) | – |
| 2. Credit note (`TypeCode 381`, `BG-3` preceding invoice) | `EN 16931` | **PASS** | **PASS** (0 errors) | – |
| 3. Multi-VAT-rate (`19 % S` + `7 % S` + `0 % E` + `0 % Z`) | `EN 16931` | **PASS** | **PASS** (0 errors) | – |
| 3b. Outside-scope VAT (`0 % O`, `VATEX-EU-O`, `PartyId` `BT-29`) | `EN 16931` | **PASS** | **PASS** (0 errors) | – |
| 4. SEPA direct debit (`TypeCode 59`, creditor ref + mandate) | `EN 16931` | **PASS** | **PASS** (0 errors) | – |
| 5. Line & document allowances/charges + invoice notes | `EN 16931` | **PASS** | **PASS** (0 errors) | – |
| 6a. `BASIC` profile | `BASIC` | **PASS** | **PASS** (0 errors) | – |
| 6b. `BASIC WL` profile (no lines, `TaxBreakdown`) | `BASIC WL` | – (WL subset) | **PASS** (0 errors) | – |
| 7. Standalone `XRechnung 3.0` (Leitweg-ID, electronic addresses, contact) | `XRECHNUNG` | **PASS** | **PASS** (0 errors) | – |
| Hybrid PDF (`T-EI-05`, multi-VAT-rate invoice) | `EN 16931` | **PASS** | **PASS** (`PDF:valid`, `XML:valid`) | **PASS** (0 failed rules) |
| Bakery sample multi-VAT-rate invoice (`EI-P4`, 7 % + 19 % + logo) | `EN 16931` | **PASS** (45/45 invoices) | **PASS** (`PDF:valid`, `XML:valid`) | **PASS** (0 failed rules) |

## 4. Additional Gate Verification

- **Validator diagnostics (`SR6001`–`SR6071`):** All 32 registered codes exercised in `ZugFerdValidatorTests` (including `0.01` mismatches on `LineNetAmount` `SR6070` and `expectedGrandTotal` `SR6071`, throwing `ReportException` and non-throwing `Try*` APIs) and documented in `doc/reference.md`.
- **Determinism:** UTF-8 without BOM, `\n` line endings, byte-identical XML across repeated runs on `net48` and `net10.0`; `SimpleReports.ZugFerd` wired to `src/BannedSymbols.txt`, zero third-party NuGet dependencies, zero static mutable state (`ArchitectureTests`).
- **x86 VB.NET Host Smoke (`T-EI-06` B2):** `HostSmoke.VB` (`net48` x86) constructs a `ZugFerdInvoice` in VB.NET, calls `ZugFerdWriter.ToPdfOptions(zfInvoice, 238D)`, renders via `Report.RenderPdf`, and verifies `pdfaid:part`, `factur-x.xml`, and `EN 16931` XMP.
- **Packaging (`T-HOST-02`):** `tools/check-packages.ps1` confirmed all 8 `.nupkg` packages (including `SimpleReports.ZugFerd.0.1.0-dev.nupkg`) are pure managed `AnyCPU` with zero native binaries.
