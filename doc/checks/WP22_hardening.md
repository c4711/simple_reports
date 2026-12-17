# Check WP22 – Hardening (Iterative Log)

Status: **in progress (`WP22.1` done)** · Started: 2026-12-17 · Plan: [WP22_plan.md](../WP22_plan.md)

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
