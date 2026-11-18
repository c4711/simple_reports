# Check K1 – PDFsharp 6 against Q19 and AD15

Status: **technically passed; licence decision open** · Date: 2026-11-18 · Plan: [implementation_plan.md](../implementation_plan.md) §2, group A

## Question

Does PDFsharp 6 meet the Q19 conditions (fonts embedded and subset, text positions readable by PdfPig, deterministic output) and AD15 (one content-addressed static font resolver, several engines with different font folders), on .NET Framework 4.8 x86 and on .NET 8?

## Setup

- Prototype: `spikes/K1_pdfsharp/` (throw-away). `K1.Render` targets net48 (x86) and net8.0; `K1.Check` (net8.0) reads the PDFs with PdfPig 0.1.16. `run.sh <outdir>` runs the whole matrix.
- Test document: 25 text lines in Liberation Sans (regular, bold, italic), Liberation Serif and Arial (from the Windows fonts folder) at 7–14 pt, with umlauts, `ß`, `€` and an en dash; one right-aligned amount; solid, dashed and dotted lines; boxes with stroke, fill and corner radius; a PNG, a JPEG and a BMP image.
- Font resolver as in AD15: font files registered by SHA-256; the font family name passed to PDFsharp is the hash key.
- Runs: two runs per runtime in separate processes; the same with compression off; 10 × 2 parallel renders per runtime with two "engines" whose font folders map the family `Sans` to different files.

## Results

| Criterion | Result |
|---|---|
| Runs on net48 x86 (netstandard2.0 build) and net8.0 | **Pass** |
| Text positions: PdfPig finds all 25 lines; deviation from the requested baseline position | **Pass**, 0.0000 pt (criterion 0.1 pt), both runtimes |
| Fonts embedded (`FontFile2`) and subset-tagged | **Pass**, all fonts |
| Images: PNG, JPEG, BMP | **Pass** |
| Content-addressed static resolver; two engines with different font folders in parallel | **Pass**: engine B gets Liberation Serif where engine A gets Liberation Sans; identical files are shared through the hash |
| Byte-identical output, same runtime, separate processes, parallel renders | **Pass, with post-processing** (see below); also identical before and after a reboot of the PC |
| Byte-identical output, net48 vs. net8 | **Fail**, cause found: the Deflate compressor differs between the runtimes. With compression off, the files are identical except for the PNG image, which is always Flate-compressed |

### Sources of non-determinism in PDFsharp 6.2.4, and the fixes used

| Source | Fix in the prototype |
|---|---|
| Random 6-letter font subset tags (`RKPFNT+Liberation Sans`) | After `Save`, replaced by `SRAAAA`, `SRAAAB`, … in order of first appearance (same length) |
| Random UUIDs in the XMP metadata (`xmpMM:DocumentID`, `InstanceID`) | Replaced by UUIDs derived from a SHA-256 of the file with the UUIDs blanked (same length) |
| Trailer comment names the runtime (`under .NET 2.0` / `.NET 8.0`) | Replaced by a fixed comment of the same length |
| `CreationDate`/`ModDate` written with the machine's UTC offset (net48 wrote `+01'00'` for a UTC date) | Date strings written directly (`D:20260101000000Z`) |
| Document `/ID` | Set through `Internals.FirstDocumentID`/`SecondDocumentID` (in the product: from a hash of the Page Model) |

All patches touch only uncompressed parts and keep the length, so every xref offset stays valid. They depend on PDFsharp's exact output format and must be covered by a test that fails if a PDFsharp update changes it.

## Findings that need a decision

### F1 – Licence: PDFsharp 6.5.0 is AGPL-3.0-only *(blocking for Q19)*

All PDFsharp releases up to **6.2.4 are MIT**. The current release **6.5.0 is licensed `AGPL-3.0-only`** (nuspec licence expression). AGPL is copyleft and conflicts with spec §9 ("no copyleft in shipped packages") and with the MIT licence of SimpleReports (Q17). The check was run on 6.2.4.

Options:

- **A – Pin PDFsharp 6.2.4 (MIT)** and keep it. If a fix is ever needed, vendor the 6.2.4 source (MIT allows it). Our renderer interface keeps the backend replaceable.
- **B – Own PDF writer** in `SimpleReports.Pdf` (objects, xref, Type0/CID fonts with our own TrueType subsetting, JPEG pass-through, PNG/BMP decoding, Flate through `System.IO.Compression`): about 1,500–2,500 LOC and 10–15 days. Deterministic by construction, no post-processing, identical output on both runtimes if we use one compressor.
- **C – Another library.** No MIT/Apache candidate known to be equal in maturity for TrueType subsetting on netstandard2.0; would need its own check.
- Not an option: PDFsharp 6.5 under AGPL, or a commercial PDFsharp licence (the published packages would carry it).

**Recommendation: A**, confirmed by check [K1b](K1b_pdfa3.md) (PDF/A-3b with embedded invoice XML passes veraPDF, with one post-save step for the XMP). 6.2.4 passes every technical criterion, and we only write PDFs, so the exposure to unfixed bugs is small. Keep B as the documented fallback (risk RK6) if the post-processing proves brittle or a needed fix is missing.

### F2 – Determinism across runtimes

Byte identity between the net48 and net8 builds (T-DET-02, AD18) is not achievable with PDFsharp, because its Flate compression differs between the two builds. Everything else (content streams, font subsets, positions) is identical.

**Recommendation:** T-DET-02 compares the two runtimes after **decompressing all streams** (and still requires byte identity within each runtime, T-DET-01). With option B (own writer) full byte identity would be possible.

## Minor observations

- PDFsharp's Flate streams have no Adler-32 trailer (the Deflate data is complete). PDF readers and PdfPig accept this; strict PDF/A validators might not (relevant for backlog B1).
- PDFsharp 6.2.4 brings two dependencies on netstandard2.0: `Microsoft.Extensions.Logging.Abstractions` 8.0.3 and `System.Security.Cryptography.Pkcs` 8.0.1 (both MIT, pure managed). On net48 they pull in polyfill assemblies; the x86 host smoke test (S2) must confirm that no binding redirects are needed in the hosts.
- The right-aligned amount was placed with PDFsharp's own measurement here. In the product, Core measures (Q27); K2 covers that.
