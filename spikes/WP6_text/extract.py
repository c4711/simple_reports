# Throw-away WP6 helper: dumps the text lines (baseline, x, text) and vector drawings of Crystal's PDFs as TSV.
# Usage: python -I extract.py <pdf> ... > lines.tsv
import sys, warnings
warnings.filterwarnings('ignore')
import pymupdf as fitz
sys.stdout.reconfigure(encoding="utf-8", newline=chr(10))

print('file\tpage\tkind\ty\tx\tx2\ty2\ttext')
for path in sys.argv[1:]:
    name = path.replace('\\', '/').split('/')[-1]
    doc = fitz.open(path)
    for pno, page in enumerate(doc, 1):
        rows = []
        for block in page.get_text('dict')['blocks']:
            for line in block.get('lines', []):
                # A line of PyMuPDF can join runs of two columns that share a baseline: split it where the runs are apart.
                groups = []
                for sp in line['spans']:
                    if groups and sp['bbox'][0] - groups[-1][-1]['bbox'][2] < 10 and abs(sp['origin'][1] - groups[-1][-1]['origin'][1]) < 1:
                        groups[-1].append(sp)
                    else:
                        groups.append([sp])
                for spans in groups:
                    text = ''.join(s['text'] for s in spans).strip()
                    if not text: continue
                    x, y = spans[0]['origin']
                    rows.append((round(y, 2), round(x, 2), 'text', '', '', text))
        for d in page.get_drawings():
            for item in d['items']:
                if item[0] == 'l':
                    p, q = item[1], item[2]
                    rows.append((round(p.y, 2), round(p.x, 2), 'line', round(q.x, 2), round(q.y, 2), ''))
                elif item[0] == 're':
                    r = item[1]
                    rows.append((round(r.y0, 2), round(r.x0, 2), 'rect', round(r.x1, 2), round(r.y1, 2), d.get('type', '')))
        for y, x, kind, x2, y2, text in sorted(rows):
            print(f'{name}\t{pno}\t{kind}\t{y}\t{x}\t{x2}\t{y2}\t{text}')
