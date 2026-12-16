# Check WP28 – PDF/A-3b Container, CC0 sRGB ICC Profile & RGBA PNG Probe

Status: **passed** · Date: 2026-12-16 · Work package: **WP28 (B1)** · Follows: [K1b_pdfa3.md](K1b_pdfa3.md)

## 1. ICC Profile License Verification & Procurement (`EI-Q1`)

- Initial check of `ellelstone/elles_icc_profiles` (`sRGB-elle-V2-srgbtrc.icc`) showed its upstream `LICENSE` releases the ICC profiles under **CC-BY-SA-3.0** (Share-Alike) and the generator code under GPL-2.0 — not CC0.
- Selected **`sRGB-v2-micro.icc`** (456 bytes, magic `acsp`) from `saucecontrol/Compact-ICC-Profiles`, which is explicitly dedicated under **CC0 1.0 Universal (Public Domain)**, embedded as `src/SimpleReports.Pdf/Resources/sRGB-v2-micro.icc` with full attribution in `THIRD-PARTY-NOTICES.md`.

## 2. RGBA PNG & Image Transparency Probe (`EI-Q11`)

Tested against **veraPDF 1.30.4** (greenfield, flavour `3b`, portable Temurin JRE 21 configured in git-ignored `local/einvoice.json`):

| Probe case | Setting | veraPDF `3b` | Finding |
|---|---|---|---|
| `icc_only.pdf` | `sRGB-v2-micro.icc` (`/GTS_PDFA1`), text + `factur-x.xml` | **PASS** (0 failed rules) | CC0 `sRGB-v2-micro.icc` satisfies rule `6.2.4.3`. |
| `images_no_group.pdf` | RGBA PNG (alpha=128) + RGB PNG + JPEG + BMP, PDFsharp defaults | FAIL (`6.2.8-3` × 3) | PDFsharp 6.2.4 defaults `XImage.Interpolate = true`, violating ISO 19005-3 clause `6.2.8` test 3 (`/Interpolate` must be `false`). No rule `6.4` failure. |
| `images_with_group.pdf` | Same + `/Group << /Type /Group /S /Transparency /CS /DeviceRGB >>` | FAIL (`6.2.8-3` × 3) | Same `6.2.8-3` `/Interpolate true` violation only. |
| `images_with_group.pdf` + `Interpolate = false` | Same + `image.Interpolate = false` in PDF/A-3b mode | **PASS** (0 failed rules) | Setting `image.Interpolate = false` + page `/Group` passes veraPDF `3b` cleanly for RGBA PNG, RGB PNG, JPEG, and BMP. |

## 3. Automated Conformance & Gate Results (`build.ps1 -Pack -RequireEInvoice`)

All suites passed on both `net48` and `net10.0` (149.0 s total):

- **`T-EI-01` (`Category=EInvoice`, veraPDF 1.30.4 `-f 3b`, 4/4 PASS on `net48` and 4/4 PASS on `net10.0`):**
  1. `MinimalPdfA3bPassesVeraPdf3b` — PASS (0 failed rules)
  2. `MultiPageWithAuthorAndUtcOffsetPassesVeraPdf3b` — PASS (0 failed rules; 3 pages, `dc:creator` + `+01:00` offset)
  3. `ImagesRgbaPngRgbPngJpegAndBmpPassVeraPdf3b` — PASS (0 failed rules; RGBA PNG + RGB PNG + JPEG + BMP + `factur-x.xml`)
  4. `FacturXAndMultipleAttachmentsPassVeraPdf3b` — PASS (0 failed rules; `factur-x.xml` + `terms.txt` + `data.csv`)
- **`T-EI-02` (Determinism):** Repeated PDF/A-3b renders are byte-identical; changing attachment bytes changes `xmpMM:DocumentID` and `xmpMM:InstanceID`; all existing golden PDF hashes (`tests/det/samples.sha256`) passed with **zero changes**.
- **`T-EI-03` (Diagnostics `SR5050`–`SR5055` & `AD46`):** All 6 diagnostic codes verified on `PdfRenderer`, `Report.RenderPdf`/`TryRenderPdf`, and `sr render` (zero bytes / no file written on error); `AD46` 0-page behavior verified unchanged with `PdfOptions`.
- **`T-GDI-04` (Preview Save as PDF):** `PreviewOptions.PdfOptions` writes byte-identical PDF/A-3b output compared to `Report.RenderPdf(path, options)`.
- **`T-EI-06` (B1 x86 VB.NET Host Smoke & Packaging):** `HostSmoke.VB` (32-bit `net48` x86) passed `Report.RenderPdf(path, PdfOptions.ForFacturX(fxXml))`; `tools/check-packages.ps1` (`T-HOST-02`) confirmed all 7 shipped `.nupkg` packages remain pure managed `AnyCPU` with zero native binaries.
