# SimpleReports Report Creation Reference

This guide explains how to author `*.report.xml` reports end-to-end — from page setup and data binding through formulas, banded sections, subreports, and the CLI/AI-agent iteration workflow.

For the exhaustive, auto-generated list of every XSD element, attribute, formula function, and diagnostic code, see the [Generated Reference](reference.md) (or run `sr schema`, `sr functions`, and `sr reference`).

---

## 1. Document Structure & Conventions

Every report is a single UTF-8 XML file named `<name>.report.xml` in the namespace `urn:simplereports:v1`:

```xml
<?xml version="1.0" encoding="utf-8"?>
<Report xmlns="urn:simplereports:v1" name="Invoice" version="1" culture="de-DE">
  <Page size="A4" orientation="portrait" margins="15mm 15mm 15mm 20mm"/>
  <Options .../>
  <Parameters>...</Parameters>
  <Data>...</Data>
  <SampleData format="json">...</SampleData>
  <RecordSelection>...</RecordSelection>
  <Formulas>...</Formulas>
  <Styles>...</Styles>
  <Groups>...</Groups>
  <Sort>...</Sort>
  <Summaries>...</Summaries>
  <RunningTotals>...</RunningTotals>
  <Sections>...</Sections>
</Report>
```

Only `<Sections>` is required; all other top-level elements are optional and appear in the order shown above.

### Units, Coordinates, and Colors

- **Units:** Lengths accept `mm`, `cm`, `in`, `pt`, or `tw` (twips, `1/20 pt`). A bare number without a unit is in `pt`. Mixing units is allowed (e.g., `mm` for positions/margins, `pt` for font sizes and line widths).
- **Coordinates:** Origin `(0, 0)` is the **top-left corner of the containing section** (inside the page margins). `x` increases right, `y` increases downward.
- **Colors:** Hex RGB `#RRGGBB` (e.g., `#1E293B`).
- **References in formulas & values:**
  - `{alias.field}` — database/data field
  - `{?ParamName}` — parameter
  - `{@FormulaName}` — named formula
  - `{#SummaryOrRTName}` — declared summary or running total

---

## 2. Page Setup & Report Options

### `<Page>`

```xml
<Page size="A4" orientation="portrait" margins="15mm 15mm 15mm 20mm"/>
```

- `size`: Standard paper sizes (`A3`, `A4`, `A5`, `Letter`, `Legal`, etc.) or `"custom"` with explicit `width` and `height` (for example, shipping labels: `size="custom" width="100mm" height="60mm"`).
- `orientation`: `portrait` (default) or `landscape`.
- `margins`: CSS shorthand — 1 value (`all`), 2 values (`top/bottom left/right`), or 4 values (`top right bottom left`).

### `<Options>`

Controls report-level semantics (all optional):

- `suppressIfNoRecords="true"` — Suppresses all output (0 pages) when no rows match the record selection. Without it, a report without rows prints each section once, details included, with null fields (as Crystal does); use `suppressBlank="true"` or a `suppress` condition with `IsNull(…)` to hide them.
- `convertNullFieldToDefault="true"` — Treats database `NULL` values as type defaults (`0`, `""`, `false`) in formulas.
- `convertOtherNullToDefault="true"` — Treats null values from formulas/parameters as defaults.
- `caseInsensitiveSql="true"` — Controls string comparison case sensitivity in formulas.

---

## 3. Data, Parameters, and Filtering

### `<Parameters>`

Declare typed inputs supplied by the host or `--param`:

```xml
<Parameters>
  <Parameter name="FromDate" type="date" default="2026-01-01"/>
  <Parameter name="CustomerId" type="number"/>
</Parameters>
```

Supported types: `string`, `number`, `currency`, `date`, `datetime`, `time`, `boolean`. Defaults use invariant formatting (`2026-01-01`, `12.50`, `true`).

### `<Data>`

Declares the tables, typed fields, and join links used by the report:

```xml
<Data>
  <Table name="invoices" alias="inv">
    <Field name="InvoiceNo" type="string"/>
    <Field name="CustomerNo" type="number"/>
    <Field name="Date" type="date"/>
    <Field name="Amount" type="currency"/>
  </Table>
  <Table name="customers" alias="cust">
    <Field name="CustomerNo" type="number"/>
    <Field name="Name" type="string"/>
  </Table>
  <Link from="inv.CustomerNo" to="cust.CustomerNo" type="inner"/>
</Data>
```

- With SQL Server (`ReportConnection`), SimpleReports builds a parameterized `SELECT` with `INNER JOIN` / `LEFT OUTER JOIN` (`type="inner"` or `type="left"`).
- With `TableDataProvider` / `CsvDataProvider`, SimpleReports executes the same joins in memory via hash join.
- With single-table `Report.SetData(...)` or CLI `--data`, rows are already flat with column names `alias.field` (or plain `field` when a `DataTable` is named like the alias).

### `<SampleData>`

Embeds inline JSON or CSV test rows directly in the `.report.xml` file for design-time previewing and CLI validation:

```xml
<SampleData format="json"><![CDATA[
  [
    { "inv.InvoiceNo": "INV-1", "inv.CustomerNo": 10, "inv.Date": "2026-11-01", "inv.Amount": 120.00, "cust.CustomerNo": 10, "cust.Name": "Acme Corp" }
  ]
]]></SampleData>
```

`sr render` and `sr dump-layout` fall back to `<SampleData>` when no `--data` file or `<name>.data.json` is present. Host applications (`ReportEngine`) ignore `<SampleData>`.

### `<RecordSelection>`

Filters rows using Crystal-compatible formula syntax (remember to XML-escape `<`, `>`, `&` as `&lt;`, `&gt;`, `&amp;`, or wrap in `<![CDATA[...]]>`):

```xml
<RecordSelection>{inv.Date} &gt;= {?FromDate} and not IsNull({inv.Amount})</RecordSelection>
```

When reading from SQL Server, eligible predicates are pushed down into a parameterized `WHERE` clause and re-checked in memory for exact parity.

---

## 4. Formulas, Summaries, and Running Totals

### `<Formulas>`

Reusable expressions referenced anywhere as `{@Name}`:

```xml
<Formulas>
  <Formula name="AmountNet" type="currency">Round({inv.Amount} / 1.19, 2)</Formula>
  <Formula name="Status" type="string">if {inv.Paid} then "Paid" else "Open"</Formula>
</Formulas>
```

Formulas support `if ... then ... else`, `Select ... Case ... Default`, `IIf`, arithmetic/comparison/logical operators (`and`, `or`, `not`, `in`, `like`, `startswith`), string concatenation (`&` or `+`), and a rich standard function library (`ToText`, `Round`, `DateAdd`, `DateDiff`, `Left`, `Mid`, `Trim`, `UpperCase`, `IsNull`, `Previous`, `Next`, `GroupName`, `PageNumber`, `TotalPageCount`, `PageNofM`, `RecordNumber`, `OnFirstRecord`, `OnLastRecord`, etc.). Run `sr functions` for the complete list.

### `<Groups>` and `<Sort>`

Records are ordered first by `<Groups>` (outermost to innermost), then by `<Sort>`:

```xml
<Groups>
  <Group name="ByCountry" on="{cust.Country}" sort="asc"/>
  <Group name="ByCustomer" on="{cust.Name}" keepTogether="true"/>
</Groups>
<Sort>
  <By field="{inv.Date}" direction="asc"/>
  <By field="{inv.InvoiceNo}" direction="desc"/>
</Sort>
```

> **Tip for determinism:** Include a unique tie-breaker column (such as an invoice ID or line number) as the final `<By>` element in `<Sort>` so row order is always deterministic regardless of database scan order.

### `<Summaries>` vs. `<RunningTotals>`

- **`<Summaries>`** (`fn="sum|count|average|minimum|maximum|distinctCount"`, `scope="report|<GroupName>"`) are precomputed over the entire group or report before layout begins. Because they are known upfront, you can display them in **headers** (e.g., showing a customer's total in `<GroupHeader>`).
- **`<RunningTotals>`** accumulate record-by-record during evaluation and support conditional evaluation (`evaluate="always|onFormula|onGroupChange"`) and flexible resets (`reset="never|onGroupChange|onFormula"`). Ideal for running balances, conditional VAT buckets per tax rate, or sequential counters.

---

## 5. Styles & Elements

### `<Styles>`

Define reusable typography and formatting presets with single inheritance via `basedOn`:

```xml
<Styles>
  <Style name="base" font="Arial" size="9pt" color="#1F1F1F"/>
  <Style name="heading" basedOn="base" bold="true"/>
  <Style name="money" basedOn="base" align="right" format="#,##0.00"/>
</Styles>
```

Elements inherit style attributes and can override any attribute locally.

### Visual Elements

| Element | Purpose | Key Attributes |
|---|---|---|
| `<Text>` | Static text | `x`, `y`, `w`, `h`, `style`, `font`, `size`, `bold`, `italic`, `underline`, `align`, `canGrow`, `maxLines`, `keepTogether`, `border`, `borderColor`, `fill`, `padding` |
| `<Field>` | Dynamic value (field, parameter, formula, summary, or inline expression) | Same as `<Text>`, plus `value="..."`, `format="..."`, `nullText="..."`, `suppressIfDuplicated="true"` |
| `<Line>` | Straight horizontal, vertical, or diagonal rule | `x1`, `y1`, `x2`, `y2`, `width`, `color`, `lineStyle` (`solid`/`dash`/`dot`), `endSection` (to span across sections) |
| `<Box>` | Rectangle or rounded box (border and/or fill) | `x`, `y`, `w`, `h`, `borderWidth`, `borderColor`, `borderStyle`, `fill`, `cornerRadius`, `endSection` |
| `<Image>` | Raster image (PNG, JPEG, BMP) | `x`, `y`, `w`, `h`, `src="relative/path.png"`, `scaling` (`contain`/`fill`/`none`) |
| `<Subreport>` | Embedded child report | `name`, `x`, `y`, `w`, `h`, `suppressBlank`, `<SubreportLink>`, plus its own `<Parameters>`, `<Data>`, `<RecordSelection>`, `<Sections>`, etc. |

### Conditional Formatting (`<Conditional>`)

Both sections and elements accept child `<Conditional property="...">formula</Conditional>` rules:

- On **sections**: `suppress` (boolean), `newPageBefore`, `newPageAfter`, `resetPageNumberAfter`, `backgroundColor` (`#RRGGBB`).
- On **`<Text>` / `<Field>`**: `suppress`, `color`, `fill`, `bold`, `italic`, `underline`, `strike`.
- On **`<Line>` / `<Box>` / `<Image>` / `<Subreport>`**: `suppress` (and color/fill where applicable).

Example:

```xml
<Field x="140mm" y="0" w="30mm" h="5mm" style="money" value="{inv.Amount}">
  <Conditional property="color">if {inv.Amount} &lt; 0 then "#C00000" else "#1F1F1F"</Conditional>
  <Conditional property="bold">{inv.Amount} &gt;= 1000</Conditional>
</Field>
```

---

## 6. Banded Sections & Pagination

Inside `<Sections>`, place bands in logical print order. You can declare **multiple sections of the same band type** (e.g., two `<Details>` sections: `Details a` and `Details b`) to stack optional rows, notes, or subreports cleanly:

1. `<ReportHeader>` — Once at the start of the report.
2. `<PageHeader>` — Top of every page (often conditionally suppressed on page 1 if `<ReportHeader>` carries the main title).
3. `<GroupHeader group="Name">` — At the start of each group (outermost first). Supports `repeatOnEachPage="true"`.
4. `<Details>` — Once per matching data record; once with null fields when there are no records.
5. `<GroupFooter group="Name">` — At the end of each group (innermost first). Supports `printAtBottomOfPage="true"`.
6. `<PageFooter>` — Anchored to the bottom of every page.
7. `<ReportFooter>` — Once after the last detail/group footer.

### Key Layout & Pagination Attributes

- `height`: Initial section height. Sections automatically grow vertically when `canGrow="true"` text/fields or `<Subreport>` elements expand.
- `keepTogether="true"`: Avoids splitting a section (or an entire `<Group>`) across a page break when it fits on a fresh page.
- `newPageBefore="true"` / `newPageAfter="true"`: Explicit page breaks (e.g., one invoice per page).
- `resetPageNumberAfter="true"`: Resets `PageNumber` to 1 after the section (useful for batch-printed multi-invoice runs).
- `suppressBlank="true"`: Collapses the section completely when none of its fields, texts, images and subreports prints. Lines and boxes do not count, so a section with only these stays. A `<Text>` or `<Subreport>` that is not suppressed always counts as content, also when it shows nothing.
- `underlayFollowing="true"`: Prints a section behind subsequent sections (useful for watermarks or full-page letterheads).

---

## 7. Subreports

Subreports are embedded directly inside the parent `.report.xml` file (no external file dependencies). Link a subreport to a parent field using `<SubreportLink>`:

```xml
<Details name="Lines" height="6mm">
  <Subreport name="OrderLines" x="0" y="0" w="170mm" h="5mm" suppressBlank="true">
    <SubreportLink parentField="{ord.OrderNo}" parameter="Pm-OrderNo" field="{line.OrderNo}"/>
    <Parameters>
      <Parameter name="Pm-OrderNo" type="number"/>
    </Parameters>
    <Data>
      <Table name="order_lines" alias="line">
        <Field name="OrderNo" type="number"/>
        <Field name="Item" type="string"/>
        <Field name="Qty" type="number"/>
      </Table>
    </Data>
    <RecordSelection>{line.OrderNo} = {?Pm-OrderNo}</RecordSelection>
    <Sections>
      <Details height="5mm">
        <Field x="0" y="0" w="15mm" h="5mm" value="{line.Qty}" format="0" align="right"/>
        <Field x="20mm" y="0" w="150mm" h="5mm" value="{line.Item}"/>
      </Details>
    </Sections>
  </Subreport>
</Details>
```

---

## 8. CLI & AI-Agent Authoring Workflow

SimpleReports is designed so both human developers and AI coding agents can author and verify reports in a fast, deterministic loop without a GUI designer:

1. **Discover the contract:**
   - `sr schema` prints the exact XSD.
   - `sr functions` lists every supported formula function and signature.
   - `sr samples --out samples` writes 9 complete example reports covering every schema feature.
2. **Author with `<SampleData>`:**
   - Put representative normal, empty, and edge-case rows directly in `<SampleData>` (or `<name>.data.json`).
3. **Validate statically with structured diagnostics:**
   ```powershell
   sr validate my_invoice.report.xml --format json
   ```
   Every error returns a stable `SRxxxx` code, exact line/column, and fix hint.
4. **Render with visual overlays and inspect:**
   ```powershell
   sr render my_invoice.report.xml --now 2026-11-15T10:00 --png --overlay
   ```
   Inspect `my_invoice-1.png` (final appearance) and `my_invoice-1.overlay.png` (magenta element boxes and dashed blue section boundaries) to catch clipping, overlaps, or misaligned columns immediately.
5. **Verify layout deterministically:**
   ```powershell
   sr dump-layout my_invoice.report.xml --now 2026-11-15T10:00 --out my_invoice.pagemodel.json
   ```
   Commit the report XML (and optionally a golden Page Model JSON) to Git so future edits are fully diffable and regression-tested.
6. **Check conditional branch coverage:**
   Add `--coverage` to `sr render` or `sr dump-layout` to verify that your test data exercises every `true`/`false` branch of your `<Conditional>` and `<RecordSelection>` formulas.

---

## Further Reading

- [Feature Samples](../samples/features/README.md) — 9 working reports demonstrating every feature.
- [Generated Reference](reference.md) — complete CLI, XSD, formula, and `SRxxxx` diagnostic catalog.
- [API Reference](api_reference.md) — integrating your reports into C# and VB.NET applications.
