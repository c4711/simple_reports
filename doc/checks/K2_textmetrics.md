# Check K2 – Text measurement against Crystal

Status: **passed for line positions and line spacing; three decisions needed** · Date: 2026-11-18 · Plan: [implementation_plan.md](../implementation_plan.md) §2, group A

## Question

Do Core's TrueType widths (unhinted advance widths from the font file, architecture §8.2) match Crystal's text positions within 2 pt (Q14 level 2)? If not, does a single per-font correction factor fix it?

## Setup

- Prototype: `spikes/K2_textmetrics/` (throw-away).
  - `K2.Crystal` (net48 x64) builds synthetic reports through **in-process RAS** from SAP's blank `CrystalReport.rpt` item template (no corpus material).
  - `K2.Compare` (PdfPig) dumps every text line with positions.
  - `K2.Gdi` dumps GDI metrics.
  - `ttwidth.py` is a 100-line TrueType width reader; `analyze*.py` and `wrap_search.py` do the analysis.
- Fonts: Arial, Arial Bold, Times New Roman, Microsoft Sans Serif (the corpus fonts), real Windows font files.
- Single-line reports: 3 texts × 7 sizes (7–14 pt) × left/center/right alignment, box 5 in wide.
- Wrap reports: one growing paragraph (≈ 60 words) per size, in 2.2 in and 3.3 in boxes (56 paragraphs).
- Crystal outputs: `ExportToDisk` (PDF export) and `PrintToPrinter` to "Microsoft Print to PDF" (600 dpi, the PC's default printer). In addition, a test with the report printer set to Adobe PDF (1200 dpi).

## Findings

### 1. Crystal's PDF export draws every font smaller than its nominal size

Crystal's export writes `Tf 6.25` for Arial 7 pt, `12.6` for 14 pt; the factor depends on the font and style (Arial 0.89–0.90, Arial Bold 0.86–0.88, Times 0.88–0.89, MS Sans Serif 0.87–0.88). It is the same for every text of a font and size. The layout (line breaks, alignment) is the same as in the print path, so in the exported PDF the text is narrower than the space Crystal reserved for it. Centered and right-aligned texts therefore start up to 20–30 pt away from where a correctly sized text would start.

The **print path** (`PrintToPrinter`, GDI) draws at the nominal size (7 pt → 6.96 pt, quantised to 600 dpi pixels).

**Consequence:** Crystal's PDF export is not a usable parity reference. SimpleReports draws text at its nominal size in all outputs (Q27), as Crystal does on paper and on screen.

### 2. Crystal's layout widths are the unhinted TrueType widths

From the left/center/right positions of the same text, Crystal's layout width L can be derived (print path). Across 4 fonts × 6 sizes (7–12 pt) × 3 texts:

| | Result |
|---|---|
| L minus unhinted TrueType width (our model) | **−0.34 … +0.31 pt** for every line |
| Left inset | 0.12–0.24 pt (one printer pixel) |
| L minus GDI widths hinted at 600 dpi | −3.0 … +2.8 pt |

So **all line start positions** (left, center, right alignment) match within 0.35 pt, far inside the 2 pt tolerance. **No correction factor is needed.** This confirms the Q27 approach (own TrueType reader, unhinted widths).

### 3. Glyph positions inside long lines drift on paper

The printer draws glyphs with its own hinted widths. Measured against our model, letters at the end of long lines (250–320 pt) are off by up to **3.7 pt (Arial 12 pt) and 5.5 pt (Times 11 pt)**. Only 45 of 65 left-aligned lines have every letter within 2 pt. This is Crystal's own output varying with the device, not something a layout engine can reproduce.

**Consequence:** Q14 level 2 has to compare **line starts**, not individual glyph or word positions.

### 4. Line spacing follows GDI metrics at 600 dpi, and can be computed from the font file

Crystal's line pitch in growing paragraphs equals GDI's `tmHeight + tmExternalLeading` at 600 dpi within about 0.05 pt (for example Arial 10 pt: 11.40 pt; Arial Bold 10 pt: 11.88 pt; unhinted metrics would give 11.50 pt for both). Those GDI values are reproduced **exactly (28 of 28 font/size combinations)** from the font tables:
- `VDMX` for ascent and descent at the pixel size;
- otherwise `ceil(winAscent·ppem/upem)` and `ceil(winDescent·ppem/upem)`;
- external leading from `hhea`/`OS/2`.

The line spacing therefore needs no Windows API. It stays in Core's TrueType reader (~60 LOC).

### 5. Line breaks match in 79 % of growing paragraphs

| Width model for the break decision | Paragraphs with identical breaks (of 56) |
|---|---|
| Unhinted TrueType, full box width (our model) | **44** (79 %); different **line count** in 3 (5 %) |
| GDI hinted at 600 dpi | 46 |
| GDI hinted at 600 dpi, rescaled, +0.9 pt | 49 (best found); different line count in 4 |
| GDI hinted at 96, 300, 1200, 1440 dpi | 22–45 |

The decisions differ only where a word ends within about ±1.3 pt of the box edge. No model found reproduces all breaks. GDI's hinted widths cannot be computed from the font file (`hdmx` covers only 24 pixel sizes, and 2–21 glyphs per size deviate from rounded linear widths), so a better match would need GDI at runtime.

### 6. Crystal's layout depends on the printer

With the report's printer set to Adobe PDF (1200 dpi) instead of the 600 dpi default printer, the same report exported again has **different line breaks and line spacing** (122 vs. 121 lines in one wrap report). Crystal formats against the printer's resolution. The same .rpt gives different output on machines with different printers, so Crystal itself is not a fixed reference unless the printer is fixed.

### 7. Side results

- **K5 (partly answered):** in-process RAS can load a report, add sections and text objects and save it. `ReportClientDocument.New()` needs a RAS server and fails. SAP's blank item template (`Common7\IDE\ItemTemplates\...\CrystalReport.rpt`) serves as the starting point.
- **Text extraction from "Microsoft Print to PDF"** sometimes places a space after the following letter (`4711v om`), so the diff must compare text with whitespace normalised.

## Recommendations (decisions needed)

| # | Decision | Recommendation |
|---|---|---|
| **D1** | Parity reference | `CrystalBridge render` uses Crystal's **print path to a fixed 600 dpi PDF printer** ("Microsoft Print to PDF", present on every Windows 10/11 PC), not `ExportToDisk`. Consequence for users: SimpleReports PDFs show text at its nominal size, like Crystal's printouts and preview. Glyphs are 10–14 % larger than in today's Crystal-exported PDFs, with the same layout and line breaks. |
| **D2** | Q14 level 2 "text run" | A **line of a text object**: its start position according to its alignment (tolerance 2 pt horizontally, 1 line vertically) and its content with normalised whitespace. Glyph and word positions inside a line are not compared. |
| **D3** | Line breaks | Keep unhinted TrueType widths (Q27, one measurement for all outputs). Accept that about 1 in 5 growing paragraphs breaks differently from Crystal at 600 dpi, and about 1 in 20 has a different line count. Measure the real impact on the host reports in S3. Fallback if it matters: break decisions with GDI widths at runtime on Windows (Crystal-like but printer-free), positions still unhinted. |
| — | Line spacing | Core computes line height like GDI at 600 dpi from `VDMX`/`OS/2`/`hhea` (finding 4). This is an architecture addition (§8.2), not a decision. |

## K2 pass criterion

"≥ 90 % of text runs within 2 pt, or a single per-font correction achieves it":
- **Passed** for line start positions (100 % within 0.35 pt) and line spacing.
- **Not met** at glyph level on paper (69 %), which is a property of Crystal's device output (D2).
- Line breaks are a separate, newly identified risk (D3).
