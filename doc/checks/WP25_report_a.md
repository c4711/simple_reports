# WP25 Check Report: Report A Diagnosis & Parity

Date: 2026-12-14  
Reference: Crystal Reports 13.0.39 (600 dpi `"Microsoft Print to PDF"`, AD27)  
Candidate: SimpleReports (`net10.0` / `net48`), local test copy (read-only)  
References: [WP13 report](WP13_crystalbridge.md) finding 18, [WP25 plan](../WP25_plan.md)

All report, table, field, and customer names below are anonymized per `CLAUDE.md` §1.1.

---

## 1. Summary of the `.rpt` Fix

Report A (0 subreports, 1 group, 3 tables, 7 formulas, 3 pictures; complexity 119) referenced **Table 3** (cover-letter table) under an outdated table name that no longer existed in any database. The owner confirmed the report is still in use and shall read the existing cover-letter table of the same kind.

- In a working copy under `local/wp25/report_a/fixed/`, the owner repointed Table 3 via *Set Datasource Location* onto the existing cover-letter table on the same ODBC DSN connection as Table 1 and Table 2.
- The Visual Studio designer save flipped `EnableSaveDataWithReport` from `false` to `true` (with `HasSavedData = False`); a throw-away RAS script reset `EnableSaveDataWithReport` back to `false` and verified `HasSavedData = False` via Crystal's runtime.
- A full before/after RAS XML dump (`K7.Inventory dump`) confirmed identical layout, links, print options, and active formulas (only Table 3's name/qualified name changed, plus a designer `CubeBuilderType` value and a recomputed result length on an unused formula).

Re-extraction with `CrystalBridge extract` against the local test copy now obtains Crystal's SQL cleanly, validates with **0 errors / 0 `SR2201`** (2 cosmetic `SR1202` header-text overlap warnings also present in Crystal), sets `suppressIfNoRecords="true"` (AD46), and marks both links to Table 3 `enforced="false"` (AD41).

---

## 2. Diagnosis of the 39 vs. 1 vs. 140 Page Difference

| Run | Pages | Cause |
|---|---:|---|
| Pre-fix conversion (SimpleReports) | **1** | Without Crystal's SQL (due to the missing table), the converter could not detect AD41 unenforced links and kept the inner join to Table 3 (1 matching row in the test copy). |
| Crystal Reports on the fixed `.rpt` | **39** | No field of Table 3 is used in the report. Crystal's SQL omits Table 3 (`AD41`) and runs `FROM Table1 LEFT OUTER JOIN Table2`, returning all 217 rows across 36 groups (3 groups span 2 pages). |
| SimpleReports on the fixed `.rpt` (before WP25 fix) | **140** | **Engine bug in `JoinPlan.Create` (`SimpleReports.Core`):** `JoinPlan` always rooted the join tree at `model.Tables[0]` (Table 2, 2,660 rows) and traversed `Table1 --leftOuter--> Table2` backwards as `FROM Table2 LEFT OUTER JOIN Table1`, emitting ~101 pages of unmatched Table 2 rows plus the 39 real pages. |

A scan of the local conversion corpus showed that **7 other host reports** (previously masked in WP15 by runtime `--select` filters) and **148 corpus reports** list the right-hand table of a `leftOuter` link before the left-hand table.

---

## 3. Engine & Converter Fixes

1. **`JoinPlan.Create` (`src/SimpleReports.Core/Data/JoinPlan.cs`):**
   - Root the join tree at the first table in model order that can reach every table without reversing any `leftOuter` link (preferring tables that are used or have an enforced link, so unused unenforced tables remain prunable leaves under AD41).
   - Shared by both `SimpleReports.Data.Sql` and `SimpleReports.Data.InMemory` (`doc/architecture.md` §7.2 updated).
   - Pinned in `JoinTests.LeftOuterLinkRootsAtFromTableEvenWhenToTableIsFirst` and `TableDataProviderTests.LeftOuterLinkRootsAtFromTableEvenWhenToTableIsFirst`.
2. **`Converter.AreaBreaks` (`tools/SimpleReports.CrystalBridge.Extraction/Converter.cs`):**
   - On Pages 20–21 of the test-copy run, one group's 6-section `GroupFooterArea1` (`ResetPageNumberAfter = true` at the area level) split across pages: section 1 (a horizontal rule) landed at the bottom of Page 20, and sections 2–6 overflowed to Page 21.
   - Crystal printed `Page 1 of 1` on **both** pages, whereas SimpleReports printed `Page 1 of 2` / `Page 2 of 2` because the converter only emitted `resetPageNumberAfter="true"` on the area's last section.
   - Propagating area-level `ResetPageNumberAfter` to every section of a body area (`GroupHeader`, `Details`, `GroupFooter`) matches Crystal both when the area stays on one page and when it splits across pages. Pinned in `ConverterTests.AreaBreaks`.

---

## 4. Parity Results (`sr diff --batch`)

Data source: live read-only local test copy (0 subreports, 217 rows, 36 groups, 0 `<Conditional>` elements; exercises all three states of the payment-method flag — `0`, `1`, and `NULL` — plus 1 unmatched `leftOuter` row, 2 normal 2-page groups, and 1 split-footer 2-page group).

| Parameter set | Selection | Pages (ours / Crystal) | Level 1 | Level 2 (runs) | Moved / Other page / Line breaks | Content (missing / extra glyphs) | Level 3 pixels (avg / min) | Verdict |
|---|---|---:|---|---:|---|---|---:|---|
| `typical` | *(none — full test copy)* | 39 / 39 | PASS | 99.8 % (2,221/2,224) | 3 / 0 / 0 | PASS (0 / 0 of 25,072) | 97.9 % / 97.1 % | **PASS** |
| `empty` | `1 = 2` (`suppressIfNoRecords`) | 0 / 0 | PASS | 100.0 % (0/0) | 0 / 0 / 0 | PASS (0 / 0 of 0) | n/a (0 pages) | **PASS** |
| `edge` | 4 boundary groups (unmatched `leftOuter`, direct debit, split footer, 2-page group) | 6 / 6 | PASS | 100.0 % (465/465) | 0 / 0 / 0 | PASS (0 / 0 of 4,669) | 98.1 % / 97.1 % | **PASS** |

- **Level 2 outliers:** The 3 moved runs in `typical` are right-aligned payment-method lines shifted by `2.02 pt` (0.02 pt past the 2.00 pt threshold, standard GDI vs. PDFsharp advance accumulation on a ~75-character Arial 10 pt string).
- **Level 3 visual check:** Inspected the lowest-similarity diff PNG (`edge`, 97.1 %). All 3 pictures, all 5 horizontal rules, the blank address area on the unmatched `leftOuter` row, and the two overlapping `SR1202` header texts align pixel-for-pixel with Crystal.
- **`--coverage` audit:** 0 conditional formulas and 0 built-in selection conjuncts; runtime `--select` exercised `0 true / 217 false` (`empty`) and `69 true / 148 false` (`edge`).

---

## 5. Host Test-System Sign-Off (`M-04`)

- Published `SimpleReports` **`0.3.4`** (containing the `JoinPlan` fix, `T-HOST-02` pure-managed scan PASS) to the local package feed.
- Owner released the fixed `.rpt`, `.report.xml`, and 3 side-by-side `.png` pictures to the Host A test system, ran `T-HOST-03` / **`M-04`** (back-to-back real-data check in Host A's repeat print workflow), and confirmed the output is correct (**Approved 2026-12-14**).
