# Throw-away K2 analysis: line breaks and line spacing of growing paragraphs (wrap reports).
import csv, collections
from ttwidth import TT

W = 'C:/Windows/Fonts/'
FONTS = {('Arial', '0'): TT(W + 'arial.ttf'), ('Arial', '1'): TT(W + 'arialbd.ttf'),
         ('Times New Roman', '0'): TT(W + 'times.ttf'), ('Microsoft Sans Serif', '0'): TT(W + 'micross.ttf')}
spec = [s for s in csv.DictReader(open('out/crystal/spec.tsv', encoding='utf-8'), delimiter='\t') if s['wrap'] == '1']
lines = list(csv.DictReader(open('out/lines.tsv', encoding='utf-8'), delimiter='\t'))

def norm(t):
    return t.replace(' ', '')

def greedy(tt, text, size, avail):
    words = text.split(' ')
    out, cur = [], ''
    for w in words:
        cand = w if not cur else cur + ' ' + w
        if tt.width(cand, size) <= avail or not cur:
            cur = cand
        else:
            out.append(cur); cur = w
    out.append(cur)
    return out

ok = {'export': 0, 'print': 0}; total = 0; pitch_rows = []
for rep in sorted({s['report'] for s in spec}):
    objs = [s for s in spec if s['report'] == rep]
    for kind, fname in (('export', rep + '.pdf'), ('print', 'print_' + rep + '.pdf')):
        ls = [l for l in lines if l['file'] == fname]
        ls.sort(key=lambda l: (int(l['page']), float(l['y'])))
        pos = 0
        for s in objs:
            tt = FONTS[(s['font'], s['bold'])]; size = int(s['size']); width = int(s['widthTw']) / 20
            # collect consecutive lines until the paragraph text is complete
            got, ys, target = [], [], norm(s['text'])
            while pos < len(ls) and len(norm(''.join(got))) < len(target):
                got.append(ls[pos]['text']); ys.append((int(ls[pos]['page']), float(ls[pos]['y']))); pos += 1
            if kind == 'export':
                total += 1
            # find the available width that reproduces Crystal's breaks (search insets 0..6 pt)
            match = None
            for inset10 in range(0, 61):
                pred = greedy(tt, s['text'], size, width - inset10 / 10)
                if [norm(p) for p in pred] == [norm(g) for g in got]:
                    match = inset10 / 10; break
            pred0 = greedy(tt, s['text'], size, width)
            same0 = [norm(p) for p in pred0] == [norm(g) for g in got]
            if same0:
                ok[kind] += 1
            if kind == 'print':
                same_page = [y for p, y in ys if p == ys[0][0]]
                pitch = (same_page[-1] - same_page[0]) / (len(same_page) - 1) if len(same_page) > 1 else None
                gdi = (tt.winAsc + tt.winDesc) * size / tt.upem
                hhea = (tt.ascender - tt.descender + tt.linegap) * size / tt.upem
                pitch_rows.append((s['font'] + (' Bold' if s['bold'] == '1' else ''), size, width, len(got), pitch, gdi, hhea, same0, match))
            if not same0 and kind == 'print':
                print(f"{rep} {s['font']} {size}pt w={width}: Crystal lines {len(got)}, TT greedy {len(pred0)}; first difference:")
                for a, b in zip(got, pred0):
                    if norm(a) != norm(b):
                        print('   crystal:', a); print('   ours   :', b); break

print(f"\nline breaks identical with TT widths and full box width: export {ok['export']}/{total}, print {ok['print']}/{total}")
print(f"\n{'font':22} {'size':>4} {'box':>6} {'lines':>5} {'pitch':>7} {'win a+d':>8} {'hhea':>7}  breaks  min inset that matches")
for r in pitch_rows:
    print(f"{r[0]:22} {r[1]:4} {r[2]:6.1f} {r[3]:5} {r[4] if r[4] is None else round(r[4],3):>7} {r[5]:8.3f} {r[6]:7.3f}  {'same' if r[7] else 'DIFF':5}  {r[8]}")
