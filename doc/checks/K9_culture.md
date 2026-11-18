# Check K9 – Culture data and string order: net48 vs. net8+ with `UseNls`

Status: **passed for culture data and string order; `double` formatting must not use .NET (AD29, AD30)** · Date: 2026-11-18 · Plan: [implementation_plan.md](../implementation_plan.md) §2, group B

## Question

Does `System.Globalization.UseNls=true` make number and date formatting, parsing, casing and string order on .NET 8+ identical to .NET Framework 4.8 (AD18)? The hosts run on net48; the CLI, the tests and the parity runs run on net8.0/net10.0. If the outputs differ, tests could pass on net8+ while the hosts behave differently, and T-DET-02 (net48 vs. net8 identical Page Model) would fail.

## Setup

- Prototype: `spikes/K9_culture/` (throw-away). `K9.Culture` (net48 **x86** as in the hosts, and net8.0 with `UseNls=true` in the runtimeconfig, as `Directory.Build.props` will set it) writes one line per result; `compare` diffs two dumps; `analyze.py` sorts the `double` differences by cause. `run.sh` builds and runs everything.
- Runs: net48 x86 (reference) · net8.0.34 NLS · net10.0.15 NLS (the net8 build rolled forward, `DOTNET_ROLL_FORWARD=LatestMajor`) · net8 and net10 with ICU (`UseNls=false`) as a control.
- Cultures: de-DE, en-US, invariant (control), created with `useUserOverride: false`, so the PC's regional settings do not leak in.
- Synthetic values from a fixed own PRNG (identical on all runtimes): 1,000 doubles (money-like with 2 and 3 decimals, wide magnitudes, integers, ties such as 0.125/2.5/1.005/2.675, −0.0, NaN, ±∞, `double.MaxValue`), 1,000 decimals, 1,000 dates 1900–2100, 1,000 strings (German and English names, umlauts, ß/ẞ, ligatures, accents precomposed and combining, soft hyphen, zero-width space, punctuation, digits).
- Tested, per culture: 35 culture data items (separators, patterns, month and day names, AM/PM, …); `double` in 17 formats (`N0`…`N4`, `F`, `C`, `P`, `E`, `G`, `G15`, `G17`, `R`, custom `#,##0.00`, `0.###`, sections, default); `decimal` in 8 and `long` in 4 formats; dates in 21 formats (standard and custom, incl. `MMM`, `dddd`, `tt`); parsing of our own output and of 27 typed-in strings; upper/lower/title case; stable sorts and 5,000 pairwise comparisons with `None`, `IgnoreCase`, `StringSort`, `IgnoreCase|IgnoreNonSpace`; `IndexOf`/`IsPrefix`/`IsSuffix` with 17 needles. Also, once: Unicode category, `IsWhiteSpace` and invariant casing of all 65,536 BMP characters; `Math.Round` and `decimal.Round` bit patterns; the conversion `(decimal)double`.
- About 400,000 results per run.

## Results

### 1. With NLS, culture data, dates, decimals, parsing of text, casing and string order are identical

| Area | Results per run | net8 NLS / net10 NLS vs. net48 |
|---|---|---|
| Culture data (de-DE, en-US, invariant) | 105 | identical |
| Dates, 21 formats | 63,000 | identical |
| `decimal` and `long` formatting | 36,000 | identical |
| Parsing typed-in numbers and dates | 81 | identical |
| Upper, lower, title case | 9,000 | identical |
| Sort (stable), equality groups | 12,012 | identical |
| Pairwise compare | 60,000 | identical |
| `IndexOf`/`IsPrefix`/`IsSuffix` | 34,068 | 6 differ (see 4) |
| `Math.Round`, `decimal.Round`, `(decimal)double` | 9,000 + 51,000 | identical |

All three runtimes report the same sort version (`394498`, NLS of Windows 10.0.26300). net8 and net10 give identical results.

**Without NLS (ICU control run)** about 18,500 results differ, which confirms that the setting is needed: 58 % of the sorted positions move (the tab character, `$`, `+1`/`-1` sort differently), 282 pairwise comparisons change sign, `ß` and `ss` are no longer equal; de-DE abbreviated months become `Mär`/`Jan.` instead of `Mrz`/`Jan` (`MMM`, and `31 Mrz 2026` no longer parses); de-DE has an `AM`/`PM` designator instead of none; en-US currency negatives change from `($1.00)` to `-$1.00`.

### 2. `double` formatting differs between net48 and net8+, with or without NLS

This is not culture data. .NET Core 3.0 made `double` formatting IEEE-exact; .NET Framework first rounds to 15 significant digits. 4,011 of 48,000 `double` results differ (the same in de-DE, en-US and invariant, the same with net10). By cause (invariant culture, 1,337 differences):

| Cause | Count | Example: net48 → net8 |
|---|---|---|
| `G` and default `ToString()`: 15 digits vs. shortest round-trip | 710 | `0.3` → `0.30000000000000004` (0.1 + 0.2) |
| Small negative that rounds to zero keeps its sign | 270 | −0.07 `N0`: `0` → `-0`; `N2`: `0.00` → `-0.00` |
| `R`: 15 or 17 digits vs. shortest round-trip | 186 | `0.33333333333333331` → `0.3333333333333333` |
| Near tie: net48 rounds the 15-digit value, net8 the exact binary value | 103 | 1.005 `N2`: `1.01` → `1.00`; 2.675: `2.68` → `2.67`; 1.115: `1.12` → `1.11` |
| More than 15 digits: net48 pads with zeros | 22 | 2⁵³ `F0`: `9007199254740990` → `9007199254740992` |
| The value −0.0 | 16 | `0` → `-0` |
| Exact tie: net48 half away from zero, net8 half to even | 13 | 0.5 `N0`: `1` → `0`; −648.5: `-649` → `-648`; 0.125 `N2`: `0.13` → `0.12` |
| `G17`, `G15`, `E3` digit details | 17 | |

Number is `double` in the spec (Q26) and number formats are .NET format strings (spec §3.5). Formatting doubles with `double.ToString` would therefore make the net48 hosts and the net8+ CLI and tests print different text for the same report, e.g. `1,01` vs. `1,00` for a field value 1.005 with two decimals.

### 3. The fix: convert to `decimal`, then format

`(decimal)d` rounds a double to 15 significant digits on all runtimes, and `decimal` formatting is identical on all runtimes (§1). Formatting `(decimal)d` instead of `d`:

- gives **identical text on net48, net8 and net10** for all formats that reports use (`N`, `F`, `C`, `P`, custom); only `R` is not defined for `decimal`;
- gives **exactly net48's `double` output** for every value within the `decimal` range (|x| < 7.9·10²⁸): rounding half away from zero on the 15-digit value, no `-0`, no `-0,00`. This is what the hosts show today through .NET, and the same rounding direction as Crystal's `Round` (K5);
- does not cover NaN, ±∞ and |x| ≥ 7.9·10²⁸ (`OverflowException`). These need their own text; Crystal's behaviour for them is a K8 case.

Whether Crystal itself displays 1.005 with two decimals as `1,01` (15-digit rule) or `1,00` (exact binary value) is not known yet and becomes a K8 case.

### 4. Two smaller runtime differences that NLS does not cover

- **Unicode character categories.** `char.GetUnicodeCategory` uses the runtime's own Unicode tables: 511 BMP characters differ for net8, 533 for net10. In the Latin ranges: U+00AD soft hyphen (`DashPunctuation` → `Format`), § and ¶ (`OtherSymbol` → `OtherPunctuation`), ª and º (`LowercaseLetter` → `OtherLetter`), and new currency signs. `char.IsWhiteSpace` and invariant upper/lower case are identical for all 65,536 characters. Anything derived from the category (`char.IsLetter`, `IsPunctuation`, `IsSymbol`, `IsSeparator`, …) can therefore differ, e.g. a line breaker that treats the soft hyphen as a dash.
- **Search for an ignorable character in an empty string.** `IndexOf("", "­")` returns −1 on net48 and 0 on net8 (`IsSuffix` False/True). All other 34,062 search results are identical.

### 5. Observations for other checks

- NLS de-DE treats these as **equal** (compare = 0, one equality group): `ß`/`ss`, `Straße`/`Strasse`, `Gruß`/`Gruss`, `SS`/`ẞ`, `œ`/`oe`, `ﬁle`/`file`, `ﬀ`/`ff`, precomposed `é`/`e`+U+0301, `a`+soft hyphen+`b`/`ab`, `A\0B`/`AB`. 1,000 strings form 958 groups (912 with `IgnoreCase`). Whether Crystal groups and sorts strings the same way, and how this relates to SQL Server's collation for pushed-down filters, is a question for K8 and K10 (AD6 sorts in memory with the culture's comparer).
- Hosts pass `CultureInfo.CurrentCulture`, which carries the user's regional overrides. That is the same on net48 and net8 and is outside K9; tests use `useUserOverride: false`.

## Consequences

1. **AD18 confirmed:** with `UseNls=true`, net8 and net10 reproduce net48's culture data, date formatting, parsing, casing and string order exactly. The ICU control run shows that the setting is required.
2. **New decision AD29 – Core formats `double` through `decimal`.** The Formatting module never calls `double.ToString`. A `double` is converted with `(decimal)d` and formatted as `decimal`; NaN, ±∞ and values outside the `decimal` range get a fixed text (Crystal's behaviour from K8). Rounding inside formulas (`Round`) uses `decimal.Round(…, AwayFromZero)` on the converted value or `Math.Round(…, AwayFromZero)`, both identical across runtimes; which one matches Crystal is a K8 case. The banned-API analyzer (T-DET-04) lists `double.ToString`, `float.ToString` and string interpolation of doubles in Core.
3. **New decision AD30 – no runtime Unicode tables in output paths.** Core does not use `char.GetUnicodeCategory` or the `char.Is…` methods derived from it where the result affects output (line breaking, `Trim`-like functions, word detection). It uses explicit character sets (space, hyphen, soft hyphen, …). `char.IsWhiteSpace` and invariant casing may be used. String functions handle empty source and needle strings themselves before calling `CompareInfo`.
4. **K8 cases added** (test plan T-FX-CONF): display of 1.005, 2.675, 1.115 and 0.285 with two decimals; ties 0.5, 2.5, −648.5, 0.125; small negatives rounding to zero (−0.004 with two decimals); NaN/∞ if Crystal can produce them; `Round` on the same values; grouping and sorting of `ß`/`ss`, `Straße`/`Strasse`, `é` precomposed/combining.
5. **T-DET-02 keeps its form:** with AD29 and AD30 the Page Model JSON can be byte-identical between net48 and net8; K9's dump becomes a regression test for the culture-sensitive APIs Core uses, on both runtimes (new T-DET-05).
