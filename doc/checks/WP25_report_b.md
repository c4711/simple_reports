# WP25 Check Report: Report B Parity & Tab-Stop Fix

Date: 2026-12-14  
Reference: Crystal Reports 13.0.39 (600 dpi `"Microsoft Print to PDF"`, AD27)  
Candidate: SimpleReports (`net10.0` / `net48`), local test copy (read-only)  
References: [WP13 report](WP13_crystalbridge.md) finding 18, [WP25 plan](../WP25_plan.md)

All report, table, field, and customer names below are anonymized per `CLAUDE.md` §1.1.

---

## 1. Context & Fresh Extraction

Report B (0 subreports, 0 groups, 3 tables, 2 inner links, 1 formula, 6 `canGrow="true"` fields, 4 pictures; complexity 106) originally lacked its main registration table in the local test copy (added to both the test copy and production in PQ6, 2026-12-01).

- Fresh extraction with `CrystalBridge extract` against the local test copy (1,072 joined rows) validates with **0 errors / 0 `SR2201`** (1 cosmetic `SR1202` field-overlap warning also present in Crystal), sets `suppressIfNoRecords="true"` (AD46), and captures Crystal's SQL cleanly.
- Host call-site audit (`local/wp25/report_b.md`): called from Host B in preview/print and PDF export modes with a single-customer selection formula (`--select`) and no parameters or table swaps.

---

## 2. Visual-Check Finding & Engine Fix (Tab Stops)

The initial parity run passed Level 1, Level 2 (100.0 %), and Content (0 missing / 0 extra glyphs) at 97.0 % pixels, but **visual inspection of the Level 3 diff PNG** revealed that 4 database text fields contain literal tab characters (`\t`, `U+0009`, after bullets and numbered prefixes).

- **Symptom:** SimpleReports passed `\t` straight into the text run, causing PDFsharp to draw a `.notdef` missing-glyph box (`□`) and shifting the following text horizontally.
- **Crystal measurement (`crystal.pdf` stream):** Crystal expands `\t` to **18.00 pt (0.25 in = 360 twips)** tab stops measured from the line's left edge (both `•\t…` and `1.\t…` / `2.\t…` placed the following word at `x + 18.00 pt` exact) and emits separate positioned runs without `\t`.
- **Fix (`TextLayout.cs` & `BlockBuilder.cs`):**
  - `TextLayout.TabStop = 18.0`: tab-aware line measurement (`MeasureLine`) and word-break boundaries in `Wrap` / `FirstLine`.
  - `BlockBuilder`: lines containing `\t` split into positioned `PText` runs at 18 pt tab stops (no `\t` emitted, both `canGrow="true"` and `canGrow="false"`). Lines without `\t` take the unchanged fast path.
  - Pinned in `LayoutRuleTests.TabsExpandToEighteenPointStopsInFixedAndGrowingFields`.
- **Result:** All 4 `□` missing-glyph boxes disappeared, all 4 tabbed lines aligned pixel-for-pixel with Crystal, and Level 3 pixel similarity rose from **97.0 % → 98.0 %**.

---

## 3. Parity Results (`sr diff --batch`)

Data source: live read-only local test copy (0 subreports, 1,072 joined rows, 0 `<Conditional>` elements, real multi-line cover-letter text across all 6 `canGrow="true"` fields and 4 pictures).

| Parameter set | Selection | Pages (ours / Crystal) | Level 1 | Level 2 (runs) | Moved / Other page / Line breaks | Content (missing / extra glyphs) | Level 3 pixels | Verdict |
|---|---|---:|---|---:|---|---|---:|---|
| `typical` | Single customer (Host B call pattern) | 1 / 1 | PASS | 100.0 % (40/40) | 0 / 0 / 0 | PASS (0 / 0 of 1,328) | 98.0 % | **PASS** |
| `empty` | `1 = 2` (`suppressIfNoRecords`) | 0 / 0 | PASS | 100.0 % (0/0) | 0 / 0 / 0 | PASS (0 / 0 of 0) | n/a (0 pages) | **PASS** |
| `edge` | 5 customers with longest address lines | 5 / 5 | PASS | 100.0 % (200/200) | 0 / 0 / 0 | PASS (0 / 0 of 6,628) | 98.0 % | **PASS** |

- **Level 3 visual check:** Inspected `typical` diff PNG (98.0 %). All 4 pictures (logo, return strip, QR code, footer strip), the footer line, all 6 growing paragraphs, and all 4 tabbed lines align pixel-for-pixel with Crystal with 0 missing-glyph boxes.
- **`--coverage` audit:** 0 conditional formulas and 0 built-in selection conjuncts; runtime `--select` exercised `1 true / 1,071 false` (`typical`), `0 true / 1,072 false` (`empty`), and `5 true / 1,067 false` (`edge`).

---

## 4. Host Test-System Sign-Off (`M-04`)

- Published `SimpleReports` **`0.3.5`** (containing the 18 pt tab-stop layout fix, `T-HOST-02` pure-managed scan PASS) to the local package feed.
- Owner deployed Report B's `.report.xml` + 4 side-by-side `.png` pictures to Host B's test system, ran `T-HOST-03` / **`M-04`** (Crystal vs. SimpleReports back-to-back in Host B's registration cover-letter workflow), and confirmed the output is correct (**Approved 2026-12-15**). No `.rpt` modification was needed.
