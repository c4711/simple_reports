# SimpleReports – WP31 Plan: Own PDF Writer (Incremental Steps)

Status: **v1.12 (done)** (2026-12-23) · Spec: [pdf_writer_spec.md](pdf_writer_spec.md) v1.9 · Backlog: [B8](backlog.md) · Parent plan: [implementation_plan.md](implementation_plan.md)

This plan replaced PDFsharp in ten small steps. Each step gives a working, measured result and ends with a checkpoint where the next steps can still be changed. The product used PDFsharp until step WP31.9.

---

## 1. How the plan stays adjustable

1. **The new writer grows next to PDFsharp.** It is internal code that no host can reach. Version 0.4.x can be fixed and released at any time meanwhile.
2. **Every step is measured with the same harness.** WP31.1 builds it first, so each later step shows real ratios against PDFsharp.
3. **The riskiest parts come first.** Font subsetting and transparent PNGs are tried before the writer is built.
4. **Each checkpoint updates the scorecard (§5)** and answers three questions: What did we learn? Does a later step change? Does the owner have to decide something?
5. **A step can be repeated or dropped alone.** Text, fonts, graphics, images and PDF/A are separate parts with their own scenarios and tests.

---

## 2. Overview

"PW-S…" are the performance scenarios of the spec (§5.1).

| Step | Content | Scenarios measured for the first time | Checkpoint decides | Size |
|---|---|---|---|---|
| **WP31.0** | Set-up: plan row, decision entries, test IDs, branch | – | – | S |
| **WP31.1** | Frozen PDFsharp copy, 19 scenarios, harness | all, PDFsharp only | Final limits; scenario list | M |
| **WP31.2** | Trial: font subsetting, transparent PNG | PW-S04, S05, S10 (trial code) | **Go or no-go for the writer** | M |
| **WP31.3** | Thin writer: file structure, plain text, basic subset, document ID | PW-S02, S03 | Is the basic design fast enough? | M |
| **WP31.4** | Fonts complete | PW-S04, S05, S17 | Font cache; compression of fonts | L |
| **WP31.5** | Lines, boxes, clipping, kerning, underline | PW-S06, S07 | Visual tolerance | M |
| **WP31.6** | Images | PW-S01, S08 – S12, S18 | Compression and size of images | L |
| **WP31.7** | PDF/A-3b, attachments, Factur-X | PW-S13, S14, S19 | – | M |
| **WP31.8** | Hardening: tuning, fuzzing, memory, threads, cold start | PW-S15, S16; all again | Ready for the gate? | M |
| **WP31.9** | Switch on a branch; full gate; host reports | all, twice | **Owner approval** | M |
| **WP31.10** | Remove PDFsharp, merge, close | – | Release 1.0 unblocked | S |

```mermaid
flowchart LR
    S0["31.0 Set-up"] --> S1["31.1 Baseline"]
    S1 --> S2["31.2 Trial"]
    S2 -->|go| S3["31.3 Thin writer"]
    S2 -->|no-go| X["Stop: keep PDFsharp"]
    S3 --> S4["31.4 Fonts"]
    S4 --> S5["31.5 Graphics"]
    S4 --> S6["31.6 Images"]
    S5 --> S7["31.7 PDF/A-3b"]
    S6 --> S7
    S7 --> S8["31.8 Hardening"]
    S8 --> S9["31.9 Switch + gate"]
    S9 -->|limit missed| S8
    S9 -->|passed| S10["31.10 Remove PDFsharp"]
```

WP31.5 and WP31.6 do not depend on each other, so their order can be swapped.

---

## 3. The steps

### WP31.0 – Set-up ✅ (2026-12-22)

- **Work:** row in `implementation_plan.md` §4.1; `Q…` entry in `feature_description.md` (supersedes Q19); `AD…` entry in `architecture.md`; the test IDs of spec §8 in `test_plan.md`; branch `wp31.1`.
- **Done when:** the corpus check passes.

### WP31.1 – Baseline ✅ (2026-12-22, [report](checks/WP31.1_baseline.md))

- **Work:**
  - Copy today's renderer, its post-save layer and font registry into the test-only project `tests/SimpleReports.PdfSharpBaseline`, unchanged except for the namespace.
  - Build PW-S01 to PW-S19 in `tests/SimpleReports.Benchmarks`, with real font and image hashes in the Page Models.
  - Build the comparison mode: alternating blocks, five rounds, cold start in new processes, JSON and table output, single scenarios selectable.
  - Record how PDFsharp draws underlines, dashes and rounded corners, and which of the untested image types it accepts.
- **Check of the harness itself:** compare PDFsharp with PDFsharp. The ratio must be 1.00 ± 0.05 in every scenario. Otherwise the measuring method is improved first.
- **Done when:** the baseline table is in `doc/checks/WP31.1_baseline.md`, both runtimes; `build.ps1` is green.
- **Can be adjusted here:** limits in spec §4.2 (recalculated); scenarios that are too noisy or measure the same thing; number of rounds.

### WP31.2 – Trial of the unknowns (throw-away code in `spikes/`) ✅ (2026-12-22, go)

- **Work:**
  - Subset a TrueType font with unchanged glyph numbers; embed it in a minimal PDF.
  - Split a transparent PNG into colour and alpha.
  - Compress with the levels of PW-F36, with and without the PNG "Up" predictor.
  - Test what veraPDF says today about characters missing in a font.
- **Done when:** the files pass veraPDF and open in PDFium and Adobe Reader (**owner opens two files**), and the times are known.
- **Go:** the measured parts of PW-S04, PW-S05 and PW-S10 stay below **40 %** of PDFsharp's time and within the size limits. This leaves room for the rest.
- **Between 40 and 50 %:** go, but the tightest scenario is tuned first in WP31.4 or WP31.6.
- **Result (2026-12-22, [report](checks/WP31.2_trial.md)):** ratios 0.14 to 0.43, file sizes within 10 %, veraPDF, PDFium and Adobe Reader accept the files. Decided: `WP31-Q3` (a), `WP31-Q4` (a) go.
- **No-go:** above 50 %, or a viewer rejects the files. Options for the owner: an exception for that scenario, another compression or size limit, or stopping B8 and releasing 1.0 with PDFsharp.

### WP31.3 – Thin writer from end to end ✅ (2026-12-22)

- **Work:** output buffer and number formatting; objects, xref, trailer; page content for plain text; the subset from the trial as product code; document ID while writing (PW-F05); the small addition to Core's `FontMetrics` (PW-F26).
- **Tests from here on:** the T-PDF tests get the renderer as a parameter. What the new writer cannot do yet is on a list of expected gaps, which must be empty by WP31.7.
- **Done when:** text positions (T-PDF-01) and structure (T-PDF-08) pass for text-only models, and output is byte-identical in repeated runs.
- **Can be adjusted here:** the basic design, while it is still small. If PW-S02 or PW-S03 is above 0.40, buffers, text encoding or the document ID are changed **before** more is built on them.
- **Result ([report](checks/WP31.3_thin_writer.md)):** ratios 0.11 to 0.15 for the list and the ledger, files 14 to 20 % smaller. The basic design stays.

### WP31.4 – Fonts complete ✅ (2026-12-22)

- **Work:** composite glyphs, font collections, two fonts with the same name, characters outside the BMP, `ToUnicode`, font cache (PW-F25).
- **Done when:** T-PDF-02, T-PDF-04 and T-PDF-09 pass, and PW-S04, PW-S05 and PW-S17 meet time and size limits.
- **Can be adjusted here:** compression level for fonts; dropping the cache if it brings less than 10 % in short documents.
- **Result ([report](checks/WP31.4_fonts.md)):** ratios 0.11 to 0.41; the cache saves over a third in PW-S04 and stays; compression levels unchanged.

### WP31.5 – Graphics and text details ✅ (2026-12-22)

- **Work:** lines, boxes, dash patterns, corners, clipping, kerning in one text operation, underline and strike-through.
- **Done when:** T-PDF-03 and the visual comparison (T-PDF-06) pass for all golden Page Models without images.
- **Can be adjusted here:** the visual tolerance, with examples for the owner, if harmless differences exceed it.
- **Result ([report](checks/WP31.5_graphics.md)):** ratios 0.06 to 0.41. Everything looks like PDFsharp's output except dashed lines of changing width. Decided: `WP31-Q5` (a) dash length of each line's own width, `WP31-Q6` (a) new pixel rule.

### WP31.6 – Images ✅ (2026-12-22)

- **Work, in this order:** JPEG and PNG pass-through; transparent PNG; BMP; palette and interlaced PNG; the diagnostic for unsupported files (PW-F37).
- **Done when:** T-PDF-10 passes, T-PDF-06 passes for all goldens and samples, and PW-S01, S08 – S12 and S18 meet the limits.
- **Can be adjusted here:** level 1 for BMP (already allowed by PW-F36); rare types without any known user, if they turn out expensive (owner decision, because it narrows `PW-Q8`).
- **Result ([report](checks/WP31.6_images.md)):** ratios 0.01 to 0.38, all below the target. Decided: `WP31-Q7` (a), images PDFsharp draws wrongly are drawn correctly.

### WP31.7 – PDF/A-3b ✅ (2026-12-22)

- **Work:** output intent, transparency group, attachments, XMP and Factur-X metadata, all written directly.
- **Done when:** all veraPDF and Mustang cases (T-EI-01, T-EI-02, T-EI-05) pass with the new writer, the list of expected gaps is empty, and PW-S13, S14 and S19 meet the limits.
- **Result ([report](checks/WP31.7_pdfa.md)):** ratios 0.04 to 0.18; veraPDF and Mustang pass. The new writer can do everything PDFsharp does today.

### WP31.8 – Hardening and tuning ✅

**Done 2026-12-23** ([report](checks/WP31.8_hardening.md)): all limits kept on both runtimes; no crash left.

- **Work:** profile the three scenarios with the worst ratio; fuzz targets for PNG, BMP, JPEG and fonts; parallel renders; peak memory; cold start.
- **From here on** the comparison is a fixed part of `build.ps1 -Full` (`PW-Q2`).
- **Done when:** all scenarios are at 0.50 or below, 0.40 being the target; memory and size limits pass; fuzzing finds no crash.
- **Can be adjusted here:** order and depth of tuning. This step may run in several rounds.

### WP31.9 – Switch and gate (branch only) ✅

**Done 2026-12-23** ([report](checks/WP31.9_gate.md)): all checks passed and the owner approved the switch. The review found a layout defect, fixed as WP32 before the approval.

- **Work:** `PdfRenderer` uses the new writer; new golden hashes are proposed; the complete gate of spec §6 runs, with two full comparison runs; the 46 signed-off host reports are compared privately.
- **Owner:** reviews the visual comparison and any host report that differs, opens three files in Adobe Reader, prints one, and approves the golden hashes.
- **If something fails:** the branch is not merged. The affected step is repeated on its own, then the gate runs again.

### WP31.10 – Remove and close ✅

**Done 2026-12-23** ([report](checks/WP31.10_removal.md)).

- **Work:** package references, notices, package description, SR5020 and rules in `CLAUDE.md`; performance baseline of the new writer; documents and work log; merge.
- **Done when:** `build.ps1 -Full -Pack -RequireSql -RequireEInvoice` is green without PDFsharp in any shipped package.
- **Then:** the hold on `v1.0.0` is lifted.
- **Left for later:** delete `tests/SimpleReports.PdfSharpBaseline`, T-PDF-06, T-PDF-07 and T-PERF-06 after the release that follows 1.0 (`PW-Q9`).

---

## 4. Rules for changing course

| Situation at a checkpoint | What happens |
|---|---|
| Ratio ≤ 0.40 | Continue |
| Ratio above 0.40, up to 0.50 | Continue; the scenario goes on the tuning list of WP31.8 |
| Ratio > 0.50 | Tune once within the step. If it is still above, **stop and ask the owner**, with numbers and options |
| File larger than allowed | Try the next compression level. If time and size cannot both be met, ask the owner |
| Visible difference from PDFsharp | Fix it. If PDFsharp is wrong, show both and ask the owner |
| A later step needs less or more than planned | Change the plan and note it in §6 |

**Changed without asking:** the order of steps, internal design, extra tests, tuning, more scenarios.

**Only with the owner's decision:** limits, dropped scenarios, supported image types, size limits, the public API, and anything that contradicts `PW-Q1` to `PW-Q10`.

---

## 5. Scorecard

Updated at every checkpoint. Values are the time ratio new : PDFsharp for net48 / net10.0. Limit 0.50, target 0.40.

| Scenario | First measured in | 31.2 | 31.3 | 31.4 | 31.5 | 31.6 | 31.7 | 31.8 | 31.9 |
|---|---|---|---|---|---|---|---|---|---|
| PW-S01 Invoice | 31.6 | | | | | 0.17 / 0.18 | 0.17 / 0.18 | 0.17 / 0.19 | 0.18 / 0.19 |
| PW-S02 List, 40 pages | 31.3 | | 0.13 / 0.15 | 0.12 / 0.15 | 0.12 / 0.15 | | | 0.11 / 0.15 | 0.12 / 0.15 |
| PW-S03 Ledger, 1,031 pages | 31.3 | | 0.11 / 0.14 | | | | | 0.11 / 0.14 | 0.11 / 0.14 |
| PW-S04 Many fonts | 31.2 | 0.14 / 0.14 | 0.15 / 0.10 | 0.12 / 0.11 | 0.11 / 0.11 | | | 0.07 / 0.11 | 0.08 / 0.10 |
| PW-S05 Many characters | 31.2 | 0.28 / **0.43** | 0.22 / **0.45** | 0.29 / **0.41** | 0.28 / **0.41** | | | 0.27 / **0.42** | 0.27 / 0.39 |
| PW-S06 Lines and boxes | 31.5 | | | | **0.41** / 0.29 | **0.42** / 0.32 | | 0.39 / 0.30 | 0.40 / 0.30 |
| PW-S07 Kerned, clipped text | 31.5 | | | | 0.08 / 0.06 | | | 0.07 / 0.07 | 0.07 / 0.07 |
| PW-S08 200 invoices, one file | 31.6 | | | | | 0.12 / 0.17 | | 0.10 / 0.17 | 0.13 / 0.17 |
| PW-S09 PNG photo | 31.6 | | | | | 0.01 / 0.01 | | 0.01 / 0.01 | 0.01 / 0.01 |
| PW-S10 Transparent PNG | 31.2 | 0.35 / 0.27 | | | | 0.33 / 0.21 | | 0.32 / 0.21 | 0.33 / 0.21 |
| PW-S11 JPEG photo | 31.6 | | | | | 0.06 / 0.12 | | 0.06 / 0.13 | 0.06 / 0.12 |
| PW-S12 BMP | 31.2 | 0.39 / 0.30 | | | | 0.38 / 0.31 | | 0.38 / 0.31 | 0.39 / 0.31 |
| PW-S13 E-invoice | 31.7 | | | | | | 0.16 / 0.18 | 0.16 / 0.19 | 0.16 / 0.19 |
| PW-S14 10 MB attachment | 31.7 | | | | | | 0.04 / 0.11 | 0.03 / 0.11 | 0.03 / 0.11 |
| PW-S15 400 invoices, 1 and 8 threads | 31.8 | | | | | | | 0.16 / 0.17 and 0.10 / 0.15 | 0.17 / 0.18 and 0.11 / 0.15 |
| PW-S16 First invoice in a process | 31.8 | | | | | | | 0.19 / 0.20 | 0.19 / 0.20 |
| PW-S17 Font collection | 31.6 | | | | | 0.15 / 0.15 | | 0.14 / 0.15 | 0.14 / 0.15 |
| PW-S18 Rare PNG types | 31.6 | | | | | 0.31 / 0.30 | | 0.31 / 0.30 | 0.32 / 0.31 |
| PW-S19 Ledger as PDF/A-3b | 31.7 | | | | | | 0.11 / 0.13 | 0.10 / 0.14 | 0.10 / 0.14 |

---

## 6. Changes to this plan

| Date | Step | Change and reason |
|---|---|---|
| 2026-12-22 | WP31.1 | Budgets recalculated (spec §4.2); all 19 scenarios kept. Timing blocks lengthened to 0.4 s because two scenarios missed the 5 % self-check |
| 2026-12-22 | WP31.2 | Added: compress converted images with the PNG "Up" predictor and compare it with PW-F36. It looks both faster and smaller |
| 2026-12-22 | WP31.2 | Predictor adopted (spec PW-F36). PW-S12 (BMP) measured already in the trial. PW-S05 on net10.0 (0.43) is tuned first in WP31.4 and is on the tuning list of WP31.8 |
| 2026-12-22 | WP31.3 | Kerning and solid lines built already (needed by the ledger). Text positions are written relative to the line before, for file size |
| 2026-12-22 | WP31.5 | Added: propose another form of the pixel rule of T-PDF-06, because PDFsharp's rounded character widths already break it |
| 2026-12-22 | WP31.4 | PW-S17 is timed in WP31.6, because the invoice needs images and boxes. A font file that differs from the Page Model gives SR5012 |
| 2026-12-22 | WP31.5 | PW-S06 on net48 (0.41) added to the tuning list of WP31.8. New test project `SimpleReports.PdfVisual.Tests` for T-PDF-06 and T-PDF-07 |
| 2026-12-22 | WP31.6 | Interlaced PNG images are compressed with `Optimal`, because PW-S18 missed the size limit on net48 by 1 % |
| 2026-12-23 | WP31.8 | One tuning round. PW-S05 on net10.0 (0.40–0.42) and PW-S06 on net48 (0.39–0.42) stay near the target: almost all of their time is compression, and faster levels cost file size |
| 2026-12-23 | WP31.10 | Added: the tests that ran with both renderers run once, because the public renderer now is the own writer; the package check also looks at dependencies |

---

## 7. Decisions

### WP31-Q1 – Where does the unfinished writer live?

- **(a)** Each step has its own short branch and is merged into `main` when `build.ps1` is green. The new writer is in the package but unused until WP31.9.
- **(b)** One long branch until the gate has passed. `main` stays free of unfinished code, but fixes for 0.4.x have to be merged across.

**Recommendation: (a).** Small merges are easier to review and undo. The switch itself (WP31.9) still happens on a branch, as the spec requires.

**Decision:** Decided 2026-12-22: **(a)** (as recommended).

---

### WP31-Q2 – At which checkpoints should work stop and wait for you?

- **(a)** At every checkpoint (ten stops).
- **(b)** After WP31.2 (go or no-go) and in WP31.9 (approval), and whenever a rule in §4 says "ask". At the others you get a short report and work continues.
- **(c)** Only in WP31.9.

**Recommendation: (b).** You decide where the direction can really change, and you can still step in after any report.

**Decision:** Decided 2026-12-22: **(b)** (as recommended).

---

### WP31-Q3 – Where does text go after a character that the font does not have?

The page shows a box for such a character. PDFsharp makes the box wider than the layout planned, so the rest of the line is shifted to the right in today's PDFs (at 9 pt type by 2.25 pt per box). The preview and the layout are not affected.

- **(a)** Follow the layout. The text after a box is where the preview shows it; PDFs with such characters look slightly different from today.
- **(b)** Copy PDFsharp's shift, so nothing changes.

**Recommendation: (a).** Today's position is a PDFsharp error, and it also breaks a PDF/A rule. Reports without missing characters do not change.

**Decision:** Decided 2026-12-22: **(a)** (as recommended; spec PW-F10).

---

### WP31-Q4 – Go or no-go for the own writer?

- **(a)** Go: continue with WP31.3 (thin writer).
- **(b)** No-go: stop B8 and release 1.0 with PDFsharp.

**Recommendation: (a)**, provided Adobe Reader opens the two test files without a message. All four measured scenarios are below the limit ([report](checks/WP31.2_trial.md)).

**Decision:** Decided 2026-12-22: **(a) Go**. The owner opened both test files in Adobe Reader without a problem.

---

### WP31-Q5 – How long are the dashes when dashed lines of different widths follow each other?

A dash is 3 line widths long. PDFsharp keeps the dash length of the line before when only the width changes, so a thick dashed line can look like a row of stripes.

- **(a)** Each line gets the dash length of its own width. Such lines look different from today's PDF, and like the preview.
- **(b)** Copy PDFsharp's behaviour, so nothing changes.

**Recommendation: (a).** Today's output is a PDFsharp error. Only documents with dashed or dotted lines of different widths change; none of the converted host reports has any.

**Decision:** Decided 2026-12-22: **(a)** (as recommended; spec PW-F13).

---

### WP31-Q6 – When do two pages count as "looking the same" (T-PDF-06)?

The spec says: at 144 dpi, no pixel differs by more than 16 of 255. 13 of the 20 compared documents fail this without a visible difference: PDFsharp rounds character widths and the new writer does not, so single characters fall on another fraction of a pixel.

- **(a)** Compare at 300 dpi and allow a character to fall on the neighbouring pixel (0.24 pt): each pixel must fit the 3 x 3 pixels around it in the other image, within 64 of 255. In addition, compare the contents of the files: the same letters, colours, lines, boxes and clips, with lines and boxes exact to 0.002 pt (T-PDF-07).
- **(b)** Keep the rule and round character widths like PDFsharp. The rule might then pass, but the text would sit less exactly than layout measured it.
- **(c)** Keep the rule but allow a share of the pixels to differ. Simple, but a missing thin line could go unnoticed.

**Recommendation: (a).** All documents pass it today (worst value 48). Tests prove that it finds a missing line, a line moved by 0.7 pt, one shortened by 1 pt, a missing outline and a missing dash pattern.

**Decision:** Decided 2026-12-22: **(a)** (as recommended; spec §8, T-PDF-06 and T-PDF-07).

---

### WP31-Q7 – How are images drawn that PDFsharp draws wrongly?

PDFsharp turns BMP files with the top row first upside down, scrambles interlaced greyscale PNGs, and makes the wrong pixels of 16-colour PNGs transparent. The preview shows all three correctly.

- **(a)** Draw them correctly, like the preview.
- **(b)** Copy PDFsharp's errors, so nothing changes.
- **(c)** Refuse them with SR5013.

**Recommendation: (a).** Nobody can want the wrong picture, and other image types do not change. The writer already works this way.

**Decision:** Decided 2026-12-22: **(a)** (as recommended; spec §3.4).
