# Check K14 – Aligning Crystal's PDF text with our runs (`sr diff` level 2)

Status: **passed: text aligns on every test; two rule changes for `sr diff` (AD35)** · Date: 2026-11-19 · Plan: [implementation_plan.md](../implementation_plan.md) §2, group C

## Question

Can `sr diff` extract the text of Crystal's reference PDFs (print path to "Microsoft Print to PDF", AD27) with PdfPig, align it with our text runs and compute the level 2 score of spec §8.3? A run is one line of a text object. It passes when its content matches, it is within 2 pt horizontally and within 1 line vertically; the criterion is ≥ 90 % of runs.

## Setup

- **Prototype:** `spikes/K14_diff/` (throw-away), with `K14.Diff` (PdfPig 0.1.16) and `run.py`.
  - `stats`: how a PDF carries its text.
  - `runs`: builds runs from a PDF itself, for self-tests.
  - `diff`: the level 2 matcher (below).
- **Input PDFs:**
  - Crystal print-path PDFs from K2 (single-line and wrapped reports in four fonts, 7–14 pt, left/centre/right aligned) and K4 (growing fields side by side, a subreport, a tall section, stacked fields);
  - two host reports from K6 (in `local/`; only figures are reported);
  - our own renderer's prototype output from K3 (Page Model printed with GDI through the same PDF printer).
- **Four tests:**
  - **T1 self-test:** runs built from each Crystal PDF, diffed against the same PDF.
  - **T2 perturbation:** the T1 runs with known errors injected: 20 % shifted 1.5 pt (must pass), 20 % shifted 3 pt (must fail), 10 % moved 1.5 lines down (must fail), 10 % with one letter changed (must be "missing").
  - **T3 our renderer:** the K3 Page Model (150 lines, Arial and Liberation, left and right aligned) against its printed PDF.
  - **T4 Crystal vs. our model:** for the 12 K2 single-line reports, our model predicts each run, in two variants: (a) the line's **start** x for every alignment; (b) the printed **edge** for centred and right-aligned runs.
    - The start comes from the box, the alignment, Crystal's 0.18 pt inset and the unhinted TrueType width (K2); the baseline is the box top plus the ascent.
    - Our layout engine does not exist yet, so the page origin is calibrated once per PDF from the first object.

## Results

### 1. How the reference PDFs carry text

| | Crystal print path (K2, K4) | Host reports (K6) | Our GDI renderer (K3) |
|---|---|---|---|
| One letter per glyph, spaces included | yes | yes | yes |
| Unicode mapping (ä, ß, €, …) | correct, 0 unmapped glyphs | correct | correct |
| Letters out of x order in the content stream | 0–9 per document | 16 in one report | 0 |
| Wide gaps on one baseline (several text objects on the same line) | 2–4 per document | **42** in one report | 0 |

- **A run cannot be recovered from the PDF alone.** Text objects that share a baseline, like table columns, appear as one line of letters, and only the gaps separate them.
- **Space glyphs are sometimes misplaced:** Crystal's output gives "4711v om" for "4711 vom".
- So matching must be driven by **our Page Model**, which knows each run, and content is compared **without whitespace**.

### 2. The matcher

For each of our runs, longest runs first, so that short texts like "1" or "EUR" cannot take letters of a longer run:

1. Search the baselines within 1 line of the expected baseline for an unused glyph sequence with the same content (whitespace removed).
2. Prefer the nearest baseline, then the nearest x.
3. Mark the glyphs as used.
4. Report each run as **PASS**, **MOVED** (found, but outside the tolerance) or **MISSING** (content not found). Glyphs left over count as **extra text**.

### 3. Scores

| Test | Result |
|---|---|
| T1 self-test (8 Crystal PDFs, 2 host reports; 640 runs) | **100 %** in every document, 0 missing, 0 extra glyphs |
| T2 perturbation (10 documents) | in every document **exactly the injected errors fail**; the 1.5 pt shifts pass, the 3 pt shifts and the line moves fail, the changed letters are reported missing |
| T3 our renderer (150 lines) | **100 %**, largest deviation 0.14 pt |
| T4 (a) start anchor (252 runs) | **all 222 runs whose content Crystal printed as predicted pass**, largest deviation 0.94 pt (incl. the calibration) |
| T4 (b) printed edge for centre/right | 22 of the same runs fail, deviations up to and beyond 2 pt |

- **T4 (b) confirms K2:** the printed right edge and centre drift with the printer's hinted glyph advances, while Crystal places the line **start** with unhinted widths. So the start of the first glyph is the anchor for every alignment. Our Page Model already holds that start for each line.
- The 30 runs missing in T4 are the 12 and 14 pt lines that do not fit their 5-inch box: **Crystal wraps them onto a second line** even in a box without "can grow", and my prediction did not. This is a layout rule for WP6/WP8, not a diff problem. The matcher reported them correctly as missing, plus the extra text of the wrapped lines.

## Consequences

1. **New decision AD35 – `sr diff` compares a Crystal PDF with our Page Model.**
   - `sr diff <reference.pdf> <ours>` reads our runs from the Page Model (our PDF's companion JSON, or `sr` renders it), not from our PDF.
   - The reference PDF is matched glyph by glyph as above.
   - Level 2 compares the **start of the first glyph** of each line, for every alignment, and the content **with all whitespace removed**.
   - Level 1 and the pixel level (3) stay as specified.
2. **Spec §8.3 and test plan T-CB-04 / §5:** "start position according to its alignment" becomes "start position of the line (first glyph), which our layout computes per alignment"; "normalised whitespace" becomes "whitespace removed". T-CB-04 gets the T2 perturbation test as its self-test.
3. **New layout fact for WP6/WP8:** a single-line text object whose text is wider than its box is wrapped by Crystal onto a further line (seen at 12 and 14 pt). It needs a Crystal-generated case before WP6 fixes the rule (maximum lines, clipping at the box height).
4. WP14 (Compare) can build on the prototype; the level 2 score is computed.
