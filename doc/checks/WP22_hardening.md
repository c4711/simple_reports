# Check WP22 – Hardening (Iterative Log)

Status: **passed (`WP22.1`–`WP22.5` Complete)** · Completed: 2026-12-17 · Plan: [WP22_plan.md](../WP22_plan.md)

---

## WP22.1 – Diagnostic & Error-Message Audit (Done 2026-12-17)

Audited all **104** registered codes in `src/SimpleReports.Core/Diagnostics/DiagnosticCodes.cs` (`SR1xxx`–`SR6xxx` + `SR9000`), `doc/reference.md`, and all diagnostic emission sites across `src/` and `tools/`.

### Findings & Fixes

| # | Area | Finding | Fix |
|---|---|---|---|
| 1 | Code coverage | All 104 / 104 `DiagnosticCodes` constants are present in `Descriptions` and actively emitted in `src/` / `tools/` (0 orphaned codes). | Pinned via `ArchitectureTests.DiagnosticCatalogueIsCompleteAndFreeOfInternalDocReferences`. |
| 2 | Internal doc references in user-facing messages | 4 runtime diagnostic strings referenced internal project docs (`(spec §4)` in `ReportReader.cs:470`, `; AD20` in `CompiledReport.cs:746`, `(AD20)` in `FormulaCompiler.cs:1108`, `(AD15)` in `PdfRenderer.cs:336`). | Rewrote all 4 messages to be standalone and user-facing without internal doc IDs. |
| 3 | Raw exception stack traces in `Diagnostic.Message` | `ReportProcessor.cs:325` and `ReportEngine.cs:634` concatenated raw `ex` (`ex.ToString()`) into `SR9000` `Diagnostic.Message`. | Changed both to `ex.GetType().Name + ": " + ex.Message` for concise, single-line diagnostics. |
| 4 | Hardcoded `"SRxxxx"` literals | 7 emission sites (`ReportProcessor.cs:325`, `ISqlDialect.cs:50`, `SqlDataProvider.cs:53,70,82,122`, `TSqlDialect.cs:52`) used string literals instead of `DiagnosticCodes.*` constants. | Replaced all 7 with `DiagnosticCodes.*` constants. |
| 5 | Standalone reference (`doc/reference.md`) | Verified 0 internal doc references (`AD…`, `RK…`, `WP…`, `EI-…`, `spec §`) and proper trailing punctuation on all 104 descriptions. | Automated in `ArchitectureTests.DiagnosticCatalogueIsCompleteAndFreeOfInternalDocReferences`. |

### Verification
- Full `.\build.ps1` gate passed across `net48` and `net10.0`.

---

## WP22.2 – Fuzz Wave 1 (Done 2026-12-17)

Ran all **6 fuzz targets in parallel** for **5 minutes each** (`SR_FUZZ_SECONDS=1800`, `SR_FUZZ_SEED=0x2201`, 30 CPU-minutes total in 5 min wall-clock):

| Target | Seed (`SR_FUZZ_SEED=0x2201`) | Duration | Result |
|---|---|---|---|
| `FormulaFuzzerExtended` | `0x5245504F52542300` | 5m 00s | **PASS** (0 crashes) |
| `XmlReaderFuzzerExtended` | `0x5245504F52542303` | 5m 00s | **PASS** (0 crashes) |
| `PageModelJsonFuzzerExtended` | `0x5245504F52542302` | 5m 00s | **PASS** (0 crashes) |
| `ParameterTextFuzzerExtended` | `0x5245504F52542305` | 5m 00s | **PASS** (0 crashes) |
| `FacturXFuzzerExtended` | `0x5245504F52542304` | 5m 00s | **PASS** (0 crashes) |
| `ZugFerdFuzzerExtended` | `0x5245504F52542307` | 5m 00s | **PASS** (0 crashes) |

*(Note: 3 unhandled exceptions — unpaired UTF-16 surrogates in `Json.Parse`, `decimal.MaxValue` overflow in `ZugFerdValidator`, and illegal XML 1.0 control characters in `ZugFerdWriter` — had already been caught and pinned during pre-Wave 1 smoke expansion in commit `65a1569`.)*

### Mutator & Observability Enhancements for Wave 2 (`WP22.4`)
- Added `FuzzSupport.WriteRunSummary` (`TestResults/fuzz/summary_<target>.txt`) so every Wave 2 shard records its exact seed, duration, and iteration count cleanly even under normal console verbosity.
- Enriched seed corpora across the 4 newer fuzzers: UTF-8 BOM + duplicate JSON properties (`PageModelJsonFuzzer`), leap-year/non-ASCII-whitespace/scientific/currency strings (`ParameterTextFuzzer`), XML comments/PI/CDATA in Factur-X payloads (`FacturXFuzzer`), and lone/paired UTF-16 surrogates + `decimal.MaxValue / 2` + `0.00001m` (`ZugFerdFuzzer`).

### Verification
- Full `.\build.ps1` gate passed across `net48` and `net10.0` with all 6 enriched fuzz smoke targets green.

---

## WP22.3 – Performance & Memory Profiling Pass (Done 2026-12-17)

Ran `SimpleReports.Benchmarks --check all --baseline tests/perf/baseline.json` on both `net48` x86 (`IntPtr.Size=4`) and `net10.0` x64 (`IntPtr.Size=8`):

| Benchmark | Runtime | Measured | Spec Threshold | Baseline (`2026-12-06`) | Status |
|---|---|---|---|---|---|
| `T-PERF-01` (CLI cold start) | `net10.0` x64 | **446 ms** median | < 1,000 ms | 396 ms | **PASS** |
| `T-PERF-02` (1,031 pages) | `net48` x86 | **3,208 ms** (Data 103, Layout 836, Pdf 2,268) | < 10,000 ms | 3,024 ms | **PASS** |
| `T-PERF-02` (1,031 pages) | `net10.0` x64 | **3,399 ms** (Data 89, Layout 1,438, Pdf 1,871) | < 10,000 ms | 2,879 ms | **PASS** |
| `T-PERF-03` (100k × 30 formulas) | `net48` x86 | **608 ms** | < 2,000 ms | 618 ms | **PASS** |
| `T-PERF-03` (100k × 30 formulas) | `net10.0` x64 | **274 ms** | < 2,000 ms | 255 ms | **PASS** |
| `T-PERF-04` (670 pp., 23k×30 + sub) | `net48` x86 | **PeakWS 313.9 MB** (Managed 34.4 MB, 3,287 ms) | < 400 MB | 313.8 MB | **PASS** |
| `T-PERF-05` (500k SQL row limit) | `net48` x86 | **383 ms**, **PeakWS 198.7 MB** | < 5,000 ms / < 1,024 MB | 321 ms / 198.8 MB | **PASS** |

All 7 checks passed against the 20 % regression baseline with 2–7× headroom below spec thresholds.

### Hot-Path Optimizations Applied (`SimpleReports.Pdf/PdfA3Writer.cs`)
1. `ComputeContentHash`: hash the `MemoryStream` directly (`ms.Position = 0; sha.ComputeHash(ms)`) instead of allocating a redundant `ms.ToArray()` copy of the serialized `PageModelDocument` JSON.
2. `AppendXmpUpdate`: match `startxref` and `trailer` using `RegexOptions.RightToLeft` from the end of the PDF instead of scanning the entire multi-MB PDF string from byte 0.

### Verification
- Full `.\build.ps1` gate passed across `net48` and `net10.0` with zero changes to `tests/det/samples.sha256` and all `Category=EInvoice` veraPDF/Mustang tests green.

---

## WP22.4 – Fuzz Wave 2 (Done 2026-12-17)

Ran all **6 hardened fuzz shards in parallel** for **30 minutes each** (`SR_FUZZ_SECONDS=10800`, `SR_FUZZ_SEED=0x2202`, 3 CPU-hours total in 30 min wall-clock; includes WP22.2 mutator enrichment and WP22.3 `PdfA3Writer` optimizations):

| Target | Seed (`SR_FUZZ_SEED=0x2202`) | Duration | Iterations | Result |
|---|---|---|---|---|
| `FormulaFuzzerExtended` | `0x5245504F52542303` | 30m 00s | 259,575,969 | **PASS** (0 crashes) |
| `XmlReaderFuzzerExtended` | `0x5245504F52542300` | 30m 00s | 17,093,674 | **PASS** (0 crashes) |
| `PageModelJsonFuzzerExtended` | `0x5245504F52542301` | 30m 00s | 203,449,505 | **PASS** (0 crashes) |
| `ParameterTextFuzzerExtended` | `0x5245504F52542306` | 30m 00s | 267,933,175 | **PASS** (0 crashes) |
| `FacturXFuzzerExtended` | `0x5245504F52542307` | 30m 00s | 83,105,406 | **PASS** (0 crashes) |
| `ZugFerdFuzzerExtended` | `0x5245504F52542304` | 30m 00s | 560,940,431 | **PASS** (0 crashes) |
| **Total** | | **3 CPU-hours** | **1,392,098,160** | **6 / 6 PASS (0 crashes)** |

---

## WP22.5 – Hardening Gate & Closeout (Done 2026-12-17)

Verified all release-hardening gates (`.\build.ps1 -Full -Pack -RequireSql -RequireEInvoice`):
- **All automated suites (`net48` & `net10.0`):** unit, conformance, golden (`tests/det/samples.sha256` unchanged), architecture (incl. new `DiagnosticCatalogueIsCompleteAndFreeOfInternalDocReferences`), reference, Bakery, `Category=Print`, x86 `HostSmoke.VB`, `Category=Sql` (343/343), `Category=EInvoice` (veraPDF 1.30.4 `3b` 4/4 + Mustangproject 2.27.0 10/10 + Bakery hybrid PDF 1/1), and 10-min `Category=Full` fuzz pass across all 6 targets — **all PASS**.
- **Performance & memory (`T-PERF-01`…`05` against `tests/perf/baseline.json`):**
  - `net48` x86: `T-PERF-02` 3,198 ms, `T-PERF-03` 627 ms, `T-PERF-04` 314.5 MB PeakWS (3,227 ms), `T-PERF-05` 357 ms / 198.8 MB PeakWS — **all PASS**.
  - `net10.0` x64: `T-PERF-01` 417 ms median, `T-PERF-02` 3,096 ms, `T-PERF-03` 260 ms — **all PASS**.
- **Packaging (`T-HOST-02`):** `tools/check-packages.ps1` confirmed all 8 `.nupkg` packages are pure managed `AnyCPU` with zero native binaries.
- **WP22 is complete — unlocks WP23 (public release).**
