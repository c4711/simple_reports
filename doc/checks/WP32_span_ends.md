# WP32 – Where spanning lines and boxes end

Status: **done; the five host reports are approved (2026-12-23)** · Date: 2026-12-23 · Plan: [implementation_plan.md](../implementation_plan.md) §4.1, WP32

## Question

In the review of WP31.9 the owner found vertical lines in a host report that are too long and run through text. Crystal's printout from the first sign-off (same data) does not have them. The lines are spanning lines (`toSection`) in group footers that print at the bottom of the page, and their end section is blank on most pages. Where does Crystal end a spanning line or box when its end section does not print?

## Setup

Synthetic reports built and printed as in [WP8](WP8_layout.md) (`spikes/WP8_layout`, cases `sp_*`; Crystal 13.0.39, "Microsoft Print to PDF"). A line and a box run from a start section to an end section; they end 10 pt and 8 pt into it. The end section prints, is blank ("suppress blank section"), is suppressed by a formula or in the design, or prints for one group only (mixed).

| Cases | What is between start and end |
|---|---|
| `sp_flow_*` | group footers in normal flow |
| `sp_area_*` | group footers whose area prints at the bottom of the page |
| `sp_break_*` | group header to group footer, across a page break |
| `sp_newpage_*` | a section with "new page after" before the end section |
| `sp_area_empty` | the only group footers are blank or suppressed, and their area prints at the bottom |
| `sp_pagefooter` | page header to a page footer that is suppressed on page 1 |

## Findings

1. **End section prints:** the span ends at the end offset inside it, as before.
2. **End section does not print** (blank or suppressed, by formula or design, all the same): the span ends **directly below the last printed section, without the end offset**. We added the offset. With "print at bottom of page" we did not end the span at all: it ran to the bottom of the body and continued on the next pages.
3. **Page break waiting before such an end section:** the span runs to the bottom of the body and does not continue on the next page.
4. **Suppressed page footer as end section:** the span ends below the last printed body section, not at the bottom of the body.
5. **"Print at bottom of page" sections that all print nothing** do not end the page: the next group follows directly. We started a new page.
6. **Not changed:** "print at bottom of page" set on **several sections** instead of on their area puts each section on a page of its own in Crystal. We keep them together, as for the area flag. No host report does this; two reports of the corpus do.

`SpanEndCaseTests` (T-LAY-23) pins 18 of these cases: text, lines and boxes on every page, within 0.5 pt (box edges 1 pt). 16 of them fail without the fix.

## Lines and boxes in `sr diff`

The parity levels compared text and page counts only, so this defect passed them. `sr diff` now has a verdict **Lines and boxes**: both sides must draw the same horizontal and vertical lines, box edges and borders, within 3 pt sideways and at the ends. Backgrounds, round corners and slanted lines are not compared. The verdict counts for PASS or FAIL.

On the saved layouts of all 46 host reports (138 runs), 126 runs pass. The other 12 are the 9 non-empty runs of the five reports with spanning lines that differ, and 3 empty runs (below).

## The five host reports

All five were laid out again with the fix, against Crystal's printouts of the first sign-off, with the same data. Pages, sections and text pass in all 15 runs. **No spanning line and no vertical line differs any more.** Remaining differences, found by the new check and not caused by spanning lines:

| # | Where | Difference | Likely cause (not measured) |
|---|---|---|---|
| 1 | Totals box, 4 of the 5 reports | The box's lower edge is 3 pt lower than Crystal's, its upper edge 2 pt | A section of 2.4 pt without any elements, with "suppress blank section": Crystal seems to keep its height, we drop it |
| 2 | A subreport's table on one page, 4 of the 5 reports | 14.6 pt higher than in Crystal | Crystal keeps the height of an empty row above it |
| 3 | Empty runs of 3 other reports | Crystal prints one line that we do not | It is in a details or group footer section; Crystal seems to print it once although there are no records |

## Open question

#### WP32-Q1 – Fix the three remaining differences?

- **(a) Fix them now**, each measured with a small Crystal report first, before the five reports are approved. Numbers 1 and 2 are probably one rule about blank sections. The rule can change the height of other reports, so all 46 are compared again.
- **(b) Approve the five reports with them**, and put the three into the backlog.
- **(c) Fix 1 and 2 now, leave 3.** An empty report with one line less is rarely printed.

**Recommendation: (a).** The check fails for these runs until they are fixed or accepted, and a failing check that is known to be harmless soon gets ignored.

**Decision:** (a), on `main` (owner, 2026-12-23). The owner approved the five reports in the same step. Results below.

## Fix of the three differences

15 further synthetic cases (`bl_*` and `em_*`, same setup) gave two rules. Neither is what we had.

**Which sections "suppress blank section" hides**

| Content of the section | Crystal |
|---|---|
| No elements at all; only lines or boxes; only a suppressed line | **kept** (we dropped it when it had no elements) |
| Fields that are null, `""` or only spaces; suppressed fields and texts | hidden |
| The same plus a line or box | **hidden** (we kept it) |
| A text object that is not suppressed, also when it is empty or has only spaces | **kept** (we hid it) |
| A subreport that is not suppressed, also when it prints nothing | **kept** (we hid it) |

A spanning line that starts in a hidden section is still drawn. It starts at the section's place, without its offset. The rules also hold for sections that print at the bottom of the page. Images were not measured: one that is not suppressed counts as content, as before. This explains difference 1.

**What a report or subreport without records prints**

- Each section prints **once**: report header, group headers, details, group footers, report footer. We printed only the report header and footer. "Suppress blank section" and "new page after" hold as usual.
- All fields are null, **also with "convert null to default"**. `RecordNumber` is 1. `OnFirstRecord`, `OnLastRecord`, `PreviousIsNull` and `NextIsNull` are true. Summaries are null, as before.
- A subreport with records of its own prints them, also in the details of a main report without records.
- "Suppress printing if no records" is not affected: such a report still has no pages.

This explains differences 2 and 3.

`BlankAndEmptyCaseTests` (T-LAY-24) pins all 15 cases: texts within 0.5 pt, lines and boxes within 1 pt.

## All 46 host reports again

All 138 runs were laid out again with the fixed engine and compared with Crystal's printouts of the first sign-off, on the same data.

| | Before | After |
|---|---:|---:|
| Runs that pass | 122 | **135** |
| Runs whose lines and boxes pass | 126 | **138** |

- The three runs left are the ones accepted in WP15.2: a number 0.26 pt too wide for its field (two runs), and records with equal sort keys (one run).
- No run got worse. In four of the five reports, more text lines now sit within the tolerance (for example 735 instead of 724 of 743).
- "Before" is the saved layout of the first sign-off, so a few gains come from other changes since then.
- The empty runs found a mistake in the first version of this fix: with "convert null to default", empty reports printed zeros. A Crystal case now pins this.
