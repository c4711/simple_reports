# Check K1b – PDF/A-3b with embedded invoice XML (ZUGFeRD / Factur-X container) with PDFsharp 6.2.4

Status: **passed with one post-save workaround** · Date: 2026-11-18 · Follows: [K1_pdfsharp.md](K1_pdfsharp.md), finding F1

## Question

Can PDFsharp 6.2.4 (the last MIT version) produce a **valid PDF/A-3b** file with an embedded `factur-x.xml` (backlog B1, B2), **without workarounds in PDFsharp's internals**? The answer decides between option A (stay on PDFsharp 6.2.4) and option B (own PDF writer) for F1.

## Setup

- Prototype: `spikes/K1_pdfsharp/K1b.PdfA/` (throw-away), run on net48 x86. A synthetic CII invoice (`factur-x.xml`, profile EN 16931, fictitious parties).
- Validator: **veraPDF 1.30.4** (greenfield), flavour `3b`, installed locally as a dev-only tool with a portable Java 21 runtime.
- ICC profile for the test: the Windows sRGB profile from `C:\Windows\System32\spool\drivers\color`. Not redistributable; the product needs a freely redistributable sRGB profile (to be chosen).
- Variants:
  - `plain`: ordinary PDF with `AddEmbeddedFile` only;
  - `setpdfa`: plain plus PDFsharp's own `SetPdfA()`;
  - `full`: plus, through PDFsharp's public object API, `AFRelationship /Alternative`, MIME subtype `text/xml`, `/Params`, catalog `/AF`, an sRGB output intent, and our own XMP with PDF/A-3b identification and the Factur-X extension schema;
  - `full + incremental update`: the `full` output with an incremental update appended after `Save`, which adds our XMP as a new object and a new catalog revision pointing to it.

## Results

| Variant | veraPDF PDF/A-3b | Failing rules |
|---|---|---|
| `plain` | FAIL | 6.6.4-1 (no PDF/A identification), 6.8-1/-3/-4 (embedded file: MIME type, `AFRelationship`, `/AF`), 6.2.4.3-2/-4 (no output intent for DeviceRGB) |
| `setpdfa` | — | Exception at the first `DrawString`: `SetPdfA()` switches PDFsharp into PDF/UA structure-tagging mode |
| `full` | FAIL | 6.6.4-1 only: PDFsharp **replaced our XMP** with its own |
| `full + incremental update` | **PASS** | – |

Everything except the XMP works through PDFsharp's public API: embedded file with `AFRelationship`, `/AF`, MIME type (`SetName("/Subtype", "/text/xml")`; PDFsharp escapes it to `text#2Fxml` correctly), `/Params`, output intent, Info/XMP consistency, font embedding. The missing Adler-32 trailer in PDFsharp's Flate streams (K1) does not bother veraPDF.

### Why XMP needs a workaround

Decompiled from PDFsharp 6.2.4 (`PdfDocument.PrepareForSave`): the last statement before writing is

```csharp
Catalog.Elements.SetReference("/Metadata", new PdfMetadata(this));
```

It runs unconditionally. `PdfMetadata` builds XMP from a fixed template (Info fields plus two random UUIDs). Its only PDF/A option is a hard-coded `pdfaid:part 1 / conformance A`, which is only written after `SetPdfA()`, and that also forces PDF/UA tagging. There is **no API to supply our own XMP**. The same code is in 6.5.0.

So a ZUGFeRD/Factur-X file needs one of:

- **a post-save incremental update** (used here, ~60 lines): append our XMP object, a new catalog revision and an xref section. This is a standard PDF mechanism and veraPDF accepts it. PDFsharp's own XMP stays in the file as an unused object (its random UUIDs are already handled by the K1 determinism patch).
- **a vendored fork of PDFsharp 6.2.4** (MIT) with that line changed to keep an existing `/Metadata`. This means building PDFsharp from source in our repository.
- **option B**, our own writer.

Not checked: the ZUGFeRD-specific validation of the container and XML (Mustang validator). Running it was blocked by the session's permission rules; it validates B2's XML content more than the PDF container, which veraPDF already covers.

## Assessment for F1

| | A – PDFsharp 6.2.4 + post-save layer | B – own writer |
|---|---|---|
| PDF/A-3b + embedded XML (B1) | **proven** (veraPDF PASS) | to be built, ~300–500 LOC on top of the writer |
| Workarounds | two post-save steps: same-length patches (K1) and an incremental update for XMP (K1b); both depend on PDFsharp 6.2.4's exact output, which is stable because the version is frozen | none |
| Effort | ~1–2 days for both post-save steps, as product code with tests | 10–15 days writer + 2–3 days PDF/A-3 |
| Cross-runtime byte identity (F2) | no (Deflate differs) | possible |
| Maintenance | frozen MIT version; PDFsharp fixes from 6.5 on are AGPL and unusable | all ours |

**Recommendation: A.** The deciding question of K1b, whether PDFsharp 6.2.4 can produce a valid e-invoice container, is answered with yes. The price is a small post-save layer in `SimpleReports.Pdf`, isolated, deterministic and covered by tests. That is far cheaper than B. B stays the documented fallback (RK6) if more PDFsharp limitations show up. The vendored fork is the intermediate step if post-save patches start to accumulate.
