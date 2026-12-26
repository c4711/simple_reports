# WP33 – A page break waits and the next section does not print

Status: **done; `WP33-Q1` decided** · Date: 2026-12-26 · Plan: [implementation_plan.md](../implementation_plan.md) §4.1, WP33

## Question

Host report `B2-14` ends with one page too many. It holds only the page header. The last group footer prints at the bottom of the page and has "new page after" and "reset page number after". After it comes only a report footer, which a formula with a database field suppresses. Crystal's printout has no such page.

Since WP15.2 the engine started the page **before** it evaluated the condition of the next section, so that conditions with the page number see the new page ([WP15.2](WP15.2_batch2.md), finding `WP15.2-3`). When does Crystal start the page, and with which page number does it evaluate the condition?

## Setup

Synthetic reports built and printed as in [WP8](WP8_layout.md) (`spikes/WP8_layout`, cases `pb_*`, `pc_*`, `pd_*`; Crystal 13.0.39, "Microsoft Print to PDF"). A group footer leaves a page break waiting. The old page has number 2; with the reset, the new page has number 1. So `PageNumber <> 1` is true on the old page only, and `PageNumber = 1` on the new page only.

The cases must be printed **one after another**. When four generators printed at the same time, two of the 61 printouts had one more line on a page. Printed alone, they did not.

## The rule

1. **Is there a new page?** Crystal evaluates the conditions of the following sections with the number of the **old** page. The first section that is not suppressed starts the page. If all of them are suppressed to the end of the report, there is no page.
2. **What prints on it?** The new page goes back to the **first section after the break** and evaluates the conditions again, with the new number. A section that was suppressed on the old page can print there.
3. A **blank** section ("suppress blank section") starts the page, although it does not print. Only "suppress" counts.

## Findings by case

| Case | Section after the break | Crystal |
|---|---|---|
| a | Report footer suppressed by a condition without the page number, or in the design | no page |
| b | Report footer, `PageNumber = 1`, directly or through a formula: false on the old page, true on the new one | **an empty page** |
| b | Report footer, `PageNumber <> 1`, directly or through a formula: true on the old page, false on the new one | **no page**, although it would print there |
| b | The same without the reset (`PageNumber = 4`, `PageNumber <> 4`), and with `TotalPageCount` | as above |
| c | Report footer that is blank | an empty page |
| d | Suppressed sections, then one that prints | one page, which starts with the one that prints |
| d | `PageNumber <> 1`, then one that prints | one page, and **both** print on it (`pc_rf_then_printed`) |
| e | Suppressed header of the next group, then details | one page, which starts with the details |
| e | Header with `PageNumber <> 1`, then details | one page, and the header prints on it (this is what `B2-15` needs) |
| | A next group that prints nothing at all | no page for it |

- **Page number and "Page N of M":** the reset waits together with the break. It takes effect on the page that the break starts. Without a page there is no reset, and the counts of the pages before do not change.
- **Lines and boxes** that span to a section that does not print end at the bottom of the body of the old page, whether or not a new page follows (as in [WP32](WP32_span_ends.md), finding 3).
- **Page header of the new page:** fields show the record of the first section that prints on the page, not of the suppressed sections before it (`pd_header_*`).
- **Break after the report header:** the same rule. If everything after it is suppressed, the page header and footer print on the first page (`pd_rh_*`). We started a second page.
- **"Print at bottom of page"** alone also leaves a break waiting, with the same results (`pb_rf_bottomonly_*`).

The proposal in the task was to evaluate the condition first unless it uses the page number. That fits a, c, d and e, but not b: a condition with the page number does not always start the page.

## Fix

`Paginator.FindBreak`: when a break waits, it looks for the first section that is not suppressed with the old page's number. If there is one, it looks again with the new page's number and starts the page at the section it finds. The sections before it print nothing on either page.

`LayoutRuleTests` (T-LAY-25) pins 58 of the 61 cases (the other three belong to `WP33-Q1` below): the texts of every page, and for `pb_span_*` the ends of lines and boxes. One more test covers nested groups. 17 of these tests fail with engine 0.5.0. `PendingPageBreakAdvancesBeforeConditionalSuppressAndOnEmptyReportHeader` passes unchanged.

## Host reports

**Parity runs** against new Crystal printouts of the same data (`sr diff --batch`):

| Report | Run | Pages (ours / Crystal) | Level 2 | Verdict |
|---|---|---:|---:|---|
| `B2-14` | `typical` | 7 / 7 | 612 / 612 | PASS |
| `B2-14` | `empty` | 0 / 0 | – | PASS |
| `B2-14` | `edge` | 8 / 8 | 759 / 759 | PASS |
| `B2-14` | **new:** `rf_suppressed`, four customers, report footer suppressed | 6 / 6 (0.5.0: 7) | 562 / 562 | PASS |
| `B2-14` | **new:** `rf_single`, one customer, report footer suppressed | 1 / 1 (0.5.0: 2) | 87 / 87 | PASS |
| `B2-15` | `typical` | 10 / 10 | 735 / 743 | PASS |
| `B2-15` | `empty` | 0 / 0 | – | PASS |
| `B2-15` | `edge` | 5 / 5 | 433 / 438 | PASS |
| `B2-06` | `typical` | 2 / 2 | 285 / 285 | PASS |
| `B2-06` | `empty` | 2 / 2 | 25 / 25 | PASS |
| `B2-06` | `edge` | 2 / 2 | 285 / 285 | PASS |

The earlier runs of `B2-14` passed because the report footer printed for the last customer in their data.

**All 46 host reports:** the 138 runs were laid out with 0.5.0 and with the fix on the same data. **All 138 Page Models are identical.** No approved output changes. `B2-14` is the only one of the 46 with a report footer that a formula suppresses after a waiting break; in the others it is suppressed in the design. So only `B2-14` changes, for data that no approved run contained, and only by the removed empty page.

## Build gate

`.\build.ps1 -Full -RequireSql` passed on 2026-12-26: 3,750 test runs over both runtimes, none failed, none skipped; performance and memory within the baseline.

## Question and decision

#### WP33-Q1 – "New page after" on a section that does not print?

In Crystal, a group footer that is suppressed by a formula or blank still breaks the page with its "new page after". Its "reset page number after" has no effect (`pd_break_field`, `pd_break_blank`; also `pc_group_GB_header`). We ignore both. This was not part of the task, and it adds pages, so nothing was changed. Not measured: a section suppressed in the design, "new page before", details, and group headers. Four host reports (`B2-15`, `B3-17` to `B3-19`) have a group header with "new page after" that a formula can suppress. Their parity runs pass with the present behaviour, so headers may follow another rule.

- **(a) Follow Crystal**, after measuring the missing cases, and compare all 46 host reports again.
- **(b) Leave it** and record it as a known difference.

**Recommendation: (a)**, as a work package of its own. The host reports passed their parity runs, but these runs do not cover every combination of conditions, as this error shows.

**Decision:** (b) (owner, 2026-12-26). Recorded as a known difference in the [spec](../feature_description.md) §3.3 and the [architecture](../architecture.md) §8.3.
