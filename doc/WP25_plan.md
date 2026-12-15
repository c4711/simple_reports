# WP25 Execution Plan: The Two Faulty Host Reports (Phase 2) — Part 1: Report A

**Target work package:** WP25 (`doc/implementation_plan.md` §4.2 Phase 2, §7 item 1)
**Primary references:** [WP13 report](checks/WP13_crystalbridge.md) finding 18, [WP15_plan.md](WP15_plan.md) §2 (per-report pipeline P1–P8, reused here), `doc/test_plan.md` §5 and §7 (M-04), `doc/architecture.md` AD36, AD41
**Confidentiality:** the real report, table and host names live only in `local/wp25/` (git-ignored). This file and every tracked file use "Report A", "Table 1–3" and "Host A–C" only (`CLAUDE.md` §1.1).

---

## 1. What is known about Report A

| Item | State |
|---|---|
| Structure | 0 subreports, 1 group, 3 tables, 7 formulas (1 unused formula left out: it names a field the debtor table no longer has), 3 pictures; complexity 119 |
| Tables | **Table 1** (invoice history, main table) → **Table 2** (debtors, left outer link); **Table 3** (cover letters) linked to Table 1 on two fields (customer number, invoice number) |
| Fault | Table 3 is named with an **outdated table name** that exists in no database. Owner, 2026-11-29: the report is still in use and shall read the existing table of the same kind |
| No Crystal SQL | Because of the missing table, Crystal gave no SQL, so the converter could not check unenforced links (AD41) or sort keys |
| Page counts | With the name corrected: Crystal **39** pages, SimpleReports **1** page; a third run gave **140** (WP13 finding 18). Not yet explained |
| Test copy (read 2026-12-14) | Table 1: 217 rows; Table 3: 1 row; Table 1 ⋈ Table 3 on both fields: 1 row |
| Fields used from Table 3 | **none** (only the two links) |
| Host call site | **not found** in the K12 call-site audit (`local/k12/callsites.tsv`) |

**Working hypothesis (to be measured, not assumed):** no field of Table 3 is used, so Crystal treats its links as unenforced and leaves Table 3 out of the SQL (AD41). Crystal then prints all 217 history rows (≈ 39 pages), while the WP13 conversion — made without Crystal's SQL — kept the inner join and found 1 row. If Crystal's SQL from the fixed `.rpt` confirms this, the converter writes `enforced="false"` and no engine change is needed.

---

## 2. Steps

Each step names who acts: **Agent** (Claude/Antigravity) or **Owner**.

### Step A0 — Set up (Agent)
- Branch `wp25` from `main`; working folder `local/wp25/report_a/` (`original/`, `fixed/`, `extract/`, `parity/`, `ready/`).
- Copy the production `.rpt` into `local/wp25/report_a/original/` (never edit the corpus file in place).

### Step A1 — Host call-site audit (Owner + Agent)
- The report does not appear in the K12 audit. **Owner:** name the host, form and call (preview/print/PDF), and any parameters, selection formula (`--select`) or table swap (`--replace`) the host passes. Possibly the report name is built at runtime, or it is started outside the three hosts.
- Agent records the answer in `local/wp25/report_a.md`; it drives the `typical` parameter set (A5).

### Step A2 — Fix the `.rpt` copy (Owner decides the method)
- In `local/wp25/report_a/fixed/`, point Table 3 at the existing table of the same kind (`Set Datasource Location`); nothing else changes.
- Options:
  1. **(Recommended)** Agent writes a throw-away RAS script under `spikes/wp25/` (Windows PowerShell 5.1) that changes only the table location and saves the copy; the owner opens the result once in the designer to confirm.
  2. Owner makes the change in the Crystal designer.
- Check: the copy opens, `TestConnectivity()` succeeds against the test copy, and a before/after RAS dump (`K7.Inventory dump`) differs only in Table 3's location.

### Step A3 — Re-extract with Crystal's SQL (Agent)
- `CrystalBridge extract` the fixed copy against the test copy; `sr validate` must give 0 errors and 0 `SR2201`.
- In `conversion.json`: the warning "Crystal gave no SQL" and the sort-key warning must be gone; record whether the two Table 3 links come out `enforced="false"` and whether Table 3 is in Crystal's SQL at all.
- Note: the SR1202 overlap warnings (two pairs of page header texts) are cosmetic and also present in Crystal; check them visually in A6.

### Step A4 — Diagnose 39 vs. 1 vs. 140 pages (Agent)
- Compare Crystal's SQL with the SQL SimpleReports sends (`sr render --verbose` / SQL log) for the same database and selection.
- Run `CrystalBridge render` and `sr render` on the fixed `.rpt` / new definition against the test copy; also an `export-data` snapshot run (`render --data`) to separate SQL from engine.
- Find the source of the **140**-page run (most likely: a run without the join or with a duplicated join, or a saved-data / snapshot run); rule out saved data in the `.rpt`, hidden selections and suppressed sections.
- **If** a converter or engine cause shows up: Crystal-case-first (`CLAUDE.md` §1.3) — minimal synthetic `.rpt` in `spikes/`, pin it in `ConverterTests` / conformance, fix, `.\build.ps1`.
- Write the anonymized diagnosis to `doc/checks/WP25_report_a.md`.

### Step A5 — Data source and parameter sets (Agent)
- 0 subreports, 217 rows: test copy is allowed if `--coverage` reaches true and false for every conditional formula and selection conjunct (WP15_plan P3); otherwise a synthetic profile `local/synth/<name>.profile.json` with unique sort keys, long strings and umlauts, and multi-page groups.
- Three sets under `local/wp25/report_a/parity/`: `typical` (the host's call from A1), `empty` (`--select "1 = 2"`, checks `suppressIfNoRecords`), `edge` (volume / page breaks inside a group / overflow).

### Step A6 — Parity runs and gate (Agent)
- `local/wp15/run-parity.ps1` (sequential: fill → Crystal render → `sr dump-layout`, same `--now`), then `sr diff --batch`.
- Gate as WP15_plan P6: Level 1 PASS on all sets, content PASS, Level 2 ≥ 90 % (target 99–100 %), Level 3 visual check (lines, the 3 pictures, the overlapping header texts), coverage audit. Failures triaged with WP15_plan P7.

### Step A7 — Delivery and sign-off (Owner)
- Agent stages `local/wp25/ready/report_a/`: the **fixed `.rpt`**, `<name>.report.xml` and its 3 pictures.
- **Owner:** release the fixed `.rpt` to the hosts' test system (Crystal keeps running it until the switch), run T-HOST-03 (host helper scenario) and **M-04** (Crystal vs. SimpleReports back-to-back on real data); verdict in `local/wp15/signoff.md` (or `local/wp25/signoff.md`).
- Production: fixed `.rpt` first (it repairs the Crystal report on its own), then `report.xml` after M-04 passes.

### Step A8 — Close Report A (Agent)
- `doc/work_log.md` section, plan row note "WP25 Report A done", `doc/checks/WP25_report_a.md`, plan §6/§7; commit `WP25: Report A …` and merge when the owner asks (`CLAUDE.md` §3). Report B follows as part 2.

---

## 3. Owner decisions needed

1. **A1:** where and how is Report A called?
   **Decision:** resolved 2026-12-14 — Host A, repeat invoice print workflow (silent print, selection on invoice/customer/print-flag, no parameters or table swaps; exact call site in `local/wp25/report_a.md`).
2. **A2:** fix the `.rpt` copy by RAS script (recommended) or in the designer?
   **Decision:** owner, 2026-12-14: the owner makes the change in the Crystal designer (option 2); `EnableSaveDataWithReport` reset to `false` via RAS script.

**Status (Part 1 — Report A):** ✅ **Done 2026-12-14** (engine `0.3.4`, [checks/WP25_report_a.md](checks/WP25_report_a.md), Host A `M-04` signed off).
**Status (Part 2 — Report B):** ✅ **Done 2026-12-15** (engine `0.3.5`, [checks/WP25_report_b.md](checks/WP25_report_b.md), 18 pt tab-stop fix, 3/3 parity PASS at 100.0 % L2, Host B `M-04` signed off). **WP25 complete.**
