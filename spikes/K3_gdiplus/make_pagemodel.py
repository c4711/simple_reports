# Throw-away K3 helper: write a small Page Model (text items with x, baseline, expected width) as TSV.
# Fonts: Liberation (repository /fonts, not installed in Windows) and Arial (Windows).
import os, sys
from ttwidth import TT
FONTS = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..', 'fonts'))
files = [('LiberationSans-Regular.ttf', 'Liberation Sans', 'Regular'), ('LiberationSans-Bold.ttf', 'Liberation Sans', 'Bold'),
         ('LiberationSans-Italic.ttf', 'Liberation Sans', 'Italic'), ('LiberationSerif-Regular.ttf', 'Liberation Serif', 'Regular'),
         ('C:/Windows/Fonts/arial.ttf', 'Arial', 'Regular')]
texts = ['Rechnung Nr. 4711 - Summe 1.234,56 EUR AOU aou ss', 'WWW iiii MMM llll 0123456789 %&/()=?',
         'Die Lieferung erfolgt frei Haus innerhalb von vierzehn Tagen nach Auftragseingang.']
out = open(sys.argv[1], 'w', encoding='utf-8', newline='\n')
out.write('id\tpage\tfile\tfamily\tstyle\tsize\talign\tx\tbaseline\twidth\tascent\ttext\tadv\n')
y = 40.0; n = 0; page = 1
for f, fam, style in files:
    path = f if os.path.isabs(f) else os.path.join(FONTS, f)
    tt = TT(path)
    for size in (7, 9, 10, 12, 14):
        for ti, t in enumerate(texts):
            w = tt.width(t, size)
            for align in ('L', 'R'):
                x = 40.0 if align == 'L' else 555.0 - w
                asc = tt.winAsc * size / tt.upem          # Core's ascent (unhinted, from OS/2 winAscent)
                out.write(f'{n}\t{page}\t{path}\t{fam}\t{style}\t{size}\t{align}\t{x:.2f}\t{y:.2f}\t{w:.4f}\t{asc:.4f}\t{t}\t' + ','.join(f'{tt.advance(c) * size / tt.upem:.4f}' for c in t) + '\n')
                n += 1
                y += size * 1.35
                if y > 780:
                    y = 40.0; page += 1
out.close()
print(n, 'items')
