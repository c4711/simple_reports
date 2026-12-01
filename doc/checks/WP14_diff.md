# WP14 – `sr diff` on the Crystal reference PDFs

Status: **done: four of five reports pass all levels; the fifth fails for known reasons** · Date: 2026-12-01 · Plan: [implementation_plan.md](../implementation_plan.md) §4.1 (WP14), architecture §13.3 (AD35)

## Setup

- `sr diff --batch` over the five reports of S3 (R1–R5) with the Crystal printouts and Page Models of the WP13 parity run. Nothing was rendered again; names and data stay in `local/`.
- T-CB-04's self-test and injected errors (K14's T1 and T2) over eight Crystal printouts of K2 and K4 (`SelfTests`, on the dev PC only, because the printouts are not in the repository).
- T-FONT-06: 222 line starts measured in K2 (`tests/fonts/k2_line_starts.tsv`).

## Results

| | Pages (ours / Crystal) | Level 1 | Runs | Level 2 | Moved | Other page | Line breaks | Missing | Extra glyphs | Pixels | Verdict |
|---|---|---|---|---|---|---|---|---|---|---|---|
| R1 | 13 / 13 | PASS | 1,611 | 100.0 % | 0 | 0 | 0 | 0 | 0 | 97.1 % | **PASS** |
| R2 | 3 / 3 | PASS | 820 | 100.0 % | 0 | 0 | 0 | 0 | 0 | 85.0 % | **PASS** |
| R3 | 31 / 31 | PASS | 3,914 | 100.0 % | 0 | 0 | 0 | 0 | 0 | 96.1 % | **PASS** |
| R4 | 76 / 76 | PASS | 19,494 | 99.9 % | 18 | 0 | 0 | 0 | 0 of 177,652 | 87.7 % | **PASS** |
| R5 | 29 / 29 | FAIL (sections on 5 pages) | 3,898 | 88.1 % | 418 | 24 | 0 | 21 | 174 of 37,278 | 88.2 % | **FAIL** |

- **R5** has tied sort keys (spec Q38): rows trade places, and nine page headers show another record of the group, which are 18 of the 21 missing runs. The other 3 are numbers Crystal prints as `#` (Q42).
- **Compared with `sr-compare`** on the same files (R4: 6 missing, 38 extra glyphs; R5: 123 missing, 958 extra glyphs): a text that moved further than 1.5 lines on its page used to count as missing. Now it is moved, and "missing" means that the text is not in the reference.
- **K2/K4 printouts:** 100 % in every self-test, and exactly the injected errors are found.
- **T-FONT-06:** 216 of 222 lines start within 0.35 pt of Crystal's place. Six right-aligned lines at 7 and 8 pt are 0.35–0.46 pt off. K2's 0.35 pt is the difference of the widths; the line start also has Crystal's inset of one or two printer pixels (0.12–0.24 pt), which the engine does not model. All are far inside level 2's 2 pt.
- **Time:** 2 s for the five reports without the pixel level, 8 s with it.

## Findings

1. **S3's two street names in R4 are not explained by leading blanks in our run.** Our Page Model has no leading blank there; Crystal starts the text about 5–6 pt further right. Either Crystal's value has leading blanks that ours lost on the way from the database, or Crystal formats the field differently. The test copy was not reachable during this check. **Open: look at the two values (WP15, with R4).** Anchoring after leading blanks is implemented and tested, but it does not change these two runs.
2. **The pixel level shows hairlines and glyph drift, not errors.** Crystal's printed glyphs drift inside a line (K2), and thin lines fall on other pixel rows. The score is only useful to find large differences (pictures, boxes, backgrounds), which the text levels do not see.
3. **Level 1 reads the sections from the text.** A section without text, or a page that differs only in lines, boxes or pictures, is not seen; the diff image on level 3 shows it.
4. **Reports with growing paragraphs are still untested against Crystal on host data** (RK20): none of the five has one. The line-break step is tested with synthetic cases.
