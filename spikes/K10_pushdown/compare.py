# K10: per option set and case, compare
#   F  = rows where Crystal's formula is True (Crystal semantics in memory)
#   S  = rows Crystal's record selection returns (what the host report really shows)
#   O  = rows the planned translator's WHERE returns, written with Crystal's semantics (case clause, ISNULL)
#   P  = rows of the plain translator's WHERE (database collation, no ISNULL; = O of the ci1 run)
#   E1 = O and F, E2 = P and F: the engine model "push a WHERE, then evaluate the whole selection in memory"
# usage: python compare.py <outdir>  -> summary on stdout, results.md next to this script
import sys, os, io

out = sys.argv[1]
here = os.path.dirname(os.path.abspath(__file__))
cases = []
for line in io.open(os.path.join(here, 'cases.tsv'), encoding='utf-8'):
    line = line.rstrip('\n')
    if line and not line.startswith('#'):
        cases.append(line.split('\t'))

def load(name):
    d = {}
    for line in io.open(os.path.join(out, name + '.tsv'), encoding='utf-8'):
        cid, kind, v = line.rstrip('\n').split('\t', 2)
        d[(cid, kind)] = v
    return d

def ids(v):
    if v.startswith('#') or v == '-': return None
    return set(int(x) for x in v.split())

def true_ids(v):
    return set(int(p.split('=')[0]) for p in v.split() if p.endswith('=1'))

def null_ids(v):
    return set(int(p.split('=')[0]) for p in v.split() if p.endswith('=null'))

def fmt(x):
    return '-' if x is None else ' '.join(str(i) for i in sorted(x))

sets = ['ci1', 'ci0', 'nd1', 'todate']
plain = load('ci1')
rows = []
summary = []
for st in sets:
    R = load(st)
    cnt = dict(S=0, O=0, E1=0, E2=0)
    print(f'\n== {st}')
    for cid, formula, sql in cases:
        F, N = true_ids(R[(cid, 'formula')]), null_ids(R[(cid, 'formula')])
        S, O, P = ids(R[(cid, 'select')]), ids(R[(cid, 'ours')]), ids(plain[(cid, 'ours')])
        E1 = F if O is None else O & F
        E2 = F if P is None else P & F
        cw = R[(cid, 'sql')]
        where = cw.split('WHERE', 1)[1].strip() if 'WHERE' in cw else '(none)'
        flags = []
        if S != F: cnt['S'] += 1; flags.append('S!=F')
        if O is not None and O != F: cnt['O'] += 1; flags.append('O!=F')
        if E1 != S: cnt['E1'] += 1; flags.append('E1!=S')
        if E2 != S: cnt['E2'] += 1; flags.append('E2!=S')
        if flags:
            print(f'  {cid:5} {",".join(flags):22} {formula}')
            print(f'        F=[{fmt(F)}] null=[{fmt(N)}] S=[{fmt(S)}] O=[{fmt(O)}] P=[{fmt(P)}]  Crystal WHERE: {where}')
        rows.append((st, cid, formula, fmt(F), fmt(N), fmt(S), where, fmt(O), fmt(E2), sql))
    summary.append((st, cnt))
print()
for st, cnt in summary:
    print(f'{st}: of {len(cases)} cases  Crystal select != formula: {cnt["S"]}  ours != formula: {cnt["O"]}  '
          f'(ours AND formula) != Crystal: {cnt["E1"]}  (plain AND formula) != Crystal: {cnt["E2"]}')

with io.open(os.path.join(here, 'results.md'), 'w', encoding='utf-8') as w:
    w.write('| set | id | selection | formula True | formula null | Crystal select | Crystal WHERE | ours (Crystal semantics) | plain ∩ formula | translator WHERE |\n')
    w.write('|---|---|---|---|---|---|---|---|---|---|\n')
    e = lambda x: x.replace('|', '\\|')
    for st, cid, formula, F, N, S, where, O, E2, sql in rows:
        w.write(f'| {st} | {cid} | `{e(formula)}` | {F} | {N} | {"=" if S == F else S} | `{e(where)}` | {"=" if O == F else O} | {"=" if E2 == S else E2} | `{e(sql)}` |\n')
