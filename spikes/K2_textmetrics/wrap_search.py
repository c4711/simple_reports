# Throw-away K2 analysis: search width model and available-width offset that best reproduce Crystal's line breaks.
import csv
from ttwidth import TT

W = 'C:/Windows/Fonts/'
TTF = {('Arial', '0'): TT(W + 'arial.ttf'), ('Arial', '1'): TT(W + 'arialbd.ttf'),
       ('Times New Roman', '0'): TT(W + 'times.ttf'), ('Microsoft Sans Serif', '0'): TT(W + 'micross.ttf')}
gdi = {(r['font'], r['bold'], int(r['size']), int(r['res'])): r
       for r in csv.DictReader(open('out/gdi.tsv', encoding='utf-8'), delimiter='\t')}
spec = [s for s in csv.DictReader(open('out/crystal/spec.tsv', encoding='utf-8'), delimiter='\t') if s['wrap'] == '1']
lines = list(csv.DictReader(open('out/lines.tsv', encoding='utf-8'), delimiter='\t'))
norm = lambda t: t.replace(' ', '')

def wf(model, font, bold, size):
    if model == 'TT':
        tt = TTF[(font, bold)]
        return lambda s: tt.width(s, size)
    scaled = model.startswith('S')
    res = int(model.lstrip('SGDI'))
    g = gdi[(font, bold, size, res)]
    w = [int(x) for x in g['widths32_255'].split(',')]
    k = (size * res / 72) / int(g['ppem']) if scaled else 1.0
    return lambda s: sum(w[ord(c) - 32] for c in s) * 72 / res * k

def greedy(f, text, avail):
    out, cur = [], ''
    for word in text.split(' '):
        cand = word if not cur else cur + ' ' + word
        if f(cand) <= avail or not cur:
            cur = cand
        else:
            out.append(cur); cur = word
    out.append(cur)
    return out

# Crystal's lines per paragraph (print)
cases = []
for rep in sorted({s['report'] for s in spec}):
    seq = sorted([l for l in lines if l['file'] == 'print_' + rep + '.pdf'], key=lambda l: (int(l['page']), float(l['y'])))
    p = 0
    for s in [s for s in spec if s['report'] == rep]:
        g = []
        while p < len(seq) and len(norm(''.join(g))) < len(norm(s['text'])):
            g.append(seq[p]['text']); p += 1
        cases.append((s, [norm(x) for x in g]))

for m in ['TT', 'GDI600', 'SGDI600', 'GDI1200', 'GDI1440', 'SGDI1440']:
    best = None
    for d10 in range(-30, 31):
        d = d10 / 10
        n = sum(1 for s, g in cases
                if [norm(x) for x in greedy(wf(m, s['font'], s['bold'], int(s['size'])), s['text'], int(s['widthTw']) / 20 + d)] == g)
        if d10 == 0: at0 = n
        if best is None or n > best[0]: best = (n, d)
    print(f'{m:9} at box width: {at0}/{len(cases)}   best: {best[0]}/{len(cases)} with available width = box {best[1]:+.1f} pt')
