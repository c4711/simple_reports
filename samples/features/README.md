# Feature samples

Example reports with synthetic data, one topic each. Together they use every element and every attribute of the report schema (a test checks this), so each feature can be seen in a report that renders. Start with the first two; the others go into one topic each.

| Sample | Shows |
|---|---|
| [01_minimal](01_minimal.report.xml) | The smallest report: one section with static text, no data. |
| [02_invoice_list](02_invoice_list.report.xml) | A list report: two linked tables, parameters, record selection, formulas, styles, two nested groups, sorting, declared summaries (also in a group header), page header and footer, conditional formatting, `nullText`, `suppressIfDuplicated`. |
| [03_running_totals](03_running_totals.report.xml) | Running totals with every evaluate and reset condition; `Previous`/`Next`, `RecordNumber`, `OnFirstRecord`/`OnLastRecord`, `TotalPageCount`. |
| [04_invoice_subreport](04_invoice_subreport.report.xml) | One invoice per page with its lines in a subreport: subreport link, the subreport's own data, formulas, groups, summaries and running total, suppressed blank subreport, page break after each invoice. |
| [05_layout](05_layout.report.xml) | Page layout: growing text, `maxLines`, Details a/b/c, keepTogether on elements, sections and areas, `suppressBlank`, a cover page, page numbers per group, a group footer at the bottom of the page, an underlay group header repeated on each page, a line and a box spanning sections. |
| [06_text_and_graphics](06_text_and_graphics.report.xml) | Fonts and font styles, alignment, borders, padding, fills, lines, boxes, images (`fill`, `contain`, `none`), styles, suppressed elements, and the properties a formula can set on each kind of element. |
| [07_formats_and_formulas](07_formats_and_formulas.report.xml) | Number, percent, date, time and boolean formats in the en-US culture; the formula language: `Select`/`Case`, `IIf`, text, date and math functions, `like`, `startswith`, `in`; the report options for string comparison and null results. |
| [08_custom_paper](08_custom_paper.report.xml) | Shipping labels on a custom paper size, landscape, one label per page; an underlay section; database nulls as default values. |
| [09_sample_data](09_sample_data.report.xml) | Rows inside the report with `<SampleData>`: JSON for the main report, CSV for a subreport; no data file needed. |

## Running a sample

Each report reads its rows from `<name>.data.json` next to it (a subreport from `<name>.<Subreport>.json`): a JSON array of objects whose properties are named `alias.field`, as declared in the report's `<Data>`. A report without such a file reads the rows of its `<SampleData>` (09_sample_data).

```text
sr validate 02_invoice_list.report.xml
sr render 02_invoice_list.report.xml --now 2026-11-24T09:00 --png --overlay
sr dump-layout 02_invoice_list.report.xml --now 2026-11-24T09:00 --out invoice_list.pagemodel.json
```

`sr render` writes the PDF (`02_invoice_list.pdf`); `--png` adds an image of each page (`02_invoice_list-1.png`, …) and `--overlay` one with the box and name of every element and section drawn on it (`02_invoice_list-1.overlay.png`). `sr dump-layout` writes the Page Model: every page with its positioned text lines, lines, boxes and images. From a host application, the same report renders to PDF, prints or opens in a preview through `ReportEngine` (package `SimpleReports`).

## Where to read more

- [doc/reference.md](../../doc/reference.md): every element and attribute, the formula functions and the diagnostic codes (generated, also printed by `sr reference`).
- `sr schema` prints the XSD, `sr functions` the formula language.

All names, addresses and amounts in these files are invented. The images in `images/` were drawn for these samples.
