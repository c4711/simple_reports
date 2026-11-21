# S3: extraction prototype = K15's extract.py with the fixes S3 needed (throw-away; WP13 productises it):
#   - <Data> holds every field the report references (formulas, conditions, sorts, groups, running totals), typed
#     from the table's field list, not only the fields with a use count in the data definition;
#   - groups and sorts are the direct children of <Groups>/<Sorts> (K15 also picked up nested group references);
#   - one <Link from to> per field pair; running totals with their field and conditions; text fonts from the paragraphs.
# Converts the RAS XML dump (K7) of each report into a draft SimpleReports definition
# (spec §3.2) and a conversion log with every item that is unsupported, approximated or untranslated.
# Output contains corpus content -> local/ only. Prints aggregated figures.
# usage: python extract.py <k7 xml dir> <report list.txt> <out dir>
import sys, os, re, json, glob, base64, collections
import xml.etree.ElementTree as ET
from xml.sax.saxutils import quoteattr, escape

NS = '{http://www.crystaldecisions.com/report}'
XSI = '{http://www.w3.org/2001/XMLSchema-instance}type'
xml_dir, list_file, out_dir = sys.argv[1:4]
os.makedirs(out_dir, exist_ok=True)

def tag(e): return e.tag.replace(NS, '')
def typ(e): return (e.get(XSI) or '').replace('CrystalReports.', '') if e is not None else ''
def ch(e, n): return e.find(NS + n) if e is not None else None
def tx(e, n, d=''):
    c = ch(e, n)
    return c.text if c is not None and c.text is not None else d
def pt(tw): return round(int(tw or 0) / 20.0, 2)

# ------------------------------------------------------------------ spec scope (MVP, spec §3-§4 after Q30-Q35)
FUNCS = {'totext', 'cstr', 'round', 'mid', 'len', 'length', 'trim', 'trimleft', 'trimright', 'abs', 'right', 'left',
         'isnull', 'year', 'month', 'day', 'isdate', 'remainder', 'truncate', 'date', 'replicatestring', 'cdbl',
         'space', 'val', 'tonumber', 'previous', 'next', 'previousisnull', 'nextisnull', 'sum', 'count', 'average',
         'minimum', 'maximum', 'iif', 'datetime', 'ccur', 'cdate'}
KEYWORDS = {'if', 'then', 'else', 'and', 'or', 'not', 'in', 'to', 'to_', 'select', 'case', 'default', 'true', 'false',
            'like', 'startswith', 'mod', 'pagenumber', 'totalpagecount', 'printdate', 'printtime', 'recordnumber',
            'groupnumber', 'currentdate', 'whilereadingrecords', 'crred', 'crblack', 'crblue', 'crgreen', 'crnocolor',
            'crsilver', 'crwhite', 'crteal', 'crmaroon', 'crnavy', 'crgray', 'cryellow', 'crfuchsia', 'crolive',
            'crpurple', 'craqua', 'crlime', 'crbold', 'crregular', 'critalic', 'crbolditalic'}
FORBIDDEN = {'whileprintingrecords', 'shared', 'global', 'local', 'numbervar', 'stringvar', 'datevar', 'booleanvar',
             'currencyvar', 'datetimevar', 'do', 'while', 'for', 'evaluateafter'}
SECTION_SLOTS = {'EnableSuppress': 'suppress', 'EnableNewPageAfter': 'newPageAfter', 'EnableNewPageBefore': 'newPageBefore',
                 'EnableResetPageNumberAfter': 'resetPageNumberAfter', 'EnableKeepTogether': 'keepTogether',
                 'EnableSuppressIfBlank': 'suppressBlank', 'EnablePrintAtBottomOfPage': 'printAtBottomOfPage',
                 'BackgroundColor': 'backColor'}
OBJECT_SLOTS = {'EnableSuppress': 'suppress', 'Color': 'color', 'Style': 'fontStyle', 'Underline': 'underline',
                'Strikeout': 'strike', 'BackgroundColor': 'backColor', 'SuppressIfDuplicated': 'suppressIfDuplicated'}
AREA = {('Report', 'Header'): 'ReportHeader', ('Page', 'Header'): 'PageHeader', ('Group', 'Header'): 'GroupHeader',
        ('Details', 'Details'): 'Details', ('Group', 'Footer'): 'GroupFooter', ('Report', 'Footer'): 'ReportFooter',
        ('Page', 'Footer'): 'PageFooter'}
SQLTYPE = {'xsd:string': 'string', 'xsd:decimal': 'number', 'xsd:long': 'number', 'xsd:short': 'number', 'xsd:int': 'number',
           'xsd:unsignedLong': 'number', 'xsd:double': 'number', 'xsd:date': 'date', 'xsd:dateTime': 'datetime',
           'xsd:time': 'time', 'xsd:boolean': 'boolean', 'persistentMemo': 'string', 'xsd:unsignedByte': 'number'}
SPECIAL = {'PrintDate': 'PrintDate', 'PageNumber': 'PageNumber', 'PageNofM': 'PageNofM', 'TotalPageCount': 'TotalPageCount',
           'PrintTime': 'PrintTime', 'RecordNumber': 'RecordNumber', 'FileAuthor': 'FileAuthor'}

TOKEN = re.compile(r'//[^\n]*|"(?:[^"]|"")*"|\'[^\']*\'|\{[^}]*\}|#[^#\n]*#|\d+(?:\.\d+)?|[A-Za-z_]\w*|<>|<=|>=|[^\s]')

class Log:
    def __init__(self): self.items = []
    def add(self, level, where, what, detail=''):
        self.items.append(dict(level=level, where=where, item=what, detail=detail))

def check_formula(text, where, log, kind='formula'):
    """Returns True when the formula is within the supported subset."""
    if not text: return True
    ok = True
    toks = TOKEN.findall(text)
    for i, t in enumerate(toks):
        low = t.lower()
        if re.match(r'[A-Za-z_]', t):
            nxt = toks[i + 1] if i + 1 < len(toks) else ''
            if low in FORBIDDEN:
                log.add('untranslated', where, f'{kind}: {low}', 'variables/loops/evaluation time are not supported'); ok = False
            elif nxt == '(' and low not in FUNCS and low not in KEYWORDS:
                log.add('untranslated', where, f'{kind}: function {low}()', 'not in the function library'); ok = False
            elif nxt != '(' and low not in KEYWORDS and low not in FUNCS:
                log.add('untranslated', where, f'{kind}: identifier {low}', 'unknown keyword'); ok = False
    if text.lstrip().lower().startswith('formula ='):
        log.add('untranslated', where, f'{kind}: Basic syntax'); ok = False
    return ok

def color(v):
    v = int(v or 0)
    if v < 0 or v == 4294967295: return None
    return '#%02X%02X%02X' % (v & 255, (v >> 8) & 255, (v >> 16) & 255)

def numformat(nf, log, where):
    dec = int(tx(nf, 'NDecimalPlaces', '2'))
    pat = ('#,##0' if tx(nf, 'ThousandsSeparator') == 'true' else '0')
    if tx(nf, 'UseLeadZero') == 'false' and dec > 0: pat = pat[:-1] + '#'   # S3: Crystal still prints 0 for zero without decimals
    if dec > 0: pat += '.' + '0' * dec
    neg = tx(nf, 'NegativeFormat')
    fmt = pat
    if neg == 'NotNegative': fmt = f'{pat};{pat}'
    elif neg not in ('LeadingMinus', ''): log.add('approximated', where, f'negative format {neg}')
    if tx(nf, 'SuppressIfZero') == 'true': fmt = (fmt if ';' in fmt else f'{pat};-{pat}') + ';""'
    if tx(nf, 'CurrencySymbolFormat') not in ('NoSymbol', ''): log.add('approximated', where, 'currency symbol shown')
    if tx(nf, 'DecimalSymbol') not in (',', '') or tx(nf, 'ThousandSymbol') not in ('.', ''):
        log.add('unsupported', where, 'fixed decimal/thousands symbols', f"{tx(nf, 'DecimalSymbol')!r}/{tx(nf, 'ThousandSymbol')!r}")
    return fmt

def dateformat(df):
    if tx(df, 'SystemDefaultType') in ('ShortDate', '') and tx(df, 'YearFormat') in ('LongYear', ''): return 'dd.MM.yyyy'
    y = 'yy' if tx(df, 'YearFormat') == 'ShortYear' else 'yyyy'
    m = 'MM' if 'LeadingZero' in tx(df, 'MonthFormat') else 'M'
    d = 'dd' if 'LeadingZero' in tx(df, 'DayFormat') else 'd'
    s1, s2 = tx(df, 'DateFirstSeparator', '.'), tx(df, 'DateSecondSeparator', '.')
    return f'{d}{s1}{m}{s2}{y}'

class Conv:
    def __init__(self, d, name):
        self.d, self.name, self.log = d, name, Log()
        self.images = 0
        self.stats = collections.Counter()

    def load(self, part, kind):
        p = os.path.join(self.d, f'{part}.{kind}.xml')
        return ET.parse(p).getroot() if os.path.exists(p) else None

    # ------------------------------------------------------------ data
    def data(self, part, out):
        db, dd = self.load(part, 'Database'), self.load(part, 'DataDefinition')
        out.append('  <Data>')
        # every {alias.field} written anywhere in the part, plus DB fields named in the data definition
        refs = set()
        for kind in ('DataDefinition', 'ReportDefinition'):
            p = os.path.join(self.d, f'{part}.{kind}.xml')
            if os.path.exists(p):
                raw = open(p, encoding='utf-8').read()
                refs.update((a.lower(), b.lower()) for a, b in re.findall(r'\{([A-Za-z_]\w*)\.([A-Za-z_]\w*)\}', raw))
        for f in (dd.iter() if dd is not None else []):
            if typ(f) == 'DBField' and tx(f, 'TableAlias'):
                refs.add((tx(f, 'TableAlias').lower(), tx(f, 'Name').lower()))
        for l in (db.iter(NS + 'TableLink') if db is not None else []):   # link fields are declared too
            for n in ch(l, 'SourceFieldNames'): refs.add((tx(l, 'SourceTableAlias').lower(), (n.text or '').lower()))
            for n in ch(l, 'TargetFieldNames'): refs.add((tx(l, 'TargetTableAlias').lower(), (n.text or '').lower()))
        used = collections.defaultdict(dict)
        for t in (db.iter(NS + 'Table') if db is not None else []):
            alias = tx(t, 'Alias') or tx(t, 'Name')
            for f in t.iter(NS + 'Field'):
                if int(tx(f, 'UseCount', '0')) > 0 or (alias.lower(), tx(f, 'Name').lower()) in refs:
                    used[alias][tx(f, 'Name')] = tx(f, 'Type')
        for t in (db.iter(NS + 'Table') if db is not None else []):
            props = {tx(p, 'Name'): tx(p, 'Value') for p in t.iter(NS + 'Property')}
            dbtype = props.get('QE_DatabaseType', '')
            if typ(t) != 'Table': self.log.add('unsupported', part, f'table kind {typ(t)}')
            if 'ODBC' not in dbtype: self.log.add('unsupported', part, f'data source {dbtype}', 'not SQL Server through the host connection')
            alias, qn = tx(t, 'Alias') or tx(t, 'Name'), tx(t, 'QualifiedName')
            name = qn.split('.')[-1] if qn else tx(t, 'Name')
            out.append(f'    <Table name={quoteattr(name)} alias={quoteattr(alias)}>')
            for fname, ftype in sorted(used.get(alias, {}).items()):
                st = SQLTYPE.get(ftype)
                if st is None: self.log.add('unsupported', part, f'field type {ftype}', f'{alias}.{fname}'); st = 'string'
                out.append(f'      <Field name={quoteattr(fname)} type="{st}"/>')
            out.append('    </Table>')
        for l in (db.iter(NS + 'TableLink') if db is not None else []):
            jt = tx(l, 'JoinType')
            kind = {'EqualJoin': 'inner', 'LeftOuterJoin': 'leftOuter', 'RightOuterJoin': 'rightOuter', 'Advance': 'inner'}.get(jt)
            if kind is None: self.log.add('unsupported', part, f'link type {jt}'); kind = 'inner'
            if jt == 'Advance': self.log.add('approximated', part, 'link "Advance"', 'per-pair operators (Q34): taken as "=" here; the real operators come from Crystal\'s SQL')
            if jt == 'RightOuterJoin': self.log.add('approximated', part, 'right outer link', 'written as left outer with the tables swapped')
            src = [n.text for n in ch(l, 'SourceFieldNames')]
            dst = [n.text for n in ch(l, 'TargetFieldNames')]
            for a_, b_ in zip(src, dst):
                out.append(f'    <Link from={quoteattr(tx(l, "SourceTableAlias") + "." + a_)} to={quoteattr(tx(l, "TargetTableAlias") + "." + b_)} type="{kind}"/>')
            self.stats['links'] += 1
        out.append('  </Data>')
        return dd

    # ------------------------------------------------------------ definitions
    def definitions(self, part, dd, out):
        params = list(ch(dd, 'ParameterFields')) if ch(dd, 'ParameterFields') is not None else []
        if params:
            out.append('  <Parameters>')
            for p in params:
                if tx(p, 'AllowMultiValue') == 'true': self.log.add('unsupported', part, 'multi-value parameter', tx(p, 'Name'))
                if tx(p, 'ValueRangeKind') not in ('Discrete', ''): self.log.add('unsupported', part, 'range parameter', tx(p, 'Name'))
                out.append(f'    <Parameter name={quoteattr(tx(p, "Name"))} type="{SQLTYPE.get(tx(p, "Type"), "string")}"/>')
            out.append('  </Parameters>')
        rf = tx(ch(dd, 'RecordFilter'), 'FreeEditingText')
        if rf:
            check_formula(rf, part, self.log, 'record selection')
            out.append(f'  <RecordSelection>{escape(rf)}</RecordSelection>')
        if tx(ch(dd, 'GroupFilter'), 'FreeEditingText'): self.log.add('unsupported', part, 'group selection')
        ff = list(ch(dd, 'FormulaFields')) if ch(dd, 'FormulaFields') is not None else []
        if ff:
            out.append('  <Formulas>')
            for f in ff:
                self.stats['formulas'] += 1
                ok = check_formula(tx(f, 'Text'), f'{part} @{tx(f, "Name")}', self.log)
                if tx(f, 'Syntax') != 'Crystal': self.log.add('untranslated', part, f'formula syntax {tx(f, "Syntax")}', tx(f, 'Name')); ok = False
                self.stats['formulas ok' if ok else 'formulas untranslated'] += 1
                status = '' if ok else ' status="untranslated"'
                out.append(f'    <Formula name={quoteattr(tx(f, "Name"))} type="{SQLTYPE.get(tx(f, "Type"), "string")}"{status}>{escape(tx(f, "Text"))}</Formula>')
            out.append('  </Formulas>')
        groups = [g for g in (ch(dd, 'Groups') if ch(dd, 'Groups') is not None else []) if ch(g, 'ConditionField') is not None]
        if groups:
            out.append('  <Groups>')
            for i, g in enumerate(groups):
                cf = ch(g, 'ConditionField')
                ref = ('{@' + tx(cf, 'Name') + '}') if typ(cf) == 'FormulaField' else ('{' + tx(cf, 'TableAlias') + '.' + tx(cf, 'Name') + '}')
                opts = ch(g, 'Options')
                cond = tx(opts, 'Condition', '')
                if tx(g, 'DateCondition') or (cond and cond not in ('0', 'AnyChange', 'crGroupConditionAnyChange')):
                    self.log.add('unsupported', part, f'group condition {cond or tx(g, "DateCondition")}')
                out.append(f'    <Group name="G{i + 1}" on={quoteattr(ref)}/>')
            out.append('  </Groups>')
        sorts = list(ch(dd, 'Sorts')) if ch(dd, 'Sorts') is not None else []
        if sorts:
            out.append('  <Sort>')
            for s in sorts:
                sf = ch(s, 'SortField')
                ref = ('{@' + tx(sf, 'Name') + '}') if typ(sf) == 'FormulaField' else ('{' + tx(sf, 'TableAlias') + '.' + tx(sf, 'Name') + '}')
                out.append(f'    <By field={quoteattr(ref)} direction="{"desc" if "Desc" in tx(s, "Direction") else "asc"}"/>')
            out.append('  </Sort>')
        for f in dd.iter(NS + 'Field'):
            if typ(f) == 'SummaryField' and tx(f, 'Operation') not in ('Sum', 'Count', 'Average', 'Maximum', 'Minimum'):
                self.log.add('unsupported', part, f'summary {tx(f, "Operation")}')
        rts = list(ch(dd, 'RunningTotalFields')) if ch(dd, 'RunningTotalFields') is not None else []
        if rts:
            out.append('  <RunningTotals>')
            for r in rts:
                if tx(r, 'Operation') not in ('Sum', 'Count', 'Average', 'Maximum', 'Minimum'):
                    self.log.add('unsupported', part, f'running total {tx(r, "Operation")}')
                ev, rs = tx(r, 'EvaluateConditionType'), tx(r, 'ResetConditionType')
                for c in (ch(r, 'EvaluateCondition'), ch(r, 'ResetCondition')):
                    if c is not None and typ(c) in ('', 'Formula') and c.text: check_formula(c.text, part, self.log, 'running-total condition')
                sfld = ch(r, 'SummarizedField')
                of = ('{@' + tx(sfld, 'Name') + '}') if typ(sfld) == 'FormulaField' else ('{' + tx(sfld, 'TableAlias') + '.' + tx(sfld, 'Name') + '}')
                def cond(kind, c, attr):
                    if kind in ('NoCondition', ''): return ''
                    if kind == 'OnChangeOfField':
                        return f' {attr}="change" {attr}On=' + quoteattr('{' + tx(c, 'TableAlias') + '.' + tx(c, 'Name') + '}')
                    if kind == 'OnChangeOfGroup':
                        gi = [i for i, g in enumerate(groups) if tx(ch(g, 'ConditionField'), 'Name') == tx(ch(c, 'ConditionField'), 'Name')]
                        return f' {attr}="group" {attr}Group="G{(gi[0] + 1) if gi else 0}"'
                    if kind == 'FormulaCondition': return f' {attr}="formula" {attr}Formula=' + quoteattr(c.text or tx(c, 'Text'))
                    self.log.add('unsupported', part, f'running total condition {kind}'); return ''
                attrs = cond(ev, ch(r, 'EvaluateCondition'), 'evaluate') + cond(rs, ch(r, 'ResetCondition'), 'reset')
                out.append(f'    <RunningTotal name={quoteattr(tx(r, "Name"))} fn="{tx(r, "Operation").lower()}" of={quoteattr(of)}{attrs}/>')
            out.append('  </RunningTotals>')

    # ------------------------------------------------------------ layout
    def conditionals(self, fmt_elem, slots, where, out, indent):
        cf = ch(fmt_elem, 'ConditionFormulas')
        if cf is None: return
        for fo in cf.iter(NS + 'Formula'):
            fid, v = tx(fo, 'ID'), ch(fo, 'Value')
            if v is None: continue
            text = tx(v, 'Text')
            self.stats['conditional formulas'] += 1
            if fid not in slots:
                self.log.add('unsupported', where, f'conditional {fid}'); continue
            check_formula(text, where, self.log, f'conditional {fid}')
            out.append(f'{indent}<Conditional property="{slots[fid]}">{escape(text)}</Conditional>')

    def font_attrs(self, fc, where):
        if fc is None: return ''
        f = ch(fc, 'Font')
        name = tx(f, 'Name')
        if name == 'Arial (W1)': self.log.add('approximated', where, 'font "Arial (W1)"', 'Q35: phase 2'); name = 'Arial'
        size = round(int(tx(f, 'Size.Low', '0')) / 10000, 2)
        a = f' font={quoteattr(name)} size="{size:g}pt"'
        for k, n in (('Bold', 'bold'), ('Italic', 'italic'), ('Underline', 'underline'), ('Strikethrough', 'strike')):
            if tx(f, k) == 'true': a += f' {n}="true"'
        c = color(tx(fc, 'Color'))
        if c and c != '#000000': a += f' color="{c}"'
        return a

    def obj(self, o, sec_name, out, part, sub_index):
        ot, of = typ(o), ch(o, 'ObjectFormat')
        where = f'{part} {sec_name}/{tx(o, "ObjectName")}'
        self.stats[f'object {ot}'] += 1
        geo = f'x="{pt(tx(o, "Left"))}" y="{pt(tx(o, "Top"))}" w="{pt(tx(o, "Width"))}" h="{pt(tx(o, "Height"))}"'
        a = ''
        if tx(of, 'CanGrow') == 'true': a += ' canGrow="true"'
        if tx(of, 'KeepTogether') == 'false': a += ' keepTogether="false"'
        if tx(of, 'Suppress') == 'true': a += ' suppress="true"'
        ha = tx(of, 'HorizontalAlignment')
        if ha in ('Right', 'HorizontalCenter'): a += f' align="{"right" if ha == "Right" else "center"}"'
        if ha == 'Justified': self.log.add('unsupported', where, 'justified text (Q33)')
        if tx(of, 'TextRotationAngle') not in ('', 'Rotate0'): a += f' rotation="{tx(of, "TextRotationAngle")[6:]}"'
        b = ch(o, 'Border')
        if b is not None and ot not in ('LineObject', 'BoxObject'):
            styles = [tx(b, k) for k in ('LeftLineStyle', 'RightLineStyle', 'TopLineStyle', 'BottomLineStyle')]
            if any(s not in ('NoLine', '') for s in styles): a += f' border={quoteattr(" ".join(s.lower() for s in styles))}'
            bc = color(tx(b, 'BackColor'))
            if bc and bc != '#FFFFFF': a += f' backColor="{bc}"'
            if tx(b, 'HasDropShadow') == 'true': self.log.add('unsupported', where, 'drop shadow')
        inner = []
        self.conditionals(of, OBJECT_SLOTS, where, inner, '        ')
        if ch(o, 'FontColor') is not None: self.conditionals(ch(o, 'FontColor'), OBJECT_SLOTS, where, inner, '        ')
        if b is not None: self.conditionals(b, OBJECT_SLOTS, where, inner, '        ')
        def emit(elem, attrs, body=''):
            if inner: out.append(f'      <{elem} {attrs}>{escape(body)}\n' + '\n'.join(inner) + f'\n      </{elem}>')
            elif body: out.append(f'      <{elem} {attrs}>{escape(body)}</{elem}>')
            else: out.append(f'      <{elem} {attrs}/>')
        if ot in ('TextObject', 'FieldHeadingObject'):
            paras = []
            for p in o.iter(NS + 'Paragraph'):
                runs = list(p.iter(NS + 'Element'))
                text = ''
                for k, el in enumerate(runs):
                    if typ(el) != 'ParagraphTextElement':
                        self.log.add('unsupported', where, f'paragraph element {typ(el)}')
                        continue
                    t = tx(el, 'Text')
                    if k > 0 and not t.strip() and len({self.font_attrs(ch(r, 'FontColor'), where) for r in runs}) > 1:
                        self.log.add('approximated', where, 'trailing whitespace run in another font dropped')
                        continue
                    text += t
                paras.append(text)
            first = next((el for el in o.iter(NS + 'Element') if ch(el, 'FontColor') is not None), None)
            fc = ch(first, 'FontColor') if first is not None else ch(o, 'FontColor')
            emit('Text', geo + a + self.font_attrs(fc, where), '\n'.join(paras))
        elif ot == 'FieldObject':
            ds = tx(o, 'DataSource')
            value = ds
            m = re.match(r'^\{(\w+)\}$', ds)
            if ds.startswith('{@') or ds.startswith('{?') or ds.startswith('{#'): pass
            elif re.match(r'^\{[^}.]+\.[^}]+\}$', ds): pass
            elif ds.startswith('Group'): value = '{GroupName' + ds[ds.find('#') + 1:ds.find(':')] + '}' if '#' in ds else ds
            elif re.match(r'^(Sum|Count|Average|Maximum|Minimum) \(', ds): value = ds
            elif ds.strip('{}') in SPECIAL: value = SPECIAL[ds.strip('{}')]
            else: self.log.add('unsupported', where, f'field source {ds}')
            ff = ch(o, 'FieldFormat')
            vt = tx(o, 'FieldValueType')
            # S3: Crystal's "Default" alignment puts numbers on the right (strings and dates on the left)
            if ha in ('Default', '') and vt in ('xsd:decimal', 'xsd:long', 'xsd:short', 'xsd:int', 'xsd:unsignedLong', 'xsd:double', 'xsd:unsignedByte'):
                a += ' align="right"'
            common = ch(ff, 'CommonFormat')
            if tx(common, 'SuppressIfDuplicated') == 'true': a += ' suppressIfDuplicated="true"'
            fmt = ''
            if vt in ('xsd:decimal', 'xsd:long', 'xsd:short', 'xsd:int', 'xsd:unsignedLong', 'xsd:double'):
                if tx(common, 'UseSystemDefault') == 'false' and ch(ff, 'NumericFormat') is not None and len(ch(ff, 'NumericFormat')):
                    fmt = numformat(ch(ff, 'NumericFormat'), self.log, where)
                else: fmt = '#,##0' if vt in ('xsd:long', 'xsd:short', 'xsd:int', 'xsd:unsignedLong') else '#,##0.00'   # K8 defaults; S3: also page numbers
            elif vt in ('xsd:date', 'xsd:dateTime'):
                df = ch(ff, 'DateFormat')
                fmt = dateformat(df) if df is not None and len(df) else 'dd.MM.yyyy'
                if vt == 'xsd:dateTime' and tx(ch(ff, 'DateTimeFormat'), 'DateTimeOrder') not in ('DateOnly', ''): fmt += '  HH:mm:ss'
            sf = ch(ff, 'StringFormat')
            if sf is not None and tx(sf, 'TextFormat') not in ('StandardText', ''): self.log.add('unsupported', where, f'text format {tx(sf, "TextFormat")}')
            if sf is not None and tx(sf, 'MaxNumberOfLines') not in ('0', ''): a += f' maxLines="{tx(sf, "MaxNumberOfLines")}"'
            if fmt: a += f' format={quoteattr(fmt)}'
            emit('Field', geo + a + self.font_attrs(ch(o, 'FontColor'), where) + f' value={quoteattr(value)}')
        elif ot in ('LineObject', 'BoxObject'):
            end = tx(o, 'EndSectionName')
            span = f' toSection={quoteattr(end)}' if end and end != sec_name else ''
            if tx(o, 'ExtendToBottomOfSection') == 'true': self.log.add('unsupported', where, 'extend to bottom of section')
            if ot == 'BoxObject' and tx(o, 'CornerEllipseWidth') not in ('', '0'): span += ' cornerRadius="%s"' % pt(tx(o, 'CornerEllipseWidth'))
            geo2 = f'x1="{pt(tx(o, "Left"))}" y1="{pt(tx(o, "Top"))}" x2="{pt(tx(o, "Right"))}" y2="{pt(tx(o, "Bottom"))}"'
            emit('Line' if ot == 'LineObject' else 'Box', geo2 + span + f' width="{max(0.5, pt(tx(o, "LineThickness")))}pt"')
        elif ot == 'PictureObject':
            pf = ch(o, 'PictureFormat')
            if tx(o, 'GraphicLocation') or tx(o, 'GraphicLocationFormula'): self.log.add('unsupported', where, 'data-bound picture')
            data = tx(o, 'PictureData')
            self.images += 1
            fn = f'{self.name}_img{self.images}.bin'
            if data:
                try:
                    open(os.path.join(out_dir, fn), 'wb').write(base64.b64decode(data))
                except Exception: self.log.add('approximated', where, 'picture data not decodable')
            else: self.log.add('approximated', where, 'picture without embedded data')
            emit('Image', geo + a + f' src={quoteattr(fn)}')
        elif ot == 'SubreportObject':
            if tx(o, 'OnDemand') == 'true': self.log.add('unsupported', where, 'on-demand subreport')
            links = [(tx(l, 'MainReportFieldName'), tx(l, 'SubreportFieldName'), tx(l, 'LinkedPName')) for l in o.iter(NS + 'Link')]
            for mf, sf_, lp in links:
                if not re.match(r'^\{[^}@?#]+\.[^}]+\}$', mf): self.log.add('unsupported', where, 'subreport link on a formula or summary', mf)
            lk = ' '.join(f'{m}->{p}' for m, s, p in links)
            emit('Subreport', geo + a + f' name={quoteattr(tx(o, "SubreportName"))} links={quoteattr(lk)}')
        else:
            self.log.add('unsupported', where, f'object {ot}')

    def layout(self, part, rd, out, ro=None):
        out.append('  <Sections>')
        areas = list(rd.iter(NS + 'Area'))
        n_groups = sum(1 for a_ in areas if tx(a_, 'AreaPairType').endswith('Group') and tx(a_, 'AreaType').endswith('Header'))
        gh = gf = 0
        for area in areas:
            if typ(area) not in ('Area', ''): self.log.add('unsupported', part, f'area {typ(area)}')
            kind = AREA.get((tx(area, 'AreaPairType').replace('crs:', ''), tx(area, 'AreaType').replace('crs:', '')), 'Unknown')
            af = ch(area, 'Format')
            hidden = tx(af, 'Hide') == 'true' or tx(af, 'Suppress') == 'true'
            area_attrs = ''
            if tx(af, 'KeepTogether') == 'true' and kind not in ('PageHeader', 'PageFooter'): area_attrs += ' keepTogether="true"'
            if kind == 'GroupHeader':
                gh += 1; area_attrs += f' group="G{gh}"'
                if tx(af, 'RepeatGroupHeader') == 'true': area_attrs += ' repeatOnNewPage="true"'
                if tx(af, 'KeepGroupTogether') == 'true': area_attrs += ' keepGroupTogether="true"'
            if kind == 'GroupFooter':
                area_attrs += f' group="G{n_groups - gf}"'; gf += 1
            if tx(af, 'PrintAtBottomOfPage') == 'true' and kind == 'GroupFooter': area_attrs += ' printAtBottomOfPage="true"'
            if tx(af, 'Hide') == 'true' and tx(af, 'Suppress') != 'true': self.stats['hidden areas -> suppress'] += 1
            for s in area.iter(NS + 'Section'):
                sf = ch(s, 'Format')
                sa = area_attrs
                sa += f' height="{pt(tx(s, "Height"))}"'
                if hidden or tx(sf, 'Suppress') == 'true': sa += ' suppress="true"'
                for k, n in (('KeepTogether', 'keepTogether'), ('NewPageBefore', 'newPageBefore'), ('NewPageAfter', 'newPageAfter'),
                             ('SuppressIfBlank', 'suppressBlank'), ('UnderlaySection', 'underlay'), ('ResetPageNumberAfter', 'resetPageNumberAfter'),
                             ('PrintAtBottomOfPage', 'printAtBottomOfPage')):
                    if tx(sf, k) == 'true' and f' {n}=' not in sa: sa += f' {n}="true"'
                bc = color(tx(sf, 'BackColor'))
                if bc and bc != '#FFFFFF': sa += f' backColor="{bc}"'
                out.append(f'    <{kind} name={quoteattr(tx(s, "Name"))}{sa}>')
                self.conditionals(sf, SECTION_SLOTS, f'{part} {tx(s, "Name")}', out, '      ')
                self.conditionals(af, SECTION_SLOTS, f'{part} {tx(s, "Name")} (area)', out, '      ')
                for o in s.iter(NS + 'ReportObject'):
                    self.obj(o, tx(s, 'Name'), out, part, 0)
                out.append(f'    </{kind}>')
        out.append('  </Sections>')

    def convert(self):
        out = ['<?xml version="1.0" encoding="utf-8"?>', f'<Report xmlns="urn:simplereports:v1" name={quoteattr(self.name)} version="1">']
        po, ro = self.load('main', 'PrintOptions'), self.load('main', 'ReportOptions')
        paper, orient = tx(po, 'PaperSize'), tx(po, 'PaperOrientation')
        if paper in ('Default', ''): self.log.add('approximated', 'main', 'printer default paper', 'written as A4'); paper = 'PaperA4'
        if paper not in ('PaperA4', 'PaperLetter'): self.log.add('unsupported', 'main', f'paper {paper}')
        m = ch(po, 'PageMargins')
        out.append(f'  <Page size="{paper[5:]}" orientation="{orient.lower()}" margins="{pt(tx(m, "Top"))} {pt(tx(m, "Right"))} {pt(tx(m, "Bottom"))} {pt(tx(m, "Left"))}"/>')
        opts = []
        if tx(ro, 'ConvertNullFieldToDefault') == 'true': opts.append('convertNullToDefault="true"')
        if tx(ro, 'ConvertOtherNullsToDefault') == 'true': opts.append('convertOtherNullsToDefault="true"')
        if tx(ro, 'EnableUseCaseInsensitiveSQLData') == 'true': opts.append('caseInsensitiveStrings="true"')
        if tx(ro, 'EnableSelectDistinctRecords') == 'true': self.log.add('unsupported', 'main', 'select distinct records')
        if opts: out.append('  <Options ' + ' '.join(opts) + '/>')
        dd = self.data('main', out)
        self.definitions('main', dd, out)
        self.layout('main', self.load('main', 'ReportDefinition'), out)
        names = {}
        idx = os.path.join(self.d, 'subreports.tsv')
        if os.path.exists(idx):
            for line in open(idx, encoding='utf-8'):
                if line.strip(): k, v = line.rstrip('\n').split('\t', 1); names[k] = v
        for part, sname in sorted(names.items()):
            self.stats['subreports'] += 1
            out.append(f'  <Subreport name={quoteattr(sname)}>')
            sdd = self.data(part, out)
            self.definitions(part, sdd, out)
            self.layout(part, self.load(part, 'ReportDefinition'), out)
            out.append('  </Subreport>')
        out.append('</Report>')
        return '\n'.join(out) + '\n'

reports = [l.strip()[:-4] for l in open(list_file, encoding='utf-8') if l.strip().lower().endswith('.rpt')]
summary = collections.Counter(); per_report = {}; levels = collections.Counter(); totals = collections.Counter()
loaded = 0
for rep in reports:
    d = next((x for x in glob.glob(os.path.join(xml_dir, '*', '')) if os.path.basename(os.path.normpath(x)).lower() == rep.lower()), None)
    if d is None: print('not found:', rep); continue
    c = Conv(d, rep)
    xml = c.convert()
    ET.fromstring(xml.encode('utf-8'))       # the draft must at least be well-formed XML
    loaded += 1
    open(os.path.join(out_dir, rep + '.report.xml'), 'w', encoding='utf-8').write(xml)
    json.dump(dict(report=rep, items=c.log.items, stats=c.stats), open(os.path.join(out_dir, rep + '.conversion.json'), 'w', encoding='utf-8'), indent=1, ensure_ascii=False)
    kinds = collections.Counter((i['level'], re.sub(r'@\S+|\{[^}]*\}|[\w ]+ \(.*', '', i['item']).strip()) for i in c.log.items)
    per_report[rep] = c.log.items
    for (lvl, item), n in kinds.items():
        summary[(lvl, item)] += 1     # reports affected
    levels.update(i['level'] for i in c.log.items)
    totals.update(c.stats)
clean = sum(1 for r, items in per_report.items() if not any(i['level'] in ('unsupported', 'untranslated') for i in items))
print(f'reports converted: {loaded} of {len(reports)}; well-formed drafts: {loaded}; without unsupported/untranslated items: {clean}')
print('totals:', dict(totals))
print('log items by level:', dict(levels))
print('items (reports affected):')
for (lvl, item), n in sorted(summary.items(), key=lambda x: (x[0][0], -x[1])):
    print(f'   {lvl:13} {n:3}  {item}')
