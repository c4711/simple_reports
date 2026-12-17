# SimpleReports – WP22 Hardening Plan (Iterative Subpackages)

Status: **v1.5 (Complete — `WP22.1`–`WP22.5` Done)** (2026-12-17) · Parent plan: [implementation_plan.md](implementation_plan.md) §5 (**WP22**) · Test spec: [test_plan.md](test_plan.md) §4.9–§4.10 (`T-PERF-01`…`05`, `T-SEC-04`) · Report: [checks/WP22_hardening.md](checks/WP22_hardening.md)

This plan splits **WP22 (Hardening: fuzzing, performance work, error-message review)** into **five small, iterative subpackages (`WP22.1`–`WP22.5`)** so that:
1. Learnings from each subpackage directly improve the next (e.g. crash patterns from Wave 1 enrich fuzzer mutators before Wave 2, and performance optimizations in `WP22.3` are stress-tested by Wave 2 in `WP22.4`).
2. If any subpackage or fuzz target fails and must be repeated, **only that small slice** is re-run instead of restarting a monolithic 24-hour run.

---

## 1. Subpackage Overview & Iterative Loop

| Subpackage | Focus | Wall-Clock / Effort | Feeds Into | Repeat Unit |
|---|---|---|---|---|
| **WP22.1** ✅ | Diagnostic & error-message audit (`SR1xxx`–`SR6xxx`) — **Done 2026-12-17** ([report](checks/WP22_hardening.md)) | ~0.5–1 day | Tightens validation guards before fuzzing | Single diagnostic family |
| **WP22.2** ✅ | **Fuzz Wave 1** – short per-target soaks (5 min × 6 targets = 30 CPU-min) + mutator enrichment — **Done 2026-12-17** ([report](checks/WP22_hardening.md)) | ~0.5–1 day (5 min parallel) | Fixes early crashes & upgrades mutators for Wave 2 | 1 target (5–10 min) |
| **WP22.3** ✅ | Performance & memory profiling (`T-PERF-01`…`05` + PDF/A-3b hot-path optimizations) — **Done 2026-12-17** ([report](checks/WP22_hardening.md)) | ~0.5–1 day | Optimized code gets stress-tested in Wave 2 | Single benchmark |
| **WP22.4** ✅ | **Fuzz Wave 2** – sharded 3 CPU-hour soak (6 × 30 min, **1.39B iterations, 0 crashes**) — **Done 2026-12-17** ([report](checks/WP22_hardening.md)) | ~30 min parallel | Final crash-free verification of all hardened code | 1 target (30 min shard) |
| **WP22.5** ✅ | Hardening gate (`build.ps1 -Full -Pack -RequireSql -RequireEInvoice`) & closeout — **Done 2026-12-17** ([report](checks/WP22_hardening.md)) | ~0.25 day | Unlocks **WP23** (public release) | Full gate (~15 min) |

```mermaid
flowchart LR
    W1["WP22.1 Error-Message Audit"] --> W2["WP22.2 Fuzz Wave 1 (6 × 5–10 min)"]
    W2 -->|"fix crashes + enrich mutators"| W3["WP22.3 Perf & Memory Pass"]
    W3 -->|"stress-test optimizations"| W4["WP22.4 Fuzz Wave 2 (6 × 30 min shards)"]
    W4 -->|"re-run only failing shard"| W5["WP22.5 Full Gate & Closeout"]
```

---

## 2. Fuzz Targets (`tests/SimpleReports.Fuzz`, `T-SEC-04`)

As of 2026-12-17, `SimpleReports.Fuzz` covers **6 targets** (1 s each in normal `build.ps1`, 100 s each in `build.ps1 -Full`, configurable via `SR_FUZZ_SECONDS` and `SR_FUZZ_SEED`):

| # | Target | Attack Surface | Expected Error Contract |
|---|---|---|---|
| 1 | `FormulaFuzzer` | Formula lexer, parser, binder/compiler, evaluator | Diagnostics (`SR2xxx`) only; no unhandled exceptions |
| 2 | `XmlFuzzer` | `ReportReader.Load` (strict + partial), `ReportValidator` | Diagnostics (`SR1xxx`) only; DTDs & oversized inputs rejected |
| 3 | `PageModelJsonFuzzer` | `PageModelJsonReader.Read` (`Json.Parse` on `net10.0` & `netstandard2.0`) | `ReportException` (`SR5010`–`SR5012`) only |
| 4 | `ParameterTextFuzzer` | `SetParameterFromText` / `ParameterText.TryParse` (AD45, all 7 types × 4 cultures) | `ReportException` (`SR1105`) only |
| 5 | `FacturXFuzzer` | `PdfOptions.ForFacturX`, `FacturXInspector`, `PdfOptionsValidator`, `PdfRenderer` (WP28) | `ReportException` (`SR5050`–`SR5055`) only |
| 6 | `ZugFerdFuzzer` | `ZugFerdValidator.Validate`, `ZugFerdWriter.TryWriteXml` / `TryToPdfOptions` (WP29) | `SR6xxx` diagnostics only; no decimal overflow or XML char crash |

---

## 3. Subpackage Details

### WP22.1 – Diagnostic & Error-Message Audit
- **Scope:** Review every code in `src/SimpleReports.Core/Diagnostics/DiagnosticCodes.cs` (`SR1xxx`–`SR6xxx`) and `doc/reference.md`.
- **Checklist:**
  1. Every code in `DiagnosticCodes` is actually emitted somewhere (or explicitly documented as reserved) and has a clear, actionable English description in `Descriptions`.
  2. No diagnostic message exposes raw .NET stack traces, internal class names, or host/corpus terms (`RK12`).
  3. File/line/column locations (`SourceLocation`) are populated wherever a source file exists (`T-DEF-05`, `SR5011`).
  4. Regenerate `doc/reference.md` if any descriptions improve.
- **Exit:** `.\build.ps1` green, `ReferenceTests` green.

### WP22.2 – Fuzz Wave 1 (Short Iterative Soaks + Mutator Enrichment)
- **Why short first:** Most unhandled exceptions surface within the first 5–10 minutes. Running short per-target passes lets us fix crashes, pin regression unit tests, and add newly discovered edge-case patterns to the fuzzer mutators *before* investing hours in Wave 2.
- **Commands (run target by target; 10 min per target = `SR_FUZZ_SECONDS=3600` since `TargetBudget` divides by 6):**
  ```powershell
  $env:SR_FUZZ_SECONDS = "3600"   # 600 s (10 min) per target
  $env:SR_FUZZ_SEED    = "0x2201"
  dotnet test tests\SimpleReports.Fuzz -c Release --nologo --filter "FullyQualifiedName~FormulaFuzzerExtended"
  dotnet test tests\SimpleReports.Fuzz -c Release --nologo --filter "FullyQualifiedName~XmlReaderFuzzerExtended"
  dotnet test tests\SimpleReports.Fuzz -c Release --nologo --filter "FullyQualifiedName~PageModelJsonFuzzerExtended"
  dotnet test tests\SimpleReports.Fuzz -c Release --nologo --filter "FullyQualifiedName~ParameterTextFuzzerExtended"
  dotnet test tests\SimpleReports.Fuzz -c Release --nologo --filter "FullyQualifiedName~FacturXFuzzerExtended"
  dotnet test tests\SimpleReports.Fuzz -c Release --nologo --filter "FullyQualifiedName~ZugFerdFuzzerExtended"
  ```
- **Per-target loop:** If a target crashes, inspect `TestResults/fuzz/crash_*.txt`, fix the root cause, add a pinned unit test, add a related mutation/seed to the fuzzer, and re-run **only that target** until clean.
- **Exit:** All 6 targets complete 10 min each with 0 crashes; all fixes pinned in unit tests; `.\build.ps1` green.

### WP22.3 – Performance & Memory Profiling Pass
- **Scope:** Run `SimpleReports.Benchmarks --bench` (`[MemoryDiagnoser]`) and `--check all --baseline tests/perf/baseline.json` on both `net48` x86 and `net10.0` x64, and inspect allocation hotspots (including PDF/A-3b and ZUGFeRD paths).
- **Rules:**
  - Any optimization must preserve 100 % byte-identical Page Model JSON and golden PDFs (`tests/det/samples.sha256` unchanged).
  - Never introduce static mutable caches (`ArchitectureTests.NoStaticMutableState`).
  - Update `tests/perf/baseline.json` (`SR_UPDATE_PERF_BASELINE=1`) only for verified, reproducible improvements.
- **Exit:** All `T-PERF-01`…`05` pass with healthy headroom on both `net48` x86 and `net10.0` x64; `.\build.ps1` green.

### WP22.4 – Fuzz Wave 2 (Sharded 3 CPU-Hour Soak)
- **Goal:** Achieve **3 CPU-hours** of crash-free fuzzing across all 6 hardened targets (**0.5 CPU-hours / 30 min per target**, owner decision 2026-12-17) using a fresh seed (`SR_FUZZ_SEED=0x2202`), running **6 independent per-target shards** (in parallel across 6 CPU cores in **~30 wall-clock minutes**, or sequentially in 3 hours).
- **Command per shard (`SR_FUZZ_SECONDS=10800` → 1,800 s = 30 min for the filtered target):**
  ```powershell
  $env:SR_FUZZ_SECONDS = "10800"  # 30 min per filtered target; 6 targets = 3 CPU-hours total
  $env:SR_FUZZ_SEED    = "0x2202"
  dotnet test tests\SimpleReports.Fuzz -c Release --no-build --nologo --filter "FullyQualifiedName~<Target>Extended"
  ```
- **Repeatability:** If one shard finds a crash, fix it, pin the regression test, and re-run **only that single 30-minute shard** (with a new seed, e.g. `0x2203`) — the other 5 shards do not need to be repeated unless shared code changed.
- **Exit:** All 6 shards (3 CPU-hours total) complete with 0 crashes.

### WP22.5 – Hardening Gate & Closeout
- Run `.\build.ps1 -Full -Pack -RequireSql -RequireEInvoice`.
- Write `doc/checks/WP22_hardening.md` (audit summary, Wave 1 & Wave 2 iteration counts, seeds, crash/fix table, `T-PERF` numbers).
- Update `doc/work_log.md`, `doc/implementation_plan.md` (mark WP22 ✅, next step **WP23** public release), and merge `wp22` into `main` (`git merge --no-ff`).
