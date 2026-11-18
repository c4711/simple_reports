# Check K4 – How Crystal splits sections and subreports across pages

Status: **rule found and reproduced; AD19 must change** · Date: 2026-11-18 · Plan: [implementation_plan.md](../implementation_plan.md) §2, group A

## Question

How does Crystal split growing sections and subreports across pages, and does the block model of AD19 (common break position that cuts no line of any element) reproduce it?

## Setup

- Prototype: `spikes/K4_pagination/` (throw-away). `K4.Crystal` builds synthetic reports through in-process RAS from SAP's blank item template and prints them through Crystal's print path to "Microsoft Print to PDF" (AD27). `summarize.py` and the K2 tools evaluate the output.
- Page: US Letter, 0.25 in margins, page header and page footer 30 pt each, body 696 pt.
- Details a is a spacer; **Details b is the test section**, which starts at about y = 527 pt on page 1, so its content has to cross the page break.
- Text objects contain **numbered lines** (one paragraph per line, no wrapping), so pagination is measured independently of line-break differences (AD26).
- Every section and object flag is set explicitly:
  - `kt` = section "Keep Together";
  - `okt` = object "Keep Object Together".
- First run (in the report header, with RAS defaults) showed that RAS creates sections with `kt = true` and text objects with `okt = true`. Both defaults move content instead of splitting it, so the cases were rebuilt with the flags set per case.

| Case | Content of the test section | kt | okt |
|---|---|---|---|
| d1 | one growing text, 40 lines | – | – |
| d2 | two growing texts side by side (Arial 10, Times 12, second one 3.5 pt lower) | – | – |
| d3 | as d2 | – | on |
| d4 | as d2 | on | – |
| d5 | growing text next to a subreport (50 lines in the subreport's report header) | – | – |
| d6 | section 1,010 pt high (taller than a page) with fixed one-line texts every 50 pt | – | – |
| d7 | as d6 | on | – |
| d8 | growing text, 25 lines (fits on an empty page) | on | – |
| d9 | growing text, plus fixed texts at 30 pt below its top | – | – |
| d10 | two growing texts stacked (second one 20 pt lower) | – | – |

## Findings

### 1. Growing elements are split independently, not at a common position

| Case | Page 1 | Page 2 |
|---|---|---|
| d1 | A01–A19, last baseline 741.2 | A20–A40, first baseline 56.8 |
| d2 | A01–A19 (to 741.2), **B01–B15 (to 740.3)** | A20–…, B16–…, first baselines 56.8 and **58.7** |
| d10 | A01–A19, C01–C17 | A20–… and C18–…, both starting at the top of the body |

- Each growing element fills the page with as many **whole lines** as fit. A line fits if the bottom of its line box (top + n · line height, AD25) is at or above the body bottom (page height − bottom margin − page footer).
- The rest of each element continues at the **top of the next page's body**, plus its own ascent. The vertical offset between elements (3.5 pt in d2, 20 pt in d10) is **not** kept on the continuation page.
- There is **no** common break line across elements. AD19's "lowest y that cuts no line of any element" would give a different split.

Model check with our metrics (line height and ascent like GDI at 600 dpi, AD25):

| Element | Lines on page 1, model / Crystal | First baseline on page 2, model / Crystal |
|---|---|---|
| d1/d2 A (Arial 10) | 19 / 19 | 56.88 / 56.8 |
| d2 B (Times 12) | 15 / 15 | 58.80 / 58.7 |
| d5 S (subreport, Arial 9) | 21 / 21 | 56.04 / 58.0 (subreport adds ≈ 2 pt) |
| d10 C (Arial 10) | 17 / 17 | 56.88 / – |

### 2. Fixed content is cut at the body bottom

- **d6, without kt:** the 1,010 pt section starts on page 1 right after the spacer. It is cut exactly at the body bottom. Everything below the cut continues on page 2 with its offset from the cut kept (M12: computed 90.25, measured 90.0).
- **d7, with kt:** the section is taller than a page, so it starts on a **new page** and is then cut the same way across pages 2 and 3.
- Not tested: a fixed object that straddles the cut.

### 3. Growing elements do not push other elements down

- **d9:** the fixed texts 30 pt below the growing text stay at their design position and overlap its lines.
- **d10:** the second growing text overlaps the first.

Crystal only grows the section. Objects keep their design position.

### 4. Keep Together works on the design height, Keep Object Together moves

- **Section `kt` (d4, d8):** the section is split anyway, because Crystal checks it against the section's **design height** (20 pt), which fits. Only a section whose design height does not fit is moved, and if it is taller than a page it then starts on a new page and is cut (d7).
- **Object `okt` (d3):** the growing objects are not split. The whole section moves to page 2, where it fits.
- **RAS defaults:** sections get `kt = true` and text objects get `okt = true`. The converter must carry both flags from each report, and the corpus defaults are to be counted (K7).

### 5. Subreports

- **d5:** a subreport splits like a growing element. With `okt` on inside the subreport (first run), the whole section moved instead.
- **A subreport prints its own page header and page footer once**, as ordinary sections after its report header (marker texts seen at the end of the subreport). This contradicts spec §3.7 ("never page header/footer").

### 6. Report-header pages (first run, to be confirmed)

When the report header filled page 1, Crystal printed **no page header and no page footer on that page**, and the page header followed the report header on page 2. This is to be confirmed on real reports in S3 (report headers longer than a page are rare).

### 7. Line pitch residual (refines K2)

Crystal's line pitch deviates from AD25 by up to ±0.05 pt per line (for example Arial Bold 11 pt: measured 13.148, model 13.20). Over a 60-line page this can move a page break by one line. No better model was found within the time box.

### 8. Side result for K5

In-process RAS can import a subreport into a section (`SubreportController.ImportSubreport`) and position it.

## Recommendations (decisions needed)

| # | Topic | Recommendation |
|---|---|---|
| **P1** | Replace the layout rule of AD19 | **Per-element fragmentation**, as in Crystal. Every growing element (text, subreport) puts as many whole lines or sub-blocks on the page as fit above the body bottom; its rest continues at the top of the next page's body. Fixed content is cut at the body bottom and keeps its offset from the cut. The section on the next page is as tall as its tallest continuation. The block structure of AD19 stays, but break positions are per element, not common. |
| **P2** | Keep Together semantics | Section `keepTogether` is checked against the **design height**. Element `keepTogether` (Crystal's "Keep Object Together") moves the section to the next page when the element would be split and fits on an empty page. Both are part of the XSD with Crystal's defaults; the converter writes them from each report. |
| **P3** | No pushing | Growing elements never move other elements (spec §3.4 and architecture §8.3 state it explicitly). |
| **P4** | Spec §3.7 | A subreport prints its own page header and page footer once, as ordinary sections, around its body. |
| **P5** | Open details for WP8 golden tests | Fixed object straddling the cut; where the next section starts after a split section; an `okt` element taller than a page; report-header pages without page header/footer (finding 6); the 2 pt subreport continuation offset. Each is settled with a Crystal-generated case when WP8 implements it. |

## K4 pass criterion

"Same page count and same split lines in all three": **passed** with the per-element rule (P1). That covers all split cases, including the subreport. AD19 as written would not pass (finding 1).
