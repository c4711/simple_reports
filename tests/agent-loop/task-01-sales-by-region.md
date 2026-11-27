# Task 01: sales by region

Write a SimpleReports report `sales.report.xml` and sample data `sales.data.json` in this folder.

## The data

One database table `sales` with the columns:

| Column | Type |
|---|---|
| `SaleNo` | whole number |
| `Region` | text (North, South, East, West) |
| `Rep` | text, the sales representative's name |
| `SaleDate` | date |
| `Amount` | money |
| `Returned` | yes/no |

Make up about 30 rows over January to March 2026, in all four regions, with a few returned sales.

## The report

- A4 landscape, margins 15 mm, US English formats.
- Title "Sales by region" and, below it, "from <date>" with the date of a parameter `FromDate` (default 1 February 2026). Only sales on or after that date are listed.
- One block per region, regions in alphabetical order, each starting with the region name in bold.
- In each block one line per sale, sorted by date: sale number, date (like Jan 5, 2026), representative, amount with two decimals and a thousands separator, right-aligned.
- Returned sales are printed in red and marked "returned"; they do not count in any total.
- After each region: the number of sales that count and their total.
- At the end: the grand total of all sales that count.
- Bottom right of each page: "Page N of M".

## Acceptance list

1. `sr validate sales.report.xml` reports no errors.
2. `sr dump-layout sales.report.xml` exits with 0.
3. Only sales from 1 February 2026 on appear (check one earlier row in the data).
4. Regions appear in alphabetical order, each once, with its name.
5. Returned sales are red, marked, and left out of the region and grand totals.
6. The region totals add up to the grand total.
7. Dates and amounts use the en-US formats asked for.
8. Every page has "Page N of M" at the bottom right.
