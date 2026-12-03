# WP18 Check Report: Synthetic Parity Data (`sr-synth`)

Date: 2026-12-03  
Tool: `tools/SimpleReports.Synth` (`sr-synth`, `net10.0`)  
Tests: `tests/SimpleReports.Synth.Tests` (`T-SYN-01`, `T-SYN-02`, `T-SYN-04`), `tests/SimpleReports.Cli.Tests` (`T-SYN-03`)  
Database: marked synthetic parity database created by `sr-synth schema` from the read-only local test copy (extended property `SimpleReports.Synth = 1`).

All report, table, and field names below are anonymized per `CLAUDE.md` §1.1.

---

## 1. Automated Suite Verification (`T-SYN-01`…`04`)

| Test ID | Scope | Status |
|---|---|---|
| `T-SYN-01` | Deterministic generation (in-memory + SQL Server round-trip) | PASS |
| `T-SYN-02` | Schema conformance (types, lengths, precision/scale, nullability, PKs, unique indexes, `midnightAndTime`, 5-pair multi-field links, SC1–SC5) | PASS |
| `T-SYN-03` | `sr render --coverage` conditional formula and pushed-conjunct counts (`CoverageTests`, `RenderSqlTests.CoverageCountsPushedConjuncts`) | PASS |
| `T-SYN-04` | Extended-property guard refuses unmarked DB on both `schema` and `fill` without touching sentinel rows; `schema` creates & marks new DB idempotently; source DB read-only | PASS |

---

## 2. End-to-End Parity Runs on Two Host Reports

Two converted host reports without sufficient local test-copy data were run end-to-end against Crystal Reports 13.0.39 (`CrystalBridge render --database` -> 600 dpi PDF) and SimpleReports (`sr dump-layout --database --coverage` -> `sr diff --batch`):

- **Batch 1 Report A:** 1 table, 0 subreports, 0 conditional formulas, 0 records in the local test copy (complexity 18).
- **Subreport Report B:** 7 tables (including 2 aliased self/lookup joins), 3 linked subreports, 4 groups, 9 running totals, 28 main-report conditional formulas, 12 subreport selection conjuncts and conditional formulas (complexity 808; Batch 2).

### 2.1 Diff Verdicts (`sr diff --batch`)

| Report | Parameter set | Pages (ours / Crystal) | Level 1 | Level 2 (runs) | Moved / Other page / Line breaks | Content (missing / extra glyphs) | Level 3 pixels | Verdict |
|---|---|---:|---|---:|---|---|---:|---|
| Batch 1 Report A | `typical` (80 rows) | 2 / 2 | PASS | 100.0 % (78/78) | 0 / 0 / 0 | PASS (0 / 0 of 5,322) | 87.2 % | **PASS** |
| Batch 1 Report A | `empty` (`1 = 2`, 0 rows) | 1 / 1 | PASS | 100.0 % (5/5) | 0 / 0 / 0 | PASS (0 / 0 of 117) | 72.3 % | **PASS** |
| Batch 1 Report A | `edge` (non-empty filter, overflow + umlauts) | 2 / 2 | PASS | 100.0 % (78/78) | 0 / 0 / 0 | PASS (0 / 0 of 5,322) | 86.9 % | **PASS** |
| Subreport Report B | `typical` (4 main groups, 3 subreports, 77 rows) | 7 / 7 | PASS | 100.0 % (612/612) | 0 / 0 / 0 | PASS (0 / 0 of 5,624) | 89.7 % | **PASS** |
| Subreport Report B | `empty` (`1 = 2`, 0 rows, `suppressIfNoRecords`) | 0 / 0 | PASS | 100.0 % (0/0) | 0 / 0 / 0 | PASS (0 / 0 of 0) | n/a (0 pages) | **PASS** |
| Subreport Report B | `edge` (single group with multi-page subreport + footer subreport) | 4 / 4 | PASS | 100.0 % (317/317) | 0 / 0 / 0 | PASS (0 / 0 of 2,948) | 92.5 % | **PASS** |

All 6 runs (3 per report) passed Level 1, Level 2 (100.0 % across all 1,090 text runs), and Content (0 missing runs, 0 extra glyphs).

### 2.2 Subreport Case Matrix (SC1–SC10) on Subreport Report B

| Case | Covered? | Notes |
|---|---|---|
| SC1 (0 child rows, `NULL` link, unmatched link) | Yes | Group 1 has 0 child rows; child table also includes 1 `NULL` link row and 1 unmatched link row. |
| SC2 (1 child row) | Yes | Group 2 has exactly 1 matching child row. |
| SC3 (several short instances) | Yes | Group 3 has 4 child rows (3 matching subreport selection). |
| SC4 (instance starting near bottom & continuing) | Yes | Group 4 subreport instance starts after group details/footers and splits across pages. |
| SC5 (instance longer than one page) | Partial (bug found) | 28 matching rows (`411.6 pt > 410.6 pt` body height) split cleanly across 2 pages and passed 100 %; **≥ 29 matching rows triggered an engine infinite loop** (see §3). |
| SC6 (subreport beside growing field) | N/A | Report B has no growing field beside a subreport in the same section. |
| SC7 (groups/summaries/running totals across instances) | Yes | 4 groups and 9 running totals evaluated across all 4 main groups and 3 subreport definitions. |
| SC8 (multi-field link) | Unit-tested (`T-SYN-02`) | Report B uses single-field subreport links; 5-pair multi-field link matching is verified in `T-SYN-02`. |
| SC9 (subreport page header/footer) | N/A | Report B's subreports have no page header/footer; subreport report header/footer are exercised in Subreport 3. |
| SC10 (strings at/beyond field width) | Yes | Both Report A (`overflowWidth: 95`, 180-char explicit row, umlauts) and Report B (long description exceeding column width) tested. |

### 2.3 `--coverage` Audit

- **Batch 1 Report A:** 0 conditional formulas, 0 built-in selection formulas. Runtime `--select` on `edge` exercised `68 true / 1 false / 11 null`; `empty` exercised `0 true / 80 false / 0 null`.
- **Subreport Report B:** 40 tracked items (28 main-report conditional formulas, 12 subreport selection conjuncts and conditional formulas):
  - **28 / 28 reachable items** reached both `true > 0` and `false > 0` (27 in `typical`; the single report-footer suppress formula is `false` in `typical` and `true` in `empty`).
  - **12 structurally unreachable / pre-partitioned items:**
    - 5 element suppress formulas inside a group header whose section-level suppress condition subsumes them (`> 990` vs `= 991`).
    - 3 element suppress formulas inside statically suppressed (`suppress="true"`) sections (2 in the main report, 1 in Subreport 2).
    - 1 subreport detail suppress formula whose condition is the negation of a conjunct already enforced in the subreport's `<RecordSelection>`.
    - 3 subreport link-key selection conjuncts (`linkField = {?linkParam}`), which are always `true` per instance because the shared-fetch partitioner pre-filters rows by link key.

---

## 3. Engine Finding Uncovered

- **Finding WP18-1 (Infinite loop on 3+-page subreport continuation):** When Subreport 2 in Subreport Report B receives **≥ 29 matching rows** (`≥ 426.3 pt` on a `~410.6 pt` page body), `sr dump-layout` hangs indefinitely in pagination (`Paginator.Flow` / `Splitter.Split`), whereas Crystal Reports renders the same 48-row synthetic dataset cleanly in 7 pages (4.9 s). At 28 matching rows (`411.6 pt`), `sr dump-layout` completes in < 1 s and matches Crystal 100.0 %.
- **Action:** Logged for a dedicated Crystal-case-backed layout fix (`CLAUDE.md` §1.3) before WP15 Batch 2 runs multi-page subreports with > 28 rows.
