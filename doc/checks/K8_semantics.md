# Check K8 – Crystal formula and formatting semantics (first conformance cases)

Status: **passed: 337 cases with stable Crystal results; semantics for nulls, rounding, comparison and default formats pinned** · Date: 2026-11-18 · Plan: [implementation_plan.md](../implementation_plan.md) §2, group B

## Question

Can Crystal's semantics be pinned down by letting Crystal evaluate synthetic formulas (spec Q26)? The check covers rounding, null handling, `ToText` and the default formats in de-DE, string comparison, integer division, coercion and dates. It adds the cases from K5 and K9, plus the report options from Q31 and the default formats from Q32. The pass criterion: at least 150 cases, each with a stable Crystal result and no contradictions.

## Setup

- Prototype: `spikes/K8_semantics/` (throw-away, built on K5).
  - `K8.Crystal` takes SAP's blank template and adds a DataSet with one synthetic record. It adds one formula field per case, or places a database field directly, saves and reopens the report, binds the DataSet with `SetDataSource`, and exports CSV.
  - Each report holds 30 cases. A chunk that fails is bisected down to the failing case, so a runtime error becomes that case's result.
  - `compare.py` compares the runs.
- **Cases:** `cases.tsv`, 337 synthetic cases in 9 groups:
  - rounding and arithmetic 43;
  - display rounding 28;
  - `ToText`/`CStr` 70;
  - nulls 35;
  - strings 56;
  - conversions 24;
  - dates 21;
  - control flow 24;
  - typed formula results and database fields shown with the default format 37.
- **Runs:** the template's defaults twice, to check stability. Then once each with:
  - case-insensitive comparison off (`ci0`);
  - "convert null field to default" on (`nd1`);
  - "convert other nulls to default" on (`ond1`);
  - Date-Time to Date (`todate`);
  - en-US (`enus`).
- **Template defaults:** case-insensitive **on**; both null conversions off; keep DateTime; German locale.
- **Results:** all cases and runs are in `spikes/K8_semantics/results.md`. The cases are synthetic, so cases and results are public (test plan §4.2).

### Harness lessons (needed for `CrystalBridge eval-formulas`)

1. **Report options are silently ignored** when the object from `rcd.ReportOptions` is changed and passed back. Only a clone works: `ro = rcd.ReportOptions.Clone(true)`, then `ModifyReportOptions(ro)`. The first runs looked identical for every option because of this; reading the saved file back exposed it.
2. The **document locale** cannot be changed once the report is open. A run in en-US sets the process culture before loading the report.
3. **Constant formulas are evaluated when the report is saved**, in the template's locale. In the en-US run, formulas that use only literals still printed German numbers. Locale-dependent cases must therefore read a field.
4. `SaveAs` can already raise a formula's runtime error, so it belongs inside the bisection.
5. Crystal messages follow the process language; the harness keeps only the message text.

## Results

**Stability:** both default runs agree on all 337 cases. No case contradicts another.

### Rounding and arithmetic

| Rule | Evidence |
|---|---|
| `Round` is half away from zero, applied to the **15-significant-digit value** | `Round(2.5)`=3, `Round(-2.5)`=−3, `Round(1.005,2)`=1.01, `Round(2.675,2)`=2.68, `Round(0.285,2)`=0.29; the same from DataSet doubles and decimals |
| `ToText(x, n)` and the default display round the same way | `ToText(1.005)`=`1,01`, `ToText(-2.5,0)`=`-3`, `ToText(999.995,2)`=`1.000,00` |
| More than 15 digits are not shown | `ToText(123456789012345.67, 2)`=`123.456.789.012.346,00` |
| No negative zero | `ToText(-0.004, 2)`=`0,00`, `ToText(-0)`=`0,00` |
| `Truncate` goes toward zero | `Truncate(-2.7)`=−2, `Truncate(-1.239,2)`=−1.23 |
| `Remainder` and `mod` take the sign of the dividend | `Remainder(-7,3)`=−1, `Remainder(7,-3)`=1, `-7 mod 3`=−1 |
| `\` rounds its operands to integers, then truncates | `7.9 \ 2`=4, `-7 \ 2`=−3 |
| Division by zero (`/`, `\`, `Remainder`) is a runtime error | "Division durch Null" |
| `ToText` allows at most 10–14 decimals | 15 is "zu groß"; 10 works |
| No scientific notation in literals | `1e15` is a syntax error |
| `-2 ^ 2` = −4; `1 + 2 * 3 ^ 2` = 19 | |

**AD29 is confirmed.** Crystal's display and `Round` match "convert to `decimal` (15 significant digits), then round half away from zero". This is exactly what AD29 prescribes, so the engine reproduces Crystal and the net48 hosts at the same time.

### Nulls (no conversion option set)

- **A formula that reads a null field without a guard returns null**, and a null result displays as empty. This holds even where three-valued logic would give a value:
  - `{nn} + 1`, `Len({s1})`, `{s1} = ""`, `{s1} = {s1}`, `"a" & {nn}`, `ToText({nn},2)`;
  - `if {nn} > 0 then … else …`, an `if` on a null boolean;
  - `{nn} > 0 or true`.
- **`and`/`or` short-circuit from left to right**, which is how a guard works: `not IsNull({s1}) and {s1} = "x"` → False, `true or {nn} > 0` → True, `IsNull({s1}) or {s1} = ""` → True.
- `IsNull` accepts **only a field**. `IsNull({nn} + 1)` is an error ("Hier ist ein Feld erforderlich").
- An empty string in the data is not null (`IsNull({s7})` = False).
- **"Convert database null to default" (`nd1`):** a null field reads as 0, "", False; a date shows empty. `IsNull` then returns False. 26 cases change.
- **"Convert other nulls to default" (`ond1`):** fields stay null, but a **null formula result becomes the default value of its type**. For example `{nn} + 1` → 0 (not 1), `{s1} = ""` → False, `Len({s1})` → 0. 7 cases change.

### Strings

- **Equality uses the culture collation, with trailing blanks ignored:**
  - `"abc" = "abc "` → True, `"" = " "` → True;
  - `Straße` = `Strasse`, and precomposed `é` = `e` + combining accent, in both case modes (as NLS does, K9).
- **Case:** with the template default (case-insensitive on), `=`, `<>`, `startswith`, `like` and `in [...]` ignore case, and so do comparisons of two literals (`"a" = "A"`). With the option off (`ci0`), these 11 cases change. Ordering (`<`, `>`) does not change: `"a" < "B"` stays True, as in the NLS collation.
- `"10" < "9"`, `"Z" > "Ä"` → True.
- **Substrings:**
  - `Mid` beyond the end gives "", but a start below 1 is an error;
  - `Left`/`Right` longer than the string return the whole string;
  - `Len` counts UTF-16 units (a combining accent counts 1).
- `"a" + 1` is an error; `&` converts with the default format (`"a" & 1` = `a1,00`, `"x" & true` = `xWahr`).

### Conversions and dates

- In de-DE:
  - `CDbl("1,5")` = 1.5, but `CDbl("1.5")` = 15 (the dot is the thousands separator);
  - `ToNumber("1,234.5")` is an error;
  - `Val` always uses `.` as the decimal point and stops at the first invalid character (`Val("1,5")` = 1, `Val("12abc")` = 12).
- `IsDate` accepts `31.01.2026`, `31.01.26`, `2026-01-31` and also `1/31/2026`; it rejects `31.13.2026` and `29.02.2025`.
- **Date arithmetic:**
  - Date − Date is a number of days; DateTime − DateTime gives fractional days;
  - Date + 1 adds a day; **Date + 0.5 is an error**;
  - an invalid `Date(…)` is an error.
- **DateTime compared with Date compares only the date part:** `{d2}` (13:05) = `Date(2026,3,1)` → True.
- **"Convert Date-Time to Date" (Q31) has no effect on DataSet data.** All cases are unchanged. The option acts in the database layer, so its semantics need a live SQL Server source (K10). It also means snapshot rendering (AD28) cannot reproduce it through a DataSet; see consequence 6.

### Default formats (Q32, de-DE)

| Value | Default display |
|---|---|
| Number (formula or double field) | `#,##0.00`: `1.234.567,89`, `42,00`, `0,00`; `Year()` gives `2.026,00` |
| Integer database field | no decimals: `42`, `-7` |
| Currency (`CCur`) | `1.234,50 €`. A DataSet `decimal` column is a Number, not a Currency |
| Date | `31.01.2026` |
| DateTime | `31.01.2026  13:05:09`, with **two spaces** |
| Boolean | `Wahr` / `Falsch` |
| `ToText(x)`, `CStr(x)` | the Number display, also for integer fields (`ToText({i1})` = `42,00`) |

In en-US (data-dependent cases only): `1,234,567.89`, `€1,234.50`, `1/31/2026  12:00:00AM`, `3/1/2026   1:05:09PM` (the hour is padded with a space), `True`/`False`.

### Format strings in `ToText`

- Date pictures behave as in .NET, except that **`d` pads a one-digit day with a space**: `"d.M.yyyy"` → `" 1.3.2026"`, and `"dddd, d. MMMM yyyy"` gives two spaces.
- **Number pictures do not round like .NET:**
  - an integer picture **truncates**: `ToText(1234.9, "0")` = `1234`, `ToText(12.7, "000000")` = `000012`, `ToText(-0.5, "0")` = `-0`;
  - with decimals the results are mixed: `ToText(1234.26, "0.0")` = `1234,2`, but `ToText(0.126, "0.00")` = `0,13`.
  
  Sections (`;`) are not allowed.
- **Host usage of number pictures** is 2 reports (`"0"`, `"000000"`, probably on integer values). The cases pin the observed results; the exact rule is settled in WP3 with more cases.

## Consequences

1. **Q26 holds:** Crystal's behaviour can be measured and is stable. The 337 cases with their results become the first conformance suite. WP3 moves them to `tests/conformance/*.cases.json`, with the run options per case: culture and the three report options.
2. **`CrystalSemantics` gets these rules** (architecture §5.2):
   - formula-level null: an unguarded null field read makes the result null;
   - left-to-right short-circuit;
   - `IsNull` takes fields only;
   - the two null conversion options as measured;
   - equality through the culture collation with trailing blanks trimmed, case per `caseInsensitiveStrings`;
   - ordering always through the culture collation;
   - `\` rounds its operands;
   - `Remainder` and `mod` take the dividend's sign;
   - Date + fraction is an error;
   - DateTime compared with Date compares dates.
3. **AD29 is confirmed** by Crystal itself: 15 significant digits, then half away from zero.
4. **Default formats (Q32):** the converter writes these formats explicitly. Note that integer database fields have no decimals but integer formula results have two.
5. **Number pictures in `ToText`** are a Crystal format language, not .NET's. The engine needs its own small formatter for `0`, `#`, `,` and `.` pictures, and its rounding rule needs more cases in WP3.
6. **New risk for Q31 / AD28:**
   - "Convert Date-Time to Date" (42 host reports) works in Crystal's database layer, not on DataSets;
   - K10 must pin its semantics against SQL Server;
   - `CrystalBridge render` from snapshots (AD28) may show DateTime values where the live report shows dates. K6 saw no difference in two reports, but this must be checked on a report that displays such a column without an explicit format.
7. **en-US** conformance is secondary (the hosts run in German). Locale-dependent en-US cases must read a field (harness lesson 3).

## Addendum: WP3 probes (2026-11-23)

WP3 ran 274 more synthetic cases through the same harness (`K8.Crystal`, template defaults; one set also with `nd1` and `ond1`). They settle the open rules above and the details WP3 needed. All cases and results are in `tests/conformance/wp3-*.cases.json`.

| Topic | Rule found |
|---|---|
| **Number pictures** (consequence 5) | The value is **first rounded to the `decimals` argument** (`ToText(x, picture, decimals)`, default 2, half away from zero), **then the picture truncates**. So `ToText(1234.26, "0.0")` = `1234,2` and `ToText(0.126, "0.00")` = `0,13`, and `ToText(1.2345, "0.000")` = `1,230`. Only `0 # , .` are allowed; anything else, `;` sections, a second `.` and `""` are errors. Integer digits fill the placeholders from the right and overflow to the left; an unfilled `0` prints `0`, an unfilled `#` a blank; a `,` is a separator at its position, printed only when a digit stands left of it (`ToText(5, "#,##0")` = `"   5"`, `ToText(1234.5, "#,#")` = `123.4`). `#` after the point prints digits like `0`. The minus sign goes in front of the blanks; its test is the rounded value (`ToText(-0.4, "0")` = `-0`, `ToText(-0.004, "0.00")` = `0,00`). Currency values get the currency pattern around the result. |
| **Date pictures** | Runs of `d` (1–4), `M` (1–4), `yy`, `yyyy`; for date-times also `h H m s` (1–2) and `t` (1–2). One-letter `d h H m s` are padded with a blank, one-letter `M` is not (`"M/d/yyyy"` → `3/ 1/2026`). For a plain date the time letters print as they are (`"HH:mm"` → `HH:mm`). Text in quotes is literal; other characters print as they are, also letters (`"Datum dd.MM.yyyy"` on a date prints `Datum 01.03.2026`, on a date-time `Dau 5 01.03.2026`). No backslash escape. `y`, `yyy`, `MMMMM`, `ddddd` are errors. |
| **Decimals limits** | `ToText(x, n)` and `Round(x, n)`: n must be a whole number up to 10 (11 is an error). `Round` and `Truncate` accept negative n (`Round(1250, -2)` = 1300). |
| **Default display of the default time** | The culture's long time with the picture rules above, the AM/PM designator glued to the seconds (en-US ` 1:05:09PM`); the default date is the culture's short date without padding. |
| **Currency** | `ToText(CCur(x))` and `&` show the currency pattern (`1.234,50 €`, `-1.234,50 €`); number and currency mixed give currency; currency × number stays currency. |
| **Formula references and null** | A null formula referenced by another formula makes that formula null too (`{@h01} + 1` with `{@h01}` null), as a null database field does; `IsNull({@f})` is allowed. With `ond1` the referenced formula is its type's default instead (string `""`, number 0). A sequence `{n1}; {nn}; 5` is null; `IIf` evaluates all three arguments, so a null field in the unused branch makes it null. |
| **`if` without `else`** | The type's default: number 0, string `""`, boolean False; dates and date-times null. `Select` without `Default` likewise. |
| **Previous/Next** | Outside the records the value is null, and the formula with it; `PreviousIsNull`/`NextIsNull` are True there. |
| **Summaries** | Nulls are skipped; `Count` of only nulls is 0, `Sum`, `Average`, `Minimum`, `Maximum` of only nulls are null. `Minimum`/`Maximum` also take an array. |
| **Dates** | `#2026-01-31#` is a **date-time** literal (midnight); `#31.01.2026#` is an error. DateTime ± a fraction moves by hours (`+ 0.5` = 12 h); DateTime − Date counts the date as midnight. |
| **Strings** | `Trim` also removes tabs. `Left`, `Right`, `Mid`, `ReplicateString`, `Space` need whole numbers ≥ 0 (`Mid` start ≥ 1); `Left("Hallo", 2.6)` is an error. `like` knows only `*` and `?`. `UpperCase("straße")` = `STRAßE`. |
| **Conversions** | `Val` skips blanks anywhere (`Val("1 2")` = 12) and knows no exponent (`Val("1e3")` = 1); `ToNumber(true)` = 1; `ToNumber("")` is an error; `IsDate` also accepts `31.1.2026`, `2026-1-31`, `31.01.2026 13:05`, `Jan 31, 2026`. |
| **Arithmetic** | `%` is percent (`7 % 2` = 350); a result that is not finite (`10 ^ 400`, `(-8) ^ (1/3)`, `0 ^ -1`) is an error. |

Two differences stay, both accepted for now and marked in the case files:

- With "convert database null to default" (`nd1`) Crystal gives a null date an empty default that `IsNull` does not see (`IsNull({dn})` = False, display empty). The engine keeps the date null. No host report is known to depend on it.
- In the en-US run Crystal shows the currency symbol of the Windows region (€), the engine the report culture's ($). The hosts run in German.
