# Throw-away K4 helper: compact per-page summary of printed lines per element.
import csv, collections, sys
rows = list(csv.DictReader(open(sys.argv[1], encoding='utf-8'), delimiter='\t'))
by = collections.defaultdict(list)
for r in rows: by[r['file']].append(r)
for f in sorted(by, key=lambda x: int(x.split('_')[0][1:]) if x[1].isdigit() else 0):
    print('=====', f)
    pages = collections.defaultdict(list)
    for r in by[f]: pages[int(r['page'])].append(r)
    for p in sorted(pages):
        ls = sorted(pages[p], key=lambda r: (float(r['y']), float(r['x0'])))
        groups = collections.OrderedDict()
        for r in ls:
            t = r['text'].replace(' ', '')
            for part in ([t] if not (t[:1] in 'ABCS' and t[1:3].isdigit()) else [t]):
                key = t[:1] + '@' + str(round(float(r['x0']))) if t[:1] in 'ABCS' and t[1:3].isdigit() else t[:12]
                groups.setdefault(key, []).append((float(r['y']), t[:3]))
        print('  page', p, ' '.join(f"{k}:{len(v)}[{v[0][1]}..{v[-1][1]} y{v[0][0]:.1f}-{v[-1][0]:.1f}]" if len(v) > 1 else f"{k}[y{v[0][0]:.1f}]" for k, v in groups.items()))
