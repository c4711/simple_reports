# K13: size of the formulas in the host reports (from the K7 XML dump), to shape the benchmark.
# Prints only aggregates: formulas per report and tokens per formula (percentiles), plus construct frequencies.
# usage: python formula_stats.py <k7 xml dir> <used_reports.txt>
import sys, os, glob, re, collections
import xml.etree.ElementTree as ET

NS = '{http://www.crystaldecisions.com/report}'
XSI = '{http://www.w3.org/2001/XMLSchema-instance}type'
xml_dir, used_file = sys.argv[1:3]
used = {l.strip().lower()[:-4] for l in open(used_file, encoding='utf-8') if l.strip().lower().endswith('.rpt') and len(l.strip()) > 4}
TOKEN = re.compile(r'"[^"]*"|\{[^}]*\}|\d+(?:\.\d+)?|[A-Za-z_]\w*|<>|<=|>=|[-+*/\\&=<>(),;\[\]^]')

per_report, sizes, constructs = [], [], collections.Counter()
for d in glob.glob(os.path.join(xml_dir, '*', '')):
    rep = os.path.basename(os.path.normpath(d))
    if rep.lower() not in used: continue
    n = 0
    for f in glob.glob(os.path.join(d, '*.DataDefinition.xml')) + glob.glob(os.path.join(d, '*.ReportDefinition.xml')):
        root = ET.parse(f).getroot()
        texts = []
        if f.endswith('DataDefinition.xml'):
            texts = [e.findtext(NS + 'Text') for e in root.iter(NS + 'Field') if (e.get(XSI) or '').endswith('FormulaField')]
        else:
            texts = [fo.find(NS + 'Value').findtext(NS + 'Text') for fo in root.iter(NS + 'Formula') if fo.find(NS + 'ID') is not None and fo.find(NS + 'Value') is not None]
        for t in texts:
            if not t: continue
            n += 1
            toks = TOKEN.findall(re.sub(r'//[^\n]*', '', t))
            sizes.append(len(toks))
            low = [x.lower() for x in toks]
            if 'if' in low: constructs['if'] += 1
            if 'select' in low: constructs['select'] += 1
            if any(x.startswith('{') for x in toks): constructs['field ref'] += 1
            if any(x.startswith('"') for x in toks): constructs['string literal'] += 1
            for fn in ('totext', 'trim', 'len', 'left', 'mid', 'right', 'round', 'isnull', 'cstr', 'isdate', 'abs', 'sum'):
                if fn in low: constructs[fn] += 1
    per_report.append(n)

def pct(v, p): v = sorted(v); return v[min(len(v) - 1, int(p / 100 * len(v)))]
print(f'host reports: {len(per_report)}; formulas incl. conditional formulas: {sum(per_report)}')
print(f'formulas per report: median {pct(per_report, 50)}, p90 {pct(per_report, 90)}, max {max(per_report)}')
print(f'tokens per formula: median {pct(sizes, 50)}, p90 {pct(sizes, 90)}, p99 {pct(sizes, 99)}, max {max(sizes)}')
print('formulas using:', ', '.join(f'{k} {v}' for k, v in constructs.most_common()))
