# WP27 Check Report: Multi-Page Subreport Pagination Fix (WP18-1)

Date: 2026-12-04  
Spike: `spikes/WP27_subreport/WP27.Layout` (Crystal Reports 13.0.39, 600 dpi `"Microsoft Print to PDF"`, AD27)  
Reference TSV: `tests/layout/crystal/wp27_crystal.tsv` (12 cases, 1,155 extracted rows)  
Tests: `tests/SimpleReports.Core.Tests/Layout/Wp27CaseTests.cs` (`T-LAY-21`)

All host report, table, and field references below are anonymized per `CLAUDE.md` §1.1.

---

## 1. Crystal 13.0.39 Measurements

Twelve synthetic cases (10 bordered `keepTogether="true"` / `"false"` variants plus 1 borderless diagnostic) were built via in-process RAS (`WP27.Layout`) and printed through `"Microsoft Print to PDF"`:

| Case | Setup | Pages | Crystal behaviour measured |
|---|---|---:|---|
| `kt1_mid_80` | Mid-page (`Spacer 6000 tw`), `Sub1` `y=0`, `keepTogether="true"`, 80 rows (960 pt > 1 page) | 3 | Moves off Page 1 to Page 2 (`+2 pt` gap: `S001@58.92`), then splits across Pages 2–3 (57 + 23 rows). |
| `kt1_mid_140` | Same, 140 rows (1,680 pt, 3+ pages) | 4 | Moves off Page 1 to Page 2 (`S001@58.92`), then splits across Pages 2–4 (57 + 57 + 26 rows). |
| `kt1_mid_y200_80` | Mid-page, `TOP` (`y=0, h=9 pt`) + `Sub1` (`y=10 pt`), `keepTogether="true"`, 80 rows | 3 | `Sub1` moves (`from = 10 - 2 = 8 pt`), pulling `TOP` (`0..9 pt`) along to Page 2 (`TOP@55.08`, `S001@66.96`); splits on Page 2 (57 + 23 rows). |
| `kt1_mid_y300_80` | Mid-page, `TOP` (`y=0, h=9 pt`) + `Sub1` (`y=15 pt`), `keepTogether="true"`, 80 rows | 3 | `TOP` stays on Page 1 (`from = 15 - 2 = 13 pt > 9 pt`), `Sub1` moves to Page 2 (`S001@58.92`) and splits across Pages 2–3 (57 + 23 rows). |
| `kt2_top_p1_80` | First Details section on Page 1 after `ReportHeader` (`29.25 pt`), `keepTogether="true"`, 80 rows | 3 | Moves to Page 2 (`S001@58.92`), leaving Page 1 body empty; splits across Pages 2–3 (57 + 23 rows). |
| `kt2_top_p1_norh_80` | First Details section on Page 1 with `ReportHeader` suppressed, `keepTogether="true"`, 80 rows | 2 | Stays on Page 1 at `S001@56.88` (no `+2 pt` gap) and splits across Pages 1–2 (57 + 23 rows). |
| `kt2_top_p2_80` | First Details section on Page 2 after `newPageAfter`, `keepTogether="true"`, 80 rows | 3 | Stays on Page 2 at `S001@56.88` (no `+2 pt` gap) and splits across Pages 2–3 (57 + 23 rows). |
| `kt3_fit_p2_35` | Mid-page (`Spacer 9000 tw`), `Sub1` `y=0`, `keepTogether="true"`, 35 rows (fits on Page 2) | 2 | Moves to Page 2 with `+2 pt` gap (`S001@58.92`, all 35 rows + `NEXT-SECTION`). |
| `kt3_fit_p2_y300_35` | Mid-page (`Spacer 9000 tw`), `TOP` (`y=0, h=9 pt`) + `Sub1` (`y=15 pt`), `keepTogether="true"`, 35 rows | 2 | `TOP` stays on Page 1; `Sub1` moves to Page 2 with `+2 pt` gap (`S001@58.92`). |
| `kt4_atTop_y300_57` | Top of Page 2 (`atTop=true`), `TOP` (`y=0, h=9 pt`) + `Sub1` (`y=15 pt`), `keepTogether="true"`, 57 rows | 3 | Even though 57 rows would fit an empty Page 3, `Sub1` stays on Page 2 (`S001@71.88`, 56 rows) and splits row 57 to Page 3 (`S057@58.92`). |
| `kt4_atTop_y300_80` | Same, 80 rows | 3 | Stays on Page 2 (`S001@71.88`, 56 rows) and splits rows 57–80 to Page 3 (`S057@58.92`). |
| `mp1_free_140` | Mid-page (`Spacer 6000 tw`), `Sub1` `y=0`, `keepTogether="false"`, 140 rows | 3 | Starts on Page 1 (`S001@386.16`, 30 rows) and splits across Pages 1–3 (30 + 57 + 53 rows). |
| `kt1_mid_noborder_80` *(diagnostic)* | Same as `kt1_mid_80`, subreport border set to `NoLine` | 3 | Moves to Page 2 with **0 pt gap** (`S001@56.88`) and **0 pt bottom slack** (58 rows on Page 2, `S058@740.88`; 22 rows on Page 3 at `S059@56.88`). |

### Key Crystal Rules Confirmed

1. **A `keepTogether="true"` subreport always moves off a non-empty page**, even when it is taller than one full page (`kt1_mid_80`, `kt1_mid_140`, `kt2_top_p1_80`). The earlier XSD note *"keepTogether only moves an instance that fits on an empty page"* was inaccurate and has been updated in `simplereports-v1.xsd`.
2. **At the top of a clean page (`atTop == true`), a `keepTogether="true"` subreport never moves** — even if it sits at `f.Top == f.Gap` (`2 pt`) after a move or below an element in the same section (`kt1_mid_y200_80`, `kt4_atTop_y300_57`, `kt4_atTop_y300_80`).
3. **Page 1 after a non-empty `ReportHeader` is not a clean page** (`kt2_top_p1_80` vs. `kt2_top_p1_norh_80`): `ReportHeader` reduces Page 1's body height, so a `keepTogether` element that does not fit moves to Page 2.
4. **Bordered vs. borderless subreports (follow-up finding `WP27-1`):** Crystal's `+2 pt` continuation/move gap and `1.5 pt` bottom slack only occur when the subreport has Crystal's default 1-pt border (as created by RAS `ImportSubreport`). A borderless subreport (`kt1_mid_noborder_80`) has `0 pt` gap and `0 pt` slack.

---

## 2. Root Cause & Fix

- **Root cause (WP18-1):** In `Splitter.Split`, moving a subreport `Flow` (`f.Gap = 2 pt`) off Page 1 shifted it to `f.Top = f.Gap = 2.0 pt` on Page 2. On Page 2 (`atTop = true`), `stays = atTop && f.Top <= Epsilon` evaluated to `false` because `2.0 > 0.001`. When the subreport was taller than Page 2 (`≥ 29` rows on Subreport Report B), `f.KeepTogether && f.Top + f.Height > c + Epsilon` called `Move(f.Top - f.Gap) = Move(0)`, returning `SplitKind.Split` with an empty head and the identical tail (`f.Top = 2.0`), causing `Paginator.Flow` to loop forever.
- **Fix:**
  - `src/SimpleReports.Core/Layout/Splitter.cs`: changed `stays = atTop && f.Top <= f.Gap + Epsilon` and guarded the `f.KeepTogether` move condition with `!atTop` (`(!atTop && f.KeepTogether && f.Top + f.Height > c + Epsilon) || (!stays && noRoom)`). Verified `SplitRows` strictly advances when `stays == true`.
  - `src/SimpleReports.Core/Layout/Paginator.cs`: tracked `PageBuilder.HasReportHeader` (set when a `ReportHeader` with `Height > Epsilon` is placed on the page) so `Flow` passes `atTop = !PageHasBody && (instance.Section.Kind == SectionKind.ReportHeader || !_page!.HasReportHeader)`.
  - `src/SimpleReports.Core/Definition/simplereports-v1.xsd`: updated `SubreportType` documentation to match the measured `keepTogether` behaviour; regenerated `doc/reference.md`.
- **Verification:** All 12 Crystal cases in `Wp27CaseTests` pass within `0.5 pt`; all 164 `Layout` tests and the full `.\build.ps1` gate pass with 0 failures and 0 skipped tests.

---

## 3. Subreport Report B `SC5` Synthetic Parity (80 Generated Child Rows, > 48 Matching Rows)

Re-ran Subreport Report B against Crystal 13.0.39 with `manyMin = manyMax = 80` (~55 matching rows in Subreport 2, spanning 3 pages):

| Parameter set | Pages (ours / Crystal) | Level 1 | Level 2 (runs) | Moved / Other page / Line breaks | Content (missing / extra glyphs) | Verdict |
|---|---:|---|---:|---|---|---|
| `typical` (4 groups, 3 subreports, 80 child rows) | 8 / 8 | **PASS** | 85.5 % (649/759) | 105 / 5 / 0 | **PASS** (0 / 0 of 6,767) | Level 1 & Content PASS; Level 2 see `WP27-1` |
| `empty` (`1 = 2`, 0 rows, `suppressIfNoRecords`) | 0 / 0 | **PASS** | 100.0 % (0/0) | 0 / 0 / 0 | **PASS** (0 / 0 of 0) | **PASS** |
| `edge` (single group, 80 child rows + footer subreport) | 5 / 5 | **PASS** | 76.2 % (354/464) | 105 / 5 / 0 | **PASS** (0 / 0 of 4,091) | Level 1 & Content PASS; Level 2 see `WP27-1` |

- **WP18-1 resolved:** `sr dump-layout` completes in < 1 s (no hang), matches Crystal's exact page count (`8/8`, `5/5`, `0/0`), and matches 100 % of text content (`0` missing, `0` extra glyphs).
- **Follow-up finding `WP27-1` (tracked separately, owner decision 2026-12-04):** The 105 moved / 5 other-page runs (1 row of 5 fields spilling from Page 2 to Page 3) are caused by Subreport Report B's subreports being **borderless** (0/594 bordered subreports in local RAS dumps). Crystal renders borderless subreports with `0 pt` gap and `0 pt` bottom slack (`kt1_mid_noborder_80`), whereas SimpleReports currently applies the hardcoded `2 pt` gap / `1.5 pt` slack measured from bordered subreports. Kept unchanged in WP27 per owner decision; tracked as a separate follow-up before WP15.2.
