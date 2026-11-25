# WP6 – Fonts and text: Crystal reference cases for line breaking

Status: **done: the open text rules settled by Crystal cases and reproduced, except the break decisions AD26 accepts** · Date: 2026-11-24 · Plan: [implementation_plan.md](../implementation_plan.md) §4.1, WP6

## Question

K14 left one layout fact open: Crystal wraps a text object that is wider than its box even when `canGrow` is off, but how many of the extra lines print, and whether they are clipped, needed a Crystal-generated case (architecture §8.2). T-FONT-02 asks for the line breaking of spaces, hyphens, long words, empty strings and trailing spaces; the S3 rules for these came from five host reports that had little such text.

## Setup

- Generator: `spikes/WP6_text/WP6.Crystal` (throw-away, as WP8): synthetic reports built through in-process RAS from SAP's blank item template, printed through Crystal's print path to "Microsoft Print to PDF" (AD27). `extract.py` dumps the text lines with PyMuPDF. Frame as in WP8.
- The printer driver leaves out glyphs that lie wholly outside an element's clip, so a clipped line in the reference is a part of our line. Rendered crops (600 dpi) confirmed what is clipped.
- Reference: `tests/layout/crystal/wp6_crystal.tsv`. `TextCaseTests` rebuilds every case and compares each Crystal line with ours (same baseline and x within 0.5 pt, relative to the element's first line where a different line count above would move it).

| Case | What it settles |
|---|---|
| t01 | fixed text objects wider than their box: 10, 12, 14 pt, Times 12; boxes 0.5 to 4.2 lines high; two paragraphs; a long word; hyphenated words; centred, right-aligned; trailing spaces; several spaces |
| t02 | fixed fields: one line, 1.6 and 2.2 lines high, right-aligned, a value with a line break; a growing field in a tall section |
| t03 | growing twins of t01: long words, hyphens, centred and right-aligned lines, trailing spaces |
| t04 | text objects and fields side by side in boxes 1.15 to 2.6 lines high |
| t05 | one-line boxes at 8 to 14 pt, Arial and Times, left and right |
| t06 | the line count scanned: 1.0 to 1.5 and 2.0 to 3.0 line heights in steps of 0.05 and 0.1, Arial 10, Arial 14, Times 12 (66 boxes) |

## Findings

1. **A fixed box shows line k when it is at least (k − 1) · 1.2 line heights high**, so always at least one line, and **clips** everything at the box, also vertically (t01 E: a half-line box cuts the line through its middle). t06 puts Crystal's factor between 1.2002 and 1.2018 for all three fonts (Arial 10: line 2 from 13.70 pt, not at 13.10; line 3 from 27.90, not at 27.35). Layout uses 1.201. The host reports confirm the vertical clip: a "g" in a 9.95 pt box of R5 loses its descender in Crystal's printout.
2. **A one-line left-aligned text object prints its first paragraph unwrapped**, cut at the box edge inside a word (t01 A, E; t04 T0; all twelve left-aligned boxes of t05, 8 to 14 pt, Arial and Times). This is what S3 saw as "a word wider than the box stays whole". With a taller box, or centred or right-aligned, the text wraps.
3. **A fixed field less than 1.5 line heights high prints its value's first line unwrapped**, whatever its alignment (t02 FA; FE right-aligned shows the end of the value). From 1.6 lines on it wraps like a text object (t02 FB, FD; t04). The switch lies between 1.45 and 1.6 lines; layout uses 1.5.
4. **A word wider than the box starts a new line and breaks between characters**: as many as fit, at least one; the rest continues on the next line with the following words (t03 GG "Gx" / "Straßenverkehrsordnu" / "ngsbehördenleiterin G2 …", GW, GH, GQ "Schaden-Gutachte" / "n P8"). This replaces S3's "stays whole", which was rule 2 in disguise.
5. **No break after a hyphen**, also when the part before it would fit (t03 GP, GQ). In GH the break "Wartungs-Reparatur-" / "Ersatzteil-…" is the character break of finding 4 that happens to fall after a hyphen.
6. **Centred and right-aligned lines count the spaces that end them**: the space of a line break (t03 GR, GJ, GI: all lines within 0.2 pt with it, 2.8 pt off without), and a text object's trailing spaces at the end of a paragraph (t01 K, L, t03 GK). A right-aligned line wider than the box starts left of it (t01 J at 14.52 pt for a box at 17.88); **a centred one starts at the box edge** (t01/t03 I). Several spaces inside a line stay (t01 N).
7. **A growing element ends its section at its last line**: the design space below the element is not kept when it grows (t02 FC: a 5-line field in a 72 pt section leaves the section at 72 pt; t03: every growing section is exactly its lines high). WP8's measurement data confirms it on all 102 comparable sections of w12. Our layout added the growth to the design height; with the fix, w12 has **18 pages like Crystal** instead of 19.
8. **Break decisions (AD26)** differ where Crystal's hinted widths fit a word that is slightly too wide unhinted: "J08 mit" at 360.8 pt in a 360 pt box (t01, t03), "A28 und" and "R27 Lieferung" (t02, t03). These lines are listed as expected deviations in `TextCaseTests`; the w12 rates stay as WP8 measured them (75 % and 84 % identical paragraphs).
9. **Not reproduced: a one-line right-aligned text object** (t03 AR, t05 right column). Crystal starts the line within 6 pt of the box's left edge and lets it run past the right edge, as if it placed the line with a narrower width than it draws it with. No width from the font file gives that; ours is the first wrapped line, right-aligned. Rare in practice (a right-aligned text object whose text does not fit its box).

### Found on the way (page breaks, for a WP8 follow-up)

- **t01:** a 72 pt section whose only element (one line) lies above the cut continues with **35.4 pt of empty space** on the next page. AD19 rule 3a says "only empty space would continue, so the next section starts on the next page"; ours starts it at the top. 35.4 pt equals the section's rest below the cut minus the bottom margin (18 pt); not yet explained.
- **t06 S18:** a fixed three-line text object (box 30.8 pt) straddling the cut is **split by lines** like a growing one (line 1 on page 1, lines 2 and 3 on page 2); AD19 rule 3c moves the whole section, as ours does. The S3 straddling cases were one-line elements.

Both need their own Crystal cases before the paginator changes (RK2). `TextCaseTests` compares positions relative to each element where they matter, so these differences do not hide the text rules.

## Result

All six cases reproduce line by line with Arial and Times New Roman, apart from the AD26 break decisions (finding 8) and the one-line right-aligned boxes (finding 9). The rules are in architecture §8.2 (v1.14). The five S3 host reports render the same Page Models apart from vertical clip rectangles on elements lower than their line height (finding 1) and the print date.
