# WP17 Execution Plan: Performance, Memory and Fuzzing (WP17.1 & WP17.2)

**Target work package:** WP17 (`doc/implementation_plan.md` §4.1: WP17.1 & WP17.2)  
**Primary references:** `doc/implementation_plan.md` §4.1 & §6 (RK15, RK16), `doc/test_plan.md` §3, §4.9 (`T-PERF-01`…`05`), §4.10 (`T-SEC-04`), §7 (item 5), §8, `doc/checks/K11_rowcounts.md`, `doc/checks/K13_evaluator.md`, `doc/work_log.md` (PQ4)  
**Repository rules:** Read and follow `CLAUDE.md` in full before making any edits.  
**Learnings log:** Document all performance/memory profiling findings, optimization trade-offs, and fuzzer bug discoveries in `doc/learnings/WP17.md` (strictly anonymized per `CLAUDE.md` §1.1).

---

## 1. Scope, Thresholds & Branching

### 1.1 Substep Split

| Substep | Scope | Gate / Timing | Tests | Effort |
|---|---|---|---|---|
| **WP17.1** (Before production) | `tests/SimpleReports.Benchmarks` with the **1,000-page report** (`T-PERF-02`) and the **x86 `net48` peak memory test** (`T-PERF-04`), run and recorded **before the first production switch**; optimize if any threshold is missed | Must pass before any host report goes to production (`test_plan.md` §7 item 5) | `T-PERF-02`, `T-PERF-04` | 1–2 d |
| **WP17.2** (Rest) | Remaining benchmarks (`T-PERF-01`, `T-PERF-03`, `T-PERF-05`), `build.ps1 -Full` baseline regression check (> 20 %), and **XML reader & formula parser fuzzer** (`tests/SimpleReports.Fuzz`, PQ4: 5 s in `build.ps1`, 10 min in `-Full`, configurable to 24 h for WP22) | Runs alongside WP15; required for **M3** / Phase 1 exit (`test_plan.md` §8) | `T-PERF-01`, `T-PERF-03`, `T-PERF-05`, `T-SEC-04` | 2–3 d |

### 1.2 Normative Thresholds (`doc/test_plan.md` §4.9 & §4.10)

| ID | Workload | Runtime / Architecture | Pass Threshold |
|---|---|---|---|
| **T-PERF-01** | Typical report, ≤ 50 pages, CLI cold start (`sr.exe`, C7) | `net10.0` (compiled `sr.exe`, fresh process) | **< 1 s** |
| **T-PERF-02** | 1,000-page report (full pipeline: data → layout → Page Model → PDF incl. AD23 post-save) | `net48` x86 **and** `net10.0` x64 | **< 10 s** |
| **T-PERF-03** | Formula evaluation: 100,000 rows × 30 host-shaped formulas (K13: 0.32 s / 0.15 s) | `net48` x86 **and** `net10.0` x64 | **< 2 s** |
| **T-PERF-04** | Peak memory: synthetic report shaped like the largest host report (23k rows × 30 columns, joins, subreport) | **x86 `net48`** fresh process (`IntPtr.Size == 4`) | **< 400 MB** (`PeakWorkingSet64`, K11 estimate 126 MB) |
| **T-PERF-05** | Row limit hit at 500,000 rows (`DataRequest.DefaultRowLimit` / `SR3010`) | **x86 `net48`** fresh process (`IntPtr.Size == 4`) | Fails with `SR3010` in **< 5 s**, peak memory **< 1 GB** |
| **Regression** | Tracking across releases (`test_plan.md` §4.9) | `build.ps1 -Full` | **≤ 20 %** regression vs. committed `tests/perf/baseline.json` |
| **T-SEC-04** | Random & mutation fuzzing of XML reader (`ReportReader`) and formula parser/compiler/evaluator | `build.ps1` (5 s), `build.ps1 -Full` (10 min), WP22 (24 h) | **0** unhandled exceptions, **0** crashes / `StackOverflowException` |

### 1.3 Prerequisites & Branching

1. **Branching (`CLAUDE.md` §3):** One branch per substep from `main`: `wp17.1` (closed & merged before first production switch), then `wp17.2`. Do not commit or push unless the owner asks.
2. **Confidentiality (`CLAUDE.md` §1.1):** All benchmark reports, synthetic schemas, and fuzz seeds must be **100 % synthetic** (generic names like `PerfInvoice`, `Orders`, `Items`, `Col01`…`Col30`). Never copy any host report XML, table name, or formula into `tests/SimpleReports.Benchmarks` or `tests/SimpleReports.Fuzz`.
3. **Packaging & Architecture Boundaries (`CLAUDE.md` §1.5):**
   - `tests/SimpleReports.Benchmarks` and `tests/SimpleReports.Fuzz` must inherit `<IsPackable>false</IsPackable>` from `Directory.Build.props`.
   - Any new NuGet package (e.g. `BenchmarkDotNet`) must be MIT-licensed, pinned in `Directory.Packages.props` under `Label="Tests"`, and referenced **only** by `tests/` (never by `src/`).
   - Never upgrade `PDFsharp` (pinned at **6.2.4**, AD23).
4. **Determinism Guard (`CLAUDE.md` §1.4):** If an optimization touches `src/SimpleReports.Core` or `src/SimpleReports.Pdf`, never introduce `Parallel.ForEach`, unordered `Dictionary`/`HashSet` iteration, or banned APIs (`src/BannedSymbols.txt`) into output paths. `T-DET-01`…`04` and `tests/det/samples.sha256` must remain **byte-identical**.

---

## 2. Substep WP17.1 — Before Production (`T-PERF-02`, `T-PERF-04`)

### 2.1 Deliverables
1. **Project `tests/SimpleReports.Benchmarks/SimpleReports.Benchmarks.csproj`** (added to `SimpleReports.sln`):
   - `OutputType`: `Exe`, `IsPackable`: `false`.
   - Multi-targets **`net48`** (with `<PlatformTarget>x86</PlatformTarget>` on `net48` so the host's exact 32-bit runtime is always measured!) and **`net10.0`** (x64).
   - Uses repo fonts (`fonts/Liberation*.ttf`) — zero dependency on installed Windows fonts or SQL Server Express.
   - Supports two CLI modes:
     - `--check [T-PERF-02|T-PERF-04|all]`: runs each selected workload in an isolated child process (or in-process for timing after 1 warmup), prints structured JSON/table results (elapsed ms, `PeakWorkingSet64`, `PeakPagedMemorySize64`, page count, `IntPtr.Size`), and exits non-zero if any threshold is exceeded.
     - `--bench [filter]`: runs `BenchmarkDotNet` (MIT, pinned in `Directory.Packages.props` under `Label="Tests"`, never shipped) for detailed allocation/hotspot profiling (`[MemoryDiagnoser]`).
2. **xUnit Gate `tests/SimpleReports.Benchmarks.Tests` (or integrated into `build.ps1 -Full`):**
   - Wire `SimpleReports.Benchmarks --check` into `build.ps1 -Full` for **both** `net48` (x86) and `net10.0` (x64), so `.\build.ps1 -Full` automatically executes and enforces `T-PERF-02` and `T-PERF-04` (and later `T-PERF-01/03/05` in WP17.2).
   - *(Why invoke the `net48` x86 exe directly from `build.ps1 -Full` rather than relying on `dotnet test`? Because `dotnet test` on 64-bit Windows runs `AnyCPU` `net48` test assemblies as **x64** by default, which would silently invalidate `T-PERF-04` and `T-PERF-05`!)*
3. **Check report `doc/checks/WP17.1_perf.md`:** Recorded measurements on `net48` x86 and `net10.0` x64 (plus any optimizations applied and before/after numbers).

### 2.2 Detailed Workload Specifications (WP17.1)

#### Workload 1: `T-PERF-02` — 1,000-Page Report (< 10 s)
- **Synthetic report definition:** Realistic banded invoice/ledger report (A4, `Liberation Sans`, page header with `PageNofM`, 1 group with group header & subtotal footer, detail band with 6–8 columns including formatted numbers, dates, and strings, report footer with grand totals).
- **Row count:** Calibrated so layout produces **≥ 1,000 pages** (e.g. ~40,000–50,000 detail rows at ~45 rows/page; assert `result.PageCount >= 1000`).
- **Full end-to-end scope:** Measure `ReportProcessor.Process(...)` (data phase + band processing + layout → `PageModel`) **plus** `PdfRenderer.Render(...)` writing the full 1,000-page PDF to a `MemoryStream` / temp file (including PDFsharp subsetting and the AD23 post-save determinism layer).
- **Measurement:** Run 1 warmup (small 10-page report to JIT/load fonts) followed by the 1,000-page run on **both** `net48` (x86, asserting `IntPtr.Size == 4`) and `net10.0` (x64). Both must complete in **< 10 s**.
- **Breakdown logging:** Record phase timings separately (`Data`, `Layout`, `PdfRender`, `Total`) so if the threshold is missed, the bottleneck is immediately obvious.

#### Workload 2: `T-PERF-04` — Peak Memory in x86 `net48` (< 400 MB)
- **Synthetic report shape (`test_plan.md` §4.9, K11):**
  - Main report: **23,000 rows × 30 columns** (mix of `int`, `decimal`/`double`, `DateTime`, and realistic 20–60 char strings), **joined** with a lookup table (e.g. 500 rows) via `TableDataProvider` (`SimpleReports.Data.InMemory`), plus a **linked subreport** (e.g. 2,000 child rows across parent groups) and groups/summaries/formulas.
  - **Harness memory isolation rule:** Generate the synthetic input rows via a lightweight streaming/reusable provider or clean `IDataProvider` (avoid duplicating 23k × 30 objects in an extra list or `DataTable` in the test harness). Run `T-PERF-04` in its **own fresh `net48` x86 child process** (`IntPtr.Size == 4` asserted at startup!) so no heap from earlier benchmarks contaminates the measurement.
- **Measurement:**
  - Execute full render (`ReportProcessor` + `PdfRenderer` to temp file).
  - Read OS-tracked `Process.GetCurrentProcess().PeakWorkingSet64` and `PeakPagedMemorySize64` (never rely solely on post-render `GC.GetTotalMemory(false)`, which misses transient peaks!).
  - Assert **`IntPtr.Size == 4`** and **`PeakWorkingSet64 < 400 MB`** (400 × 1024 × 1024 bytes). Record managed peak (`GC.GetTotalMemory(true)` after load/layout) alongside OS peak for diagnostics.

### 2.3 Optimization Protocol (Only If a Threshold Is Missed)
If `T-PERF-02` ≥ 10 s or `T-PERF-04` ≥ 400 MB:
1. Profile using `--bench` (`BenchmarkDotNet` with `[MemoryDiagnoser]`) and phase timings to identify the exact hotspot (e.g. string allocations in `PdfRenderer` / AD23 post-save pass, `Value[]` allocations, font width lookup, or `PageModel` element overhead).
2. Implement targeted, deterministic optimizations in `src/` (preserving `netstandard2.0` compatibility and zero third-party deps in `Core`).
3. Re-verify `.\build.ps1 -RequireSql` (confirming `T-DET-01`…`04` and all golden hashes are unchanged) and re-run `T-PERF-02` / `T-PERF-04`.
4. Document before/after metrics in `doc/checks/WP17.1_perf.md` and `doc/learnings/WP17.md`.

### 2.4 WP17.1 Exit Criteria
- `T-PERF-02` (< 10 s on both `net48` x86 and `net10.0` x64) and `T-PERF-04` (< 400 MB peak working set on `net48` x86 with `IntPtr.Size == 4`) pass.
- `.\build.ps1 -RequireSql` and `.\build.ps1 -Full` pass cleanly.
- `doc/checks/WP17.1_perf.md` written; `doc/work_log.md`, `doc/implementation_plan.md` (WP17.1 ✅, RK15/RK16 updated), and `doc/learnings/WP17.md` updated.
- Production deployment gate (`test_plan.md` §7 item 5) is now unlocked.

---

## 3. Substep WP17.2 — Remaining Benchmarks, Regression Baseline & Fuzzing (`T-PERF-01/03/05`, `T-SEC-04`)

### 3.1 Deliverables
1. **Remaining benchmarks in `tests/SimpleReports.Benchmarks`:** `T-PERF-01`, `T-PERF-03`, `T-PERF-05`, plus baseline comparison against `tests/perf/baseline.json` (> 20 % regression fails `-Full`).
2. **Fuzzer project `tests/SimpleReports.Fuzz/SimpleReports.Fuzz.csproj`** (added to `SimpleReports.sln`, PQ4):
   - xUnit test project (`IsPackable`: `false`, targeting `net10.0` only so normal `build.ps1` stays at 5 s and `-Full` at 10 min).
   - Runs **5 s** in every normal `.\build.ps1`, **10 min** in `.\build.ps1 -Full` (`[Trait("Category", "Full")]`), and supports `SR_FUZZ_SECONDS=86400` (or a CLI entry point) for WP22's 24-hour hardening run.
3. **`build.ps1` updates:**
   - Ensure `build.ps1` runs the 5 s fuzz test automatically (normal test filter already includes tests without `Category=Full`).
   - Ensure `build.ps1 -Full` runs the 10 min fuzz test **and** `SimpleReports.Benchmarks --check` (both `net48` x86 and `net10.0` x64) with baseline regression checking.
4. **Check report `doc/checks/WP17.2_perf_fuzz.md`:** Full `T-PERF-01`…`05` table, baseline values, fuzzing iteration counts, and any bugs found & fixed.

### 3.2 Detailed Workload Specifications (WP17.2)

#### Workload 3: `T-PERF-01` — CLI Cold Start (< 1 s)
- **Target:** Spawn the **compiled** `src/SimpleReports.Cli/bin/Release/net10.0/sr.exe` directly via `Process.Start` (NEVER `dotnet run`, which adds ~2 s of MSBuild overhead!).
- **Inputs:** A synthetic typical report (~30–50 pages, ~1,500 rows) with `--data <temp.csv>` and `--fonts <repo>/fonts` writing `--out <temp.pdf>`.
- **Measurement:** Spawn fresh `sr.exe` processes, assert exit code 0 and valid non-empty PDF, record first launch + median of 3 fresh processes; assert **< 1 s**.

#### Workload 4: `T-PERF-03` — Formula Evaluation (< 2 s)
- **Target:** Evaluate **100,000 rows × 30 host-shaped formulas** through the real production `SimpleReports.Core` formula compiler & evaluator (using the K13 formula mix: field refs, `If`/`Select`, `ToText`, `Trim`, `Len`, `Left`/`Mid`/`Right`, `Round`, `Abs`, `CStr`, `IsNull`, `in` lists/ranges, date parts, ~5 % nulls, including one ~50-token and one ~160-token formula).
- **Runtimes:** Run on **both** `net48` x86 (`IntPtr.Size == 4`) and `net10.0` x64. Assert **< 2 s** on both (K13 baseline: 0.32 s on `net48` x86, 0.15 s on `net8.0` x64).

#### Workload 5: `T-PERF-05` — Row Limit Hit at 500,000 Rows (< 5 s, < 1 GB in x86)
- **Critical harness design rule:** Do **not** pre-allocate 500,000 rows in a `DataTable` or `RowSource.FromObjects(...)` (which materializes all rows before `ToRowSet` checks `RowLimit`, inflating test memory). Instead, supply a **streaming fake `DbConnection` / `DbDataReader`** to the real `SqlDataProvider` (`SimpleReports.Data.Sql`, which enforces `rows.Count >= request.RowLimit` while streaming) generating rows on the fly up to 500,001+ rows!
- **Optionally also test `HashJoin` row limit:** A small 2-table join (e.g. 1,000 × 600 matching rows) through `TableDataProvider` confirming `HashJoin` also hits `SR3010` cleanly within threshold.
- **Measurement:** Run in a **fresh `net48` x86 child process** (`IntPtr.Size == 4`). Assert:
  1. Throws `ReportException` containing diagnostic **`SR3010`** (row limit exceeded).
  2. Fails in **< 5 s**.
  3. `PeakWorkingSet64` **< 1 GB** (1,024 × 1024 × 1024 bytes).

#### Regression Baseline (`tests/perf/baseline.json`)
- Record the measured `net48` x86 and `net10.0` x64 values for `T-PERF-01`…`05` in `tests/perf/baseline.json`.
- In `build.ps1 -Full`, fail if any metric exceeds `baseline * 1.20` **and** exceeds a small noise floor (e.g. +50 ms / +10 MB so tiny sub-second fluctuations don't cause false flakes), unless `SR_SKIP_PERF_BASELINE=1` is set.
- Support `SR_UPDATE_PERF_BASELINE=1` to refresh `tests/perf/baseline.json` intentionally before a release.

### 3.3 Fuzzer Architecture (`tests/SimpleReports.Fuzz`, `T-SEC-04`)

Build a **deterministic, zero-dependency, structure-aware + mutational fuzzer** using a seeded `SplitMix64` PRNG (never unseeded `Random`, so every failure prints its exact `seed` and offending input for 1-click reproduction):

1. **Target 1 — Formula Lexer, Parser, Compiler & Evaluator:**
   - **Grammar-based generator:** Randomly generates valid and near-valid Crystal-subset expressions (nested `if/then/else`, `select/case`, binary/unary operators, function calls from the real function registry with random arities/types, `in` lists/ranges, string/date/number literals, `{table.field}`, `{?param}`, `{@formula}`, comments `//`).
   - **Mutation fuzzer:** Takes seed formulas from `tests/conformance/*.cases.json` and `samples/features/*.report.xml` and applies byte/char/token mutations (truncation, insertion, encoding edge cases, NUL bytes, unpaired quotes/parens, extreme numeric literals `1e999`, deep nesting up to 500+ levels).
   - **Explicit adversarial cases (run every time):** Deeply nested parens `(((...)))`, chained `not not ...`, chained `if ... then if ...`, huge string literals, malformed dates/numbers.
   - **Invariant:** Calling lexer → parser → compiler → evaluator (with a small synthetic row context) may return diagnostics or throw `ReportException` ONLY. Any other exception (`NullReferenceException`, `IndexOutOfRangeException`, `ArgumentException`, `InvalidOperationException`, `OverflowException`, `FormatException`, etc.) fails the test immediately with the exact seed and input written to `TestResults/fuzz/crash_<seed>.txt`.
2. **Target 2 — XML Reader & XSD Validator (`ReportReader`):**
   - **Structure-aware XML generator:** Generates `<Report>` documents with random valid/invalid combinations of sections, groups, elements, attributes, missing/duplicate IDs, bad numbers/dimensions/colors, invalid subreport links, and cyclic/nested subreports.
   - **Mutation fuzzer:** Mutates the committed `samples/features/*.report.xml` and `AllFeatures.report.xml` (truncation, random attribute deletion/corruption, malformed UTF-8/XML entities, deep XML nesting, oversized attributes).
   - **Invariant:** `ReportReader.Read(...)` may return a `ReportDefinition` or diagnostics / `ReportException` ONLY (never unhandled CLR exceptions, never hang/OOM on bounded inputs).
3. **Time budgets & Crash Reproducibility:**
   - **Normal `build.ps1`:** `FuzzSmokeTests` (no `Category=Full` trait) — 2.5 s formula fuzzing + 2.5 s XML fuzzing (**5 s total**). Uses a deterministic seed (logged on failure).
   - **`build.ps1 -Full`:** `FuzzExtendedTests` (`[Trait("Category", "Full")]`) — 5 min formula fuzzing + 5 min XML fuzzing (**10 min total**), overridable via `SR_FUZZ_SECONDS` for WP22's 24-hour run.
   - **Bug-fix loop:** Every unhandled exception or `StackOverflowException` found during WP17.2 is fixed in `src/SimpleReports.Core` (e.g. adding missing parser recursion depth guard or null check) and pinned as a permanent regression unit test in `tests/SimpleReports.Core.Tests`!

### 3.4 WP17.2 Exit Criteria
- All 5 performance/memory tests (`T-PERF-01`…`05`) pass on their required runtimes (`net48` x86 and/or `net10.0` x64) and `tests/perf/baseline.json` is committed.
- `tests/SimpleReports.Fuzz` passes both its **5 s** run in `.\build.ps1` and its **10 min** run in `.\build.ps1 -Full` with **0** unhandled exceptions or crashes; every bug discovered by fuzzing is fixed and pinned in unit tests.
- `.\build.ps1 -RequireSql` and `.\build.ps1 -Full` pass completely.
- `doc/checks/WP17.2_perf_fuzz.md` written; `doc/learnings/WP17.md`, `doc/work_log.md`, `doc/implementation_plan.md` (WP17 ✅, RK16 updated), and `doc/test_plan.md` (§4.9–§4.10 "as built" notes) updated; `.\tools\check-corpus.ps1` clean.

---

## 4. Agent Pitfalls & Guardrails (Self-Review Checklist)

1. **Never let `T-PERF-03/04/05` silently run as x64 on `net48`:** Set `<PlatformTarget>x86</PlatformTarget>` for `net48` in `SimpleReports.Benchmarks.csproj`, invoke the compiled `net48` `.exe` directly from `build.ps1 -Full`, and assert `IntPtr.Size == 4` at runtime.
2. **Never measure `T-PERF-01` via `dotnet run`:** Always spawn the compiled `sr.exe` directly; `dotnet run` adds 1.5–3 s of MSBuild overhead.
3. **Never measure `T-PERF-04/05` memory with post-render `GC.GetTotalMemory(false)` alone:** Run each memory benchmark in a **fresh child x86 process** and assert OS `Process.PeakWorkingSet64`.
4. **Never pre-allocate 500,000 rows in `T-PERF-05`'s harness:** `RowSource.FromObjects`/`FromDataReader` materializes all rows upfront; use a streaming fake `DbConnection`/`DbDataReader` into `SqlDataProvider` (plus optional `HashJoin` fan-out test) so only engine memory is measured.
5. **Never benchmark `T-PERF-02` without `PdfRenderer`:** Include both `ReportProcessor` and `PdfRenderer` (with AD23 post-save) in the 1,000-page timing.
6. **Guard against uncatchable `StackOverflowException` in `SimpleReports.Fuzz`:** Write the current seed (or use a deterministic seed) and log/flush before deep-nesting tests so any stack overflow is immediately reproducible; add explicit recursion-depth limits in the parser/reader if missing.
7. **Keep `build.ps1` fast:** Normal `build.ps1` adds only 5 s (`FuzzSmokeTests`); heavy benchmarks (`T-PERF-01`…`05`) and the 10 min fuzzer run **only** under `build.ps1 -Full`.
8. **Protect determinism and packaging:** No `Parallel.ForEach` or unordered `Dictionary` iteration in `src/` optimizations; `SimpleReports.Benchmarks` and `SimpleReports.Fuzz` stay `IsPackable=false`; run `.\build.ps1 -Pack` or `.\build.ps1 -RequireSql` to verify `T-DET-*` and `T-HOST-02`.

---

## 5. Decisions (Resolved 2026-12-06)

All open questions were decided by the owner on 2026-12-06 and folded into the plan above:

### OQ1. `BenchmarkDotNet` package in `tests/SimpleReports.Benchmarks` (`test_plan.md` §3)
- **(a) Decided:** Add `BenchmarkDotNet` (MIT, pinned in `Directory.Packages.props` under `Label="Tests"`, never shipped) for `--bench` profiling, alongside a deterministic `--check` mode invoked by `build.ps1 -Full` to enforce `T-PERF-01`…`05` thresholds and the 20 % regression gate.

### OQ2. Performance regression baseline file (`test_plan.md` §4.9)
- **(a) Decided:** Commit `tests/perf/baseline.json` (updated explicitly via `SR_UPDATE_PERF_BASELINE=1` at releases), enforce `≤ 1.20 × baseline` (plus a small noise floor of 50 ms / 10 MB) in `build.ps1 -Full`, and allow `SR_SKIP_PERF_BASELINE=1` on other hardware.

### OQ3. Target framework for `tests/SimpleReports.Fuzz` (`T-SEC-04`, PQ4)
- **(a) Decided:** Target `net10.0` only for `tests/SimpleReports.Fuzz` (same `netstandard2.0` parser/reader IL; keeps normal `build.ps1` at exactly 5 s and `-Full` at 10 min).
