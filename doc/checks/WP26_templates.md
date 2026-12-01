# WP26 – Report templates for Q42 and Q43

Status: **base reports generated and measured 2026-12-01; the three edited templates are open (owner)** · Plan: [implementation_plan.md](../implementation_plan.md) §4.1 (WP26.2, WP26.3)

## Why by hand

Two report settings decide what WP26.2 and WP26.3 must build, and Crystal's SDK (RAS) can neither read nor set them:

- **Allow Field Clipping** of a number field (spec Q42);
- **Suppress Printing If No Records** of a report (spec Q43).

They can only be set in the designer. The generator `spikes/WP26_templates` (throw-away) has written finished base reports with synthetic data, so only the setting itself has to be changed. All files are in `local/wp26/`; `.rpt` files are never committed.

| Base report | Save as | Setting to change |
|---|---|---|
| `clip_base.rpt` | `clip_on.rpt` | Allow Field Clipping **on** for all fields |
| `norecords_base.rpt` | `norecords_on.rpt` | Suppress Printing If No Records **on** |
| `norecords_sub_base.rpt` | `norecords_sub_on.rpt` | Suppress Printing If No Records **on** (main report) |

Do not edit the base reports: they are the reference for the default. `norecords_sub_source.rpt` is only an ingredient.

German labels of the designer are in brackets. They are taken from the designer's resource files of 13.0.39. The order and place of menu items were not tried out, so a menu may look slightly different.

## Preparation

1. Close any host solution in Visual Studio, so that nothing is added to it.
2. In the Explorer, open `local\wp26` in the repository and **copy** the three base reports. Rename the copies to the names in the table (`clip_on.rpt`, `norecords_on.rpt`, `norecords_sub_on.rpt`).
3. Start Visual Studio 2022 without a project ("Continue without code").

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

## Template 2: `norecords_on.rpt`

1. *File → Open → File…* and choose `local\wp26\norecords_on.rpt`.
2. Right-click an **empty** place of the design area → *Report* (Bericht) → **Report Options…** (*Berichtoptionen…*). The same entry is in the menu *Crystal Reports → Report*.
3. Under *General Settings* (Allgemeine Einstellungen), tick **Suppress Printing If No Records** (*Druck unterdrücken, wenn keine Datensätze ausgewählt sind*). Change nothing else.
4. *OK*, then *File → Save*. Saved data: **No**.

## Template 3: `norecords_sub_on.rpt`

1. Open `local\wp26\norecords_sub_on.rpt`. It is the same report with a subreport in the report footer.
2. Stay in the **main report** (tab *Main Report*); do not open the subreport.
3. Steps 2–4 of template 2.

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
| `norecords_on rows=0` | **no page or no PDF**, or an error line: that is the finding WP26.3 needs |
| `norecords_on rows=3` | 1 page, `ROW 1` to `ROW 3` |
| `norecords_sub_on rows=0` | open: whether the subreport's rows make Crystal print; this is the question |
| `norecords_sub_on rows=3` | 1 page |

If `norecords_on rows=0` still gives a page with headers and `clip_on` still shows `#`, the setting was not saved: check it again in the designer. If it is set there, report it; it is then a finding about Crystal.

Then tell Claude that the templates are ready. Nothing needs to be committed.

## Measured on the base reports (2026-12-01)

Crystal 13.0.39, de-DE, printed to "Microsoft Print to PDF"; Arial 10 pt.

- **Q42, default (off in a new report):** Number, Currency and Integer fields that are too narrow print `#` characters in place of the number; the number of `#` grows with the field width (1 at 10 pt, 3 at 20 pt, 5 at 30 pt, 7 at 40 pt, 9 at 50 pt, 10 at 60 pt). `1.234.567,89` first prints at 70 pt, `-1.234,50` at 50 pt, `12.345` at 40 pt, `7,00` at 30 pt. The exact rule comes with WP26.2.
- **Q43, default (off):** without records Crystal prints one page with report header, page header, report footer and page footer; the subreport of `norecords_sub_base` prints its rows.
