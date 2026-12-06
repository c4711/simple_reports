# WP15 Execution Plan: Host Report Migration (WP15.1 – WP15.3)

**Target work package:** WP15 (`doc/implementation_plan.md` §4.1: WP15.1, WP15.2, WP15.3; Milestone M1 and M3)  
**Primary references:** `doc/implementation_plan.md` §4.1–§4.2 & §6–§7, `doc/test_plan.md` §5, §5.1, §6 (M-04), §7–§8, `doc/feature_description.md` §8.3, §15, §17, Q14, Q29, Q38, Q40, Q42, Q43, `doc/architecture.md` §10 (AD34, AD45, AD46) & §13.1–§13.4, `doc/checks/K12_hosts.md`, `doc/checks/WP13_crystalbridge.md`, `doc/checks/WP14_diff.md`, `doc/checks/WP18_synth.md`, `doc/learnings/WP18.md`  
**Repository rules:** Read and follow `CLAUDE.md` in full before making any edits.  
**Learnings log:** Record all migration learnings, recurring diff causes, and tooling/profile patterns in `doc/learnings/WP15.md` (strictly anonymized per `CLAUDE.md` §1.1).

---

## 1. Scope, Confidentiality & Pre-Flight Gates

### 1.1 Scope Summary (44 Phase 1 Host Reports in 3 Batches)

The authoritative report-to-batch mapping lives in `local/wp15/batches.md` (git-ignored). The two faulty host reports of **WP25** were moved to **Phase 2** (owner decision 2026-12-06) and are out of scope for WP15. Every substep runs in sequence: **a batch starts only after the previous batch has completed its parity runs (and any resulting engine or converter fixes are verified and merged) AND the owner explicitly requests starting the next batch** (OQ4 decision 2026-12-06).

| Substep | Reports | Complexity | Subreport Reports | Test-Copy Data Profile | Key Additions / Gates |
|---|---:|---:|---:|---|---|
| **WP15.1** (Batch 1) | 10 | 18 – 50 | 0 | 3 with ≥ 10 rows; 7 with < 10 rows (synthetic) | Three VB.NET host helper modules (AD45); **M1** end-to-end pilot; **no production switch before WP17.1** |
| **WP15.2** (Batch 2) | 15 | 57 – 914 | 2 (3 & 4 subreports) | 5 with ≥ 10 rows; 8 with < 10 rows; 1 whole-table (needs host selection); 1 subreport report with 0 rows | Full SC1–SC10 subreport matrix; R4 finding 1 (street names) |
| **WP15.3** (Batch 3) | 19 | 82 – 915 | 4 (1, 4, 4, 4 subreports) | 2 with ≥ 10 rows (1 large: 42k rows); 17 with < 10 rows | Completes all 44 Phase 1 reports → **M3** (with WP17 & owner sign-offs) |

### 1.2 Non-Negotiable Confidentiality Rules (`CLAUDE.md` §1.1, RK12)

WP15 works directly with all 44 proprietary host reports and the 3 host applications. To prevent any leak into tracked files:

1. **Anonymization index in `local/`:** Before starting WP15.1, create `local/wp15/index.md` (git-ignored) mapping each real report name to a stable anonymous ID matching `local/wp15/batches.md` order:
   - Batch 1: `B1-01` … `B1-10`
   - Batch 2: `B2-01` … `B2-15`
   - Batch 3: `B3-01` … `B3-19`
   - Hosts: `Host A`, `Host B`, `Host C` (matching `doc/checks/K12_hosts.md`).
2. **Strict boundary:**
   - **Strictly inside `local/wp15/` and `local/synth/` (git-ignored):** `.rpt` files, `.report.xml`, `.conversion.json`, `.profile.json`, `export-data` snapshots, Crystal PDFs, Page Model JSONs, `sr diff` HTML/TSV outputs, host call-site notes, sign-off sheets, and helper scripts.
   - **Tracked files (`doc/checks/WP15_*.md`, `doc/learnings/WP15.md`, `doc/work_log.md`, `tests/`, commit messages, branch names):** use **only** anonymous IDs (`B1-01`, `Host A`, `Table 1`, `Field 1`). Never include report names, table/column names, host project/file names, DSNs, server/database names, printer names, paths to host repos, or customer values.
3. **Mandatory leak check:** Run `.\tools\check-corpus.ps1` after editing any tracked file and before every commit. Add any newly encountered proprietary identifiers to `local/denylist.txt`.

### 1.3 Entry Gates & Branching

- **Branching (`CLAUDE.md` §3):** Use one dedicated branch from `main` per substep: `wp15.1`, `wp15.2`, `wp15.3`. Close and (when requested by the owner) commit & merge (`git merge --no-ff`) each substep before branching the next.
- **Pre-flight checks before WP15.1 starts:**
  1. **WP17.1 completed first (OQ3 decision 2026-12-06):** `T-PERF-02` and `T-PERF-04` passed and merged on `main` (`doc/WP17_plan.md`).
  2. **M2 green:** `.\build.ps1 -RequireSql` passes on `main` (WP1–WP14, WP16, WP17.1, WP18, WP26, WP27, WP27.1 all green).
  3. **CrystalBridge up to date:** `tools/SimpleReports.CrystalBridge/bin/Release/net48/CrystalBridge.exe` is built by `build.ps1` (includes WP26.1 redirected subreport SQL, WP26.3 empty-run `suppressIfNoRecords` probe, and WP27.1 `<Subreport border>`).
  4. **M1 packaging ready (OQ2 decision 2026-12-06):** `SR_LOCAL_FEED` is already configured on the dev PC; publish version **`0.1.0`** via `.\build.ps1 -Publish -Version 0.1.0`.

---

## 2. Standard Per-Report Migration Pipeline (All Batches)

Every one of the 44 Phase 1 reports follows this deterministic 8-step pipeline. Do not skip steps or ad-hoc edit `.report.xml` to mask engine bugs.

### Step P1: Host Call-Site Audit (`local/k12/`)
Before extracting or designing data, inspect the host call-site records in `local/k12/` for the report:
- Which host(s) call it (`Host A`, `Host B`, `Host C`) and in which modes (`RenderPdf` / `TryRenderPdf`, `Print`, `Print(printerName)`, `ShowPreview(True|False)`, `RowCount` check)?
- Positional parameters passed (`--param`), runtime selection formulas (`--select`, including `"-"` → `""` clearing built-in selection), and table swaps (`"*+,x,old,new"` → `--replace old=new`).
- Does it use in-memory `SetDataSource(DataTable)` (2 reports in `Host A` per K12 §3)? If yes, parity uses `--data` JSON/CSV snapshots (or a synthetic table matching the `DataTable` schema) rather than live SQL tables alone.
- Record all findings in `local/wp15/index.md`.

### Step P2: Fresh Extraction & Validation
Always **re-extract** from the `.rpt` using the current `CrystalBridge.exe` (do not reuse stale WP13 outputs from before WP26/WP27.1):

```powershell
# Re-extract a single report (or batch list via --list)
tools\SimpleReports.CrystalBridge\bin\Release\net48\CrystalBridge.exe extract `
    <path-to-rpt> --out local\wp15\batch<N>\extract\<id> `
    --server <testCopyServer> --database <testCopyDb>

# Validate the extracted definition (must exit 0 with 0 errors and 0 SR2201)
dotnet run --project src\SimpleReports.Cli -c Release -- validate `
    local\wp15\batch<N>\extract\<id>\<name>.report.xml
```

- Inspect `<name>.conversion.json`:
  - **Untranslated formulas (`SR2201`):** Rewrite into supported SimpleReports formula syntax (verify semantics against Crystal via `CrystalBridge eval-formulas` if any edge case is unclear; never guess).
  - **Sort-key warning (Q38 / RK25):** Note whether non-unique sort keys were flagged (33 of 46 reports). Apply the PQ2 rule (Step P5).
  - **`suppressIfNoRecords` (Q43 / AD46):** Verify whether the empty probe set `<Options suppressIfNoRecords="true"/>`.
  - **Unenforced links (AD41):** Check Crystal's SQL output in the conversion log; confirm no tables were erroneously dropped or retained.
  - **Pictures & Fonts:** Confirm all extracted `.png` files sit next to `<name>.report.xml` and no missing-font warnings (`SR4001`) appear (remember Q35: `"Arial (W1)"` maps to `Microsoft Sans Serif`).

### Step P3: Data Source Selection & Synthetic Profile Authoring
Choose the parity database per `doc/test_plan.md` §5:
- **Use the local test copy** *only* if:
  1. The report has **0 subreports**, AND
  2. It does **not** read staging tables or in-memory `DataTable`s, AND
  3. The test copy holds **≥ 10 rows** under the host's typical selection, AND
  4. `sr dump-layout --coverage` confirms all reachable conditional formulas and selection conjuncts reach both `true > 0` and `false > 0`.
- **Use the synthetic parity database (`sr-synth`)** in **all other cases**:
  1. Ensure every table referenced by the batch exists in the marked synthetic DB (`SimpleReports.Synth = 1` extended property guard). Note: `--reports` discovers `<Table name="...">` from `.report.xml`, so if `local/k12/` shows runtime `--replace old=new` table swaps, also pass `--tables` for the replacement table `new`:
     ```powershell
     dotnet run --project tools\SimpleReports.Synth -c Release -- schema `
         --reports local\wp15\batch<N>\extract [--tables local\wp15\batch<N>\extra_tables.txt]
     ```
  2. Author `local/synth/<name>.profile.json` (or reuse/update an existing WP18 profile if already present):
     - Set a fixed `seed` (e.g. `42`) for determinism (`T-SYN-01`).
     - Declare `sortKeys` on every sorted/grouped table so sort keys are unique (eliminates Q38 tie noise).
     - Use `explicitRows` to hit every conditional formula and selection conjunct branch (`--coverage`), plus bulk `rows` for volume/multi-page pagination.
     - For `datetime` columns backing `Date` fields, keep `dateMode: "midnightAndTime"` (tests both `00:00:00` and non-midnight timestamps).
     - For strings, include `overflowWidth` / long values and umlauts/special characters (SC10) and multi-line `\n` for `canGrow="true"` fields (RK20).
     - For numeric fields, test values that fit and (where relevant) values near/above field width to verify Q42 `#` overflow behavior.
     - **Parent-multiplicity rule (WP18 learning):** When a parent table has multiple rows sharing the same group/link key, place one representative row per distinct link key at the top of `explicitRows` and set `defaultMin: 0, defaultMax: 0` in the link `distribution` so `zero`/`one`/`few`/`many` map cleanly to distinct groups without multiplying child rows.
     - **Subreports (Batch 2 & 3):** Cover every applicable case in **SC1–SC10** (`doc/test_plan.md` §5.1), specifically including **SC5** (an instance longer than 2 full pages, e.g. 80+ child rows) to exercise multi-page continuation (WP27/WP27.1).

### Step P4: Parameter Sets (Minimum 3 per Report)
Every report requires at least **3 parameter sets** (stored as subfolders `typical/`, `empty/`, `edge/` under `local/wp15/batch<N>/parity/<id>/`):
1. **`typical`:** Representative host call (parameters, `--select`, `--replace`) producing realistic multi-record/multi-page output and exercising main conditional branches.
2. **`empty`:** Guaranteed 0-row result (`--select "1 = 2"` or an empty-matching parameter value). Verifies Q43/AD46 (`crystal.empty.json` vs. 0-page `ours.pagemodel.json`, or matching 1-page empty report when `suppressIfNoRecords="false"`). If a report structurally cannot be empty (e.g. static unbound report), document that explicitly in the parity report.
3. **`edge`:** Boundary/stress case — e.g. large volume / multi-page pagination, multi-page subreport (SC5), extreme numeric/date values, long/overflow strings (SC10), alternate host `--replace` table swap, or remaining conditional branches not hit in `typical`.

### Step P5: Parity Execution (`CrystalBridge` + `sr` + `sr diff`)
Use a reusable script `local/wp15/run-parity.ps1` (git-ignored) to avoid manual copy-paste errors. For 138+ runs, build once (`dotnet build -c Release`) and invoke the compiled `sr.exe` (`src\SimpleReports.Cli\bin\Release\net10.0\sr.exe`) and `sr-synth.exe` (`tools\SimpleReports.Synth\bin\Release\net10.0\sr-synth.exe`) directly to avoid repeated `dotnet run` startup overhead. **Critical tooling rules:**

1. **NEVER run `CrystalBridge render` or `sr-synth fill` in parallel:**
   - `CrystalBridge render` prints through the shared Windows `"Microsoft Print to PDF"` spooler; parallel calls can deadlock or corrupt print output.
   - `sr-synth fill` truncates tables in the shared synthetic parity database; always execute `sr-synth fill` → `CrystalBridge render` → `sr dump-layout` **sequentially in lockstep** for each `(report, profile)` before filling the next profile.
2. **NEVER pass `--server` to `CrystalBridge render` for ODBC-DSN reports** (WP18 learning §3.1): passing `--server` overwrites the `.rpt`'s ODBC DSN and breaks `TestConnectivity()`. Pass `--database <db>` only.
3. **Synchronize `--now`:** Capture `$runDate = (Get-Date).ToString('yyyy-MM-dd')` before running `CrystalBridge render` and pass `--now $runDate` to `sr dump-layout` so `Today` and `PrintDate` match exactly.
4. **Host selection clearing (`--select ""`) & PowerShell argument trap:** If the host passes `"-"` to clear the report's built-in selection, pass an empty string to `--select` on both `CrystalBridge render` and `sr dump-layout`. In PowerShell, passing `--select ""` directly to native `.exe` commands can silently drop the empty argument — invoke via `System.Diagnostics.ProcessStartInfo.ArgumentList` in `run-parity.ps1` (or verify in `coverage.json` that built-in selection conjuncts were cleared).
5. **Tied sort keys on test-copy reports (Q38 / PQ2):**
   - If a test-copy report fails Level 2 solely because SQL Server returned tied rows in different order across the two live queries:
     - First check whether ties visibly alter **page headers, group breaks, running totals, or page splits** (like R5).
     - **If YES:** Flag the report in the owner action list for a selective `.rpt` tie-breaker sort-key edit (PQ2). Until the owner updates the `.rpt`, verify engine parity using an `export-data` snapshot (`CrystalBridge export-data` → `CrystalBridge render --data` + `sr dump-layout --data`) or a unique-key synthetic profile.
     - **If NO (harmless adjacent detail swaps only):** Run parity on a unique-key synthetic profile (or `export-data` snapshot), optionally add a deterministic tie-breaker `<Sort>` in `.report.xml` (G5), and note harmless tie swaps for owner sign-off.

Command sequence per `(report, parameterSet)`:

```powershell
# 1. If synthetic: fill database deterministically
dotnet run --project tools\SimpleReports.Synth -c Release -- fill local\synth\<name>.profile.json

# 2. Crystal reference (600 dpi Microsoft Print to PDF; writes crystal.pdf or crystal.empty.json)
$runDate = (Get-Date).ToString('yyyy-MM-dd')
tools\SimpleReports.CrystalBridge\bin\Release\net48\CrystalBridge.exe render `
    <path-to-rpt> --out <runDir>\crystal.pdf --database <parityDb> `
    [--select ...] [--param ...] [--replace ...]

# 3. SimpleReports candidate (Page Model + coverage)
dotnet run --project src\SimpleReports.Cli -c Release -- dump-layout `
    <path-to-report-xml> --out <runDir>\ours.pagemodel.json `
    --server <sqlServer> --database <parityDb> --now $runDate --coverage --format json `
    [--select ...] [--param ...] [--replace ...] > <runDir>\coverage.json

# 4. Batch diff across all parameter sets of the report (or entire batch)
dotnet run --project src\SimpleReports.Cli -c Release -- diff --batch local\wp15\batch<N>\parity\<id>
```

### Step P6: Coverage & Diff Gate
A report passes automated parity **only when ALL of the following hold** across all its parameter sets:
1. `sr validate` exits 0 (0 errors, 0 `SR2201`).
2. **Level 1 (structural):** `PASS` on every parameter set (exact page count and section sequence; 0-page vs `crystal.empty.json` = `PASS`).
3. **Content equality:** `PASS` (0 missing runs, 0 extra glyphs; 100 % exact text/number/date/total equality).
4. **Level 2 (text positions):** `≥ 90 %` of text runs within 2 pt horizontally and 1 line vertically (target 99–100 %; investigate any run outside 2 pt even when ≥ 90 %).
5. **Level 3 (pixels):** Visually inspect diff PNGs in `<runDir>/<name>.diff.html` for lines, boxes, fills, borders, and pictures (which Level 1/2 do not measure, per WP14 finding 2–3).
6. **`--coverage` audit:** Every reachable conditional formula and selection conjunct across `typical` + `empty` + `edge` has both `true > 0` and `false > 0`. Any item stuck at `0` must be inspected and classified as either:
   - *Profile gap* → extend `local/synth/<name>.profile.json` and re-run; or
   - *Structurally unreachable / pre-partitioned* (e.g. subsumed by section suppress, statically suppressed section, negated by `<RecordSelection>`, or subreport link-key conjunct pre-filtered by shared-fetch partitioner — see `doc/learnings/WP18.md` §3.2) → document explicitly in the parity report.

### Step P7: Triage & Fix Protocol (When a Diff Fails)
Classify every failure into one of five buckets before acting:

| Bucket | Example | Required Action |
|---|---|---|
| **A. Test/profile setup** | Missing `--now`, stale `--server` on CrystalBridge, missing `--select`/`--replace`, tied sort keys on test copy | Fix the profile or runner invocation; re-run. |
| **B. Converter gap** | Missing flag, wrong area break, dropped border/format, untranslated formula | Reproduce with a minimal synthetic Crystal `.rpt` if rule is unclear (`CLAUDE.md` §1.3), fix `SimpleReports.CrystalBridge.Extraction`, add unit test in `ConverterTests`, re-extract affected reports. |
| **C. Engine bug (formula / data / layout / PDF)** | Wrong calculation, pagination split mismatch, clipping/overflow difference, line pitch drift (RK22) | **Crystal-case-first (`CLAUDE.md` §1.3):** create minimal synthetic Crystal `.rpt` case, measure via 600 dpi PDF, pin in `tests/conformance/` or `tests/SimpleReports.Core.Tests/Layout/`, fix engine, run `.\build.ps1`, inspect any golden changes (update with `SR_UPDATE_GOLDEN=1` on **one** TFM, verify both, get owner approval), re-run parity. |
| **D. Accepted AD26/RK20 line-break difference** | Growing paragraph breaks a word 1 line earlier/later with identical content | Verify diff report isolates it under `Line breaks`; confirm page count still matches (or raise to owner if RK20 shifts page count and requires fallback). |
| **E. Faulty `.rpt` / data defect** | Broken sort key affecting headers/totals (PQ2), missing/outdated table (WP25) | Document for owner with concrete page/line evidence; do not silently alter proprietary `.rpt` without owner approval. |

### Step P8: Test-System Integration & Sign-Off (Owner Gate — M-04)
Per `doc/test_plan.md` §7 & §7.1:
1. Prepare the report's delivery package in `local/wp15/ready/<id>/` containing `<name>.report.xml` **and every extracted `<name>_Picture*.png` file** (they must stay side-by-side with `<name>.report.xml` when deployed next to `<name>.rpt`).
2. Host helper scenario **T-HOST-03** runs on the host's test system (render, print, preview as the host uses it).
3. Owner executes **M-04** (§7.1: Crystal run vs. SimpleReports run back-to-back with real data on the test system) and records the verdict in `local/wp15/signoff.md` (report name, date, engine version, parity result, sign-off status).
4. If M-04 finds a difference on real data, delete `<name>.report.xml` from the test system, add the real-data pattern as a new synthetic profile case (RK26), fix, and re-verify.
5. **Production deployment:** Only after M-04 passes **and** WP17.1 (`T-PERF-02`, `T-PERF-04`) is complete.

---

## 3. Substep WP15.1 — Batch 1 (10 Least Complex Reports + Host Helpers + M1)

**Branch:** `wp15.1` (from `main`)  
**Reports:** 10 reports (`B1-01` … `B1-10`; complexity 18–50; 0 subreports, 0 pictures, 0 conditional formulas, 0 running totals, ≤ 1 group).  
**Data split:** 3 reports have ≥ 10 rows in the local test copy; 7 reports have < 10 rows and require `sr-synth` profiles (1 of the 7 already has a WP18 profile in `local/synth/` to refresh/verify).

### 3.1 Phase 15.1a — Infrastructure, M1 Pilot & 3 Test-Copy Reports (Decoupled from Synth)
1. **Create tracking & automation in `local/wp15/`:**
   - `local/wp15/index.md` (anonymous ID mapping for all 46 reports + host call-site audit from `local/k12/`).
   - `local/wp15/run-parity.ps1` (standardized runner for `sr-synth fill` → `CrystalBridge render` → `sr dump-layout --coverage` → `sr diff --batch`).
   - `local/wp15/signoff.md` (sign-off tracker for M-04).
2. **Extract & parity-test the 3 test-copy reports first** (`B1-04`, `B1-05`, `B1-10` — the 3 Batch 1 reports with ≥ 10 rows in the test copy):
   - Run Steps P1–P7 on each (typical, empty, edge; `--coverage`).
   - If any of the 3 has unexercised branches or tied-sort-key noise on the test copy, add a `sr-synth` profile for it as well (IMP-6).
3. **Publish local NuGet packages for M1 (OQ2):**
   - `SR_LOCAL_FEED` is configured on the dev PC.
   - Run `.\build.ps1 -Publish -Version 0.1.0` (runs full gate + `tools/check-packages.ps1` `T-HOST-02` + publishes `SimpleReports` `0.1.0` and its 5 dependency packages to `SR_LOCAL_FEED`).
4. **M1 pilot report (OQ2):** **`B1-05`** (from `local/wp15/batches.md`, Batch 1 test-copy report).

### 3.2 Phase 15.1b — Three VB.NET Host Helper Modules (AD34, AD45, Spec §17)
Stage ready-to-drop VB.NET helper modules and call-site patch instructions for all three hosts (`Host A`, `Host B`, `Host C`) in **`local/wp15/hosts/`** (git-ignored) for owner review and integration into the host repositories (OQ1 decision 2026-12-06; do **not** edit the host repositories directly), covering every Crystal call site mapped in `doc/checks/K12_hosts.md`:

- **Per-report file switch (Spec §17):**
  - Given `<path>\<name>.rpt`, check `File.Exists(Path.ChangeExtension(rptPath, ".report.xml"))` (or `<name>.report.xml` next to `.rpt`).
  - If present → route to SimpleReports; if absent → fall through to existing Crystal code untouched.
- **Standard API mapping (must use AD45 & AD34):**
  - `RecordSelection`: map host `"-"` → `""` (clears built-in selection); map `""` / `Nothing` → do not overwrite (keeps report's built-in selection).
  - Positional parameters: iterate `0` to `Math.Min(values.Length, report.Parameters.Length) - 1` and call `report.SetParameterFromText(i, text)` (replaces host `Date`/`Integer`/`String` guessing, AD45).
  - Table swap `"*+,x,old,new"`: guard with `If report.HasTable(old) Then report.ReplaceTable(old, new)` (AD45).
  - Test-system DB redirect: `ReportConnection.WithDatabase(testDb)` (H3).
  - Outputs:
    - PDF export: `TryRenderPdf(path)` / `RenderPdf(path)` — handle `PageCount = 0` (`suppressIfNoRecords`, AD46) gracefully without throwing an unhandled error to the user; map `ReportException` to the host's existing message box.
    - Direct print: `Print(printerName)` with duplex forced to simplex (matching Crystal's `PrintToPrinter`).
    - Print dialog (viewer mode 1): `Print()` (AD34).
    - Modal preview: `ShowPreview(allowPrint)` (AD34; hides print button when `False`).
    - Empty check: `RowCount` (H8).
  - **Host-specific requirements (from K12 §3):**
    - **Host A:** Wire the 2 viewer/print forms, PDF-export module, shared load helper, AND `SetData(table)` for the 2 in-memory `DataTable` journal reports (AD34).
    - **Host B:** Wire the 6 viewer/print/export forms, test-system redirect routine, AND the 1 direct export loop outside the forms; verify printing to the virtual Factur-X PDF printer works via `Print(printerName)`.
    - **Host C:** Implement the existing reporting interface (`Export(report, selection, target)`, `DataSources(report)` — replace ODBC DSN startup check with `ReportConnection` connectivity check).
- **Verify M1 & T-HOST-03:**
  - Reference `SimpleReports` `0.1.0` from `SR_LOCAL_FEED` via the host's `nuget.config`.
  - Run **T-HOST-03** in the x86 host: `<name>.report.xml` absent → Crystal; present → SimpleReports; `"-"` → empty selection; `"*+,x,old,new"` → `ReplaceTable`; PDF, print, and preview all verified.
  - **Milestone M1 reached** once the pilot report passes end-to-end in the x86 host + Q14 diff + `--coverage` + empty run.

### 3.3 Phase 15.1c — Remaining 7 Batch 1 Reports (Synthetic Parity)
1. Run `sr-synth schema --reports local\wp15\batch1\extract` to ensure all Batch 1 tables exist in the marked synthetic DB.
2. Refresh/verify the existing WP18 profile (`B1-01`) and author synthetic profiles in `local/synth/` for the remaining 6 reports (`B1-02`, `B1-03`, `B1-06`, `B1-07`, `B1-08`, `B1-09`).
3. Run Steps P1–P7 for all 7 reports (3 parameter sets each = ≥ 21 runs; total Batch 1 ≥ 30 parity runs).
4. Fix any engine or converter findings (Step P7) with Crystal cases + automated tests before closing WP15.1.

### 3.4 WP15.1 Exit Criteria
- All 10 Batch 1 reports pass `sr validate` (0 errors, 0 `SR2201`), Level 1 `PASS`, Content `PASS`, Level 2 `≥ 90 %`, visual Level 3 check, and `--coverage` audit across all ≥ 3 parameter sets.
- All 3 VB.NET host helper modules implemented and **T-HOST-03** verified (at least on the M1 host; all 3 hosts before closing M1/WP15.1).
- **M1** reached and recorded; any engine/converter fixes verified in `.\build.ps1 -RequireSql`.
- Anonymized parity report written to `doc/checks/WP15.1_batch1.md`; `doc/learnings/WP15.md`, `doc/work_log.md`, and `doc/implementation_plan.md` updated; `.\tools\check-corpus.ps1` clean.
- Delivery packages staged in `local/wp15/ready/B1-*/` for owner M-04 sign-off (remember: **no production deployment before WP17.1**).

---

## 4. Substep WP15.2 — Batch 2 (15 Arbitrary Reports, Including 2 Subreport Reports)

**Branch:** `wp15.2` (from `main`, **only on explicit owner request** after WP15.1 parity & fixes are merged; OQ4 decision 2026-12-06)  
**Reports:** 15 reports (`B2-01` … `B2-15`; complexity 57–914; 2 subreport reports with 3 and 4 subreports).  
**Data split:** 5 with ≥ 10 rows in the test copy; 8 with < 10 rows; 1 whole-table report requiring host selection; 1 4-subreport report with 0 rows. (Note: `B2-14`, the 3-subreport report, already has a verified WP18/WP27.1 synthetic profile to refresh and extend.)

### 4.1 Execution Order Within WP15.2
Group the 15 reports in three waves to surface systemic issues early:

1. **Wave 1 — 5 Test-Copy Reports (`B2-01`, `B2-02`, `B2-04`, `B2-05`, `B2-10`):**
   - Extract, validate, check host call sites, run `--coverage` on the test copy.
   - **Mandatory check — WP14 Finding 1 (R4 street names):** `B2-10` (1,985 rows in test copy) corresponds to S3's R4. Inspect the two street-name values directly in the read-only local test copy (`SELECT` with `DATALENGTH` / `UNICODE` / hex) to determine whether Crystal's 5–6 pt right shift comes from leading spaces/characters stripped on read or a Crystal field-formatting rule. Pin the finding with a Crystal case and fix if it is an engine/data-reader bug; record in `doc/checks/WP15.2_batch2.md`.
   - For any report among the 5 where the test copy leaves reachable `--coverage` branches unexercised or has tied sort keys (PQ2), add a `sr-synth` profile (IMP-6).
2. **Wave 2 — 8 Non-Subreport Synthetic Reports (`B2-03`, `B2-06`, `B2-07`, `B2-08`, `B2-09`, `B2-11`, `B2-12`, `B2-13`):**
   - Run `sr-synth schema --reports local\wp15\batch2\extract`.
   - Watch for **growing paragraphs (RK20)** and **line pitch drift (RK22)**: Batch 2 introduces higher-complexity reports (up to complexity 171 without subreports) with conditional formulas, running totals, pictures, and growing text. Measure actual RK20 line-break rates on the first host report with growing paragraphs and record in `doc/checks/WP15.2_batch2.md` and `doc/implementation_plan.md` §6.
   - Note that several Batch 2/3 reports share invoice/letter layouts and table structures — reuse base table/column templates in `local/synth/` to speed up profile authoring while customizing per-report conditional branches.
3. **Wave 3 — 2 Subreport Reports (`B2-14` with 3 subreports; `B2-15` with 4 subreports):**
   - `B2-14` (whole-table without host selection): refresh and re-verify the existing WP18/WP27.1 profile (`typical`, `empty`, `edge` with 80+ child rows for SC5) using the latest `CrystalBridge` extraction and host selection formula.
   - `B2-15` (complexity 914, 4 subreports, 0 rows in test copy): author a full synthetic profile covering all applicable **SC1–SC10** cases (including SC5 > 2 pages, SC7 running totals/groups across instances, SC8 multi-field links if used, SC9 subreport page header/footer if used, SC10 overflow/wrapping) and full `--coverage` audit across main report and all 4 subreports.
   - **Key risk focus (RK24):** Verify borderless subreport spacing (WP27.1), repeated group headers in multi-page subreports (WP26.2), and subreport `suppressIfNoRecords` / empty-instance behavior.

### 4.2 WP15.2 Exit Criteria
- All 15 Batch 2 reports pass `sr validate`, Level 1 `PASS`, Content `PASS`, Level 2 `≥ 90 %`, visual Level 3 check, and `--coverage` audit across all ≥ 3 parameter sets (≥ 45 parity runs).
- WP14 Finding 1 (R4 two street names) resolved and documented.
- SC1–SC10 matrix completed and documented for both subreport reports (`B2-14`, `B2-15`).
- RK20 (growing paragraphs) and RK22 (line pitch) measurements recorded if encountered.
- All engine/converter fixes backed by Crystal cases and passing `.\build.ps1 -RequireSql`.
- Anonymized parity report written to `doc/checks/WP15.2_batch2.md`; `doc/learnings/WP15.md`, `doc/work_log.md`, and `doc/implementation_plan.md` updated; `.\tools\check-corpus.ps1` clean.
- Delivery packages staged in `local/wp15/ready/B2-*/` for owner M-04 sign-off.

---

## 5. Substep WP15.3 — Batch 3 (Remaining 19 Reports, Including 4 Subreport Reports)

**Branch:** `wp15.3` (from `main`, **only on explicit owner request** after WP15.2 is closed and merged; OQ4 decision 2026-12-06)  
**Reports:** 19 reports (`B3-01` … `B3-19`; complexity 82–915; 4 subreport reports: one 1-subreport report and three 4-subreport reports; the 2 WP25 reports moved to Phase 2).  
**Data split:** 2 with ≥ 10 rows in the test copy (including one 42,001-row table); 17 with < 10 rows.

### 5.1 Execution Order Within WP15.3
1. **Wave 1 — 2 Test-Copy Reports (`B3-13` with 12 rows; `B3-16` with 42,001 rows):**
   - **Caution on `B3-16` (42,001 rows, S3's R5):** Always apply the host's runtime `--select` formula from `local/k12/` (never run unbounded against all 42,001 rows on the first try unless testing `edge` volume). Per OQ5 (2026-12-06), if R5's `.rpt` does not yet have a tie-breaker sort key, run automated parity via `export-data` snapshot / unique-key synthetic profile and re-verify live once the owner releases the updated `.rpt`.
   - Add synthetic profiles where test copy has too few rows (`B3-13` has only 12 rows) or leaves `--coverage` branches unexercised.
2. **Wave 2 — 13 Non-Subreport Synthetic Reports (Invoice/Letter Variant Family):**
   - Many of these 13 reports (`B3-01`..`B3-12`, `B3-14`) are closely related layout/copy/cover-letter variants sharing underlying tables.
   - Run `sr-synth schema --reports local\wp15\batch3\extract`.
   - Build a shared base profile per table family in `local/synth/` and specialize per report for distinct conditional formulas, copy watermarks/labels, cover-letter sections, and `suppressIfNoRecords` settings.
   - Verify all 13 pass Level 1, Content, Level 2 ≥ 90 %, Level 3 visual check, and `--coverage`.
3. **Wave 3 — 4 Subreport Reports (`B3-15` with 1 subreport; `B3-17`, `B3-18`, `B3-19` each with 4 subreports, complexity 911–915):**
   - `B3-15` (1 subreport, complexity 148): author synthetic profile covering all applicable SC1–SC10 cases and `--coverage`.
   - `B3-17`, `B3-18`, `B3-19` (4 subreports each, closely related to `B2-15` from Batch 2): adapt and extend `B2-15`'s verified synthetic profile to cover every variant's unique conditional formulas, cover-letter/copy sections, and all applicable SC1–SC10 cases.

### 5.2 WP15.3 Exit Criteria & Path to M3
- All 19 Batch 3 reports (bringing the cumulative total to **44 / 44 Phase 1 host reports**) pass `sr validate`, Level 1 `PASS`, Content `PASS`, Level 2 `≥ 90 %`, visual Level 3 check, and `--coverage` audit across all ≥ 3 parameter sets (≥ 57 runs in Batch 3; ≥ 132 total parity runs across WP15).
- Zero open Severity 1 or Severity 2 defects (`doc/test_plan.md` §8).
- All engine/converter fixes backed by Crystal cases and passing `.\build.ps1 -RequireSql`.
- Anonymized parity report written to `doc/checks/WP15.3_batch3.md` (including a 44-report cumulative summary table).
- `doc/learnings/WP15.md`, `doc/work_log.md`, and `doc/implementation_plan.md` (§4.1 WP15 ✅, §6 risks RK20/RK21/RK22/RK24/RK25/RK26, §7 next steps) updated; `.\tools\check-corpus.ps1` clean.
- Delivery packages staged in `local/wp15/ready/B3-*/` for owner M-04 sign-off.
- **Milestone M3** is reached once all 44 Phase 1 reports are signed off by the owner (M-04, `doc/test_plan.md` §7) and WP17 (WP17.1 + WP17.2) is complete.

---

## 6. Risk Controls & Agent Guardrails (Self-Review Checklist)

To prevent the most common failure modes an AI agent faces during a 44-report migration:

1. **Never leak proprietary identifiers (`CLAUDE.md` §1.1):** Always use `B1-01`..`B3-19` and `Host A`/`B`/`C` in tracked docs, tests, and commits. Run `.\tools\check-corpus.ps1` before every commit.
2. **Never run `CrystalBridge render` or `sr-synth fill` in parallel:** Serialize `fill` → `CrystalBridge render` → `sr dump-layout` (shared print spooler + shared synthetic DB truncation).
3. **Never pass `--server` to `CrystalBridge render`** on ODBC-DSN reports; pass `--database` only.
4. **Always pass `--now <YYYY-MM-DD>` to `sr dump-layout`** matching the Crystal run date (20 host reports use `Today`), and use `ProcessStartInfo.ArgumentList` when passing empty `--select ""`.
5. **Always re-extract reports fresh** with the current `CrystalBridge.exe` (do not reuse pre-WP26/WP27.1 `.report.xml` files).
6. **Always check `local/k12/` host call sites** before running a report (catches required `--select`, `--param`, `--replace` — including extra tables for `sr-synth schema --tables` — and Host A's 2 in-memory `SetDataSource` reports).
7. **Never edit `.report.xml` to work around an engine bug, and never guess Crystal semantics (`CLAUDE.md` §1.3):** Reproduce with a minimal synthetic Crystal `.rpt`, pin in tests, fix engine/converter.
8. **Never blindly edit `.rpt` files for tied sort keys (PQ2):** Use unique-key synthetic profiles or `export-data` snapshots for parity; escalate `.rpt` edits to the owner only when ties visibly break headers, group breaks, running totals, or page splits on real data.
9. **Never update golden files with both TFMs at once (`CLAUDE.md` §2):** Set `SR_UPDATE_GOLDEN=1` for one TFM, unset it, run both, inspect visual diffs, and get owner approval.
10. **Never write to the local test copy or any host database (`CLAUDE.md` §1.6):** Only `sr-synth` writes, and only to databases bearing the `SimpleReports.Synth` extended property.
11. **Never deploy a report to production before WP17.1 (`T-PERF-02`, `T-PERF-04`)** and owner M-04 sign-off.

---

## 7. Decisions (Resolved 2026-12-06)

All open questions were decided by the owner on 2026-12-06 and folded into the plan above:

### OQ1. Delivery mode for the three VB.NET host helper modules (WP15.1)
- **(a) Decided:** Stage ready-to-drop VB.NET helper modules and call-site patch instructions in `local/wp15/hosts/` (git-ignored) for owner review and integration into the three host repositories.

### OQ2. M1 packaging & pilot report selection (WP15.1)
- **Decided:** (1) `SR_LOCAL_FEED` is already configured on the dev PC; (2) publish package version **`0.1.0`**; (3) M1 pilot report is **`B1-05`**.

### OQ3. Sequencing of WP15.1 relative to WP17.1
- **(b) Decided:** Complete **WP17.1** (`doc/WP17_plan.md`) first, then start **WP15.1**.

### OQ4. Batch gating (RK9)
- **Decided:** **Start Batch 2 (and Batch 3) on explicit owner request, not automatically** after the previous batch finishes.

### OQ5. Status of R5 tie-breaker `.rpt` edit (PQ2, `implementation_plan.md` §7 item 6)
- **(a) Decided:** If R5's `.rpt` has not been updated yet, run R5's automated parity via `export-data` snapshot / unique-key synthetic profile during Batch 3, and re-verify live against the test copy once the owner releases the updated `.rpt`.
