# Check K13 – Speed of the closure-compiled formula evaluator (AD4)

Status: **passed: 100k rows × 30 formulas in 0.32 s on net48 x86 (criterion < 2 s, T-PERF-03)** · Date: 2026-11-19 · Plan: [implementation_plan.md](../implementation_plan.md) §2, group C

## Question

Is a formula evaluator that compiles each formula into a tree of delegates (AD4: closures, no IL emit, netstandard2.0) fast enough? The criterion is T-PERF-03: 100,000 rows × 30 formulas in under 2 s.

## Setup

- **Prototype:** `spikes/K13_evaluator/` (throw-away), about 350 lines. It has:
  - a lexer and recursive-descent parser for the Crystal subset the host formulas use;
  - compilation to `Func<Ctx, Value>` closures;
  - `Value` as a readonly struct (type tag, double, string, ticks; null as a flag, no boxing), as in architecture §5.2;
  - columns stored as `Value[]` per field.
- **The K8 semantics that cost time are implemented:**
  - null propagation and left-to-right short-circuit of `and`/`or`;
  - string comparison through the de-DE collation, ignoring case and trailing blanks;
  - number text through `decimal` with half-away-from-zero rounding (AD29);
  - the DateTime default format;
  - a `try`/`catch` around every formula evaluation, as the engine needs for runtime errors (SR2501).
- **Formulas:** 30 synthetic formulas (`formulas30.txt`) shaped like the host reports. `formula_stats.py` measured the 1,302 formulas and conditional formulas of the 55 host reports: median 7 tokens, p90 26, p99 51, maximum 163 tokens; 13 formulas per report (median), 122 at most.
  - The set has the same constructs in about the same proportion: field references, string literals, `If` chains, `Select`, `ToText`, `Trim`, `Len`, `Left`/`Mid`/`Right`, `Round`, `Abs`, `CStr`, `IsNull`, `in` lists and ranges, date parts.
  - It includes one 51-token and one 163-token formula.
- **Data:** synthetic, 9 columns (doubles, integers, strings with umlauts and blanks, DateTime), about 5 % nulls.
- **Runs:** net48 **x86**, as in the hosts, and net8.0 x64; best of 3–5 repetitions.

## Results

| Run | net48 x86 | net8.0 x64 |
|---|---|---|
| **100,000 rows × 30 formulas (T-PERF-03)** | **318 ms** | 145 ms |
| 100,000 rows × 120 formulas (the largest host report has 122) | 1,271 ms | 532 ms |
| 42,000 rows × 30 formulas (the largest table a host report reads, K11) | 135 ms | – |
| Time per formula evaluation | ≈ 106 ns | ≈ 46 ns |
| Compiling all 30 formulas | 5 ms | 7 ms |

- **The criterion is met with a factor of about 6 on the hosts' platform**, and AD4's estimate (10–50 ns per node) holds.
- Even the worst realistic combination (the largest table × the most formulas of any host report) stays around 0.5 s on net48 x86.
- Time per evaluation is dominated by string work: text formatting, concatenation and collation compares. Arithmetic and comparisons cost only a few nanoseconds per node.

## Limits of the prototype

The real evaluator adds a few cheap per-formula costs: `Previous`/`Next`, summaries and running totals, the formula name and record number in diagnostics. None of them changes the order of magnitude. The 2.5× gap between net48 x86 and net8 x64 is the runtime; the hosts' platform is the slower one and it passes.

## Consequences

1. **AD4 confirmed.** No fallback is needed (no constant folding of sub-trees, no expression-tree compilation on net8).
2. **T-PERF-03** keeps its threshold. WP17 runs it on net48 x86 as well as on net8, because the hosts run x86.
3. **RK16** (performance targets missed) stays Low; the formula part is settled.
