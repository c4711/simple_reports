# Throw-away WP8 helper: compact per-page view of lines.tsv (runs of numbered lines collapsed).
import csv, sys, re, collections
rows = list(csv.DictReader(open(sys.argv[1], encoding='utf-8', errors='replace'), delimiter='\t'))
want = sys.argv[2:] 
by = collections.OrderedDict()
for r in rows:
    if want and not any(r['file'].startswith(w) for w in want): continue
    by.setdefault(r['file'], collections.OrderedDict()).setdefault(int(r['page']), []).append(r)
for f, pages in by.items():
    print('=====', f)
    for p, rs in pages.items():
        out = []; run = None
        for r in rs:
            if r['kind'] != 'text':
                out.append(f"{r['kind']}({r['x']},{r['y']})-({r['x2']},{r['y2']})"); run = None; continue
            m = re.match(r'^([A-Z]+)(\d+) Zeile', r['text']) or re.match(r'^(R|P)(\d{2,3})\b', r['text'])
            key = (m.group(1), r['x']) if m else None
            if key and run and run[0] == key:
                run[2] = r; run[3] += 1; continue
            if run: out.append(fmt(run)) if False else None
            if key:
                run = [key, r, r, 1]; out.append(run); continue
            run = None
            out.append(f"{r['text'][:28]}@{r['x']},{r['y']}")
        def show(o):
            if isinstance(o, list):
                a, b, n = o[1], o[2], o[3]
                return f"[{a['text'][:4]}..{b['text'][:4]} n={n} y{a['y']}-{b['y']} x{a['x']}]" if n > 1 else f"{a['text'][:28]}@{a['x']},{a['y']}"
            return o
        print('  p', p, ' | '.join(show(o) for o in out))
