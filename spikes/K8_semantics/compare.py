# K8: stability check (base1 vs base2) and the effect of each report option and of the locale on every case.
# usage: python compare.py <outdir>   -> prints a summary and writes <outdir>/results.md (all cases, all runs)
import sys, os, io

out = sys.argv[1]
cases = []
for line in io.open(os.path.join(os.path.dirname(__file__), 'cases.tsv'), encoding='utf-8'):
    line = line.rstrip('\n')
    if line and not line.startswith('#'):
        cid, typ, text = line.split('\t', 2)
        cases.append((cid, typ, text))

def load(name):
    d = {}
    for line in io.open(os.path.join(out, name + '.tsv'), encoding='utf-8'):
        cid, v = line.rstrip('\n').split('\t', 1)
        d[cid] = v
    return d

runs = ['base1', 'base2', 'ci0', 'nd1', 'ond1', 'todate', 'enus']
R = {r: load(r) for r in runs if os.path.exists(os.path.join(out, r + '.tsv'))}
base = R['base1']
unstable = [c for c, _, _ in cases if R['base1'].get(c) != R['base2'].get(c)]
print(f'cases: {len(cases)}; unstable between two runs: {len(unstable)} {unstable}')
errors = [c for c, _, _ in cases if base[c].startswith('#')]
print(f'Crystal errors in base: {len(errors)}')
for r in runs[2:]:
    if r not in R: continue
    diff = [c for c, _, _ in cases if R[r][c] != base[c]]
    print(f'\n{r}: {len(diff)} cases differ from base')
    for c in diff:
        text = next(t for i, _, t in cases if i == c)
        print(f'   {c:4} {text[:60]:60} {base[c]!r:28} -> {R[r][c]!r}')

with io.open(os.path.join(out, 'results.md'), 'w', encoding='utf-8') as w:
    w.write('| id | type | formula | ' + ' | '.join(r for r in runs if r in R and r != 'base2') + ' |\n')
    w.write('|---|---|---|' + '---|' * (len(R) - 1) + '\n')
    for c, typ, text in cases:
        cells = []
        for r in runs:
            if r not in R or r == 'base2': continue
            v = R[r][c]
            cells.append('`' + v.replace('|', '\\|') + '`' if r == 'base1' or v != base[c] else '=')
        w.write(f'| {c} | {typ} | `{text.replace("|", chr(92) + "|")}` | ' + ' | '.join(cells) + ' |\n')
