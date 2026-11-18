# Check K7 – Corpus and host-report inventory, second pass

Status: **done; spec questions Q30–Q35 raised and decided as recommended (spec v1.2)** · Date: 2026-11-18 · Plan: [implementation_plan.md](../implementation_plan.md) §2, group B

## Question

What do the host reports and the corpus use that the first inventory (spec §12) did not measure? Every item must map to a spec feature or to a new decision before WP2/WP3 start.

Items from the plan: link types and operators, `justify`, multi-column details, number and date format variety, repeat group header, text with embedded fields, subreport link kinds, formula functions per report, section and object Keep Together (K4), sections taller than a page (K4).

## Method

- Prototype: `spikes/K7_inventory/` (throw-away).
  - `K7.Inventory dump` loads every report with the SDK and writes the **complete RAS object model** of the main report and of every subreport as XML. It uses Crystal's own serializer (`CrystalDecisions.ReportAppServer.XmlSerialize`): report definition, data definition, database (tables and links), subreport links, print options and report options.
  - `analyze.py` aggregates the XML.
  - The dump is a much better base than the first inventory, which read a hand-picked set of properties through the engine API. It also suits K15 (extraction) and WP13.
- Output stays in `local/k7/` (corpus content). Only the aggregated figures below are public.
- Scope:
  - **Corpus:** 546 reports. The folder has grown by 9 reports since the first inventory (537).
  - **Host subset:** 55 reports. The host list has 60 distinct names; 55 of them are in the corpus. The spec's "about 54" becomes 55.
- All 546 reports and their 253 subreports load and serialize without errors.
- Figures are given as **host / corpus = number of reports using the feature**, unless stated otherwise.

## Results by plan item

| Item | Host / corpus | Mapping |
|---|---|---|
| **Link types** | Equal 39 / 289, LeftOuter 15 / 252, RightOuter 0 / 1, "Advance" 1 / 43 | Spec §5 (join type). "Advance" is **Q34** |
| **Link operators** | only `=` (no `>`, `<`, `<>` link types anywhere) | Spec §5 |
| Links with several field pairs | 2 fields 8 / 111, 3 fields 9 / 64, 4–5 fields 0 / 12 | `<Link>` must allow several field pairs (check XSD) |
| **Justify** | 0 / 1 (2 fields in one report) | **Q33** |
| **Multi-column details** | 0 / 0 | **Q33** (Q10 can be dropped) |
| **Repeat group header** | 37 / 262 | Spec §3.3 `repeatOnNewPage` ✓ |
| **Text with embedded fields** | 0 / 0 | **Q33** |
| **Subreport link kinds** | main side: DB field 7 / 109, formula 0 / 27, summary 0 / 16; every link uses a `Pm-` parameter | Host: DB fields only. Formula and summary links: phase 2 (§3.7 must allow them later) |
| **Formula functions** (host) | 14 functions: `ToText` 35, `Len` 30, `Left` 22, `CStr` 21, `IsDate` 21, `Mid` 9, `Trim` 9, `Sum` 13, `Right` 8, `IsNull` 8, `Round` 7, `Abs` 7, `TrimLeft` 1, `Length` 1 | Spec §4 ✓. **No `Previous`/`Next`, `Year`, `Remainder` or `Truncate` in host reports** |
| **Section keepTogether** | Details: true in 50 / 324, false in 12 / 373 reports; page header/footer always true | Spec §3.3 ✓; converter copies the flag |
| **Object keepTogether** ("Keep Object Together") | **true on every object** in the corpus (34,275 objects) | XSD default `true`; converter copies it |
| **Area keepTogether** (all subsections of a details/group area) | Details 27 / 85, GroupFooter 9 / 143, GroupHeader 1 / 14 | **Q30** |
| **Sections taller than the page body** | 0 / 0 (also report headers) | K4's "section taller than a page" stays a rule, but no host report needs it |

## Further findings

### Hidden sections ("Hide (Drill-Down OK)")

Crystal has two ways to hide a section: suppress, and hide for drill-down. The first inventory counted only suppress.

- **Hidden areas with visible objects:** host 12 reports, corpus 171. By area: report header 8 / 54, group header 5 / 114, details 2 / 21, group footer 1 / 9.
- **A synthetic test** (`K7.Inventory hidetest`, blank template with a DataSet) confirms that **Crystal neither prints nor exports a hidden area**. Without the flag, the report header and the group headers print; with it, they do not.
- **Mapping:** the converter writes `suppress="true"` for hidden areas. This is a converter rule; the spec needs no new feature (spec §11 has no drill-down).

### Report options that change data and semantics

| Option | Host / corpus | Effect | Spec today |
|---|---|---|---|
| Convert Date-Time field: **To Date** | 42 / 502 (rest: keep DateTime) | SQL `datetime` columns become Crystal **Date** values. In the report designs, Date fields outnumber DateTime fields 1,003 to 20 | §5 maps `datetime` → DateTime. **Q31** |
| Convert Database NULL to Default | 48 / 391 | – | ✓ (§3.6) |
| **Convert Other NULL Values to Default** | 16 / 179 | – | missing. **Q31** |
| **Database Server is Case-Insensitive** | 18 / 82 | changes string comparison in record selection (K5 suspected a report option) | missing. **Q31**, K8, K10 |
| Select Distinct Records | 0 / 15 | – | phase 2 |

All formulas use Crystal syntax, and the null treatment of every formula is "Exceptions for nulls". The per-formula option "Default Values for Nulls" is never used.

### Number and date formats

- **Number fields:** 43 / 489 reports use "system default" formats on some fields, which K8 must pin down. The rest set the format explicitly:
  - decimals 0–5, with the rounding level equal to the decimals; thousands separator on (33 / 379) or off (48 / 482);
  - negative values: leading minus, or **no sign** (`NotNegative`, 1 / 29);
  - **suppress if zero** in 20 / 319;
  - **no leading zero** in 3 / 142;
  - the currency symbol is never shown (`NoSymbol` everywhere);
  - fixed decimal and thousands symbols (`.`/`,` instead of the culture's): 0 / 2.

  .NET format strings with sections express all of these: `#,##0.00;#,##0.00` for no sign, `;;""` for suppress if zero, `.00` for no leading zero. The converter maps them. **Q32** covers the defaults.
- **Date fields:** system short date in 47 / 373; explicit formats only `dd.MM.yy` (10 / 221) and `dd.MM.yyyy` (1 / 127). Time parts appear only in DateTime fields (24-hour format).
- **Boolean** fields are rare (0 / 4), and no field uses RTF or HTML text interpretation.

### Layout properties missing from the spec

| Property | Host / corpus | Spec |
|---|---|---|
| **Print at bottom of page** (group footer; set on the area or the section) | 10 / 217 | missing. **Q30** |
| **Keep group together** (group option) | 4 / 27 | §8.3 of the architecture only keeps the header with the first details. **Q30** |
| Area-level Keep Together (see above) | 27 / 85 (details) | missing. **Q30** |
| New page after (group header/footer), conditional new page after (26 / 93) | ✓ | ✓ |
| Suppress if duplicated | 12 / 94 | ✓ |
| Borders on text and field objects, background colour | 11 / 114, 26 / 170 | ✓ (`border*`, `backColor`) |
| Underlay, page number reset | 0 / 1 each | ✓ |

### Not used anywhere (confirms the first inventory or narrows the MVP)

Embedded fields in text objects, multi-column details, paragraph line spacing other than single, indents (0 / 2), tab stops (0 / 9), text rotation, vertical alignment other than top, on-demand subreports, data-bound picture locations, group selection, date grouping, descending sorts in host reports (0 / 11), RTF/HTML text, lines that are not closed at page breaks, "extend to bottom of section".

### Fonts

- Host reports use **Arial only**: 10 pt in all 55 reports, plus 9, 11 and 8 pt. Times New Roman appears in 2.
- The corpus also uses the face name **"Arial (W1)"** in 53 reports (419 objects). The first inventory, which read the engine API, reported these objects as Microsoft Sans Serif: GDI falls back to it because no font of that name exists. Corpus only: **Q35**.
- 3 host text objects end in a one-character run in another font (a trailing space in Consolas). The converter drops trailing whitespace runs; no rich text is needed.

### Page setup

A4 portrait 44 / 425, A4 landscape 2 / 97, **"default paper size" 9 / 21** (the printer's paper), Letter 0 / 2. The hosts' only printer uses A4 (M-01), so the converter writes A4 for "default". Margins vary per report and are copied.

## New questions for the spec (decided as recommended, spec v1.2)

The plan requires new items to go to the spec as questions before WP2/WP3. Recommendations are given; the owner decides (spec §13).

- **Q30 – Layout properties found in host reports.** Recommendation: add to the MVP:
  - `printAtBottomOfPage` on group footer sections (10 host reports);
  - `keepTogether` on the area: details or group with all its subsections (27 host reports);
  - `keepTogether` on the group: keep the whole group on one page when it fits (4 host reports).
- **Q31 – Report options with semantic effect.** Recommendation: three report-level attributes, written by the converter and pinned by K8 cases:
  - `dateTimeAsDate` (Convert Date-Time to Date, 42 host reports): the binder types such columns as Date;
  - `convertOtherNullsToDefault` (16);
  - `caseInsensitiveStrings` (18). K10 checks it against SQL Server's collation for pushed-down filters.
- **Q32 – Default number and date formats.** 43 host reports show numbers in Crystal's "system default" format. Recommendation: K8 pins the default for Number, Currency and Date fields in de-DE (decimals, thousands separator, negatives); the converter writes an explicit format for every field, so the engine needs no hidden defaults beyond `ToText`.
- **Q33 – Planned features without any use.** Recommendation:
  - drop **embedded fields in `Text`** from the MVP (0 reports); this also removes the need for `{{` escaping (Q22);
  - drop **`justify`** from the MVP (0 host reports, 1 corpus report). AD17 becomes moot until a report needs it;
  - drop **multi-column details** (Q10) entirely and remove the column-cursor abstraction from AD19.
- **Q34 – Link type "Advance".** 43 corpus reports and 1 host report have links that RAS reports as `Advance`; the engine API reports them as `Equal`. Recommendation: K15 settles it with Crystal's generated SQL for the host report (`RowsetController.GetSQLStatement` with a database logon; without one the call hangs). Until then the converter treats them as inner joins and lists them in the conversion log.
- **Q35 – Font "Arial (W1)".** Corpus only (53 reports). Recommendation: phase 2. Confirm with a print what Crystal draws, then map the name in the converter.

## Consequences

1. The host subset needs fewer features than the corpus: 14 functions; no `Previous`/`Next`; only DB-field subreport links; no embedded fields, justify or multi-column. This shortens WP3 and WP8 for M1–M3.
2. New items for WP2 and WP8 (if Q30 and Q31 are accepted): `printAtBottomOfPage`, area-level and group-level `keepTogether`, and three report options.
3. The converter (WP13) gets new rules:
   - Hide → suppress;
   - object `keepTogether` defaults to true;
   - Crystal number options → .NET format sections;
   - "default paper" → A4;
   - drop trailing whitespace runs in other fonts.
4. K15 builds on the RAS XML dump instead of the engine API.
