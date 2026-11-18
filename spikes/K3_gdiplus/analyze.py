# Throw-away K3 analysis: printed GDI+ positions vs. Page Model.
import csv, collections, statistics
pm = list(csv.DictReader(open('out/pagemodel.tsv', encoding='utf-8'), delimiter='\t'))
lines = list(csv.DictReader(open('out/lines.tsv', encoding='utf-8'), delimiter='\t'))
A4H = 841.89
for variant in ('ad16', 'gridfit'):
    got = collections.defaultdict(list)
    for l in lines:
        if l['file'] == variant + '.pdf': got[int(l['page'])].append(l)
    rows = []
    for page in sorted({int(p['page']) for p in pm}):
        items = sorted([p for p in pm if int(p['page']) == page], key=lambda p: float(p['baseline']))
        ls = sorted(got[page], key=lambda l: float(l['y']))
        ls = [l for l in ls if l['text'].replace(' ', '')]  # drop empty
        assert len(ls) == len(items), (variant, page, len(ls), len(items))
        for it, l in zip(items, ls):
            ok = l['text'].replace(' ', '') == it['text'].replace(' ', '')
            x0 = float(l['x0']); x1 = float(l['x1']); y = float(l['y'])
            rows.append(dict(fam=it['family'], style=it['style'], size=float(it['size']), align=it['align'], ok=ok,
                             dx0=x0 - float(it['x']), dx1=x1 - (float(it['x']) + float(it['width'])), dy=y - float(it['baseline'])))
    bad = sum(1 for r in rows if not r['ok'])
    print(f'== {variant}: {len(rows)} lines, text mismatches {bad}')
    for k in ('dx0', 'dx1', 'dy'):
        v = [r[k] for r in rows]
        print(f'   {k}: mean {statistics.mean(v):+.3f}  max|.| {max(abs(x) for x in v):.3f} pt  within 0.5 pt: {sum(1 for x in v if abs(x) <= 0.5)}/{len(v)}')
    worst = sorted(rows, key=lambda r: -abs(r['dx1']))[:4]
    print('   worst line ends:', '; '.join(f"{r['fam']} {r['style']} {r['size']:.0f}pt {r['align']} {r['dx1']:+.2f}" for r in worst))
    by = collections.defaultdict(list)
    for r in rows: by[(r['fam'], r['style'])].append(r['dy'])
    print('   baseline offset per font:', ', '.join(f'{k[0]} {k[1]} {statistics.mean(v):+.2f}' for k, v in by.items()))

m = list(csv.DictReader(open('out/ad16.measure.tsv', encoding='utf-8'), delimiter='\t'))
print('\n== GDI+ measured width minus Page Model width (AntiAlias), and GDI+ cell ascent minus Core ascent')
for k in ('gdipW96', 'gdipW600'):
    d = [float(r[k]) - float(r['modelWidth']) for r in m]
    rel = [abs(float(r[k]) - float(r['modelWidth'])) / float(r['modelWidth']) for r in m]
    print(f'   {k}: max|d| {max(abs(x) for x in d):.3f} pt, max rel {max(rel)*100:.3f} %')
d = [float(r['gdipAscent']) - float(r['coreAscent']) for r in m]
print(f'   ascent: max|d| {max(abs(x) for x in d):.4f} pt')
