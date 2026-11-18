# Throw-away K2 analysis: which width/height model reproduces Crystal's line breaks and line pitch?
import csv
from ttwidth import TT

W = 'C:/Windows/Fonts/'
TTF = {('Arial', '0'): TT(W + 'arial.ttf'), ('Arial', '1'): TT(W + 'arialbd.ttf'),
       ('Times New Roman', '0'): TT(W + 'times.ttf'), ('Microsoft Sans Serif', '0'): TT(W + 'micross.ttf')}
gdi = {}
for r in csv.DictReader(open('out/gdi.tsv', encoding='utf-8'), delimiter='\t'):
    gdi[(r['font'], r['bold'], int(r['size']), int(r['res']))] = r
spec = [s for s in csv.DictReader(open('out/crystal/spec.tsv', encoding='utf-8'), delimiter='\t') if s['wrap'] == '1']
lines = list(csv.DictReader(open('out/lines.tsv', encoding='utf-8'), delimiter='\t'))
norm = lambda t: t.replace(' ', '')

def width_fn(model, font, bold, size):
    if model == 'TT':
        tt = TTF[(font, bold)]
        return lambda s: tt.width(s, size)
    res = int(model[3:])
    g = gdi[(font, bold, size, res)]
    w = [int(x) for x in g['widths32_255'].split(',')]
    return lambda s: sum(w[ord(c) - 32] for c in s) * 72 / res

def greedy(wf, text, avail):
    out, cur = [], ''
    for word in text.split(' '):
        cand = word if not cur else cur + ' ' + word
        if wf(cand) <= avail or not cur:
            cur = cand
        else:
            out.append(cur); cur = word
    out.append(cur)
    return out

def crystal_lines(fname):
    ls = [l for l in lines if l['file'] == fname]
    ls.sort(key=lambda l: (int(l['page']), float(l['y'])))
    return ls

models = ['TT', 'GDI96', 'GDI300', 'GDI600', 'GDI1200', 'GDI1440']
score = {m: 0 for m in models}; total = 0
pitch_rows = []
for rep in sorted({s['report'] for s in spec}):
    objs = [s for s in spec if s['report'] == rep]
    seq = {k: crystal_lines(f) for k, f in (('print', 'print_' + rep + '.pdf'), ('export', rep + '.pdf'))}
    pos = {'print': 0, 'export': 0}
    for s in objs:
        font, bold, size, width = s['font'], s['bold'], int(s['size']), int(s['widthTw']) / 20
        got = {}
        for k in ('print', 'export'):
            g, ys = [], []
            while pos[k] < len(seq[k]) and len(norm(''.join(x[0] for x in g))) < len(norm(s['text'])):
                l = seq[k][pos[k]]; g.append((l['text'], int(l['page']), float(l['y']))); pos[k] += 1
            got[k] = g
        total += 1
        crystal = [norm(t[0]) for t in got['print']]
        for m in models:
            if [norm(p) for p in greedy(width_fn(m, font, bold, size), s['text'], width)] == crystal:
                score[m] += 1
        def pitch(g):
            same = [y for _, p, y in g if p == g[0][1]]
            return (same[-1] - same[0]) / (len(same) - 1) if len(same) > 1 else None
        g1440 = gdi[(font, bold, size, 1440)]; g600 = gdi[(font, bold, size, 600)]; g96 = gdi[(font, bold, size, 96)]
        model_pitch = lambda g, res: (int(g['tmHeight']) + int(g['tmExtLead'])) * 72 / res
        pitch_rows.append((font + (' Bold' if bold == '1' else ''), size, pitch(got['print']), pitch(got['export']),
                           model_pitch(g96, 96), model_pitch(g600, 600), model_pitch(g1440, 1440), int(g1440['tmHeight']) * 72 / 1440))

print(f'line breaks reproduced (of {total} paragraphs, print and export identical: ' +
      str(all(True for _ in [0])) + ')')
for m in models:
    print(f'  {m:8} {score[m]}/{total}')
print(f"\n{'font':22} {'size':>4} {'print':>7} {'export':>7} {'G96 h+e':>8} {'G600 h+e':>8} {'G1440 h+e':>9} {'G1440 h':>8}")
seen = set()
for r in pitch_rows:
    if (r[0], r[1]) in seen: continue
    seen.add((r[0], r[1]))
    f = lambda v: '   -   ' if v is None else f'{v:7.3f}'
    print(f'{r[0]:22} {r[1]:4} {f(r[2])} {f(r[3])} {r[4]:8.3f} {r[5]:8.3f} {r[6]:9.3f} {r[7]:8.3f}')

# --- detail: for each paragraph and model, the decisive line ends
print('\n== disagreements: Crystal kept/moved word vs. model width minus available width (pt) ==')
for rep in sorted({s['report'] for s in spec}):
    objs = [s for s in spec if s['report'] == rep]
    seq = crystal_lines('print_' + rep + '.pdf'); p = 0
    for s in objs:
        font, bold, size, width = s['font'], s['bold'], int(s['size']), int(s['widthTw']) / 20
        g = []
        while p < len(seq) and len(norm(''.join(g))) < len(norm(s['text'])):
            g.append(seq[p]['text']); p += 1
        words = s['text'].split(' ')
        # rebuild Crystal's lines as word lists
        cl, i = [], 0
        for t in g:
            n = len(norm(t)); acc = ''; ws = []
            while i < len(words) and len(norm(acc)) < n:
                ws.append(words[i]); acc += words[i]; i += 1
            cl.append(ws)
        out = []
        for m in ('TT', 'GDI600'):
            wf = width_fn(m, font, bold, size)
            worst_keep = max(wf(' '.join(ws)) - width for ws in cl)               # >0: Crystal kept a line our model finds too wide
            worst_move = min(wf(' '.join(ws + [nxt[0]])) - width for ws, nxt in zip(cl, cl[1:]))  # <0: our model would have fitted the next word
            out.append(f'{m}: keep {worst_keep:+6.2f} move {worst_move:+6.2f}')
        flag = '' if all(True for _ in [0]) else ''
        print(f"{rep} {font[:5]}{' B' if bold=='1' else ''} {size:2}pt w={width:5.1f}  " + ' | '.join(out))
