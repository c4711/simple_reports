# Check K5 – Generating formula reports for the conformance suite through RAS

Status: **passed** · Date: 2026-11-18 · Plan: [implementation_plan.md](../implementation_plan.md) §2, group A

## Question

Can CrystalBridge generate reports with formula fields and test data through in-process RAS (Crystal Reports for Visual Studio, no RAS server), let Crystal evaluate the formulas, and export the results as text? This is the mechanism behind `CrystalBridge eval-formulas` and the formula conformance suite (Q26, test plan §4.2).

## Setup

- Prototype: `spikes/K5_formulas/` (throw-away). `K5.Crystal` (net48 x64) takes SAP's blank item template, adds a DataSet as data source, adds one formula field per test case plus a field object in the Details section, and exports CSV and text.
- Test data: one record of table `T` with `n1 = 7`, `n2 = 2`, `n3 = −2.5`, `s1 = NULL`, `s2 = "abc"`, `d1 = 2026-01-31` (`DateTime` column), `c1 = 1234.5` (`decimal`).
- 14 synthetic formulas (`cases.tsv`).

## Mechanism that works

1. `ReportDocument.Load(blank template)`, then `ReportClientDocument`. Creating a report from scratch (`New()`) needs a RAS server, as K2 already showed.
2. Data source:
   ```csharp
   rcd.DatabaseController.AddDataSource(DataSetConverter.Convert(dataSet))
   ```
   `DataSetConverter.AddDataSource(ReportClientDocument, DataSet)` cannot be used with Crystal Reports for Visual Studio, because the object is a `ReportClientDocumentWrapper`.
3. Formula field: `DataDefController.FormulaFieldController.Add(new FormulaField { Name, Text, Syntax = Crystal, Type })`.
4. Field object: `ReportObjectController.Add(new FieldObject { DataSourceName = "{@name}", FieldValueType, … }, detailSection, -1)`.
5. Export with `ExportFormatType.CharacterSeparatedValues` (tab as separator). This gives **one row per record, one column per formula, formatted the way Crystal displays the field**, which is exactly what the conformance suite compares. The `Text` export gives the same values with page layout.

All 14 formulas were accepted and evaluated. One generated report evaluates any number of cases at once (one formula and one column per case).

## Results (also first conformance data for K8)

The PC's regional settings are German.

| Formula | Crystal result | Note |
|---|---|---|
| `Round(2.5)` | `3,00` | half away from zero (as assumed in Q26) |
| `Round({T.n3})` (−2.5) | `-3,00` | half away from zero |
| `ToText(1234.5)` | `1.234,50` | default 2 decimals, culture separators |
| `ToText({T.d1})` | `31.01.2026  00:00:00` | **a DataSet `DateTime` column becomes a Crystal DateTime**, not a Date; note the two spaces |
| `{T.n1} \ {T.n2}` | `3,00` | integer division |
| `Remainder({T.n1}, 3)` | `1,00` | |
| `IsNull({T.s1})` | `Wahr` | **boolean display text is localised** |
| `{T.s2} = "ABC"` (s2 = "abc") | **`Wahr`** | **string comparison case-insensitive** in this report; probably the report option "Database Server is Case-Insensitive"; to be pinned in K8 |
| `CStr(1/3)` | `0,33` | |
| `Truncate(-2.7)` | `-2,00` | |
| `Mid("Hallo Welt", 2, 3)` | `all` | |
| `ToText({T.c1}, 2)` | `1.234,50` | |
| `"[" + {T.s1} + "]"` (s1 = NULL) | *(empty)* | a null makes the whole expression null (no "convert null to default") |
| `{T.n1} / {T.n2}` | `3,50` | default number format: 2 decimals |

## Consequences

- **eval-formulas is feasible as planned.** The template fallback is not needed.
- **Conformance case format:** each case must declare the report options that change semantics (case sensitivity, "convert null to default") and the culture. The harness sets them on the generated report.
- **Date inputs:** a DataSet column is always a DateTime in Crystal. Cases that need a Crystal `Date` construct it in the formula (`Date({T.d1})`), or declare the input as a formula value.
- **New Q26 facts for K8:** booleans display as localised words; string comparison can be case-insensitive depending on a report option; DateTime default format with two spaces. The converter must carry the case-sensitivity report option.
