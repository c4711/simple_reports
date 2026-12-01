# WP26 – Report templates for Q42 and Q43

Status: **done 2026-12-01: `clip_on` made by the owner; the templates for Q43 are not possible in this designer and not needed (measured on the host reports instead)** · Plan: [implementation_plan.md](../implementation_plan.md) §4.1 (WP26.2, WP26.3)

## Why by hand

Two report settings decide what WP26.2 and WP26.3 must build, and Crystal's SDK (RAS) can neither read nor set them:

- **Allow Field Clipping** of a number field (spec Q42);
- **Suppress Printing If No Records** of a report (spec Q43).

The clipping setting was made in the designer, on a base report that the generator `spikes/WP26_templates` (throw-away) writes with synthetic data. All files are in `local/wp26/`; `.rpt` files are never committed.

**Suppress Printing If No Records cannot be set here.** Crystal Reports for Visual Studio 13.0.39 has no such box in *Report Options* (owner, 2026-12-01). The label exists only in the resources of the old COM designer component, whose API has no property for it either; RAS and the engine API have none. The Section Expert's *Suppress Blank Section* (Leere Sektion unterdrücken) is another setting: it hides a section whose objects are empty, and is `suppressBlank` in SimpleReports. The flag can come from reports made with the full Crystal Reports product.

## Template 1: `clip_on.rpt`

1. *File → Open → File…* and choose `local\wp26\clip_on.rpt`. The Crystal designer opens. If it opens as binary: close it, click the arrow beside the dialog's *Open* button, choose *Open With…* and the Crystal Reports designer.
2. The section *Details* (Detailbereich) holds three columns of nine fields each: left Number, middle Currency, right Integer. All fields of one column must be changed.
3. Select the **left** column: click the top field, then hold *Ctrl* and click the other eight (or draw a frame around the column with the mouse).
4. Right-click one of the selected fields → *Format Multiple Objects…* (*Mehrere Objekte formatieren*).
5. Tab **Number** (Zahl) → button **Customize…** (Anpassen).
6. In the window that opens, tab **Number** (Zahl): tick **Allow Field Clipping** (*Abschneiden von Feld zulassen*). If the box is grey-filled (mixed), click until it shows a tick. Change nothing else.
7. *OK*, *OK*.
8. Repeat steps 3–7 for the **middle** column (Currency) and the **right** column (Integer).
9. Check: click one field in each column → right-click → *Format Object…* → Number → Customize: the box is ticked. *Cancel*.
10. *File → Save* (Ctrl+S). If Crystal asks whether to save data with the report: **No**.

If step 4 offers no Number tab for a column, format its nine fields one by one with *Format Object…*.

## Check the result

Close the reports in Visual Studio, then run in PowerShell, in the repository folder:

```powershell
.\spikes\WP26_templates\WP26.Crystal\bin\Release\net48\WP26.Crystal.exe check .\local\wp26
```

(Build it first if it is missing: `dotnet build spikes\WP26_templates\WP26.Crystal -c Release`.) It prints each report to a PDF in `local\wp26`. The templates are right when:

| Line | Expected |
|---|---|
| `clip_base rows=3` | as below; `clip_base_3.pdf` shows `#` in the narrow fields |
| `clip_on rows=3` | `clip_on_3.pdf` shows **no** `#`; the narrow fields show cut-off digits |

## Measured (2026-12-01)

Crystal 13.0.39, de-DE, printed to "Microsoft Print to PDF"; Arial 10 pt.

- **Q42, default (off in a new report):** Number, Currency and Integer fields that are too narrow print `#` characters in place of the number; the number of `#` grows with the field width (1 at 10 pt, 3 at 20 pt, 5 at 30 pt, 7 at 40 pt, 9 at 50 pt, 10 at 60 pt). `1.234.567,89` first prints at 70 pt, `-1.234,50` at 50 pt, `12.345` at 40 pt, `7,00` at 30 pt. The exact rule comes with WP26.2.
- **Q43, default (off):** without records Crystal prints one page with report header, page header, report footer and page footer; the subreport of `norecords_sub_base` prints its rows.
- **Q42, clipping on (`clip_on`):** no `#`; the number is cut off at the **left**, because it is right-aligned: `1.234.567,89` prints as `67,89` at 20 pt and `-1.234,50` as `34,50`. It can look like a valid, wrong number.
- **Q43, host reports:** all 46 printed live, read-only, with the selection `1 = 2` (no records; parameters get dummy values; `WP26.Crystal scan`, results in `local/wp26/empty.tsv`):

| Result | Reports | With a group | With subreports |
|---|---|---|---|
| nothing printed (no print job) | **33** | 32 | 6 |
| printed (11 with one page, 1 with two) | **12** | 3 | 0 |
| did not run (wrong table name, WP25) | 1 | 1 | 0 |

- **Cause.** Most likely the flag itself: no setting that could be read explains it. Generated reports with a group, also with a page break or page number reset after the group, keep group together, a repeated group header or a suppressed group header, all print without records; four of the 33 still print nothing when their page breaks, keep-together and repeated headers are switched off (that the keep-group and repeat switches took effect was not verified). Not excluded: a cause in the live database access. Crystal still reports one page for them (`GetLastPageNumber`), so the missing print job is the only sign.
- **Not measured:** a main report without records whose report footer holds a subreport with records. No host report has that case, so the rule of architecture §10 (0 pages) stays as it is.

## Consequence for WP26.3

No template is needed. `<Options suppressIfNoRecords="true"/>` is set where the empty run prints nothing. The probe can run in `CrystalBridge extract` when a database is given, so the converter sets the option itself.
