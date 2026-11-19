# K14 driver: builds the expected-run files for four tests and runs the level-2 diff prototype on each.
#   T1 self-test     runs built from the Crystal PDF itself              -> must score 100 %
#   T2 perturbation  the T1 runs with known shifts and a changed letter  -> exactly the shifted runs fail
#   T3 our renderer  K3 Page Model vs. its GDI print through "Microsoft Print to PDF" (v_gdi, v_gdiprivate)
#   T4 Crystal       K2 report specs (box, alignment) vs. Crystal's print-path PDFs (print_line_*)
# usage: python run.py [<extra crystal pdf> ...]   (extra PDFs, e.g. host reports from local/, get T1 and T2 only)
import os, sys, csv, random, subprocess, statistics

HERE = os.path.dirname(os.path.abspath(__file__))
SP = os.path.dirname(HERE)
OUT = os.path.join(HERE, 'out'); os.makedirs(OUT, exist_ok=True)
EXE = ['dotnet', os.path.join(HERE, 'K14.Diff', 'bin', 'Release', 'net8.0', 'K14.Diff.dll')]

def run(*args):
    r = subprocess.run(EXE + list(args), capture_output=True, text=True, encoding='utf-8')
    if r.returncode: print(r.stderr); sys.exit(1)
    return r.stdout.strip()

def read(p):
    return list(csv.DictReader(open(p, encoding='utf-8'), delimiter='\t'))

def write(p, rows):
    with open(p, 'w', encoding='utf-8', newline='') as w:
        w.write('page\talign\tanchor\tbaseline\tsize\ttext\n')
        for r in rows:
            w.write(f"{r['page']}\t{r['align']}\t{float(r['anchor']):.3f}\t{float(r['baseline']):.3f}\t{float(r['size']):.2f}\t{r['text']}\n")

def self_and_perturb(pdf, tag, out=OUT):
    base = os.path.join(out, tag + '.self.tsv')
    run('runs', pdf, base)
    print('T1', run('diff', pdf, base))
    rows = read(base)
    rnd = random.Random(14)
    expect_fail = 0
    for r in rows:
        u = rnd.random()
        if u < 0.2: r['anchor'] = float(r['anchor']) + 1.5                       # within tolerance
        elif u < 0.4: r['anchor'] = float(r['anchor']) + 3.0; expect_fail += 1    # beyond 2 pt
        elif u < 0.5: r['baseline'] = float(r['baseline']) + 1.5 * 1.2 * float(r['size']); expect_fail += 1   # 1.5 lines down
        elif u < 0.6 and len(r['text'].strip()) > 3: r['text'] = r['text'][:-1] + ('#' if r['text'][-1] != '#' else '%'); expect_fail += 1
    p = os.path.join(out, tag + '.perturbed.tsv')
    write(p, rows)
    print(f'T2 expected failures {expect_fail} of {len(rows)}:', run('diff', pdf, p, os.path.join(out, tag + '.perturbed.report.tsv')))

# --- T1/T2 on Crystal print-path PDFs (K2, K4) and any extra PDFs given
crystal = [os.path.join(SP, 'K2_textmetrics', 'out', 'crystal', f) for f in ('print_line_00_0.pdf', 'print_line_02_1.pdf', 'print_wrap_00.pdf', 'print_wrap_03.pdf')]
crystal += [os.path.join(SP, 'K4_pagination', 'out', f) for f in ('c1_side.pdf', 'c2_sub.pdf', 'c3_tall.pdf', 'c6_stack.pdf')]
for i, pdf in enumerate(crystal + sys.argv[1:]):
    tag = os.path.splitext(os.path.basename(pdf))[0] if i < len(crystal) else f'extra{i - len(crystal) + 1}'
    print(f'--- {tag}')
    # extra PDFs are host reports: their text goes to local/k14, never into the repository (spec §10)
    local = os.path.join(SP, '..', 'local', 'k14'); os.makedirs(local, exist_ok=True)
    self_and_perturb(pdf, tag, OUT if i < len(crystal) else local)

# --- T3: our own renderer (K3): Page Model vs. its print through Microsoft Print to PDF
pm = read(os.path.join(SP, 'K3_gdiplus', 'out', 'pagemodel.tsv'))
for pdf, fam_filter in (('v_gdi.pdf', lambda f: f == 'Arial'), ('v_gdiprivate.pdf', lambda f: f != 'Arial')):
    items = [p for p in pm if fam_filter(p['family'])]
    pages = sorted({int(p['page']) for p in items})
    rows = []
    for p in items:
        right = p['align'] == 'R'
        rows.append(dict(page=pages.index(int(p['page'])) + 1, align='R' if right else 'L',
                         anchor=float(p['x']) + (float(p['width']) if right else 0.0), baseline=p['baseline'], size=p['size'], text=p['text']))
    path = os.path.join(OUT, 'k3_' + pdf.replace('.pdf', '.tsv'))
    write(path, rows)
    print('T3', run('diff', os.path.join(SP, 'K3_gdiplus', 'out', pdf), path, path.replace('.tsv', '.report.tsv')))

# --- T4: Crystal print path vs. predictions from the K2 report spec, with our model's rules:
#   start x = box left + inset (left), box right - inset - width (right), box centre - width / 2 (centre), where width is the
#   unhinted TrueType width (K2); baseline = box top + ascent. Our layout engine does not exist yet, so the page origin is
#   calibrated once per PDF from the first left-aligned object. Runs are compared by their start (first glyph); a second
#   pass compares centred and right-aligned runs by their printed centre / right edge, to show why the start is the anchor.
sys.path.insert(0, os.path.join(SP, 'K2_textmetrics'))
from ttwidth import TT
FONTFILES = {('Arial', '0'): 'arial.ttf', ('Arial', '1'): 'arialbd.ttf', ('Times New Roman', '0'): 'times.ttf', ('Microsoft Sans Serif', '0'): 'micross.ttf'}
tts = {k: TT(os.path.join('C:/Windows/Fonts', v)) for k, v in FONTFILES.items()}
spec = read(os.path.join(SP, 'K2_textmetrics', 'out', 'crystal', 'spec.tsv'))
INSET = 0.18   # Crystal's left/right inset, K2: 0.12-0.24 pt
ASCENT = 0.905
for rep in sorted({s['report'] for s in spec if s['report'].startswith('line_')}):
    pdf = os.path.join(SP, 'K2_textmetrics', 'out', 'crystal', 'print_' + rep + '.pdf')
    objs = [s for s in spec if s['report'] == rep]
    selfp = os.path.join(OUT, 'print_' + rep + '.self.tsv'); run('runs', pdf, selfp)
    obs = read(selfp)
    first = objs[0]   # the first object is left-aligned and fits its box
    o0 = next(o for o in sorted(obs, key=lambda r: float(r['baseline'])) if o['text'].replace(' ', '') == first['text'].replace(' ', ''))
    ox = float(o0['anchor']) - (int(first['leftTw']) / 20 + INSET)
    oy = float(o0['baseline']) - (int(first['topTw']) / 20 + ASCENT * float(first['size']))
    for mode in ('start', 'edge'):
        rows = []
        for s_ in objs:
            size = float(s_['size'])
            w = tts[(s_['font'], s_['bold'])].width(s_['text'], size)
            left, box = ox + int(s_['leftTw']) / 20, int(s_['widthTw']) / 20
            start = {'L': left + INSET, 'R': left + box - INSET - w, 'C': left + box / 2 - w / 2}[s_['align']]
            if mode == 'start': align, anchor = 'L', start
            else: align, anchor = s_['align'], {'L': start, 'R': left + box - INSET, 'C': left + box / 2}[s_['align']]
            rows.append(dict(page=1, align=align, anchor=anchor, baseline=oy + int(s_['topTw']) / 20 + ASCENT * size, size=size, text=s_['text']))
        path = os.path.join(OUT, f'k2_{rep}.{mode}.tsv'); write(path, rows)
        print(f'T4 {mode:5}', run('diff', pdf, path, path.replace('.tsv', '.report.tsv')))
