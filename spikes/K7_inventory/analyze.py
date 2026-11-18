# K7: aggregate the RAS XML dumps (K7.Inventory dump) into feature counts for the host reports and the corpus.
# Prints only aggregated figures (safe for the docs); with --detail it also writes per-report lists to local/.
# usage: python analyze.py <xmlDir> <usedReports.txt> [--detail <file>]
import sys, os, re, glob, collections
import xml.etree.ElementTree as ET

NS = '{http://www.crystaldecisions.com/report}'
XSI = '{http://www.w3.org/2001/XMLSchema-instance}type'
xml_dir, used_file = sys.argv[1], sys.argv[2]
detail = sys.argv[sys.argv.index('--detail') + 1] if '--detail' in sys.argv else None

def tag(e): return e.tag.replace(NS, '')
def typ(e): return (e.get(XSI) or '').replace('CrystalReports.', '')
def child(e, name):
    return e.find(NS + name) if e is not None else None
def text(e, name, default=''):
    c = child(e, name)
    return c.text if c is not None and c.text is not None else default
def load(path):
    try: return ET.parse(path).getroot()
    except Exception: return None

used = set()
for line in open(used_file, encoding='utf-8'):
    n = line.strip().lower()
    if n.endswith('.rpt') and len(n) > 4: used.add(n[:-4])

reports = sorted(d for d in glob.glob(os.path.join(xml_dir, '**', 'done'), recursive=True))
reports = [os.path.dirname(d) for d in reports]

# feature -> set of reports, per scope; plus occurrence counters
F = {'H': collections.defaultdict(set), 'C': collections.defaultdict(set)}
N = {'H': collections.Counter(), 'C': collections.Counter()}
V = {'H': collections.defaultdict(collections.Counter), 'C': collections.defaultdict(collections.Counter)}  # value histograms (occurrences)
VR = {'H': collections.defaultdict(lambda: collections.defaultdict(set)), 'C': collections.defaultdict(lambda: collections.defaultdict(set))}
funcs = {'H': collections.defaultdict(set), 'C': collections.defaultdict(set)}
details = collections.defaultdict(list)

def scopes(rep): return ['C', 'H'] if rep in hostset else ['C']
def add(rep, feature, n=1):
    for s in scopes(rep): F[s][feature].add(rep); N[s][feature] += n
def val(rep, key, value):
    for s in scopes(rep): V[s][key][value] += 1; VR[s][key][value].add(rep)

KW = set('if then else and or not in to select case default local global shared numbervar stringvar datevar booleanvar currencyvar datetimevar timevar whileprintingrecords whilereadingrecords beforereadingrecords evaluateafter true false do while for step exit is like startswith mod formula dim as end next return'.split())
def scan_formula(rep, t):
    if not t: return
    t = re.sub(r'//[^\r\n]*', '', t); t = re.sub(r'"[^"]*"', '""', t); t = re.sub(r"'[^'\r\n]*'", "''", t); t = re.sub(r'\{[^}]*\}', 'X', t)
    for m in re.finditer(r'(?i)\b([a-z_][a-z0-9_]*)\s*\(', t):
        n = m.group(1).lower()
        if n in KW or n.startswith('cr'): continue
        for s in scopes(rep): funcs[s][n].add(rep)

def ref_kind(ds):
    ds = (ds or '').strip()
    if ds.startswith('{@'): return 'formula'
    if ds.startswith('{?'): return 'parameter'
    if ds.startswith('{#'): return 'runningTotal'
    if re.match(r'^\{[^}.]+\.[^}]+\}$', ds): return 'dbField'
    if ds.lower().startswith(('sum', 'count', 'maximum', 'minimum', 'average')) or ds.startswith('Sum ('): return 'summary'
    if ds.startswith('Group'): return 'groupName'
    return 'special:' + ds.strip('{}')

def numeric_sig(ff):
    nf = child(ff, 'NumericFormat')
    if nf is None: return None
    keys = ['NDecimalPlaces', 'RoundingFormat', 'ThousandsSeparator', 'NegativeFormat', 'CurrencySymbolFormat', 'CurrencyPosition', 'UseLeadZero', 'SuppressIfZero', 'DisplayReverseSign']
    sig = ' '.join(k + '=' + text(nf, k) for k in keys)
    if text(nf, 'ZeroValueString'): sig += ' Zero=' + repr(text(nf, 'ZeroValueString'))
    if text(nf, 'DecimalSymbol') not in ('', ','): sig += ' Dec=' + repr(text(nf, 'DecimalSymbol'))
    if text(nf, 'ThousandSymbol') not in ('', '.'): sig += ' Thou=' + repr(text(nf, 'ThousandSymbol'))
    if text(nf, 'CurrencySymbol') not in ('', '€'): sig += ' Cur=' + repr(text(nf, 'CurrencySymbol'))
    return sig

def date_sig(ff):
    df = child(ff, 'DateFormat')
    if df is None: return None
    keys = ['SystemDefaultType', 'YearFormat', 'MonthFormat', 'DayFormat', 'DateOrder', 'DayOfWeekType', 'DateFirstSeparator', 'DateSecondSeparator']
    return ' '.join(k + '=' + text(df, k) for k in keys)

def time_sig(ff):
    tf = child(ff, 'TimeFormat')
    if tf is None: return None
    return ' '.join(k + '=' + text(tf, k) for k in ['TimeBase', 'HourFormat', 'MinuteFormat', 'SecondFormat', 'AMPMFormat', 'HourMinuteSeparator'])

def field_format(rep, ff, vt, where):
    if ff is None: return
    common = child(ff, 'CommonFormat')
    sysdef = text(common, 'UseSystemDefault')
    if text(common, 'SuppressIfDuplicated') == 'true': add(rep, 'field:suppressIfDuplicated')
    if vt in ('xsd:decimal', 'xsd:long', 'xsd:short', 'xsd:unsignedLong', 'xsd:int', 'xsd:double', 'xsd:unsignedShort', 'xsd:byte'):
        val(rep, f'numberFormat({where}) systemDefault', sysdef)
        nf = child(ff, 'NumericFormat')
        if nf is not None and sysdef == 'false':
            for e in nf:
                k = tag(e)
                if k in ('ConditionFormulas',): continue
                val(rep, f'numberAttr {k}', repr(e.text) if k in ('ZeroValueString', 'DecimalSymbol', 'ThousandSymbol', 'CurrencySymbol') else e.text)
    elif vt in ('xsd:date', 'xsd:dateTime'):
        val(rep, f'dateFormat({where}) systemDefault', sysdef)
        df = child(ff, 'DateFormat')
        if df is not None and sysdef == 'false':
            for e in df:
                k = tag(e)
                if k in ('ConditionFormulas',): continue
                val(rep, f'dateAttr {k}', repr(e.text) if 'Separator' in k else e.text)
        elif df is not None:
            val(rep, 'dateAttr(systemDefault) SystemDefaultType', text(df, 'SystemDefaultType'))
        if vt == 'xsd:dateTime':
            dt = child(ff, 'DateTimeFormat')
            val(rep, f'dateTimeOrder({where})', text(dt, 'DateTimeOrder'))
            val(rep, f'timeFormat({where}) in DateTime', time_sig(ff) or '')
    elif vt == 'xsd:time':
        val(rep, f'timeFormat({where})', time_sig(ff) or '')
    elif vt == 'xsd:boolean':
        val(rep, f'booleanFormat({where})', text(child(ff, 'BooleanFormat'), 'OutputFormat'))
    elif vt in ('xsd:string', 'persistentMemo'):
        sf = child(ff, 'StringFormat')
        if sf is not None:
            val(rep, 'string:textFormat', text(sf, 'TextFormat'))
            if text(sf, 'MaxNumberOfLines') not in ('', '0'): add(rep, 'string:maxNumberOfLines')
            if text(sf, 'EnableWordWrap') == 'false': add(rep, 'string:noWordWrap')
            if text(sf, 'CharacterSpacing') not in ('', '0'): add(rep, 'string:characterSpacing')

def body_height(po, rd):
    ph = sum(int(text(s, 'Height', '0')) for a in rd.iter(NS + 'Area') if text(a, 'AreaPairType').endswith('Page')
             for s in a.iter(NS + 'Section') if text(child(s, 'Format'), 'Suppress') != 'true')
    return int(text(po, 'PageContentHeight', '0')) - ph

def analyze_def(rep, rd, po, is_sub):
    where = 'sub' if is_sub else 'main'
    for a in rd.iter(NS + 'Area'):
        val(rep, 'area:type', typ(a))
        if typ(a) == 'MultiColumnArea': add(rep, 'details:multiColumn')
        if 'Column' in ET.tostring(a, encoding='unicode'): add(rep, 'area:mentionsColumn')
        af = child(a, 'Format')
        kind = text(a, 'AreaPairType').replace('crs:', '') + text(a, 'AreaType').replace('crs:', '')
        if typ(af) == 'GroupAreaFormat' and kind == 'GroupHeader':
            add(rep, 'group')
            if text(af, 'RepeatGroupHeader') == 'true': add(rep, 'group:repeatHeader')
            if text(af, 'KeepGroupTogether') == 'true': add(rep, 'group:keepGroupTogether')
            if text(af, 'VisibleGroupNumberPerPage') not in ('', '0'): add(rep, 'group:visibleGroupsPerPage')
        if af is not None:
            if text(af, 'KeepTogether') == 'true': add(rep, f'area:keepTogether:{kind}')
            if text(af, 'PrintAtBottomOfPage') == 'true': add(rep, f'area:printAtBottomOfPage:{kind}')
            if text(af, 'VisibleRecordNumberPerPage') not in ('', '0'): add(rep, 'area:visibleRecordsPerPage')
            if text(af, 'Hide') == 'true' and text(af, 'Suppress') != 'true':
                add(rep, f'area:hidden(not suppressed):{kind}')
                vis = [o for s in a.iter(NS + 'Section') if text(child(s, 'Format'), 'Suppress') != 'true' for o in s.iter(NS + 'ReportObject') if text(child(o, 'ObjectFormat'), 'Suppress') != 'true']
                if vis: add(rep, f'area:hidden, with visible objects:{kind}')
        for s in a.iter(NS + 'Section'):
            sf = child(s, 'Format')
            add(rep, 'section')
            kt = text(sf, 'KeepTogether')
            val(rep, f'section:keepTogether({kind})', kt)
            if text(sf, 'PrintAtBottomOfPage') == 'true': add(rep, f'section:printAtBottomOfPage:{kind}')
            if text(sf, 'UnderlaySection') == 'true': add(rep, 'section:underlay')
            if text(sf, 'NewPageBefore') == 'true': add(rep, f'section:newPageBefore:{kind}')
            if text(sf, 'NewPageAfter') == 'true': add(rep, f'section:newPageAfter:{kind}')
            if text(sf, 'ResetPageNumberAfter') == 'true': add(rep, 'section:resetPageNumberAfter')
            if text(sf, 'BackColor') not in ('', '-1', '16777215'): add(rep, 'section:backColor')
            if text(sf, 'PageOrientation') not in ('', 'Default'): add(rep, 'section:pageOrientation')
            h = int(text(s, 'Height', '0'))
            if po is not None and not is_sub:
                bh = body_height(po, rd)
                if bh > 0 and h > bh and kind not in ('PageHeader', 'PageFooter'):
                    add(rep, f'section:tallerThanBody:{kind}')
                    details['tallerThanBody'].append((rep, kind, h, bh))
            for o in s.iter(NS + 'ReportObject'):
                ot = typ(o)
                of = child(o, 'ObjectFormat')
                add(rep, f'object:{ot}')
                okt = text(of, 'KeepTogether')
                grow = text(of, 'CanGrow') == 'true'
                val(rep, f'object:keepTogether {ot}{" canGrow" if grow else ""}', okt)
                ha = text(of, 'HorizontalAlignment')
                val(rep, f'object:hAlign {ot}', ha)
                if ha.lower().startswith('justif'): add(rep, 'align:justified(object)')
                if text(of, 'CloseAtPageBreak') == 'false' and ot in ('LineObject', 'BoxObject'): add(rep, f'{ot}:notClosedAtPageBreak')
                if text(of, 'SuppressIfDuplicated') == 'true': add(rep, 'object:suppressIfDuplicated')
                if text(of, 'TextRotationAngle') not in ('', '0', 'Rotate0'): val(rep, 'object:textRotation', text(of, 'TextRotationAngle'))
                if text(of, 'VerticalAlignment') not in ('', 'Top', 'Default', 'DefaultAlign', 'TopAlign'): val(rep, 'object:vAlign', text(of, 'VerticalAlignment'))
                b = child(o, 'Border')
                if b is not None:
                    if ot not in ('LineObject', 'BoxObject') and any(text(b, k) not in ('', 'NoLine') for k in ('LeftLineStyle', 'RightLineStyle', 'TopLineStyle', 'BottomLineStyle')): add(rep, f'object:border:{ot}')
                    if text(b, 'BackColor') not in ('', '-1', '16777215', '4294967295'): add(rep, 'object:backColor')
                    if text(b, 'HasDropShadow') == 'true': add(rep, 'object:dropShadow')
                fc = child(o, 'FontColor')
                if fc is not None:
                    fnt = child(fc, 'Font')
                    if text(fnt, 'Bold') == 'true': add(rep, 'font:bold')
                    if text(fnt, 'Italic') == 'true': add(rep, 'font:italic')
                    if text(fnt, 'Underline') == 'true': add(rep, 'font:underline')
                    if text(fnt, 'Strikethrough') == 'true': add(rep, 'font:strikethrough')
                    val(rep, 'font:size', str(int(text(fnt, 'Size.Low', '0')) / 10000))
                    val(rep, 'font:name', text(fnt, 'Name'))
                    if text(fc, 'Color') not in ('', '0'): add(rep, 'font:color')
                if ot in ('LineObject', 'BoxObject'):
                    if text(o, 'EndSectionName') and text(o, 'EndSectionName') != text(o, 'SectionName'): add(rep, f'{ot}:spansSections')
                    if text(o, 'ExtendToBottomOfSection') == 'true': add(rep, f'{ot}:extendToBottom')
                    val(rep, f'{ot}:lineStyle', text(o, 'LineStyle') or text(b, 'TopLineStyle'))
                if ot == 'BoxObject' and (text(o, 'CornerEllipseWidth') not in ('', '0')): add(rep, 'box:roundedCorners')
                if ot == 'FieldObject':
                    vt = text(o, 'FieldValueType')
                    val(rep, 'field:valueType', vt)
                    ds = text(o, 'DataSource')
                    val(rep, 'field:refKind', ref_kind(ds))
                    field_format(rep, child(o, 'FieldFormat'), vt, 'field')
                    if grow: add(rep, 'field:canGrow')
                    if grow and text(child(child(o, 'FieldFormat'), 'StringFormat'), 'EnableWordWrap') == 'false': add(rep, 'field:canGrow+noWordWrap')
                if ot == 'TextObject':
                    if grow: add(rep, 'text:canGrow')
                    tof = child(o, 'TextObjectFormat')
                    if text(tof, 'SuppressEmbedBlankLines') == 'true': add(rep, 'text:suppressEmbeddedBlankLines')
                    has_field = False
                    for p in o.iter(NS + 'Paragraph'):
                        al = text(p, 'Alignment')
                        val(rep, 'paragraph:alignment', al)
                        if al.lower().startswith('justif'): add(rep, 'align:justified(paragraph)')
                        isf = child(p, 'IndentAndSpacingFormat')
                        if isf is not None:
                            if text(isf, 'LineSpacing') not in ('', '1') or text(isf, 'LineSpacingType') not in ('', 'Multiple'):
                                val(rep, 'paragraph:lineSpacing', text(isf, 'LineSpacingType') + ' ' + text(isf, 'LineSpacing'))
                            if any(text(isf, k) not in ('', '0') for k in ('FirstLineIndent', 'LeftIndent', 'RightIndent')): add(rep, 'paragraph:indent')
                        tsp = child(p, 'TabStops')
                        if tsp is not None and len(tsp) > 0: add(rep, 'paragraph:tabStops')
                        els = list(p.iter(NS + 'Element'))
                        fonts = set()
                        for el in els:
                            et = typ(el)
                            val(rep, 'paragraph:elementType', et)
                            fc2 = child(el, 'FontColor')
                            if fc2 is not None:
                                f2 = child(fc2, 'Font')
                                fonts.add((text(f2, 'Name'), text(f2, 'Size'), text(f2, 'Bold'), text(f2, 'Italic'), text(f2, 'Underline'), text(fc2, 'Color')))
                            if et == 'ParagraphFieldElement':
                                has_field = True
                                val(rep, 'embeddedField:refKind', ref_kind(text(el, 'DataSource')))
                                field_format(rep, child(el, 'FieldFormat'), text(el, 'FieldValueType') or guess_vt(el), 'embedded')
                        if len(fonts) > 1: add(rep, 'text:mixedFontsInParagraph')
                    if has_field: add(rep, 'text:embeddedField')
                if ot == 'SubreportObject':
                    if text(o, 'OnDemand') == 'true': add(rep, 'subreport:onDemand')
                    val(rep, 'subreport:canGrow', str(grow).lower())
                    for l in o.iter(NS + 'Link'):
                        mk = ref_kind(text(l, 'MainReportFieldName'))
                        val(rep, 'subreportLink:mainKind', mk)
                        sk = ref_kind(text(l, 'SubreportFieldName'))
                        val(rep, 'subreportLink:subKind', sk)
                        add(rep, 'subreportLink')
                if ot == 'PictureObject':
                    if text(o, 'GraphicLocation') or text(o, 'GraphicLocationFormula'): add(rep, 'picture:dynamicLocation')
                    val(rep, 'picture:type', text(child(o, 'PictureFormat'), 'PictureType') or text(o, 'PictureType'))
    for fo in rd.iter(NS + 'Formula'):
        fid = child(fo, 'ID'); v = child(fo, 'Value')
        if fid is None or v is None: continue
        add(rep, 'conditionalFormula'); val(rep, 'conditionalFormula:slot', fid.text)
        scan_formula(rep, text(v, 'Text'))

def guess_vt(el):
    ff = child(el, 'FieldFormat')
    return ''

def analyze_data(rep, dd, db, ro):
    if db is not None:
        tables = list(db.iter(NS + 'Table'))
        val(rep, 'tables per (sub)report', str(len(tables)))
        for t in tables: val(rep, 'table:type', typ(t))
        for l in db.iter(NS + 'TableLink'):
            add(rep, 'link')
            val(rep, 'link:joinType', text(l, 'JoinType'))
            sfn = child(l, 'SourceFieldNames'); nf = len(sfn) if sfn is not None else 0
            val(rep, 'link:fieldCount', str(nf))
    if dd is not None:
        for f in dd.iter(NS + 'Field'):
            if typ(f) == 'FormulaField':
                val(rep, 'formula:syntax', text(f, 'Syntax'))
                val(rep, 'formula:nullTreatment', text(f, 'FormulaNullTreatment'))
                scan_formula(rep, text(f, 'Text'))
        rf = child(dd, 'RecordFilter')
        if rf is not None and text(rf, 'FreeEditingText'):
            add(rep, 'recordSelection'); scan_formula(rep, text(rf, 'FreeEditingText'))
        gf = child(dd, 'GroupFilter')
        if gf is not None and text(gf, 'FreeEditingText'): add(rep, 'groupSelection')
        for g in dd.iter(NS + 'Group'):
            cf = child(g, 'ConditionField')
            val(rep, 'group:conditionFieldType', typ(cf) if cf is not None else '')
            val(rep, 'group:dateCondition', text(g, 'DateCondition') or '-')
        for s in dd.iter(NS + 'Sort'):
            val(rep, 'sort:type+direction', typ(s) + ' ' + text(s, 'Direction'))
        for rt in dd.iter(NS + 'RunningTotalFields'):
            for f in rt:
                val(rep, 'runningTotal:evaluate', text(f, 'EvaluateConditionType'))
                val(rep, 'runningTotal:reset', text(f, 'ResetConditionType'))
        for p in dd.iter(NS + 'ParameterField') if False else []:
            pass
    if ro is not None:
        for k in ('ConvertNullFieldToDefault', 'ConvertOtherNullsToDefault', 'EnableUseCaseInsensitiveSQLData', 'ConvertDateTimeType', 'EnableSelectDistinctRecords'):
            val(rep, 'reportOption:' + k, text(ro, k))

hostset = set()
names = {}
for d in reports:
    rel = os.path.relpath(d, xml_dir)
    names[d] = rel
    if os.path.basename(d).lower() in used and os.sep not in rel: hostset.add(d)

for d in reports:
    rd = load(os.path.join(d, 'main.ReportDefinition.xml'))
    po = load(os.path.join(d, 'main.PrintOptions.xml'))
    ro = load(os.path.join(d, 'main.ReportOptions.xml'))
    add(d, 'reports')
    if po is not None:
        val(d, 'page:paper', text(po, 'PaperSize') + ' ' + text(po, 'PaperOrientation'))
        m = child(po, 'PageMargins')
        val(d, 'page:margins(twips) L/R/T/B', '/'.join(text(m, k) for k in ('Left', 'Right', 'Top', 'Bottom')))
    if rd is not None: analyze_def(d, rd, po, False)
    analyze_data(d, load(os.path.join(d, 'main.DataDefinition.xml')), load(os.path.join(d, 'main.Database.xml')), ro)
    subs = sorted(glob.glob(os.path.join(d, 'sub??.ReportDefinition.xml')))
    if subs: add(d, 'hasSubreports', len(subs))
    for s in subs:
        p = s[:-len('.ReportDefinition.xml')]
        srd = load(s)
        if srd is not None: analyze_def(d, srd, None, True)
        analyze_data(d, load(p + '.DataDefinition.xml'), load(p + '.Database.xml'), None)
        lk = load(p + '.Links.xml')
        if lk is not None:
            for l in lk.iter(NS + 'Link'):
                val(d, 'subreportLinks.xml:mainKind', ref_kind(text(l, 'MainReportFieldName')))
                val(d, 'subreportLinks.xml:linkedParam', 'yes' if text(l, 'LinkedPName') else 'no')

nH, nC = len(F['H']['reports']), len(F['C']['reports'])
print(f'Reports: corpus {nC}, host subset {nH} (of {len(used)} names in the host list)')
print('\n=== Features: reports using (host / corpus), occurrences (host / corpus)')
for k in sorted(set(F['C']) | set(F['H'])):
    print(f'  {k:45} {len(F["H"][k]):4} {len(F["C"][k]):5}   {N["H"][k]:6} {N["C"][k]:7}')
print('\n=== Value histograms: value: occurrences host/corpus (reports host/corpus)')
for k in sorted(V['C']):
    print('  ' + k)
    for v, c in V['C'][k].most_common(25):
        print(f'      {v!s:90.90} {V["H"][k][v]:6}/{c:<6} ({len(VR["H"][k][v])}/{len(VR["C"][k][v])})')
print('\n=== Functions: reports using (host / corpus)')
for f in sorted(funcs['C'], key=lambda f: -len(funcs['C'][f])):
    print(f'  {f:28} {len(funcs["H"][f]):4} {len(funcs["C"][f]):5}')
if detail:
    with open(detail, 'w', encoding='utf-8') as out:
        out.write('host reports found:\n' + '\n'.join(sorted(names[d] for d in hostset)) + '\n')
        out.write('host names not found: ' + ', '.join(sorted(used - {os.path.basename(d).lower() for d in hostset})) + '\n')
        for k in sorted(F['C']):
            if len(F['C'][k]) <= 40: out.write(f'{k}: ' + ', '.join(sorted(names[d] for d in F['C'][k])) + '\n')
        for k, rows in details.items():
            for r in rows: out.write(f'{k}: {names[r[0]]} {r[1:]}\n')
