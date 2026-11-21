# S4 – Go/no-go review after phase 0

Status: **Go** · Date: 2026-11-21 · Plan: [implementation_plan.md](../implementation_plan.md) §3 · Decision: spec Q39

## Question

Do the results of phase 0 (checks K1–K15 and spike steps S1–S3) meet the go criteria? Do they change the estimates or the risk list for phase 1?

## Go criteria

The criteria come from implementation plan §3 and test plan §8 (phase 0).

| Criterion | Evidence | Result |
|---|---|---|
| K1 PDFsharp (Q19): subset fonts, positions, determinism | [K1](K1_pdfsharp.md), [K1b](K1b_pdfa3.md); S2: T-PDF-01 within 0.1 pt on net48 and net8.0, subset fonts (T-PDF-02), T-DET-01 byte-identical across runs | **pass** |
| T-DET-02: net48 and net8 give the same output | Checked again in S4 on the spike report. The Page Model JSON is byte-identical. The PDFs are identical after decompression, **after one fix**: the XMP UUIDs were derived from a hash of the file, and the compressed bytes differ between runtimes (AD24). They now come from the Page Model hash, like the document `/ID`. New test `XmpUuidsDeriveFromThePageModel`. | **pass** (after the fix) |
| K2 text metrics within 2 pt | [K2](K2_textmetrics.md): line starts within 0.35 pt. S3 on real reports: 99.5–100 % of passing runs within 1 pt; the largest deviation is 1.6 pt (right-aligned Times numbers) | **pass** |
| K3 GDI printing | [K3](K3_gdiplus.md): GDI with per-glyph advances within 0.17 pt, real text; M-01 on the hosts' printer within 0.5 mm | **pass** |
| T-FONT-04: same line breaks in PDF and print | Holds by construction: the Page Model stores the broken lines (Q27), and the K3 renderer places each glyph from it. There is no product WinForms renderer yet, so the test itself runs in WP10. | **pass by design**, test in WP10 |
| K4 workable pagination rule | [K4](K4_pagination.md): per-element fragmentation reproduces Crystal exactly; S3 settled the straddling-element detail | **pass** |
| K8 ≥ 150 conformance cases | [K8](K8_semantics.md): 337 cases with stable Crystal results | **pass** |
| K9 culture (`UseNls`) | [K9](K9_culture.md) | **pass** |
| K13 evaluator speed | [K13](K13_evaluator.md): 0.32 s on net48 x86 (limit 2 s) | **pass** |
| S2 x86 smoke (T-HOST-01, reduced) | [S2](S2_spike.md); `build.ps1 -RequireSql` passes again on 2026-11-21 | **pass** |
| S3 level 2 ≥ 80 % on 5 host reports | [S3](S3_parity.md): 100 / 100 / 100 / 99.9 / 88.8 %; level 1 passes on all five | **pass** |

**All go criteria are met.** The remaining 11 % of R5 come from records with equal sort keys (Q38). That is a property of the report, not an engine error, so "a reachable 90 %" (test plan §8) holds.

## Extra probe: the K8 cases against the spike evaluator

The test plan wants the first ≥ 150 conformance cases to *pass*. The conformance suite itself is WP3. As a probe, S4 ran the 315 formula cases of K8 (the database-field cases left out) through the spike evaluator in `src/`, with the template defaults and de-DE. This was a throw-away harness in the scratch folder.

| | Cases |
|---|---|
| Same result as Crystal | **179** |
| Not compiled: function or syntax not in the spike yet | 101 |
| Different result | 35, of which 2 are harness artefacts (trailing blanks are trimmed when the SQL provider reads a string, not in the evaluator) |

- **Not compiled (101).** Mostly functions the spike does not have yet. In order of frequency: `Date` (30 cases), `IsDate`, `Remainder`, `Val`, `\`, `Truncate`, `ToNumber`, `CDbl`, `^`, `DateTime`, `Year`, `like`, the range syntax `[a to b]`, `ToText` with 3 arguments, and `IsNull` on non-fields. They are all in the spec §4 list.
- **Different (33):**
  - number pictures in `ToText` truncate (14, known from K8);
  - formula-level null: an unguarded null field read makes the whole result null (6, known from K8). The spike propagates null only through the expression;
  - the words `Wahr`/`Falsch` for booleans in de-DE (5);
  - `ToText` with 15 or more decimals, or with `;` sections in the picture, is an error in Crystal (4);
  - `if` without `else` gives the type's default value, not null (2);
  - DateTime arithmetic (2);
  - `Round` with negative digits (1).

None of these is new to the design. They are the WP3 work list, and they settle the WP3 estimate (see below). The S3 host reports hit none of them.

## Gaps and how they are handled

| Gap | Decision |
|---|---|
| **Subreports were not measured on host reports** (S3). The local test copy has only 4–13 rows for the host reports that use them. | Not a no-go. The rules come from K4 (Crystal-generated subreport splits, reproduced exactly) and K6 (rebinding with four subreports). Host-report parity for subreports is measured in WP15 with snapshots captured on the test systems (AD28). Subreport reports come late in the host-report order anyway (§4.2). New risk **RK24**. |
| **RK20 and RK22** (line breaks, line pitch of growing text) were not measured. None of the five reports has multi-line growing text with data. | Measured in WP6/WP8 on a Crystal-generated report with growing paragraphs, and on the first host report that has them. |
| **Tied sort keys** (Q38) cost R5 11 % and change which record some page headers show. | The converter warns (WP13). The owner adds a final sort key to the Crystal report, which makes the order deterministic in both. New risk **RK25**. |
| **T-FONT-04** has no product test yet. | WP10 (the test needs the WinForms renderer). |
| **.NET 10 SDK** is missing on the dev PC. | Install before WP12 (CLI). |

## The spike code in `src/`

S2 and S3 built the slice in the product structure: about 6,700 lines in `src/` and `tools/`, with 32 tests per runtime. Implementation plan §1 says prototype code does not become product code by accident. This one is a deliberate exception:

- **Kept as the base of phase 1:** `src/` and `tools/SimpleReports.Compare`. The work packages widen and harden it, and the S3 parity rules stay pinned by `ParityRuleTests`.
- **Restructured, not extended as is:** `Engine/ReportRun.cs` and `Layout/Paginator.cs` grew rule by rule in S3. WP7 and WP8 move them into the band processor (§8.1) and the block model (AD19) before they add subreports, `canShrink`, underlay and spanning elements.
- **Thrown away:** everything in `spikes/`, including the Python extractor. WP13 rewrites the extractor in CrystalBridge (C#), with S3 finding 1 as its test list.

## Updated estimates

These are the phase 1 figures from implementation plan §4.1, revised with what S2/S3 already built. Unchanged WPs are left out.

| WP | Before | Now | Why |
|---|---|---|---|
| WP2 Definition | 6–9 | 5–8 | Reader, units, styles, sections and elements exist; XSD, semantic validation and the diagnostic catalogue remain |
| WP3 Expressions | 8–12 | 7–10 | Parser and closure compiler exist and pass 179 K8 cases; about 15 functions and the 33 known differences remain, plus the suite harness |
| WP4 Data | 5–7 | 4–6 | Filter model, in-memory provider, sort, groups, summaries and running totals exist; the adapters remain |
| WP5 SQL providers | 5–7 | 4–6 | SQL builder, `ReportConnection` and the AD33 pushdown exist; the date-range rule, subreport fetch and the row limit remain |
| WP6 Fonts and text | 3–5 | 2–4 | Reader, AD25 line height and the S3 wrapping rules exist; TTC, styles, the cache and the RK20/RK22 measurement remain |
| WP7 Band processor | 5–7 | 4–6 | `Previous`/`Next`, running totals and conditionals exist; restructuring and subreport instances remain |
| WP8 Layout | 12–18 | 10–16 | Ten S3 rules are implemented and tested; the restructuring into blocks, subreports, `canShrink`, underlay, spanning elements, the page-count re-layout and the open AD19 details remain |
| WP9 Page Model and PDF | 4–6 | 3–4 | Renderer, determinism and the JSON writer exist; the reader, boxes, images and `dump-layout` remain |
| WP11 Processing and host API | 4–6 | 3–5 | `ReportProcessor` and the facade exist; cache, `TryRenderPdf`, print/preview wiring and HostSmoke widening remain |
| WP14 Compare | 3–4 | 2–3 | `sr-compare` is the first cut; levels 1 and 3 in full, HTML and batch remain |

**Total phase 1: 79–124 days** (was 90–137). WP15 stays at 15–25 days. S3 found ten parity rules on five reports, so the long tail of host-report differences is still the largest uncertainty, together with WP8.

## Risk list changes

| Risk | Change |
|---|---|
| RK1 text positions | Confirmed on host reports (S3). Severity **Medium → Low** |
| RK2 page splits | Level 1 matched on all five host reports (S3). Stays Medium until subreports are measured |
| RK3 formula semantics | Probe: 179 of 315 K8 cases pass on the spike evaluator; the differences are listed above. Stays Medium |
| RK4 layout effort | WP8 also restructures the spike paginator. Stays **High** |
| RK20, RK22 line breaks, line pitch | Not measurable in S3; check moves to WP6/WP8. Stay Medium |
| RK23 Date-Time to Date | Confirmed in S3 (R4 printed its Date fields over `datetime` columns as Crystal did). **Closed** |
| **RK24 (new)** subreports unmeasured on host reports | Medium / medium → **Medium** |
| **RK25 (new)** tied sort keys | High / low → **Medium**: two of five spike reports have them; each needs an owner change to the Crystal report |

## Decision

**Go for phase 1** (spec Q39, 2026-11-21), on these terms:

1. The spike code in `src/` is the base of phase 1, with the restructuring of WP7/WP8 described above.
2. The S3 findings 2–10 are folded into the spec (v1.7) and the architecture (v1.4).
3. Phase 1 starts with WP1 and WP2 on the M1 path (implementation plan §4.2).
