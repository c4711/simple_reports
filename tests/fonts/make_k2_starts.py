# Writes k2_line_starts.tsv (T-FONT-06) from the K2 measurements (doc/checks/K2_textmetrics.md; spikes/K2_textmetrics/out,
# dev PC only): where Crystal's print path starts each single line of a 5 in wide box, per font, size and alignment.
# Lines that Crystal wrapped (14 pt, some 12 pt) are left out.
import collections, csv, os
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '..', '..', 'spikes', 'K2_textmetrics', 'out')
read = lambda p: list(csv.DictReader(open(os.path.join(OUT, p), encoding='utf-8'), delimiter='\t'))
squash = lambda s: s.replace(' ', '')
lines = collections.defaultdict(list)
for l in read('lines.tsv'):
    lines[l['file']].append(l)
n = 0
with open(os.path.join(HERE, 'k2_line_starts.tsv'), 'w', encoding='utf-8', newline='\n') as w:
    w.write('# Crystal line starts (pt from the page edge), box at x 54, 360 pt wide. Written by make_k2_starts.py.\n')
    w.write('font\tbold\tsize\talign\tx\ttext\n')
    for report in sorted({s['report'] for s in read(os.path.join('crystal', 'spec.tsv')) if s['wrap'] == '0'}):
        order = [s for s in read(os.path.join('crystal', 'spec.tsv')) if s['report'] == report]
        printed = sorted(lines['print_' + report + '.pdf'], key=lambda l: float(l['y']))
        # Objects and lines are in the same order; a wrapped object adds a line, so only up to the first of them.
        for s, l in zip(order, printed):
            if squash(s['text']) != squash(l['text']):
                break
            w.write(f"{s['font']}\t{s['bold']}\t{s['size']}\t{s['align']}\t{float(l['x0']):.3f}\t{s['text']}\n")
            n += 1
print(n, 'lines')
