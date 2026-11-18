# K9: classify the double-formatting differences between net48 and net8 (NLS) by cause.
import sys, collections
from decimal import Decimal, ROUND_HALF_UP, ROUND_HALF_EVEN, getcontext
getcontext().prec = 400
def load(p):
    d = {}
    for line in open(p, encoding='utf-8'):
        s, c, k, v = line.rstrip('\n').split('\t')
        d[(s, c, k)] = v
    return d
a, b = load(sys.argv[1] + '/net48.tsv'), load(sys.argv[1] + '/net8_nls.tsv')
val = {}
for (s, c, k), v in b.items():
    if s == 'double' and c == 'inv' and k.endswith(' R'):
        val[int(k.split()[0])] = v
def q(x, places, mode):
    return x.quantize(Decimal(1).scaleb(-places), rounding=mode)
def sig15(x):
    if x == 0: return x
    e = x.adjusted()
    return q(x, 14 - e, ROUND_HALF_UP)
causes = collections.Counter(); fmts = collections.Counter(); ex = {}
for key in sorted(a):
    s, c, k = key
    if s != 'double' or c != 'inv' or a[key] == b.get(key): continue
    i, f = k.split(' ', 1)
    v = val[int(i)]
    fmts[f] += 1
    if v in ('NaN', 'Infinity', '-Infinity'): cause = 'special'
    elif v == '-0': cause = 'the value -0.0: net48 "0", net8 "-0"'
    elif b[key].startswith('-') and not a[key].startswith('-') and float(v) > -1: cause = 'small negative rounding to zero: net48 "0.00", net8 "-0.00"'
    elif f in ('N0', 'N2', 'N4', 'F0', 'F2', 'C', '#,##0.00', '0.###', 'P1', '0.00%'):
        x = Decimal(float(v))
        if f in ('P1', '0.00%'): x *= 100
        places = {'N0': 0, 'F0': 0, 'N2': 2, 'F2': 2, 'C': 2, '#,##0.00': 2, '0.###': 3, 'N4': 4, 'P1': 1, '0.00%': 2}[f]
        exact_away, exact_even, s15 = q(x, places, ROUND_HALF_UP), q(x, places, ROUND_HALF_EVEN), q(sig15(x), places, ROUND_HALF_UP)
        num = lambda t: Decimal(t.replace(',', '').replace('$', '').replace('¤', '').replace('%', '').replace('(', '-').replace(')', '').strip() or '0')
        na, nb = num(a[key]), num(b[key])
        if abs(x) >= Decimal(10) ** 15: cause = 'beyond 15 digits: net48 pads with zeros, net8 exact digits'
        elif x == exact_away and False: pass
        elif q(x, places + 5, ROUND_HALF_UP) == x and abs(x - q(x, places, ROUND_HALF_UP)) == Decimal(5).scaleb(-places - 1) and nb == exact_even and na == exact_away:
            cause = 'exact tie: net48 away from zero, net8 to even'
        elif na == s15 and nb == exact_away:
            cause = 'near tie: net48 rounds the 15-digit value, net8 the exact binary value'
        else: cause = 'other'
    elif f in ('G', '(default)', 'R', 'G17', 'G15', 'E3'):
        cause = {'G': 'G/default: net48 15 digits, net8 shortest round-trip', '(default)': 'G/default: net48 15 digits, net8 shortest round-trip',
                 'R': 'R: net48 R gives 15 or 17 digits, net8 shortest round-trip', 'G17': 'G17: net48 not exact', 'G15': 'G15: net48 rounding of 15th digit', 'E3': 'E3: net48 rounds 15-digit value'}[f]
    else: cause = 'other'
    causes[cause] += 1
    ex.setdefault(cause, []).append(f"{f} value={v}: net48 {a[key]!r} net8 {b[key]!r}")
print('per format:', dict(fmts))
for cse, n in causes.most_common():
    print(f'{n:5}  {cse}')
    for e in ex[cse][:4]: print('         ', e[:160])
