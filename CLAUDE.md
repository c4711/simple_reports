# CLAUDE.md – Agent Instructions for SimpleReports

SimpleReports is a lean, deterministic, open-source C# banded reporting engine (`netstandard2.0` / `net48` / `net10.0`) modeled on Crystal Reports, authored in XML (`*.report.xml`) without a graphical designer. Existing VB.NET applications on .NET Framework 4.8 (including x86 processes) are its primary consumers.

Read `doc/implementation_plan.md` (§7 Next steps) first to see current status, then consult `doc/feature_description.md` (the spec), `doc/architecture.md` (normative package/module contracts and ADs), `doc/test_plan.md`, and `doc/reference.md` (generated user/CLI reference) as needed. Optional machine-specific notes belong in `CLAUDE.local.md` (git-ignored), never in tracked files.

---

## 1. Non-negotiable rules

1. **Corpus & host confidentiality (`doc/feature_description.md` §10, risk RK12):**
   - The repository will become public under MIT; the reference corpus and host applications are proprietary.
   - **Never** place `.rpt` files, `.conversion.json` files, data snapshots, host/corpus report names, database names, table names, field names, or customer values into tracked files, tests, samples, check reports (`doc/checks/`), or Git commit messages.
   - All corpus/host paths, conversions, synthetic data profiles (`local/synth/`), and parity outputs stay strictly inside `local/` (git-ignored). Refer to host reports and tables generically in `doc/` (e.g. "Report A", "R1–R5", "the local test copy").
   - `tools/check-corpus.ps1` enforces the private deny-list (`local/denylist.txt`) and forbidden extensions in `build.ps1` and the pre-commit hook.

2. **Single build & test gate (`doc/architecture.md` AD22):**
   - Run `.\build.ps1` before every commit that touches code, build files, tests, `samples/`, or `doc/reference.md`. It runs the corpus check, builds all target frameworks (`netstandard2.0`, `net48`, `net10.0`, plus `CrystalBridge` when the SAP Crystal runtime is installed), and runs unit, conformance, golden, print (`Category=Print`), x86 host smoke, and SQL Server integration (`Category=Sql`) tests.
   - **Pure prose/documentation commits** (`doc/*.md` other than `doc/reference.md`, `doc/checks/*.md`, `CLAUDE.md`, `AGENTS.md`) only require `.\tools\check-corpus.ps1` (also run automatically by the `pre-commit` hook); skip `.\build.ps1` and unit tests for them.
   - Use `.\build.ps1 -RequireSql` when verifying SQL changes and `.\build.ps1 -Full` before releases or performance/fuzz checks.

3. **Crystal-case-first parity discipline (spec Q26, AD19):**
   - Crystal Reports 13.0.39 (printed via the 600 dpi `"Microsoft Print to PDF"` path, AD27) is normative for formula semantics, formatting, text layout, and pagination.
   - **Never guess** Crystal edge-case behaviour. Before changing layout or formula semantics, reproduce the case with a minimal synthetic Crystal report (`CrystalBridge eval-formulas` or a throw-away generator in `spikes/`), pin the measured result in automated tests (`tests/conformance/` or `tests/SimpleReports.Core.Tests/Layout/`), and record the finding in `doc/checks/` plus the spec/architecture.

4. **Determinism & banned APIs (goal G5, `src/BannedSymbols.txt`, AD18, AD29, AD30):**
   - Identical inputs must produce byte-identical Page Model JSON (across `net48` and `net10.0`) and byte-identical PDFs within each runtime (identical after stream decompression across runtimes, AD24).
   - Never use `DateTime.Now`, `TimeZoneInfo.Local`, `ToLocalTime`/`ToUniversalTime`, `CultureInfo.CurrentCulture`, `Guid.NewGuid`, `Random`, `double.ToString`/`float.ToString` (format doubles via `decimal`, AD29), `char.GetUnicodeCategory`-based helpers (use explicit character sets, AD30), or unordered dictionary/hash-set iteration in output paths below the facade.
   - All `net8+`/`net10.0` executables and test projects we own must keep `System.Globalization.UseNls=true` (AD18).

5. **Architecture & target-framework boundaries (`doc/architecture.md` §2–§3):**
   - Keep `SimpleReports.Core` lean and free of third-party NuGet dependencies, database drivers, joins (Q3), and UI/renderer references.
   - Shipped packages must remain pure managed `AnyCPU` (no native binaries, `T-HOST-02`). Public facade APIs in `SimpleReports` must stay VB.NET-friendly on `.NET Framework 4.8` (no required generics, `Span<T>`, `ref struct`, or async-only surfaces).
   - `PDFsharp` is pinned at **6.2.4** (the last MIT release; 6.5+ is AGPL-3.0, AD23)—never upgrade it.
   - `tests/SimpleReports.Architecture.Tests` enforces the assembly and Core module dependency graphs and the absence of static mutable state (except the two documented content-addressed font registries, AD15 and AD16 G2).

---

## 2. Synchronisation checklists when changing contracts

- **When changing `simplereports-v1.xsd` or `ReportReader`:**
  1. Document every new element and attribute with `xs:documentation` in `src/SimpleReports.Core/Definition/simplereports-v1.xsd` (checked by tests; no references to internal project docs like `spec §…`, `AD…`, or `Q…`, because `sr reference` ships standalone).
  2. Update `tests/SimpleReports.Core.Tests/Definition/AllFeatures.report.xml` (`T-DEF-01` sync test) and exercise new elements/attributes in `samples/features/` (`SampleCoverageTests`).
  3. Regenerate `doc/reference.md` via `sr reference --out doc/reference.md` (never hand-edit `doc/reference.md`; `ReferenceTests` checks exact equality).
- **When changing diagnostics (`DiagnosticCodes`):**
  1. Register the stable `SRxxxx` code and description in `src/SimpleReports.Core/Diagnostics/DiagnosticCodes.cs` (codes are never reused).
  2. Regenerate `doc/reference.md`.
- **When layout or PDF output of committed samples changes intentionally:**
  1. Inspect visual differences (`sr render --png --overlay` or `sr diff`) before updating goldens.
  2. Re-approve golden Page Models and `tests/det/samples.sha256` with `SR_UPDATE_GOLDEN=1` on both `net48` and `net10.0`.
- **Keep documentation in sync:** When a work package or design decision changes scope, contracts, or tests, update `doc/feature_description.md`, `doc/architecture.md`, `doc/test_plan.md`, and `doc/implementation_plan.md` in the same change.
