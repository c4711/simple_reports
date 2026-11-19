# Check K10 – WHERE pushdown on SQL Server vs. Crystal's own record selection

Status: **passed with a revised rule: push what Crystal pushes, in SQL Server's semantics, and always re-evaluate the whole selection in memory (AD33 replaces AD7 and the trust rule of AD12)** · Date: 2026-11-19 · Plan: [implementation_plan.md](../implementation_plan.md) §2, group B

## Question

Does WHERE pushdown give the same rows as in-memory filtering on SQL Server (AD7, AD13)? K7 and K8 added three questions:

- how case-insensitive comparison (Q31, 18 host reports) and "convert null to default" (48 of 55 host reports) behave when the database filters;
- what "Convert Date-Time to Date" (Q31, RK23) does against a real database;
- what Crystal itself sends to SQL Server.

## Setup

- **Database:** synthetic database `SrK10` on the dev PC's SQL Server Express 2025 (`spikes/K10_pushdown/schema.sql`).
  - Database collation `Latin1_General_CI_AS`, as in the host database.
  - One table with 24 rows and columns of the types the host database uses: `nvarchar`, `float`, `int`, `decimal`, `datetime2`, `datetime`, `bit`.
  - The data has the edge cases: nulls in every column, case variants, umlauts, `ß`/`ss`, precomposed and combining `é`, trailing and leading blanks, the empty string, `%`/`_`/`[` in values, ties like 1.005, times just before and after midnight.
- **Prototype:** `K10.Crystal` (throw-away). It builds a report through in-process RAS that reads the table through **ODBC Driver 18, as the hosts do**. For each case it records three row sets:
  - **F:** Crystal evaluates the selection as a formula on every row, in memory. This is Crystal's formula semantics.
  - **S:** Crystal runs the selection as the report's record selection, which is what a host report really prints. It also records the SQL Crystal generated (`RowsetController.GetSQLStatement`).
  - **O:** the planned translator's WHERE, run directly on SQL Server. It is written "correctly" for Crystal's semantics: a `COLLATE` clause when case-sensitive, `ISNULL()` when nulls convert to defaults.
  
  `compare.py` evaluates them.
- **Cases:** 63 selection formulas (`cases.tsv`):
  - strings: `=`, `<>`, `<`, `>`, ranges, lists, `startswith`, `like` with wildcards in data and pattern, `IsNull`, `not`, `Len`, `Trim`;
  - numbers, `Round`, `\`, `Remainder`, arithmetic;
  - booleans;
  - Date and DateTime comparisons and ranges on `datetime2` and `datetime`;
  - `and`/`or` combinations with nulls.
- **Option sets:**
  - `ci1`: template default, case-insensitive;
  - `ci0`: case-sensitive;
  - `nd1`: convert null to default;
  - `todate`: Date-Time to Date.

  That makes 252 case runs. All row sets and the SQL are in `spikes/K10_pushdown/results.md`.

## Results

### 1. Crystal pushes the selection and then re-checks it in memory

- **What Crystal pushes:** field-vs-constant comparisons, ranges, lists, `startswith`/`like` (as `LIKE`), `IsNull`, booleans, and `and`/`or`/`not`. `not (n > 0)` becomes `n <= 0`.
- **Dates:**
  - Date comparisons on DateTime columns become **day ranges**: `{d} = Date(2026,1,31)` → `d >= '2026-01-31' AND d < '2026-02-01'`.
  - DateTime equality becomes a **one-second range**, and the upper bound of a DateTime range becomes `< t + 1 s`. Crystal's DateTime resolution is the second.
- **Not pushed:** function calls and arithmetic (`Len`, `Trim`, `Round`, `Year`, `\`, `Remainder`, `n * 2`). Crystal evaluates these only in memory.
- **The result is the intersection** of the rows the pushed WHERE returns (with SQL Server's semantics) and the rows where the formula is true (with Crystal's semantics). Evidence: the plain translation, which writes the same predicates as Crystal's WHERE, intersected with F equals S in all 252 runs, apart from the two deliberate variants named in §2.
  - `startswith "a%"` is pushed unescaped as `LIKE N'a%%'`, which is broader than the formula, yet Crystal still returns only the row the formula accepts.

### 2. Where pushdown and formula disagree, Crystal's output follows the database

- **Template default (`ci1`)** and **Date-Time to Date (`todate`):** S = F in all 63 cases. SQL Server's `Latin1_General_CI_AS` agrees with Crystal's formula semantics (NLS) on every string case:
  - case;
  - `ß` = `ss`, `Straße` = `Strasse`;
  - precomposed `é` = combining `é`;
  - trailing blanks.
- **Case-sensitive (`ci0`, 37 of 55 host reports):** 2 of 63 differ. `{s} <> "abc"` and `not ({s} = "abc")` lose `ABC` and `Abc`: the formula says they differ, but the database's case-insensitive `<>` removes them before Crystal sees them. Equality cases still agree, because the in-memory check removes the extra rows the database returns.
- **Convert null to default (`nd1`, 48 of 55 host reports):** 9 of 63 differ. The formula treats a null as "" / 0 / false / the default date and accepts the row. The pushed WHERE has already dropped it (`s = ''`, `s <> 'abc'`, `s <= 'abc'`, `n <= 0`, `b = 0`, `b <> 1`, `d < …`, `d <= …`, `not`).
- So a **"correct" translation with Crystal's semantics** (O, with `COLLATE` and `ISNULL`) reproduces the formula, **not** what the host reports print. The plain translation in the database's own semantics, intersected with the formula, reproduces Crystal in every case. The only exceptions are two deliberate variants: a pushed `ROUND()`, which Crystal does not push (SQL's float `ROUND(1.005, 2)` gives 1.00, Crystal's 1.01), and an extra null guard.

### 3. Nulls under `or`

With the formula alone, `{i} = 2 or {n} > 0` is null for a row with `i` null and `n` = 3 (Crystal stops at the first null, K8), while SQL's `OR` returns the row. Because Crystal re-checks in memory, its output drops the row. The intersection model covers this without any null guard in the SQL.

### 4. Strings from the database lose trailing blanks

`Len({s}) > 3` is false for `"abc "`: Crystal removes trailing blanks from database strings when it reads them. K8 shows the same for DataSet strings (`"  pad  "` has length 5). Literals keep their blanks.

### 5. "Convert Date-Time to Date" does not act at run time

- **At run time:** the option changes none of the 63 cases, and none of 5 extra cases that test the time part directly (`ToText({d})`, equality with a DateTime, `<` with a time of day). This is the same as with DataSets (K8).
- **What the corpus shows:** reports with the option store most date columns as **Date fields** in the report itself (host reports with the option: 667 Date and 338 DateTime fields; without it: DateTime only).
- **Conclusion:** the option takes effect when Crystal maps the database fields (designing or verifying the report), and the stored field type decides at run time. **The converter must copy each field's stored type, not the report option.** This narrows RK23: snapshot rendering (AD28) gets the same stored types. One open item: confirm on a host report that a stored Date field over a `datetime` column drops the time when printed (S3/K15).

### 6. Other observations

- `GetSQLStatement` shows `SELECT DISTINCT`, but the executed query keeps duplicate rows: a table with rows 1, 1, 2 prints three rows. The shown SQL is a description, not the exact statement.
- Date literals as strings depend on the server's language (`'2026-01-31'` failed for `datetime` under German settings). The translator passes values as parameters (§7.3), so this does not apply to it; Crystal uses ODBC `{ts …}` escapes.

## Consequences

1. **New decision AD33 – Pushdown as Crystal does it, plus a full in-memory re-check.** It replaces AD7 and the "a conjunct is applied in one place" rule of AD12:
   - Core pushes **exactly the predicates Crystal pushes**: field-vs-value comparisons, ranges, lists, `startswith`/`like`, `IsNull`, booleans, `and`/`or`/`not`, Date as day ranges, DateTime with second resolution. It writes them **in the database's own semantics**: no `COLLATE`, no `ISNULL`, values as parameters.
   - Functions and arithmetic stay in memory.
   - **The engine always evaluates the whole selection in memory** on the fetched rows, with `CrystalSemantics`.
   - The result equals Crystal's output, including its database-dependent effects (case-sensitive reports on a case-insensitive database, null conversion). Escaping `LIKE` wildcards is allowed, because it only narrows the WHERE to rows the formula needs anyway.
   - `FetchResult.AppliedFilters` remains, but only as information for diagnostics; correctness no longer depends on it.
   - Providers without pushdown (in-memory, CSV) return F. For those sources this is the documented behaviour.
2. **T-SQL-03 changes:** the reference is Crystal's record selection (S), not "pushed = in memory". K10's 63 cases × 4 option sets become the first golden cases; CrystalBridge can regenerate them.
3. **`CrystalSemantics` / Data:**
   - trailing blanks are removed from database and DataSet strings on read;
   - DateTime values have second resolution. A conformance case is still needed for rounding vs. truncation of fractional seconds (WP3).
4. **Q31 revised:** `dateTimeAsDate` is not a report option. Each field in `<Data>` carries the type Crystal stored (Date or DateTime), and the binder converts a `datetime` column to Date when the field says so (spec §3.6, §5; AD32).
5. **RK23 narrowed** to one confirmation on a host report.
