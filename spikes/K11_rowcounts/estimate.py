# K11: memory estimate per host report (spec Q25) from table row counts.
# Worst case, as in Q25: no selection is applied; a (sub)report reads as many rows as its largest table has
# (lookups via joins add columns, not rows); every used column costs ~40 B per row.
# usage: python estimate.py <report_tables.tsv> <counts.tsv> [<counts2.tsv>]   (counts from k11_rowcounts.sql)
import sys, collections

BYTES_PER_VALUE = 40
FIXED_MB = 70            # Page Model (~20 MB for 1,000 pages) + PDF in memory (~10-50 MB), Q25
LIMIT_MB = 250           # K11 pass criterion
ROW_LIMIT = 500_000      # default row limit (Q25)

def counts(path):
    c = {}
    for line in open(path, encoding='utf-8-sig'):
        p = line.rstrip('\n').split('\t')
        if len(p) < 2 or not p[1].strip().isdigit():
            continue
        c[p[0].strip().lower()] = int(p[1])
    return c

uses = collections.defaultdict(list)          # (report, part) -> [(table, usedColumns)]
for line in list(open(sys.argv[1], encoding='utf-8'))[1:]:
    rep, part, alias, qn, table, cols = line.rstrip('\n').split('\t')
    uses[(rep, part)].append((table.lower(), int(cols)))

runs = [(p, counts(p)) for p in sys.argv[2:]]
reports = sorted({r for r, _ in uses})
result = []
for rep in reports:
    line = [rep]
    for _, c in runs:
        mb, rows_max, missing = 0.0, 0, []
        for (r, part), tl in uses.items():
            if r != rep:
                continue
            known = [(t, k) for t, k in tl if t in c]
            missing += [t for t, k in tl if t not in c]
            rows = max((c[t] for t, k in known), default=0)
            cols = sum(k for t, k in tl)
            mb += rows * cols * BYTES_PER_VALUE / 1e6
            rows_max = max(rows_max, rows)
        line.append((mb + FIXED_MB, rows_max, missing))
    result.append(line)

result.sort(key=lambda l: -l[-1][0])
hdr = '  '.join(f'{p[-30:]:>30}' for p, _ in runs)
print(f'{"report":40} {hdr}')
for l in result[:15]:
    cells = '  '.join(f'{mb:8.0f} MB {rows:>10,} rows{" *" if miss else "  "}' for mb, rows, miss in l[1:])
    print(f'{l[0][:40]:40} {cells}')
for i, (p, _) in enumerate(runs):
    worst = max(l[i + 1][0] for l in result)
    over_rows = [l[0] for l in result if l[i + 1][1] > ROW_LIMIT]
    est = sorted(l[i + 1][0] for l in result)
    print(f'\n{p}: {len(est)} reports; median {est[len(est) // 2]:.0f} MB; '
          f'<= 100 MB: {sum(e <= 100 for e in est)}; <= 250 MB: {sum(e <= 250 for e in est)} (incl. {FIXED_MB} MB fixed)')
    print(f'{p}: largest estimate {worst:.0f} MB (criterion <= {LIMIT_MB} MB: {"pass" if worst <= LIMIT_MB else "FAIL"}); '
          f'reports with a table above the {ROW_LIMIT:,}-row limit: {len(over_rows)}')
print('\n* = some tables were not found in that database (counted as 0 rows)')
