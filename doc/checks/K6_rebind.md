# Check K6 – Crystal reference rendering from a DataSet snapshot

Status: **passed; one consequence for how snapshots are taken** · Date: 2026-11-18 · Plan: [implementation_plan.md](../implementation_plan.md) §2, group A

## Question

Does Crystal's `SetDataSource(DataSet)` give the same output as the live database for host reports with joined tables and subreports (Q7)? This decides whether `CrystalBridge render` can feed Crystal the same data snapshot as SimpleReports.

## Setup

- Prototype: `spikes/K6_rebind/` (throw-away). `K6.Crystal` (net48 x64):
  1. renders a report against the live database;
  2. loads every table of the main report and of each subreport completely into a DataSet. The DataTables are named like the report's tables, i.e. the aliases; the physical names come from `Table.Location`;
  3. binds the DataSets with `SetDataSource` (main report and every subreport);
  4. renders again.

  Both renders go through Crystal's print path to the 600 dpi reference printer (AD27). The text is compared with the K2 line tool.
- Data: the local test copy of the host database (SQL Server Express, Windows authentication).
- Reports: three host reports, copied to `local/` and named R1–R3 here (names stay local, spec §10):

| | Tables | Subreports | Parameters |
|---|---|---|---|
| R1 | 7 (two tables used twice under an alias) | 4 | 2 prompted, plus subreport links |
| R2 | 3 | 1 | subreport link only |
| R3 | 5 | – | – (record selection) |

## Results

| Report | Pages live / DataSet | Text lines live / DataSet | Identical text | Max position difference |
|---|---|---|---|---|
| R1 | 1 / 1 | 27 / 27 | 27 | 0.000 pt |
| R2 | 1 / 1 | 20 / 20 | 20 | 0.000 pt |
| R3 | empty / empty | – | – | – |

- **Rebinding works:** joined tables, aliases (a table used twice), four subreports, prompted parameters and subreport links all give byte-identical text output.
- **Control:** with every string value in the DataSet marked with `#`, the DataSet render shows the marks (4 lines) and the live render does not. Crystal really reads the DataSet and does not query the database again.
- **R3 is empty both live and from the DataSet.** Its tables are **staging tables** that the host application fills just before it prints the report. In the test copy they hold nothing for this report. R1's main table is also such a staging table; it happened to contain data from an earlier run.
- Loading whole tables is fast enough for the test copy (largest table 12,890 rows, about 1 s per report).
- K5 showed that a DataSet `DateTime` column becomes a Crystal DateTime. In R1 and R2 this caused no visible difference.

## Consequences

1. **Q7 confirmed:** `CrystalBridge render` binds the snapshot with `SetDataSource`. The live-database fallback is only needed when a report cannot be rebound (none found).
2. **Snapshots must be taken when the host runs the report.** Many host reports read staging tables that the host fills just before printing. A snapshot taken later from the database, as `export-data` was planned, misses that data. Recommendation (decision D-K6):
   - the **host helper module** (spec §17) gets a **capture mode** (switched on per host by configuration, test systems only). Right before it would print a report, it writes the report's tables, already filtered by the record selection where possible, plus the parameter values to a snapshot file in `local/`;
   - `CrystalBridge export-data` stays for reports that read only permanent tables.
3. **Snapshot content:** only the tables and columns the report uses (from `<Data>`), not whole tables. The DataTables are named like the report's table aliases.
4. **Date vs. DateTime:** the snapshot stores the SQL type of each column, so `render` can tell `date` from `datetime`. Whether Crystal formats a rebound `date` column like the live one is checked on a report that displays a pure date column (T-CB-02).
