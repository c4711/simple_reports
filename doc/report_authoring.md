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
  <Options suppressIfNoRecords="true"/>
  <Parameters><!-- ... --></Parameters>
  <Data><!-- ... --></Data>
  <SampleData format="json"><!-- ... --></SampleData>
  <RecordSelection><!-- ... --></RecordSelection>
  <Formulas><!-- ... --></Formulas>
  <Styles><!-- ... --></Styles>
  <Groups><!-- ... --></Groups>
  <Sort><!-- ... --></Sort>
  <Summaries><!-- ... --></Summaries>
  <RunningTotals><!-- ... --></RunningTotals>
  <Sections><!-- ... --></Sections>
</Report>
```

Only `<Sections>` is required; all other top-level elements are optional. The order shown above is the usual one; inside a `<Subreport>` it is mandatory.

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

- `size`: `A3`, `A4` (default), `A5`, `Letter`, `Legal`, `FanfoldGerman`, or `FanfoldGermanLegal`.
- `width` and `height`: Custom paper size, given together and instead of `size`, in portrait orientation (for example, shipping labels 100 mm wide and 60 mm high: `width="60mm" height="100mm" orientation="landscape"`).
- `orientation`: `portrait` (default) or `landscape` (swaps width and height).
- `margins`: One length for all four sides, or four lengths in the order top, right, bottom, left (default 0).

### `<Options>`

Controls report-level semantics (all optional):

- `suppressIfNoRecords="true"` — Suppresses all output (0 pages) when no rows match the record selection. Without it, a report without rows prints each section once, details included, with null fields (as Crystal does); use `suppressBlank="true"` or a `suppress` condition with `IsNull(…)` to hide them.
- `convertNullToDefault="true"` — Database `NULL` values become the default of their type (`0`, `""`, `false`).
- `convertOtherNullsToDefault="true"` — Null formula results become the default of their type.
- `caseInsensitiveStrings="true"` — String comparison in formulas and the record selection ignores case.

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
    <Field name="Paid" type="boolean"/>
  </Table>
  <Table name="customers" alias="cust">
    <Field name="CustomerNo" type="number"/>
    <Field name="Name" type="string"/>
    <Field name="Country" type="string"/>
  </Table>
  <Link from="inv.CustomerNo" to="cust.CustomerNo" type="inner"/>
</Data>
```

- With SQL Server (`ReportConnection`), SimpleReports builds a parameterized `SELECT` with `INNER JOIN` / `LEFT OUTER JOIN` (`type="inner"`, the default, or `type="leftOuter"`).
- With `TableDataProvider` / `CsvDataProvider`, SimpleReports executes the same joins in memory via hash join.
- With single-table `Report.SetData(...)` or CLI `--data`, rows are already flat with column names `alias.field` (or plain `field` when a `DataTable` is named like the alias).

### `<SampleData>`

Embeds inline JSON or CSV test rows directly in the `.report.xml` file for design-time previewing and CLI validation:

```xml
<SampleData format="json"><![CDATA[
  [
    { "inv.InvoiceNo": "INV-1", "inv.CustomerNo": 10, "inv.Date": "2026-11-01", "inv.Amount": 120.00, "inv.Paid": true, "cust.CustomerNo": 10, "cust.Name": "Acme Corp", "cust.Country": "DE" }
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

Formulas support `if ... then ... else`, `Select ... Case ... Default`, `IIf`, arithmetic/comparison/logical operators (`and`, `or`, `not`, `in`, `like`, `startswith`), string concatenation (`&` or `+`), and a rich standard function library (`ToText`, `Round`, `Date`, `Year`, `Left`, `Mid`, `Trim`, `UpperCase`, `IsNull`, `Previous`, `Next`, `GroupName`, `PageNumber`, `TotalPageCount`, `PageNofM`, `RecordNumber`, `OnFirstRecord`, `OnLastRecord`, etc.). Run `sr functions` for the complete list.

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

- **`<Summaries>`** (`fn="sum|count|average|minimum|maximum"`, `scope="report|<GroupName>"`) are precomputed over the entire group or report before layout begins. Because they are known upfront, you can display them in **headers** (e.g., showing a customer's total in `<GroupHeader>`).
- **`<RunningTotals>`** accumulate record-by-record during evaluation and support conditional evaluation (`evaluate="none|change|group|formula"`) and resets (`reset="none|change|group|formula"`). The default `none` means every record counts and the total never resets. The other values need their condition: `evaluateOn` / `resetOn` (the field whose change counts), `evaluateGroup` / `resetGroup` (a group name), or `evaluateFormula` / `resetFormula` (a boolean formula). Ideal for running balances, conditional VAT buckets per tax rate, or sequential counters.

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
| `<Text>` | Static text | `x`, `y`, `w`, `h`, `style`, `font`, `size`, `bold`, `italic`, `underline`, `strike`, `color`, `backColor`, `align`, `vAlign`, `canGrow`, `maxLines`, `keepTogether`, `border`, `borderColor`, `padding` |
| `<Field>` | Dynamic value (field, parameter, formula, summary, or inline expression) | Same as `<Text>`, plus `value="..."`, `format="..."`, `nullText="..."`, `suppressIfDuplicated="true"` |
| `<Line>` | Horizontal or vertical rule | `x1`, `y1`, `x2`, `y2`, `width`, `color`, `style` (`solid`/`dash`/`dot`), `toSection` (name of the section where a vertical line ends) |
| `<Box>` | Rectangle or rounded box (border and/or fill) | `x`, `y`, `w`, `h`, `width`, `color`, `style` (of the border), `backColor` (fill), `cornerRadius`, `toSection` (name of the section where the bottom edge lies) |
| `<Image>` | Raster image (PNG, JPEG, BMP) | `x`, `y`, `w`, `h`, `src="relative/path.png"`, `fit` (`fill`/`contain`/`none`; default `fill`) |
| `<Subreport>` | Embedded child report | `name`, `x`, `y`, `w`, `h`, `suppressBlank`, `border`, `borderColor`, `<SubreportLink>`, plus its own `<Parameters>`, `<Data>`, `<RecordSelection>`, `<Sections>`, etc. |

### Conditional Formatting (`<Conditional>`)

Both sections and elements accept child `<Conditional property="...">formula</Conditional>` rules:

- On **sections**: `suppress`, `suppressBlank`, `keepTogether`, `newPageBefore`, `newPageAfter`, `resetPageNumberAfter`, `printAtBottomOfPage`, `underlay` (all boolean), `backColor` (`#RRGGBB`).
- On **`<Text>` / `<Field>`**: `suppress`, `color`, `backColor`, `bold`, `italic`, `underline`, `strike`.
- On **`<Line>`**: `suppress`, `color`.
- On **`<Box>`**: `suppress`, `color`, `backColor`.
- On **`<Image>` / `<Subreport>`**: `suppress`.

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
3. `<GroupHeader group="Name">` — At the start of each group (outermost first). Supports `repeatOnNewPage="true"`.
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
- `underlay="true"`: Prints a section behind subsequent sections (useful for watermarks or full-page letterheads).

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
