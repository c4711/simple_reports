# WP27 Implementation Plan: Multi-Page Subreport Pagination Fix

Date: 2026-12-04  
Target: Engine finding WP18-1 ([doc/checks/WP18_synth.md](checks/WP18_synth.md))

---

## 1. Analysis & Assumption Verification

### 1.1 Root Cause Identified in `Splitter.cs` / `Paginator.cs`

Inspecting `src/SimpleReports.Core/Definition/ReportReader.cs`, `src/SimpleReports.Core/Layout/Splitter.cs`, and `src/SimpleReports.Core/Layout/Paginator.cs` explains why multi-page subreports can loop infinitely while all existing `Wp26CaseTests` cases pass:

1. **Default `keepTogether="true"` on `<Subreport>`:** All existing WP26.2 subreport tests in `tests/SimpleReports.Core.Tests/Layout/Wp26CaseTests.cs` set `keepTogether="false"` explicitly, whereas `ReportReader.cs` (line 784) defaults `<Subreport>` to `keepTogether: true` (matching all 377 `<Subreport>` elements in `local/`).
2. **The `stays` bug in `Splitter.Split` (`Splitter.cs` lines 108–116):**
   - When a subreport `Flow` (`f.Gap = 2` pt) with `f.KeepTogether = true` does not fit on Page 1 (`atTop = false`), `Splitter.Split` calls `Move(f.Top - f.Gap)` and returns `SplitResult.Move(from)`.
   - `Paginator.Flow` (`Paginator.cs` lines 189–193) opens Page 2 and shifts the block by `-r.Shift`, so on Page 2 **`f.Top` becomes `f.Gap` (`2.0` pt)** (`> Epsilon`).
   - On Page 2 (`atTop = true`), `Splitter.Split` computes:
     ```csharp
     bool stays = atTop && f.Top <= Epsilon; // false! (f.Top == 2.0)
     ```
   - If the subreport fits on Page 2 (e.g. `≤ 28` rows on Subreport Report B), `b.Height <= c + Epsilon` returns `SplitResult.Fits` on line 73 and it succeeds.
   - Once the subreport is **taller than Page 2** (`≥ 29` rows on Subreport Report B), `stays` is `false` and `f.KeepTogether && f.Top + f.Height > c + Epsilon` is `true`, so it calls `Move(f.Top - f.Gap)` = `Move(0)`, setting `from = 0, moves = true`. Because `atTop` is `true`, line 169 (`if (moves && !atTop && ...)`) does **not** return `Move`; instead it returns `SplitKind.Split` with an empty `headBlock` and the **exact same `tailBlock`** (`f.Top = 2.0`, all rows). `Paginator.Flow` then loops forever.
3. **Secondary edge case in `Move(f.Top - f.Gap)`:** If `f.Top == 0` (`< f.Gap`) on a non-`atTop` page and `Move(f.Top - f.Gap)` is called, `from` becomes `-2.0`, shifting the block **down** by `+2.0` pt on the next page (`f.Top = 2.0`), triggering the same `stays == false` loop.

### 1.2 Verification of WP27 Assumptions

| Assumption in `doc/implementation_plan.md` §4.1 | Status | Finding |
|---|---|---|
| Infinite loop in `Paginator.Flow` / `Splitter.Split` on Subreport Report B at ≥ 29 rows | **Confirmed** | Triggered when `b.Height > c` on Page 2+ after a `Move` (or `keepTogether="true"` subreport taller than 1 page). |
| Specifically caused by "3rd or later page continuation" | **Refined** | Not 3rd-page continuation per se (`g1_*` in `Wp26CaseTests` already tests 4-page subreports with `keepTogether="false"`). It is specifically a **`keepTogether="true"` subreport (the default) taller than 1 page** (or any `Move` leaving `f.Top == f.Gap > Epsilon`), which happened to cross 1 page body at 29 rows in Subreport Report B. Both `keepTogether="true"` and 3+-page `keepTogether="false"` variants will be verified. |
| Crystal behaviour for `keepTogether="true"` on a subreport taller than 1 page | **Needs Crystal measurement (Step 1)** | `simplereports-v1.xsd` (line 944) states *"keepTogether only moves an instance that fits on an empty page"*, whereas `Splitter.cs` currently moves `f` off Page 1 even when `f.Height > pageBody`. Must measure Crystal 13.0.39 directly before fixing. |
| Prerequisites (`WP8`, `WP18`, `WP26.2`), `CrystalBridge`, and `local/synth` available | **Confirmed** | All three WPs are ✅; `local/crystalbridge.json` and `local/synth/` are present; `Wp26CaseTests` passes (79/79 on `net10.0`). |

---

## 2. Detailed Implementation Plan

### Step 0: Branch Setup
1. Ensure the working tree is clean on `main`, then create a dedicated WP branch:
   ```powershell
   git checkout -b wp27
   ```

### Step 1: Reproduce & Measure Crystal 13.0.39 Behaviour (`Q26`, `AD19`)
Before modifying any layout code (`CLAUDE.md` §1.3), reproduce the cases in a throw-away generator in `spikes/` (or extend `spikes/WP26_templates/WP26.Crystal`) and render with Crystal 13.0.39 (`600 dpi`, `"Microsoft Print to PDF"`):
1. **Case matrix to measure against Crystal:**
   - **KT-1 (mid-page start, `keepTogether="true"`, taller than 1 page, 3+ pages):** Subreport at `y > 0` (or after a spacer/text on Page 1) with `keepTogether="true"` and ~45–60 rows spanning > 2 full pages. Measure:
     - Does Crystal **move** it to Page 2 and then split across Pages 2–4, **or** does Crystal **keep it on Page 1** and split across Pages 1–3 (because it does not fit on an empty page)?
     - Where does the first row start on each continuation page (body top vs. `+2 pt` gap)?
   - **KT-2 (top-of-page start, `keepTogether="true"`, taller than 1 page):** Subreport at `y = 0` at the top of Page 1 with > 1 page of rows.
   - **KT-3 (`keepTogether="true"`, fits on 1 empty page, does not fit remainder of Page 1):** Verify existing `Move` + `+2 pt` gap on Page 2 still matches Crystal.
   - **MP-1 (`keepTogether="false"`, 3+ pages with repeated group headers and/or section design space below):** Verify 3+-page continuation without `keepTogether` also matches Crystal.
2. **Verify Subreport Report B's exact trigger locally:** Run `sr dump-layout` on the 28-row vs. 29-row synthetic dataset in `local/synth/` (keeping all proprietary names/paths strictly out of tracked files) to confirm no other trigger (e.g. `Rebuild` path divergence, `RepeatOnNewPage`, or `noRoom`) is involved.

### Step 2: Pin Measured Crystal Cases in Automated Layout Tests
1. Add the measured Crystal reference lines to `tests/layout/crystal/wp27_crystal.tsv`.
2. Add `tests/SimpleReports.Core.Tests/Layout/Wp27CaseTests.cs` using `[CrystalFact]` / `[CrystalTheory]` and `LayoutKit.Render(..., fonts: WindowsFonts)` asserting page count, every text line's `(X, Baseline)` within `0.5 pt`, and no extra/missing text.
3. Run:
   ```powershell
   dotnet test tests\SimpleReports.Core.Tests -c Release -f net10.0 --filter "FullyQualifiedName~Wp27CaseTests"
   ```
   Confirm the new test(s) reproduce the hang / failure before the fix.

### Step 3: Fix `Splitter.Split` (and `Paginator.Flow` if needed)
Based on Step 1's Crystal measurements, fix `src/SimpleReports.Core/Layout/Splitter.cs` (and `src/SimpleReports.Core/Layout/Paginator.cs` if `Flow`/`Rebuild` is involved):
1. **Fix `stays` after `Move`:** Ensure a flow that was moved to the top of the page (so `f.Top == f.Gap`, or more generally when `atTop` is `true` and no content precedes `f` above `f.Top`) is treated as `stays = true`, so it splits instead of calling `Move(0)` at the top of the page.
2. **Apply Step 1's `keepTogether` rule for `Flow`s taller than a page:**
   - If Crystal splits on Page 1 when `f.Height > fullPageBody` (matching `simplereports-v1.xsd` line 944), guard the `f.KeepTogether` move check with the full-page body height (or `atTop` / design-vs-content rule as measured) and emit `tooTall(f)` (`DiagnosticCodes.BlockCut`) when split.
   - If Crystal moves to Page 2 and then splits, fixing `stays` + guarding `Move(f.Top - f.Gap)` against negative shifts (`Math.Max(0, f.Top - f.Gap)`) handles Page 1 → Page 2 → Page 3+ cleanly.
3. **Verify `SplitRows` progress invariant:** Confirm that whenever `atTop == true` (`stays == true`) and `f.Rows.Count > 0`, `SplitRows` always places at least one non-repeated row (or advances `head` strictly) so `tail` is strictly smaller than `f.Rows`, preventing any infinite loop in `Paginator.Flow`.
4. **Update XML documentation/comments** in `Splitter.cs` and `simplereports-v1.xsd` (if behaviour differs from line 944; if `simplereports-v1.xsd` changes, regenerate `doc/reference.md` per `CLAUDE.md` §2).

### Step 4: Verify Layout Tests & Regression Suites
1. Run all layout tests:
   ```powershell
   dotnet test tests\SimpleReports.Core.Tests -c Release -f net10.0 --filter "FullyQualifiedName~Layout"
   ```
2. Verify **no unintended golden diffs** on existing samples. (If any golden legitimately changes, inspect visually with `sr render --png --overlay` and get owner approval before updating goldens.)

### Step 5: Re-run Subreport Report B Synthetic Parity (`SC5`, ≥ 48 rows)
1. Using the existing `local/synth/` database and profile for Subreport Report B with the **≥ 48-row** `SC5` dataset:
   - Run `sr dump-layout --database --coverage` (confirming it completes cleanly without hanging).
   - Compare against Crystal 13.0.39 (`CrystalBridge render --database` -> 600 dpi PDF) via `sr diff`.
   - Verify **Level 1 PASS**, **Level 2 100.0 % PASS**, and **Content PASS** (0 missing runs, 0 extra glyphs).
   - Also re-verify the existing `typical`, `empty`, and `edge` parameter sets for Subreport Report B.

### Step 6: Full Build & Test Gate
Run the full gate across all target frameworks (`netstandard2.0`, `net48`, `net10.0`, `CrystalBridge`) and all test categories:
```powershell
.\build.ps1
```
Confirm 0 failures and note any skipped tests.

### Step 7: Documentation & Closing Checklist (`CLAUDE.md` §2 & §3)
1. **Check report:** Create `doc/checks/WP27_subreport_pagination.md` recording:
   - Crystal measurements for `KT-1`..`KT-3` and `MP-1`
   - Root cause & fix summary
   - Subreport Report B `SC5` (≥ 48 rows) `sr diff` table (anonymized per `CLAUDE.md` §1.1 — no proprietary report, table, field, or path names)
2. **Specs & Architecture:**
   - Update `doc/architecture.md` (`AD19` / §8.3) if the `keepTogether` / `stays` subreport rule was refined.
   - Update `doc/test_plan.md` with the new WP27 layout test ID(s) / coverage.
   - If `simplereports-v1.xsd` changed, regenerate `doc/reference.md`:
     ```powershell
     dotnet run --project src\SimpleReports.Cli -c Release -- reference --out doc\reference.md
     ```
3. **Plan & Work Log:**
   - Add a `"Done <date>"` section to `doc/work_log.md`.
   - Mark **WP27 ✅** in `doc/implementation_plan.md` §4.1, update risk **RK24** in §6, and update §7 (Next steps — unblocking WP15.2).
4. **Corpus check:** Run `.\tools\check-corpus.ps1` before committing, and report any manual owner checks needed.
