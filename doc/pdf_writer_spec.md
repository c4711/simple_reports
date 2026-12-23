# SimpleReports – Own PDF Writer Specification (B8)

Status: **v1.9 (Built, WP31 done)** (2026-12-23) · Backlog item: [B8](backlog.md#b8--replace-pdfsharp-624-with-an-own-minimal-pdfa-3b-writer) · Based on: [architecture.md](architecture.md) §9.1 (AD15, AD23, AD24, AD47), [K1 check](checks/K1_pdfsharp.md), [WP28 check](checks/WP28_pdfa3.md)

Changes in v1.9 (2026-12-23, WP31.10): the writer is the product's renderer and PDFsharp is removed; T-PERF-07 as built (PW-P08) ([check report](checks/WP31.10_removal.md)).

Changes in v1.8 (2026-12-23, WP31.8): a damaged font file gives SR5012 before the first byte (PW-F25) ([check report](checks/WP31.8_hardening.md)).

Changes in v1.7 (2026-12-22, WP31.7): as-built notes on attachments, time offset and checks (PW-F03, PW-F05, PW-F44) ([check report](checks/WP31.7_pdfa.md)).

Changes in v1.6 (2026-12-22, WP31.6): SR5013 (PW-F37), SR5012 for a changed image file (PW-F35), compression of interlaced and palette images (PW-F36), document ID uses the image file's hash (PW-F05) ([check report](checks/WP31.6_images.md)).

Changes in v1.5 (2026-12-22, WP31.5): dash length of each line's own width (PW-F13, `WP31-Q5`); new pixel rule and content comparison (T-PDF-06, T-PDF-07, `WP31-Q6`) ([check report](checks/WP31.5_graphics.md)).

Changes in v1.4 (2026-12-22, WP31.4): a missing or changed font file gives SR5012 (PW-F25) ([check report](checks/WP31.4_fonts.md)).

Changes in v1.3 (2026-12-22, WP31.3): the font data for the writer is a class `FontProgram` of its own (PW-F26); the document ID also covers the `ToUnicode` maps (PW-F05) ([check report](checks/WP31.3_thin_writer.md)).

Changes in v1.2 (2026-12-22, WP31.2): converted images use the PNG "Up" predictor (PW-F36); copied text of missing characters (PW-F11); result of the trial ([check report](checks/WP31.2_trial.md)).

Changes in v1.1 (2026-12-22, WP31.1): official baseline in §4.2 ([check report](checks/WP31.1_baseline.md)); image list and measuring rules completed.

Changes in v1.0 (2026-12-22): all ten questions decided (§9) and folded into the requirements. A review against the code and further measurements closed the gaps listed in §11: compression levels, supported image types, document ID, font cache key, gate procedure and visual tolerance.

This document specifies the replacement of PDFsharp 6.2.4 in `SimpleReports.Pdf` with an own PDF writer. The writer must be at least twice as fast as PDFsharp in every scenario of §5. PDFsharp is removed only after a side-by-side test has proven that (§6).

**Schedule (`PW-Q10`):** B8 was done before release 1.0; the gate in §6 passed on 2026-12-23 ([check report](checks/WP31.9_gate.md)). Version 0.4.0 was published on 2026-12-17 and still uses PDFsharp.

---

## 1. Summary of the analysis

1. **The replacement is feasible, and the speed target looks reachable in all 16 measured scenarios.** That is an estimate from measured parts (§4). Font subsetting and PNG alpha splitting have not been prototyped.
2. **A fast writer alone is not enough.** Three costs lie outside PDFsharp's drawing code and would use up most of the time budget if they were carried over:
   - **Document ID:** today the whole Page Model is serialised to JSON and hashed. For a 40-page list on net10.0 this takes 16.5 ms, and the budget for the entire PDF is 22.5 ms (`PW-Q3`).
   - **Compression level:** with .NET's `Optimal` level, compression alone exceeds the budget for the BMP image and the font-heavy scenario on both runtimes, and for the transparent PNG on net10.0. Faster levels solve this (`PW-Q4`, PW-F36).
   - **Font loading:** every render reads and parses its font files again. This takes about 0.4 ms of a budget of about 1 ms for a one-page invoice on net10.0 (`PW-Q5`).
3. **The target can only apply to the PDF step.** In the 1,000-page benchmark, data and layout take 1,238 ms of 2,647 ms on net10.0. Halving the total would leave 85 ms for the PDF. The gate therefore covers the PDF step (`PW-Q1`).
4. **The font work is smaller than B8 assumed.** An embedded TrueType font addressed by glyph number does not need its `cmap`, `name`, `OS/2` or `post` table, so these need not be rebuilt (§3.3).
5. **The effort figures in the documents disagree.** B8 says 3–4.5 days; [K1](checks/K1_pdfsharp.md) said 10–15 days for the same writer. Neither includes the side-by-side performance harness required here.

---

## 2. Goals and non-goals

### Goals

| ID | Goal |
|---|---|
| G-1 | **Speed:** each scenario in §5 takes at most half of PDFsharp's time, on net48 x86 and on net10.0 x64. |
| G-2 | **Same output for the reader:** text, lines, boxes and images look the same and sit at the same positions as today. |
| G-3 | **No third-party dependency** in `SimpleReports.Pdf`. `PDFsharp`, `System.Security.Cryptography.Pkcs` and their transitive packages leave the hosts' deployment (about 1.8 MB, B5). |
| G-4 | **No post-save patching:** one xref table, with the PDF/A-3b metadata written directly. The regex passes over the finished file (AD23) and the incremental update (AD47) go away. |
| G-5 | **Unchanged public API:** `PdfRenderer.Render`, `PdfOptions`, `PdfAttachment` and the `Report` facade keep their signatures. Hosts do not change code. |

### Non-goals

- Reading, merging or changing existing PDFs; encryption; signatures; forms; bookmarks; links; tagged PDF.
- A general-purpose drawing API. The writer draws the Page Model and nothing else.
- OpenType fonts with CFF outlines, which the engine does not support today either.
- Faster data access or layout. That is separate work.

---

## 3. Functional requirements

### 3.1 Document structure

| ID | Requirement |
|---|---|
| PW-F01 | Write a valid PDF 1.7 file: header, objects, one classic xref table, trailer with a deterministic `/ID`. |
| PW-F02 | `/Info` keeps today's values (title, author, creator, dates). `/Producer` becomes `SimpleReports`. |
| PW-F03 | PDF/A-3b mode writes the sRGB output intent, page transparency group, embedded files with `/AF`, XMP metadata and Factur-X extension schema natively, with the same content as AD47. As built: attachments are stored uncompressed, as today; their names are sorted by their bytes in the file. |
| PW-F04 | The writer never modifies bytes it has already written. The xref is built from recorded offsets. |
| PW-F05 | **Document ID (`PW-Q3`):** SHA-256 over the uncompressed content while writing: page sizes, page content, font subsets with their `ToUnicode` maps, images (the SHA-256 of each file, checked against its bytes), title, author, attachments with their properties, conformance, time offset and Factur-X metadata. Each part has a length prefix. Creation date and the ID itself are left out, as today. The XMP packet contains the ID, so it is written last. |
| PW-F06 | Changing an attachment, the title or a page size changes the ID. The ID is equal on net48 and net10.0. |

### 3.2 Drawing

| ID | Requirement |
|---|---|
| PW-F10 | Text: one text line of the Page Model at its exact position, with kerning applied inside one show-text operation. Every glyph lies within 0.1 pt of the Page Model (T-PDF-01), also after a character missing in the font, where PDFsharp shifts the text (`WP31-Q3`). |
| PW-F11 | Text stays searchable and copyable (`ToUnicode`), including characters outside the Basic Multilingual Plane. A character missing in the font is copied as U+FFFD. |
| PW-F12 | Underline and strike-through keep the position and thickness PDFsharp gives them today. |
| PW-F13 | Lines and boxes: solid, dash and dot patterns, fill, stroke and corner radius as PDFsharp draws them today. Patterns and curves are measured from its output, not guessed. One exception (`WP31-Q5`): a dash pattern always follows the line's own width, where PDFsharp keeps the pattern of the line before when only the width changes. |
| PW-F14 | Clipping of text and images as today. |
| PW-F15 | Graphics state (font, colour, line width) is written only when it changes, to keep content streams small. |

### 3.3 Fonts

| ID | Requirement |
|---|---|
| PW-F20 | Fonts are embedded as `Type0`/`CIDFontType2` with `Identity-H`, and subset to the used glyphs including the parts of composite glyphs. |
| PW-F21 | The subset holds `glyf`, `loca`, `head`, `hhea`, `hmtx`, `maxp` and, when present, `cvt`, `fpgm` and `prep`. Glyph numbers are kept, so no mapping table is needed. The trial of WP31.2 confirmed this with veraPDF, PDFium and Adobe Reader. |
| PW-F22 | Faces of a font collection (TTC) work as today. |
| PW-F23 | Two different fonts with the same name work in one document and one process **without** renaming (this replaces the workaround in AD15). |
| PW-F24 | No process-wide font resolver. SR5020 (foreign PDFsharp resolver) can no longer occur; the code is retired and not reused. |
| PW-F25 | **Font cache (`PW-Q5`):** one process-wide, read-only cache of parsed fonts replaces the AD15 registry. The key is the font's hash and face index from the Page Model, so a cached font needs no file access. On a miss, the file is read and its hash checked; a missing, different or damaged file gives SR5012, before the first byte is written. |
| PW-F26 | The writer needs glyph numbers and table data, which `SimpleReports.Core` keeps internal today. Core exposes them through a small read-only class `FontProgram` next to `FontMetrics` (as built: apart, so that printing and preview do not keep whole font files in memory); there is no second font parser in `SimpleReports.Pdf`. |

### 3.4 Images

| ID | Requirement |
|---|---|
| PW-F30 | JPEG: the file's bytes are embedded unchanged. |
| PW-F31 | PNG without transparency and without interlacing: the compressed data is embedded unchanged, using the PDF PNG predictor. It is not decompressed, but the chunk checksums are verified, so a damaged file is still found. |
| PW-F32 | PNG with transparency: colour and alpha are split, and alpha becomes a soft mask. |
| PW-F33 | BMP is converted to RGB and compressed. |
| PW-F34 | Each image file is embedded once per document, however often it is drawn. |
| PW-F35 | The supported variants are those in the table below (`PW-Q8`). All images are checked before the first byte is written, and all unusable ones are reported together. A missing file, or one that differs from the Page Model's hash, gives SR5012. |
| PW-F36 | **Compression (`PW-Q4`):** page content uses `Optimal`. Fonts and converted images use `Fastest` on net48 and zlib level 2 on net10.0, where levels can be chosen. Converted images are stored with the PNG "Up" predictor, which makes them smaller and faster (measured in WP31.2). If PW-S12 misses its time limit, level 1 is allowed for BMP; its size still meets PW-P07. As built (WP31.6): interlaced images use `Optimal`, because PW-S18 has time to spare and was too large; colour numbers of a palette are stored without the predictor, which does not help them. |
| PW-F37 | An unsupported or damaged image gives the diagnostic SR5013, which names the file and the reason. Today it is reported as SimpleReports' internal error ("a bug in SimpleReports"). |

**Image types PDFsharp 6.2.4 accepts** (measured 2026-12-22, same result on both runtimes):

| Format | Must work | Not supported today, gives the diagnostic |
|---|---|---|
| PNG | 8-bit RGB, RGBA, greyscale, greyscale with alpha; palette 4 and 8 bit; palette with transparency; interlaced | 1-bit greyscale; all 16-bit types; damaged or truncated files |
| BMP | 1, 4, 8, 24 and 32 bit; bottom-up and top-down | 16 bit; run-length compressed |
| JPEG | RGB and greyscale | CMYK |

- Measured in WP31.1: progressive JPEG and 1-bit palette PNG work and must keep working; 2-bit palette and 2- and 4-bit greyscale PNG are rejected today and give the diagnostic.
- An RGB PNG with a single transparent colour is drawn opaque today, and stays so.
- BMP with the top row first, interlaced greyscale PNG and 16-colour PNG with transparency are drawn correctly, like the preview, where PDFsharp draws them wrongly (`WP31-Q7`).
- A truncated JPEG is embedded without an error today. Only its header is checked, and that stays so.

### 3.5 Quality rules that stay in force

| ID | Requirement |
|---|---|
| PW-F40 | Byte-identical output within a runtime; identical after decompression across net48 and net10.0 (G5, AD24; `PW-Q6`). |
| PW-F41 | Pure managed code, `netstandard2.0` and `net10.0`, no `System.Drawing`, no banned APIs. |
| PW-F42 | Numbers are formatted with integer arithmetic, never `double.ToString` (AD29). |
| PW-F43 | Parallel renders do not influence each other. |
| PW-F44 | If rendering fails, no partial file is left behind, as today. As built: options, Page Model version, fonts and images are checked before the first byte is written. |

---

## 4. Performance baseline

### 4.1 First probe

The figures in §1 and §4.3 come from this probe, not from the official baseline. Where they differ, §4.2 counts: with a proper warm-up, for example, PW-S02 on net10.0 is 29.6 ms instead of 45.1 ms, and the images of the official scenarios have other sizes.

- Date 2026-12-22, dev PC, Release builds of the product assemblies from 2026-12-19 (benchmark output folder).
- Measured call: `PdfRenderer.Render` as shipped, which includes PDFsharp, the document hash and the post-save layer.
- Median of 5 to 60 runs after warm-up; cold start is the median of 5 new processes.
- The probe was throw-away code and is not in the repository. Step 1 in §7 builds the permanent harness and **replaces these figures**.
- **Uncertainty:** repeated medians of the one-page scenarios differed by up to about 15 %. Results near a limit are not proof.

### 4.2 PDFsharp today, and the resulting budget

Official baseline of WP31.1 ([check report](checks/WP31.1_baseline.md)), in ms. The budget is 50 % of the PDFsharp time. It is a guide: absolute times vary between runs, so the gate uses the ratio measured in one run.

| ID | Scenario | net48 x86 today | Budget | net10.0 x64 today | Budget |
|---|---|---:|---:|---:|---:|
| PW-S01 | Invoice, 1 page | 3.82 | **1.91** | 1.77 | **0.89** |
| PW-S02 | List, about 40 pages | 84.6 | **42.3** | 29.5 | **14.8** |
| PW-S03 | Ledger, 1,031 pages | 2,133 | **1,067** | 804 | **402** |
| PW-S04 | 8 font files, 4 pages | 46.8 | **23.4** | 15.6 | **7.82** |
| PW-S05 | Very many characters | 57.0 | **28.5** | 15.2 | **7.59** |
| PW-S06 | Lines and boxes, 100 pages | 602 | **301** | 207 | **104** |
| PW-S07 | Kerned, clipped text, 100 pages | 982 | **491** | 411 | **205** |
| PW-S08 | 200 invoices in one PDF | 230 | **115** | 77.6 | **38.8** |
| PW-S09 | PNG photo, 3 MP | 249 | **125** | 145 | **72.3** |
| PW-S10 | Transparent PNG, 0.6 MP | 64.6 | **32.3** | 41.1 | **20.6** |
| PW-S11 | JPEG photo, 3 MP | 11.9 | **5.97** | 3.17 | **1.58** |
| PW-S12 | BMP, 3 MP | 124 | **62.1** | 60.7 | **30.3** |
| PW-S13 | E-invoice (PDF/A-3b) | 4.59 | **2.30** | 2.08 | **1.04** |
| PW-S14 | PDF/A-3b, 10 MB attachment | 244 | **122** | 51.2 | **25.6** |
| PW-S15a | 400 invoices, 1 thread | 1,703 | **852** | 871 | **436** |
| PW-S15b | 400 invoices, 8 threads | 666 | **333** | 310 | **155** |
| PW-S16 | First invoice in a process | 115 | **57.3** | 87.1 | **43.6** |
| PW-S17 | Invoice, font collection | 4.41 | **2.21** | 2.30 | **1.15** |
| PW-S18 | Palette, grey, interlaced PNG | 525 | **263** | 313 | **157** |
| PW-S19 | Ledger as PDF/A-3b | 2,192 | **1,096** | 798 | **399** |

### 4.3 Where the budget would go

Costs the new writer shares with PDFsharp, measured separately in ms:

| Scenario | Runtime | Budget | Today's JSON hash | Compression `Optimal` | Compression `Fastest` |
|---|---|---:|---:|---:|---:|
| PW-S02 | net10.0 | 22.5 | **16.5** | 5.1 | 1.0 |
| PW-S03 | net10.0 | 397 | **231** | 122 | 22 |
| PW-S03 | net48 | 1,258 | 626 | 288 | 81 |
| PW-S05 | net48 | 23.5 | 0.3 | **23.5** | 10.4 |
| PW-S05 | net10.0 | 7.5 | 0.2 | **9.4** | 3.0 |
| PW-S10 | net48 | 35.4 | 0.1 | **31.0** | 12.3 |
| PW-S10 | net10.0 | 19.3 | 0.0 | **16.2** | 3.9 |
| PW-S12 | net48 | 73.4 | 0.1 | **82.7** | 43.6 |
| PW-S12 | net10.0 | 34.4 | 0.0 | **43.3** | 15.9 |

- **PW-S10** also needs about 3–4 ms to decompress the PNG. With `Optimal` that totals 19.5 ms on net10.0 (over budget) and 34.8 ms on net48 (no room left).
- **A crude content writer** without subsetting, rounded corners or underlines produced the 1,031 ledger pages in 61 ms (net10.0) and 93 ms (net48). Its uncompressed output was 28 MB. SHA-256 over that took 12 and 16 ms, against 231 and 626 ms for today's JSON hash.
- **Estimate for PW-S03 on net10.0:** 61 + 12 + 164 (`Optimal`, on this larger output) = **237 ms of 397 ms**, before fonts.
- **Intermediate levels on net10.0** (time and size of all compressed streams of PDFsharp's file):

| Scenario | Budget | Level 1 (`Fastest`) | Level 2 | Level 6 (`Optimal`) | PDFsharp file |
|---|---:|---:|---:|---:|---:|
| PW-S04 | 6.5 ms | 0.7 ms, 128 KB | **1.4 ms, 106 KB** | 2.6 ms, 101 KB | 112 KB |
| PW-S05 | 7.5 ms | 2.7 ms, 446 KB | **4.9 ms, 369 KB** | 11.4 ms, 353 KB | 393 KB |
| PW-S10 | 19.3 ms | 3.9 ms, 559 KB | **6.2 ms, 467 KB** | 16.1 ms, 398 KB | 402 KB |
| PW-S12 | 34.4 ms | 15.8 ms, 2,226 KB | **24.3 ms, 1,737 KB** | 43.2 ms, 1,326 KB | 1,330 KB |

- Level 1 would make PW-S04 and PW-S05 about 14 % larger than today and break the 10 % size limit. Level 2 meets both limits.
- **PW-S05 is the tightest case:** level 2 leaves 2.6 ms on net10.0 for building two large subsets and everything else.
- **File size:** `Fastest` instead of `Optimal` makes the BMP case 32 % (net48) to 68 % (net10.0) larger, and the crude ledger 37 % to 95 % larger.

---

## 5. Performance requirements

| ID | Requirement |
|---|---|
| PW-P01 | **Main requirement.** It covers the PDF step: Page Model in, finished PDF bytes out (`PW-Q1`). For every scenario and both runtimes: `time(new) ≤ 0.50 × time(PDFsharp)`. "50 % faster" is read as *half the time per use case*. |
| PW-P02 | **No averaging.** Each scenario passes on its own. One failure on one runtime means PDFsharp stays. |
| PW-P03 | **Design target 0.40**, so that measurement noise does not decide the result. |
| PW-P04 | **Fair comparison:** both renderers get the same Page Model object and options, run in the same process on the same runtime, and write to a memory stream. The PDFsharp side is the shipped code, frozen. |
| PW-P05 | **Fast must also be correct:** the output of every scenario passes the checks in §8 before its time counts. |
| PW-P06 | **Memory:** peak working set in PW-S03 and PW-S14 is not higher than with PDFsharp, and T-PERF-04 stays below 400 MB. |
| PW-P07 | **File size (`PW-Q7`):** at most 10 % larger than PDFsharp per scenario and runtime; at most 75 % for PW-S10 and PW-S12. |
| PW-P08 | **After the switch,** the new writer's own times become the baseline in `tests/perf/baseline.json`. The existing rule applies: more than 20 % slower fails `build.ps1 -Full`. As built: differences below 0.1 ms (10 ms for PW-S16) do not count, and a slow scenario is measured up to three times. |
| PW-P09 | **For information only:** the whole report run (data, layout, PDF) of PW-S02 and PW-S03 is reported with both renderers. |

### 5.1 Test scenarios

All data is synthetic, uses the Liberation fonts and is generated by code. Every scenario runs on net48 x86 and net10.0 x64.

| ID | What it represents | Content | Main cost tested |
|---|---|---|---|
| PW-S01 | The most frequent host call | 1 page, about 140 texts, 25 lines, 1 box, small PNG logo | Fixed cost per document, fonts |
| PW-S02 | Typical list | `PerfLedger` report, 1,900 rows, about 40 pages | Text, document hash |
| PW-S03 | Largest output (as T-PERF-02) | `PerfLedger`, 49,500 rows, 1,031 pages | Throughput, memory |
| PW-S04 | Mixed styles | 1,600 texts in 8 font files, 4 pages | Subsetting of many fonts |
| PW-S05 | Unusual characters | Every code point from U+0021 to U+25FF except control characters, 2 fonts | Large subsets, `ToUnicode` |
| PW-S06 | Forms and tables | 100 pages with 600 dashed or dotted lines, filled boxes and rounded boxes each | Vector graphics |
| PW-S07 | Worst case for text | 100 pages with 300 kerned, clipped texts each, one third underlined | Kerning, clipping |
| PW-S08 | Batch in one file | 200 invoice pages with the same logo | Reuse of images and fonts |
| PW-S09 | Photo as PNG | 2000 × 1500, RGB | PNG pass-through |
| PW-S10 | Transparent logo | 1000 × 600, RGBA | Alpha split |
| PW-S11 | Photo as JPEG | 2000 × 1500 | JPEG pass-through |
| PW-S12 | Old bitmap | 2000 × 1500, 24 bit | Conversion, compression |
| PW-S13 | Electronic invoice | PW-S01 as PDF/A-3b with a small XML file | PDF/A overhead |
| PW-S14 | Large attachment | PW-S01 as PDF/A-3b with 10 MB of random data | Hashing and copying |
| PW-S15 | Server or batch run | 400 different invoices: (a) in sequence, (b) on 8 threads | Allocation, locks |
| PW-S16 | First print after program start | PW-S01 in a new process | JIT, static set-up |
| PW-S17 | Font collection *(no baseline yet)* | PW-S01 with fonts from a TTC built from Liberation | Face extraction |
| PW-S18 | Rare PNG types *(no baseline yet)* | Palette, greyscale and interlaced PNG, 2000 × 1500 each, one per page | Decoder paths |
| PW-S19 | Long PDF/A | PW-S03 as PDF/A-3b | Today's post-save passes |

### 5.2 Measurement rules

1. Release build, dev PC, no other load, never in parallel with other tests.
2. Warm up until the median is stable. On net10.0, one-page scenarios need several hundred renders: with only 10, the probe reported 3.4 ms instead of 1.9 ms.
3. Alternate the renderers in blocks (PDFsharp, new, PDFsharp, new …), so that clock speed and temperature affect both.
4. Five rounds. Each round gives the ratio of the two medians; the median of the five ratios must be ≤ 0.50. The harness prints all five.
5. Blocks last about 0.4 s, in the order A B B A. The method is valid when PDFsharp against itself gives 0.95 to 1.05 in every scenario.
6. Cold start: at least 10 new processes per renderer, alternating.
7. Page Models carry the real font and image hashes, because the font cache uses them.
8. The gate is part of every `build.ps1 -Full` from step 4 until PDFsharp is removed (`PW-Q2`). It does not run on the GitHub runners.
9. The report lists time, ratio, allocated memory and file size per scenario and runtime.

---

## 6. Removal gate for PDFsharp

PDFsharp stays the renderer on `main` until **all** of these hold. The switch is made on the work package's branch, so that the existing test suites run against the new writer. The branch is merged only when the gate has passed.

| # | Condition | Evidence |
|---|---|---|
| 1 | PW-P01 passes for PW-S01 … PW-S19 on both runtimes, in two separate full runs | `doc/checks/` report with the full table |
| 2 | Memory and file size limits pass (PW-P06, PW-P07) | same report |
| 3 | All output checks in §8 pass | `build.ps1 -Full -Pack -RequireSql -RequireEInvoice` |
| 4 | The owner has reviewed the visual comparison and approved the new golden hashes | sign-off in the check report |
| 5 | All 46 signed-off host reports pass T-PDF-06 and T-PDF-07 against their PDFsharp output. A report that passes keeps its sign-off; one that differs goes to the owner | private result in `local/`, only the counts in the report |

If a scenario misses the limit, the writer is improved and measured again. Only the owner can accept an exception; it is recorded here as a decision.

---

## 7. Implementation steps

The detailed plan with checkpoints is [WP31_plan.md](WP31_plan.md); it splits step 1 into WP31.1, step 2 into WP31.2, step 3 into WP31.3–31.7, step 4 into WP31.8–31.9 and step 5 into WP31.10.

| Step | Content | Result |
|---|---|---|
| 1 | **Baseline:** copy today's renderer unchanged into a test-only project; build the scenarios and the harness; measure PDFsharp, including its underline position, dash patterns and corner curves | Official baseline, replaces §4.2 |
| 2 | **Spike for the two unknowns:** font subsetting (PW-F21) and PNG alpha splitting | Go or no-go: PW-S04, PW-S05 and PW-S10 within time and size limits, veraPDF passes, and the files open in PDFium and Adobe Reader |
| 3 | **Writer:** container, text, vector graphics, images, PDF/A-3b, as internal code in `SimpleReports.Pdf`; `PdfRenderer` still uses PDFsharp | All scenarios render |
| 4 | **Switch on the branch, then prove it:** `PdfRenderer` uses the new writer; run §8 and §5 against the frozen copy | Check report, new golden hashes for approval |
| 5 | **Remove and merge:** after the gate, the package references leave the product and the branch is merged | New baseline; release 1.0 is unblocked |

The frozen PDFsharp copy stays as a test-only project until the release after 1.0 and is then deleted (`PW-Q9`).

**Also to check in step 2:** PDF/A-3 forbids drawing the "missing glyph" box, which the engine prints for characters a font does not have (SR4003). The spike shows what veraPDF says about today's output in that case. If it already fails today, it is recorded as a known limit and not solved in B8.

**Result (WP31.2):** it already fails today (rules 6.2.11.8 and 6.2.11.5), so it is a **known limit**: a PDF/A-3b file with SR4003 warnings is not valid PDF/A. The writer removes the second error only.

Steps 4 and 5 also touch:

- `tests/SimpleReports.Architecture.Tests` (allowed references) and the font resolver tests, which use PDFsharp directly;
- the `Fonts` module of Core (PW-F26) and `DiagnosticCodes` (new image code, SR5020 retired);
- `Directory.Packages.props`, the package description, `THIRD-PARTY-NOTICES.md`, `doc/reference.md` (regenerated);
- the PDFsharp rules in `CLAUDE.md`, the spec (Q19), the architecture (AD15, AD23, AD24, AD47), the test plan, and risks RK6 and RK19.

---

## 8. Tests

These IDs are listed in [test_plan.md](test_plan.md) as planned.

| ID | Test |
|---|---|
| T-PERF-06 | Side-by-side gate: all scenarios, both runtimes, ratio ≤ 0.50 (§5.2). Runs in every `build.ps1 -Full` from step 4 until PDFsharp is removed, afterwards on demand while the frozen copy exists. |
| T-PERF-07 | After the switch: the new writer against its own stored baseline in `build.ps1 -Full`. |
| T-PERF-08 | Peak memory and file size per scenario (PW-P06, PW-P07). |
| T-PDF-06 | Visual equality: every golden Page Model, every sample and one page per scenario, rendered with both writers and rasterised with PDFium: at 300 dpi, every pixel must fit the 3 x 3 pixels around it in the other image, within 64 of 255 per colour channel, in both directions (`WP31-Q6`). |
| T-PDF-07 | Content equality: PdfPig reads the same letters, lines, boxes and clips with the same colours from both files. Letters lie within 0.4 pt (PDFsharp rounds character widths), lines and boxes within 0.002 pt. |
| T-PDF-08 | Structure: every xref entry points at its object, stream lengths are right, there is exactly one xref section, and no PDFsharp traces remain. |
| T-PDF-09 | Font subsets: composite glyphs, TTC faces, same-named fonts, missing glyphs, characters outside the BMP. |
| T-PDF-10 | Image matrix: all variants of the table in §3.4; damaged and unsupported files give the diagnostic. |
| T-SEC-04 (extended) | New fuzz targets for the PNG, BMP and JPEG readers and the font subsetter. |
| Existing | T-PDF-01 … 04, T-DET-01 … 05, T-EI-01 … 06 (veraPDF), T-GDI-04, T-HOST-02 and T-PERF-01 … 05 keep passing. T-PDF-05 is replaced by T-PDF-08. |
| Manual | The owner opens three files (invoice, long list, PDF/A-3b) in Adobe Reader and prints one. |

---

## 9. Decisions

### PW-Q1 – What exactly must be twice as fast?

- **(a)** The PDF step only: Page Model in, finished PDF bytes out.
- **(b)** The whole report run, including data and layout. On net10.0, data and layout already use 47 % of the 1,000-page time, so 50 % is practically out of reach.
- **(c)** (a) as the gate, plus the whole run reported for information.

**Recommendation: (c).** It tests what the new library is responsible for and still shows what users gain.

**Decision:** Decided 2026-12-22: **(c)** (as recommended; folded into PW-P01, PW-P09).

---

### PW-Q2 – Where does the performance gate run?

- **(a)** On the dev PC only, started by hand before the switch.
- **(b)** In every `build.ps1 -Full` until PDFsharp is removed.
- **(c)** On the GitHub runners as well. Shared machines vary too much for a hard limit.

**Recommendation: (b).** A regression during development shows up at once, and normal builds stay fast.

**Decision:** Decided 2026-12-22: **(b)** (as recommended; folded into §5.2, T-PERF-06).

---

### PW-Q3 – How is the document ID computed?

Today it is a hash of the Page Model written as JSON. This costs up to 37 % of the PDF time.

- **(a)** Keep it. IDs stay the same, but PW-S02 on net10.0 would leave 6 ms for everything else.
- **(b)** Hash the uncompressed PDF content (page streams, fonts, images, metadata, attachments) while writing. About 12 ms instead of 231 ms for 1,031 pages, and still equal on both runtimes.
- **(c)** Hash the finished, compressed file. Simple, but the ID would differ between net48 and net10.0.

**Recommendation: (b).** All IDs change once, together with the golden hashes, which change anyway.

**Decision:** Decided 2026-12-22: **(b)** (as recommended; folded into PW-F05, PW-F06).

---

### PW-Q4 – Which compression level?

- **(a)** `Optimal` everywhere: smallest files, but PW-S05 and PW-S12 cannot meet the target, and PW-S10 misses it on net10.0.
- **(b)** `Fastest` everywhere: quickest, but long lists could become up to about twice as large on net10.0.
- **(c)** `Optimal` for page content; `Fastest` for fonts and converted images. JPEG and simple PNG are passed through.
- **(d)** Like (c), plus a public option for hosts.

**Recommendation: (c).** Text pages stay small and all budgets remain reachable. An option can follow if a host asks for it.

**Decision:** Decided 2026-12-22: **(c)** (as recommended; folded into PW-F36, which refines "Fastest" to zlib level 2 on net10.0 to meet the size limit of `PW-Q7`).

---

### PW-Q5 – May parsed fonts be kept in memory between renders?

The project forbids static mutable state, with two documented exceptions. One of them, the PDFsharp font registry (AD15), disappears with PDFsharp.

- **(a)** No cache. Clean, but font loading takes about 0.4 ms of the 0.9 ms budget of PW-S01 on net10.0.
- **(b)** Replace the AD15 registry with a read-only cache of parsed fonts, keyed by content hash. The number of exceptions stays at two.
- **(c)** Keep the cache in `ReportEngine`. No static state, but `PdfRenderer.Render` is static, so callers that use it directly would not benefit.

**Recommendation: (b).** It replaces an accepted exception with a simpler one. Step 1 should confirm the gain.

**Decision:** Decided 2026-12-22: **(b)** (as recommended; folded into PW-F25).

---

### PW-Q6 – Should net48 and net10.0 produce byte-identical files?

This was question 2 of the backlog item. It needs an own compressor, because the two runtimes compress differently.

- **(a)** No. Keep today's rule: identical after decompression (AD24).
- **(b)** Yes, with an own managed compressor. More code, and probably slower than the native one in .NET, which puts the speed target at risk.
- **(c)** Yes, by not compressing. Files would be about ten times larger.

**Recommendation: (a).** No host needs identical files across runtimes. The compressor can be added later behind the same interface.

**Decision:** Decided 2026-12-22: **(a)** (as recommended; folded into PW-F40).

---

### PW-Q7 – How much larger may the files become?

- **(a)** No limit.
- **(b)** At most 10 % larger than PDFsharp per scenario, and at most 75 % for PW-S10 and PW-S12, where `Fastest` is needed.
- **(c)** Never larger than PDFsharp. This conflicts with the speed target for PW-S10 and PW-S12.

**Recommendation: (b).** On net10.0, `Fastest` made the image data about 40 % (PW-S10) and 67 % (PW-S12) larger than PDFsharp's file. Both cases are rare. Step 4 checks whether the 10 % holds for long lists.

**Decision:** Decided 2026-12-22: **(b)** (as recommended; folded into PW-P07).

---

### PW-Q8 – Which image variants must work?

- **(a)** Only what the samples use: 8-bit RGB and RGBA PNG, RGB JPEG, 24-bit BMP.
- **(b)** Everything PDFsharp accepts today. Step 1 measures that list; anything outside it gives a clear diagnostic.
- **(c)** The full PNG, JPEG and BMP standards, including 16-bit PNG, CMYK JPEG and compressed BMP.

**Recommendation: (b).** No host report can break, and no effort goes into formats that never worked.

**Decision:** Decided 2026-12-22: **(b)** (as recommended; folded into §3.4; the list is measured).

---

### PW-Q9 – What happens to PDFsharp after the switch?

- **(a)** Remove it from the product and the tests. Old results remain in the check report.
- **(b)** Remove it from the product and keep the frozen copy as a test-only project, so the comparison can be repeated.
- **(c)** Ship both for one release, with a switch for hosts. Safest fallback, but the dependency stays and two outputs need support.

**Recommendation: (b)** for one release, then (a). It adds nothing to the hosts' deployment. The fallback for hosts is the previous package version.

**Decision:** Decided 2026-12-22: **(b)** (as recommended; folded into §7).

---

### PW-Q10 – When is B8 done?

- **(a)** Before release 1.0. Version 1.0 never depends on PDFsharp, but the release waits.
- **(b)** After 1.0, as its own work package. Every host PDF changes in a later update and needs another look.
- **(c)** Only when PDFsharp causes a real problem.

**Recommendation: (b).** All 46 host reports are signed off with today's output, and nothing is broken. Step 1 can start any time without affecting the product.

**Decision:** Decided 2026-12-22: **(a)** (not the recommendation (b); folded into the schedule at the top and into §6. Version 0.4.0 is already public with PDFsharp, so this means "before 1.0").

---

## 10. Risks

| Risk | Likelihood | Impact | Mitigation |
|---|---|---|---|
| One scenario misses the 50 % limit | medium | high (PDFsharp stays) | Spike for the unknowns first (step 2); design target 0.40; costs outside the drawing code removed (`PW-Q3` to `PW-Q5`) |
| A font subset shows errors in one viewer | medium | high | veraPDF, PDFium and Adobe Reader in the spike; T-PDF-09 |
| Small visual changes in signed-off host reports | medium | medium | T-PDF-06 on all goldens; private run over the host reports (gate condition 5) |
| Own parsers fail on damaged files | medium | medium | Fuzzing of all new readers, limits on image size |
| Measurement noise gives a wrong verdict | medium | medium | Alternating blocks, five rounds, two full runs |
| Release 1.0 is delayed by a missed limit | medium | medium | Go or no-go after step 2; the owner can accept an exception (§6) or release 1.0 with PDFsharp |
| More own code to maintain | certain | low | Narrow scope (§2), no general drawing API |

---

## 11. Readiness review (2026-12-22)

**Result: ready to start with steps 1 and 2.** The writer itself (step 3) starts only after a "go" in step 2, because font subsetting has not been tried and PW-S05 leaves little time for it.

Gaps found in v0.1 and closed in this version:

| Gap | Resolution |
|---|---|
| `Fastest` for fonts broke the 10 % size limit on net10.0 | Level 2 (PW-F36), measured in §4.3 |
| The list of image types was unknown | Measured (§3.4) |
| "Damaged images give a diagnostic" contradicted embedding PNG data unread | Checksum test (PW-F31); JPEG limit stated |
| Content of the document ID was not defined, and page sizes would have been missed | PW-F05, PW-F06 |
| A cache keyed by content hash would still have read each file | The key comes from the Page Model (PW-F25) |
| The writer has no access to glyph numbers in Core | PW-F26 |
| The gate asked for test results that the product, still on PDFsharp, could not give | Switch on the branch first (§6, §7) |
| "No visible difference" had no measure | Fixed tolerance (T-PDF-06) |
| T-PERF-06 was "on demand", against `PW-Q2` | Runs in every `-Full` from step 4 |

The project bookkeeping (WP31, Q45, AD49, test IDs) was done on 2026-12-22.
