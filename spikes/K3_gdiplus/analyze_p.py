# Throw-away K3 analysis: positions of printed Liberation lines (installed font) vs. the Page Model.
import csv, collections, statistics
pm = [p for p in csv.DictReader(open('out/pagemodel.tsv', encoding='utf-8'), delimiter='\t') if p['family'] != 'Arial']
lines = list(csv.DictReader(open('out/lines_p.tsv', encoding='utf-8'), delimiter='\t'))
pages = sorted({int(p['page']) for p in pm})
for variant in ('v_gdiprivate',):
    got = collections.defaultdict(list)
    for l in lines:
        if l['file'] == variant + '.pdf': got[int(l['page'])].append(l)
    rows = []
    for k, page in enumerate(pages):
        items = sorted([p for p in pm if int(p['page']) == page], key=lambda p: float(p['baseline']))
        ls = sorted(got[k + 1], key=lambda l: float(l['y']))
        for it, l in zip(items, ls):
            adv = [float(v) for v in it['adv'].split(',')]
            exp = [float(it['x'])]
            for v in adv[:-1]: exp.append(exp[-1] + v)
            got_x = [float(v) for v in l['letterX'].split(',')]
            # letters without spaces on both sides (spaces may be missing in extraction)
            et = [(c, x) for c, x in zip(it['text'], exp) if c != ' ']
            gt = [(c, x) for c, x in zip(l['text'], got_x) if c != ' ']
            letter_err = max(abs(a[1] - b[1]) for a, b in zip(et, gt)) if len(et) == len(gt) else None
            rows.append(dict(size=float(it['size']), style=it['style'], align=it['align'], ok=l['text'].replace(' ', '') == it['text'].replace(' ', ''),
                             dx0=float(l['x0']) - float(it['x']), dx1=float(l['x1']) - (float(it['x']) + float(it['width'])),
                             dy=float(l['y']) - float(it['baseline']), letter=letter_err))
    print(f'== {variant}: {len(rows)} Liberation lines, text equal: {sum(r["ok"] for r in rows)}')
    for k in ('dx0', 'dx1', 'dy', 'letter'):
        v = [r[k] for r in rows if r[k] is not None]
        print(f'   {k:6}: mean {statistics.mean(v):+.3f}  max|.| {max(abs(x) for x in v):.3f} pt  within 0.5 pt: {sum(1 for x in v if abs(x) <= 0.5)}/{len(v)}')
