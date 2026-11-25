# Writes liberation_metrics.tsv, the reference data of test T-FONT-01 (test plan 4.4): the metrics fontTools reads from
# the Liberation fonts in /fonts. Run once when the fonts change: python -I tests/fonts/make_reference.py
# Needs fontTools (pip install fonttools).
import os
import sys

from fontTools.ttLib import TTFont

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
FONTS = os.path.join(ROOT, 'fonts')
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'liberation_metrics.tsv')

# Basic Latin, Latin-1, Latin Extended-A, typographic punctuation, the euro sign; U+4E00 and U+1F600 are not in the fonts.
CODE_POINTS = (list(range(0x20, 0x7F)) + list(range(0xA0, 0x180))
               + [0x2013, 0x2014, 0x2018, 0x2019, 0x201A, 0x201C, 0x201D, 0x201E, 0x2022, 0x2026, 0x20AC, 0x2122, 0x4E00, 0x1F600])


def main():
    lines = ['# T-FONT-01 reference: metrics of the Liberation fonts read with fontTools ' + __import__('fontTools').version
             + ' (tests/fonts/make_reference.py).',
             '# font\tkey\tvalue: "upem", "hhea" (ascender descender lineGap), "win" (winAscent winDescent), "names" (family subfamily),',
             '# or a code point in hex with its advance width in font units and 1 if the font maps it (0: glyph 0).']
    for name in sorted(os.listdir(FONTS)):
        if not name.lower().endswith('.ttf'):
            continue
        font = TTFont(os.path.join(FONTS, name))
        cmap = font.getBestCmap()
        hmtx = font['hmtx']
        order = font.getGlyphOrder()
        hhea, os2 = font['hhea'], font['OS/2']
        lines.append(f'{name}\tupem\t{font["head"].unitsPerEm}')
        lines.append(f'{name}\thhea\t{hhea.ascent} {hhea.descent} {hhea.lineGap}')
        lines.append(f'{name}\twin\t{os2.usWinAscent} {os2.usWinDescent}')
        lines.append(f'{name}\tnames\t{font["name"].getDebugName(1)}|{font["name"].getDebugName(2)}')
        for cp in CODE_POINTS:
            glyph = cmap.get(cp, order[0])
            lines.append(f'{name}\t{cp:04X}\t{hmtx[glyph][0]} {1 if cp in cmap else 0}')
    with open(OUT, 'w', encoding='utf-8', newline='\n') as f:
        f.write('\n'.join(lines) + '\n')
    print(OUT, len(lines))


if __name__ == '__main__':
    sys.exit(main())
