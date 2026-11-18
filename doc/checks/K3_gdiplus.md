# Check K3 – Does the print/preview renderer draw the Page Model faithfully?

Status: **passed with a different drawing method than AD16; decisions G1–G4 taken (architecture AD16); M-01 passed** · Date: 2026-11-18 · Plan: [implementation_plan.md](../implementation_plan.md) §2, group A

## Question

Does GDI+ draw the Page Model faithfully as specified in AD16:
- fonts from the Page Model's files through a `PrivateFontCollection`;
- `TextRenderingHint.AntiAlias`;
- top of line = baseline − ascent from Core?

The pass criterion is positions within 0.5 pt at 600 dpi, plus a documented drift on screen. Printed objects within 0.5 mm on a host printer (M-01) is a manual check by the owner.

## Setup

- Prototype: `spikes/K3_gdiplus/` (throw-away).
  - `make_pagemodel.py` writes a Page Model of 150 text lines: Liberation Sans regular, bold and italic, Liberation Serif, and Arial; 7–14 pt; left- and right-aligned; positions and per-glyph advances from our unhinted TrueType widths.
  - `K3.Print` (net48, **x86** like the hosts) prints it through a real `PrintDocument` (`StandardPrintController`) to "Microsoft Print to PDF" (600 dpi GDI printer path).
  - PdfPig measures where the text landed (`analyze*.py`).
- Liberation is **not installed** in Windows; Arial is.
- Variants:

| Variant | Text drawing | Fonts |
|---|---|---|
| ad16 | GDI+ `DrawString`, `GenericTypographic`, `AntiAlias` | `PrivateFontCollection` (AD16 as written) |
| gridfit, single, singlegrid, system | as ad16 with other `TextRenderingHint` values | `PrivateFontCollection` |
| installed | GDI+ `DrawString`, `AntiAlias` | installed font by family name (Arial lines only) |
| gdi | GDI `ExtTextOutW` with **explicit per-glyph advances** (`lpDx`) from the Page Model, `TA_BASELINE` at the Page Model baseline | installed font (Arial lines only) |
| gdiprivate | as gdi | **process-private fonts** from the Page Model's files (`AddFontResourceEx`, `FR_PRIVATE`) (Liberation lines) |

## Results

### 1. GDI+ with private fonts sends text to the printer as images

With a `PrivateFontCollection`, every line arrives at the printer as a **bitmap**, whatever the rendering hint (ad16, gridfit, single, singlegrid, system): 280 images, 0 fonts, no text operators, 1.3 MB for 3 pages. GDI+ cannot hand a private font to the printer driver, so it rasterises the string.

On paper this is low-quality bitmap text. On the hosts' PDF/archive printers (`eDoc_*`) it gives unsearchable, oversized files. **AD16 as written is not usable for printing.**

### 2. Installed fonts through GDI+: real text, but line ends drift

| installed (30 Arial lines) | max deviation | within 0.5 pt |
|---|---|---|
| line start | 0.06 pt | 30/30 |
| baseline | 0.10 pt | 30/30 |
| line end | **3.14 pt** | 22/30 |
| any letter | **3.12 pt** | 12/30 |

The output is real text (2 embedded fonts, 98 kB), but GDI+ hands the string to the driver, which positions the glyphs with its own hinted widths. That is the same drift as Crystal's printout (K2 finding 3).

### 3. GDI `ExtTextOut` with per-glyph advances: exact, real text, also with private fonts

| | gdi (30 Arial lines, installed) | gdiprivate (120 Liberation lines, private, regular/bold/italic) |
|---|---|---|
| line start | 0.06 pt | 0.06 pt |
| baseline | 0.05 pt | 0.05 pt |
| line end | 0.14 pt | 0.14 pt |
| any letter | 0.16 pt | 0.17 pt |
| within 0.5 pt | 30/30 | 120/120 |
| output | real text, 2 fonts, 99 kB | real text, 8 fonts embedded by the driver, 153 kB |

How it works:
- Each glyph's advance is given in device pixels (rounded cumulatively, so the error never exceeds half a pixel = 0.06 pt at 600 dpi). The driver places every glyph where the Page Model says.
- Fonts loaded with `AddFontResourceEx(FR_PRIVATE)` from the Page Model's files are selected by face name, weight and italic. The driver embeds them, so nothing has to be installed.

### 4. Preview (screen): GDI+ is exact, but only with one font collection per file

GDI+ `MeasureString` (`GenericTypographic`, `AntiAlias`) at 96 and 600 dpi gives exactly the Page Model width (**0.000 %**) for all fonts, but only if **every font file gets its own `PrivateFontCollection`**. With one shared collection, GDI+ picked the wrong face for Liberation Sans Bold (−3.5 % … +0.4 %).

### 5. Ascent

GDI+'s cell ascent equals Core's ascent (`OS/2 winAscent`) within 0.001 pt. The GDI path places text directly on the baseline (`TA_BASELINE`), so no ascent conversion is needed there.

### 6. Not covered

- **Hard-margin compensation:** "Microsoft Print to PDF" has no hard margins. The GDI path subtracts `PHYSICALOFFSETX/Y`; this needs the manual print check M-01 on a host printer, with a calibration page.
- **Lines, boxes and images through GDI+** on the printer: vector output is expected; to be confirmed in M-01 and T-GDI-01.
- **The GDI path inside `PrintPreviewDialog`** (metafile): expected to work, because `PreviewPrintController` records GDI calls; to be confirmed in WP10.

## Recommendations (decisions needed)

| # | Decision | Recommendation |
|---|---|---|
| **G1** | Text drawing on the printer | **GDI `ExtTextOutW` with per-glyph advances** (`lpDx`, cumulative rounding) and `TA_BASELINE` at the Page Model baseline, replacing GDI+ `DrawString`. Lines, boxes and images stay on GDI+. This is the only variant with exact positions **and** real text. |
| **G2** | Fonts for printing | Load the Page Model's font files with `AddFontResourceEx(FR_PRIVATE)`, process-wide and content-addressed like the PDFsharp resolver (AD15): added once per file, never removed while the process runs. Select them with `CreateFont` (face, weight, italic). Verify the selected face against the Page Model hash (`GetFontData` size and checksum); a mismatch is SR5030. This is a second documented process-wide exception besides AD15. |
| **G3** | Preview | Use the **same GDI path** in `PrintPreviewDialog`, so preview and printout are one code path. Fallback if the metafile path shows problems in WP10: GDI+ `DrawString` with `AntiAlias` and **one `PrivateFontCollection` per font file** (exact on screen, finding 4). |
| **G4** | Never | GDI+ `DrawString` with a `PrivateFontCollection` on a printer (bitmap text), and one shared `PrivateFontCollection` for several files (wrong face). |
| — | Manual check | M-01 (calibration page on a host printer, including hard margins) stays with the owner and is needed before M1. |

## M-01 – Physical print on the hosts' laser printer (2026-11-18)

The calibration page (`K3.Print calibrate`, the GDI path of G1/G2) was printed on the only printer the hosts use, a 600 dpi laser printer, and measured with a steel ruler. **Passed.**

| Item | Deviation |
|---|---|
| Corner crosshairs at 20/20, 190/20, 20/277, 190/277 mm (x and y) | 0.0 mm |
| Centre crosshair 105/148.5 mm | x 0.0 mm, y **+0.5 mm** |
| Box 100 × 50 mm at 55/180 mm (width, height, left, top) | 0.0 mm |
| Right-aligned Arial 12 pt and Liberation 14 pt lines end at the 190 mm line | yes |
| 7 pt Liberation (private font) printed as sharp, real text | yes |

**Interpretation:**
- No offset, so the hard-margin compensation works.
- No scaling, so the driver prints at 100 %.
- The per-glyph positions reach the driver, and private fonts print as real text.

**The centre deviation of +0.5 mm** (at the tolerance limit) is attributed to the measurement, not to rendering:
- the centre crosshair is drawn by the same code as the corner crosshairs;
- the values above and below it (y = 20, 180, 230 and 277 mm) are exact. An offset would shift all of them, and a scaling error would reach about 0.9 mm at 277 mm;
- 148.5 mm is the only target on a half-millimetre mark, and a steel ruler reads to about ±0.25–0.5 mm.

A re-measurement with calipers is optional.

**Follow-up found while recording the printer values:** GDI+ reports the hard margins rounded to 1/100 inch (5.84/4.06 mm), while the GDI physical offset is exact (6.01/4.23 mm). The prototype drew lines and boxes with the GDI+ value and text with the GDI value, a 0.17 mm difference below a ruler's resolution. The architecture now compensates lines, boxes and images with the exact GDI offset too (§9.2).

## K3 pass criterion

"Positions within 0.5 pt at 600 dpi": **passed** with G1/G2 (max 0.17 pt, 150/150 lines). **Not passed** with AD16 as written: bitmap text, and with installed fonts line ends off by up to 3.1 pt. Screen drift: none with GDI+ and one collection per file (finding 4). The physical printer check M-01 passed (all values within 0.5 mm).
