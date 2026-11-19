# Check K11 – Row counts and memory estimate for the host reports

Status: **passed: the largest host report is estimated at 126 MB (criterion ≤ 250 MB)** · Date: 2026-11-19 · Plan: [implementation_plan.md](../implementation_plan.md) §2, group B

## Question

Is the memory estimate of spec Q25 right for the data the host reports read? The pass criterion: the largest host report needs at most 250 MB in an x86 host process.

## Basis

- **Data source:** the local SQL Server Express database. The owner confirmed on 2026-11-19 that it is as large as the production instance; no host application is in production yet. A separate production measurement is therefore not needed.
- **Tables:**
  - The tables come from K7's report dump: **35 tables** used by the 55 host reports and their subreports, in 203 table uses.
  - **32** of them exist in the database. The other 3 exist only in the report definitions and are left out, as decided by the owner.
- **Measurement:** row and column counts from the catalogue only. The script is `spikes/K11_rowcounts/`; the query and the per-table figures stay in `local/k11/`, because they name host tables.
- **Estimate (worst case, as in Q25):**
  - no record selection is applied;
  - a (sub)report reads as many rows as its largest table has (joined lookups add columns, not rows);
  - each used column costs about 40 B per row;
  - plus 70 MB fixed for the Page Model and the PDF of a 1,000-page document.

## Results

| Figure | Value |
|---|---|
| Largest table used by a host report | 42,002 rows (30 columns) |
| Widest large table | 23,184 rows × 104 columns |
| Tables with at most 3,000 rows | 27 of 32 |
| Tables above the 500,000-row limit | none |
| Estimate, largest host report | **126 MB** |
| Estimate, median host report | 71 MB (of which 70 MB is the fixed share) |
| Host reports ≤ 100 MB | 53 of 55 |

- **Q25 holds.** The peak is about half the criterion and a factor of about 10 below the usable address space of a 32-bit process (≈ 1.2–1.5 GB). The figures match the Q25 table (largest table ≈ 23,000 rows × 104 columns). The one larger table found, 42,002 rows with 30 columns, is not the largest consumer.
- **The estimate is conservative.** Real reports select fewer rows (AD33 pushdown) and only the used columns. The fixed share assumes a 1,000-page document.
- **Staging tables** (K6) hold whatever the last print run left. Their counts in the local database are a snapshot; they are small tables (≤ 3,000 rows) in all host reports.

## Consequences

1. Q25 is confirmed; the default row limit of 500,000 stays.
2. Typed column storage is not needed for the MVP. WP17 measures real memory use with T-PERF-04/05.
3. **RK15** drops to **Low/closed**. The remaining exposure is unfiltered reports on large history tables that no host report uses today, and the row limit covers it.
