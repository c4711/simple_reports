# K15: which report files do the host applications call from live code (not from comments)?
# Scans .vb files for string literals ending in .rpt outside VB comments. Writes the names (host material) to <out>.
# usage: python live_reports.py <host root> <out.txt> <app folder> [<app folder> ...]
import sys, os, re

root, out, apps = sys.argv[1], sys.argv[2], sys.argv[3:]
LIT = re.compile(r'"((?:[^"]|"")*)"')

def code_part(line):
    # VB comment: the first ' outside a string literal
    in_str = False
    for i, ch in enumerate(line):
        if ch == '"': in_str = not in_str
        elif ch == "'" and not in_str: return line[:i]
    return line

live, commented = set(), set()
for app in apps:
    for dp, dn, fn in os.walk(os.path.join(root, app)):
        dn[:] = [d for d in dn if d.lower() not in ('bin', 'obj', '.vs', 'tests', 'testresults')]
        for f in fn:
            if not f.lower().endswith('.vb'): continue
            for line in open(os.path.join(dp, f), encoding='utf-8-sig', errors='replace'):
                code = code_part(line)
                for m in LIT.finditer(line):
                    name = m.group(1).replace('""', '"').strip()
                    if not name.lower().endswith('.rpt'): continue
                    name = os.path.basename(name.replace('\\', '/')).lower()
                    (live if m.start() < len(code) else commented).add(name)
with open(out, 'w', encoding='utf-8') as w:
    w.write('\n'.join(sorted(live)) + '\n')
print(f'live report names: {len(live)}; only in comments: {len(commented - live)}')
