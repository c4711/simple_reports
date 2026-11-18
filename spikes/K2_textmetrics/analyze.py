# Throw-away K2 analysis: compare Crystal text positions (export and print) with TrueType-based predictions.
import csv, sys, collections
from ttwidth import TT

W = 'C:/Windows/Fonts/'
FONTS = {('Arial', '0'): TT(W + 'arial.ttf'), ('Arial', '1'): TT(W + 'arialbd.ttf'),
         ('Times New Roman', '0'): TT(W + 'times.ttf'), ('Microsoft Sans Serif', '0'): TT(W + 'micross.ttf')}

spec = list(csv.DictReader(open('out/crystal/spec.tsv', encoding='utf-8'), delimiter='\t'))
lines = list(csv.DictReader(open('out/lines.tsv', encoding='utf-8'), delimiter='\t'))
by_file = collections.defaultdict(list)
for l in lines:
    by_file[l['file']].append(l)

def tt_width(tt, text, size):            # model A: unhinted TrueType advances at the nominal size
    return tt.width(text, size)

def gdi_width(tt, text, size, dpi):      # model B: per-glyph advances rounded to device pixels
    ppem = round(size * dpi / 72)
    return sum(round(tt.advance(c) * ppem / tt.upem) for c in text) * 72 / dpi

def layout_width_models(tt, text, size):
    return {'TT': tt_width(tt, text, size), 'GDI96': gdi_width(tt, text, size, 96),
            'GDI600': gdi_width(tt, text, size, 600), 'GDI1440': gdi_width(tt, text, size, 1440)}

rows = []
for s in spec:
    if s['wrap'] == '1':
        continue
    tt = FONTS[(s['font'], s['bold'])]
    size = int(s['size'])
    if size == 14:
        continue  # wraps in a 5 in box; covered by the wrap reports
    text = s['text']
    rep = s['report']
    order = [o for o in spec if o['report'] == rep]
    idx = order.index(s)
    for kind, fname in (('export', rep + '.pdf'), ('print', 'print_' + rep + '.pdf')):
        ls = sorted(by_file[fname], key=lambda l: float(l['y']))
        if idx >= len(ls):
            continue
        l = ls[idx]
        if l['text'] != text:
            print('mismatch', fname, idx, l['text'][:30], '|', text[:30]); continue
        x0, x1 = float(l['x0']), float(l['x1'])
        rows.append(dict(kind=kind, font=s['font'] + (' Bold' if s['bold'] == '1' else ''), size=size, align=s['align'],
                         text=text, x0=x0, x1=x1, w=x1 - x0, models=layout_width_models(tt, text, size),
                         letters=[float(v) for v in l['letterX'].split(',')]))

# 1. drawn width vs. models (how wide are the glyphs that are actually drawn?)
print('== drawn line width: measured minus model (pt), mean / max abs over all lines ==')
for kind in ('export', 'print'):
    for m in ('TT', 'GDI96', 'GDI600', 'GDI1440'):
        d = [r['w'] - r['models'][m] for r in rows if r['kind'] == kind]
        print(f'{kind:6} {m:8} mean {sum(d)/len(d):7.2f}  max|d| {max(abs(x) for x in d):6.2f}')

# 2. Crystal's layout width L, derived from left/center/right starts of the same text and size
print('\n== Crystal layout width L from alignment (print): L = 2*(center - x0_center); inset = right_edge - x0_right - L ==')
key = lambda r: (r['kind'], r['font'], r['size'], r['text'])
groups = collections.defaultdict(dict)
for r in rows:
    groups[key(r)][r['align']] = r
res = []
for k, g in groups.items():
    if len(g) < 3 or k[0] != 'print':
        continue
    left = 18 + 720 / 20; width = 7200 / 20
    L = 2 * (left + width / 2 - g['C']['x0'])
    inset = left + width - g['R']['x0'] - L
    m = g['L']['models']
    res.append((k[1], k[2], L, inset, L - m['TT'], L - m['GDI1440'], L - m['GDI600'], g['L']['w'] - L))
print(f"{'font':22} {'size':>4} {'L':>8} {'inset':>6} {'L-TT':>7} {'L-G1440':>8} {'L-G600':>7} {'drawn-L':>8}")
for t in sorted(res):
    print(f'{t[0]:22} {t[1]:4} {t[2]:8.2f} {t[3]:6.2f} {t[4]:7.2f} {t[5]:8.2f} {t[6]:7.2f} {t[7]:8.2f}')

# 3. per-letter position error along the line (left aligned, print) for the TT model
print('\n== left-aligned, print: max |letter x - predicted x| along the line ==')
for m in ('TT', 'GDI600'):
    worst = []
    for r in rows:
        if r['kind'] != 'print' or r['align'] != 'L':
            continue
        tt = FONTS[[k for k in FONTS if (k[0] + (' Bold' if k[1] == '1' else '')) == r['font']][0]]
        x = r['x0']; err = 0
        for c, lx in zip(r['text'], r['letters']):
            err = max(err, abs(lx - x))
            x += (tt.advance(c) * r['size'] / tt.upem) if m == 'TT' else round(tt.advance(c) * round(r['size'] * 600 / 72) / tt.upem) * 72 / 600
        worst.append((err, r['font'], r['size'], r['w']))
    worst.sort(reverse=True)
    within = sum(1 for w in worst if w[0] <= 2.0)
    print(f'{m}: lines with all letters within 2 pt: {within}/{len(worst)}; worst: ' +
          ', '.join(f'{w[1]} {w[2]}pt {w[0]:.2f}pt (line {w[3]:.0f}pt)' for w in worst[:4]))
