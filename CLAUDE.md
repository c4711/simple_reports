# CLAUDE.md – Agent Instructions for SimpleReports

SimpleReports is a lean, deterministic, open-source C# banded reporting engine (`netstandard2.0` / `net48` / `net10.0`) modeled on Crystal Reports, authored in XML (`*.report.xml`) without a graphical designer. Existing VB.NET applications on .NET Framework 4.8 (including x86 processes) are its primary consumers.

**Where to read.** Start with `doc/implementation_plan.md` §7 (next steps) and the row of your work package (WP) in §4.1. Then search the other documents by ID (`AD45`, `Q42`, `T-LAY-17`, `RK24`, …) instead of reading them in full; they are large:

| Document | Content |
|---|---|
| `doc/feature_description.md` | the spec: features, decisions `Q…` (§13), host usage `H…` (§15) |
| `doc/architecture.md` | normative package and module contracts, decisions `AD…` (§15) |
| `doc/test_plan.md` | tests `T-…`, parity (§5), acceptance of a report (§7) |
| `doc/checks/` | measurements against Crystal, one report per check or WP |
| `doc/work_log.md` | history: what was built per WP, decided reviews (not normative) |
| `doc/reference.md` | generated user and CLI reference |

Optional machine-specific notes belong in `CLAUDE.local.md` (git-ignored), never in tracked files.

---

## 1. Non-negotiable rules

1. **Corpus & host confidentiality (`doc/feature_description.md` §10, risk RK12):**
   - The repository will become public under MIT; the reference corpus and host applications are proprietary.
   - **Never** place `.rpt` files, `.conversion.json` files, data snapshots, host/corpus report names, host application names, server, database, data source (DSN), table or field names, printer names, paths to host or corpus files, or customer values into tracked files, tests, samples, check reports (`doc/checks/`), branch names or Git commit messages.
   - All corpus/host paths, conversions, synthetic data profiles (`local/synth/`), and parity outputs stay strictly inside `local/` (git-ignored). Refer to host reports and tables generically in `doc/` (e.g. "Report A", "R1–R5", "host A", "the local test copy", "the hosts' laser printer").
   - `tools/check-corpus.ps1` enforces the private deny-list (`local/denylist.txt`) and forbidden extensions: files in `build.ps1` and the `pre-commit` hook, commit messages in the `commit-msg` hook. It only knows listed terms, so it does not replace your own check; add new identifiers to the list.

2. **Single build & test gate (`doc/architecture.md` AD22):**
   - Run `.\build.ps1` before every commit that touches code, build files, tests, `samples/`, or `doc/reference.md`. It runs the corpus check, builds all target frameworks (`netstandard2.0`, `net48`, `net10.0`, plus `CrystalBridge` when the SAP Crystal runtime is installed), and runs unit, conformance, golden, print (`Category=Print`), x86 host smoke, and SQL Server integration (`Category=Sql`) tests.
   - **Pure prose/documentation commits** (`doc/*.md` other than `doc/reference.md`, `doc/checks/*.md`, `CLAUDE.md`, `AGENTS.md`) only require `.\tools\check-corpus.ps1` (also run automatically by the `pre-commit` hook; hooks are installed by `build.ps1`); skip `.\build.ps1` and unit tests for them.
   - Use `.\build.ps1 -RequireSql` when verifying SQL changes and `.\build.ps1 -Full` before releases or performance/fuzz checks.

3. **Crystal-case-first parity discipline (spec Q26, AD19):**
   - Crystal Reports 13.0.39 (printed via the 600 dpi `"Microsoft Print to PDF"` path, AD27) is normative for formula semantics, formatting, text layout, and pagination.
   - **Never guess** Crystal edge-case behaviour. Before adding or changing layout or formula semantics, reproduce the case with a minimal synthetic Crystal report (`CrystalBridge eval-formulas` or a throw-away generator in `spikes/`), pin the measured result in automated tests (`tests/conformance/` or `tests/SimpleReports.Core.Tests/Layout/`), and record the finding in `doc/checks/` plus the spec/architecture.

4. **Determinism & banned APIs (goal G5, `src/BannedSymbols.txt`, AD18, AD29, AD30):**
   - Identical inputs must produce byte-identical Page Model JSON (across `net48` and `net10.0`) and byte-identical PDFs within each runtime (identical after stream decompression across runtimes, AD24).
   - Below the facade (Core, Pdf, Data.*, WinForms), the APIs in `src/BannedSymbols.txt` are build errors; that file is the full list and gives the replacement. The main ones: `DateTime.Now`, `TimeZoneInfo.Local`, `ToLocalTime`/`ToUniversalTime`, `CultureInfo.CurrentCulture`, `Guid.NewGuid`, `Random`, `double.ToString`/`float.ToString` (format doubles via `decimal`, AD29), `char.GetUnicodeCategory`-based helpers (use explicit character sets, AD30). The analyzer does not see unordered dictionary or hash-set iteration: never let it reach the output.
   - All `net8+`/`net10.0` executables and test projects we own must keep `System.Globalization.UseNls=true` (AD18).

5. **Architecture & target-framework boundaries (`doc/architecture.md` §2–§3):**
   - Keep `SimpleReports.Core` lean and free of third-party NuGet dependencies, database drivers, joins (Q3), and UI/renderer references.
   - Shipped packages must remain pure managed `AnyCPU` (no native binaries, `T-HOST-02`). Public facade APIs in `SimpleReports` must stay VB.NET-friendly on `.NET Framework 4.8` (architecture §10: no generics in public types, so arrays instead of `IReadOnlyList<T>`; no `ref struct`, extension methods, optional-parameter-only overloads or async-only members).
   - PDFs come from the own writer in `SimpleReports.Pdf/Writer` (AD49). `PDFsharp` is used only by the test-only project `tests/SimpleReports.PdfSharpBaseline` until the release after 1.0: pinned at **6.2.4** (the last MIT release; 6.5+ is AGPL-3.0)—never upgrade it, never reference it from a shipped package (`tools/check-packages.ps1`).
   - `tests/SimpleReports.Architecture.Tests` enforces the assembly and Core module dependency graphs and the absence of static mutable state (except the two documented content-addressed font registries, AD49 and AD16 G2).

6. **Databases:**
   - Never write to the local test copy or to any host database; only read them. Tests and tools write only to databases they create themselves and drop or mark as theirs.
   - The dev PC's login has full rights on the SQL Server instance, so nothing stops a mistake. Ask the owner before changing the instance's configuration or logins.
   - The engine itself only ever sends parameterised `SELECT` (spec §9).

---

## 2. Synchronisation checklists when changing contracts

- **When changing `simplereports-v1.xsd` or `ReportReader`:**
  1. Document every new element and attribute with `xs:documentation` in `src/SimpleReports.Core/Definition/simplereports-v1.xsd` (checked by tests; no references to internal project docs like `spec §…`, `AD…`, or `Q…`, because `sr reference` ships standalone).
  2. Update `tests/SimpleReports.Core.Tests/Definition/AllFeatures.report.xml` (`T-DEF-01` sync test) and exercise new elements/attributes in `samples/features/` (`SampleCoverageTests`).
  3. Regenerate `doc/reference.md` (command in §4; never hand-edit `doc/reference.md`; `ReferenceTests` checks exact equality).
- **When changing diagnostics (`DiagnosticCodes`):**
  1. Register the stable `SRxxxx` code and description in `src/SimpleReports.Core/Diagnostics/DiagnosticCodes.cs` (codes are never reused).
  2. Regenerate `doc/reference.md`.
- **When layout or PDF output of committed samples changes intentionally:**
  1. Inspect visual differences (`sr render --png --overlay` or `sr diff`) before updating goldens.
  2. Write the golden Page Models and `tests/det/samples.sha256` with `SR_UPDATE_GOLDEN=1` for **one** target framework, remove the variable, then run **both**. Never write them with both: the second run would overwrite the first one's hashes and hide a difference between the runtimes.
  3. Check the diff of every golden file; the owner approves intended layout changes per feature.
- **Keep documentation in sync:** When a work package or design decision changes scope, contracts, or tests, update `doc/feature_description.md`, `doc/architecture.md`, `doc/test_plan.md`, and `doc/implementation_plan.md` in the same change (§3, closing a WP).

---

## 3. Working mode

- **Roles.** Claude writes code, tests and synthetic samples, triages diffs and reviews the golden files it writes. The owner decides, approves intended layout changes per feature, runs manual checks (`M-…`) and designer steps, and signs off host reports (test plan §7, §12).
- **Detailed plans.** Whenever a detailed plan is created, write it to a `.md` file and do not post it in the chat; the chat shall only contain a summary.
- **Decisions are the owner's.** When the spec leaves something open that changes behaviour, API or scope, write the question with options and a recommendation into the document concerned, with an empty `**Decision:**` line, and ask. Record the answer as `Q…` (spec), `AD…` (architecture) or in the plan. Backlog items enter a phase only after a decision (RK13).
- **Closing a WP** (or a part, e.g. WP26.1):
  1. the tests named in its plan row pass in `.\build.ps1`, and anything skipped is named;
  2. a report in `doc/checks/` where something was measured against Crystal;
  3. `doc/work_log.md`: a "Done <date>" section; in the plan row ✅ and one line;
  4. "as built" notes, a new version and a "Changes from v…" entry in every document whose contracts changed;
  5. plan §6 (risks touched) and §7 (next steps);
  6. tell the owner what they have to do or check.
- **Git.** One branch per WP from `main`. Push only when the user asks. When committing a completed WP, merge its branch into `main` in the same step (`git merge --no-ff`, after the commit's checks passed). Subject lines like `WP26.1: …` in English. The working tree may hold the owner's edits: look before overwriting.
- **Language.** Documents, code, diagnostics and commit messages in plain English; German only in texts users of the sample application or the preview see.
- **Readable IDs in communication.** Never present bare project identifiers (such as `M1`, `M-04`, `PQ2`, `T-HOST-03`, `AD46`, `RK25`, or `OQ5`) to the owner without explanation; always add at least a short descriptive phrase or sentence in brackets next to the ID (e.g. `M-04 (manual back-to-back test-system sign-off per report)`).

---

## 4. Commands

```powershell
.\build.ps1                                                             # full gate (§1.2)
.\tools\check-corpus.ps1                                                # prose commits
dotnet test tests\SimpleReports.Core.Tests -c Release -f net10.0 --filter "FullyQualifiedName~ParityRuleTests"   # one test class
dotnet run --project src\SimpleReports.Cli -c Release -- validate <file.report.xml>                              # any sr command
dotnet run --project src\SimpleReports.Cli -c Release -- reference --out doc\reference.md                        # reference
```

- `sr` is not on the PATH; it is `src/SimpleReports.Cli`. Its commands are in `doc/reference.md`.
- Crystal's SDK loads only in .NET Framework (CrystalBridge, net48 x64) or Windows PowerShell 5.1 (`powershell.exe`), **not** in `pwsh` 7. The Crystal tools run on the dev PC only; defaults are in `local/crystalbridge.json`.
- A single target framework is fine while working; the gate runs both.
