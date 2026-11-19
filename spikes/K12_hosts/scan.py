# K12: scan host application source code (read-only) for PDF libraries and for every use of the Crystal API.
# Prints counts per application and member; with --detail <file> also writes every call site (file:line: code)
# to a local file (host code stays out of the repository).
# usage: python scan.py <host root> <app folder> [<app folder> ...] [--detail <file>]
import sys, os, re, collections

args = sys.argv[1:]
detail = None
if '--detail' in args:
    i = args.index('--detail'); detail = args[i + 1]; del args[i:i + 2]
root, apps = args[0], args[1:]

PDF = re.compile(r'(?i)\b(pdfsharp|migradoc|pdfsharpcore|itextsharp|itext7|pdfium|ghostscript|spire\.pdf|syncfusion\.pdf|questpdf|aspose\.pdf|IFontResolver|GlobalFontSettings)\b')
# Crystal members and types; each match is classified into a call-site category
CATS = [
    ('type: ReportDocument / load', r'\bReportDocument\b|\.Load\s*\(\s*[^)]*\.rpt|\.Load\s*\('),
    ('parameters: SetParameterValue', r'\.SetParameterValue\s*\('),
    ('parameters: ParameterFields/CurrentValues', r'\bParameterFields\b|\bParameterDiscreteValue\b|\bCurrentValues\b|\bApplyCurrentValues\b'),
    ('selection: RecordSelectionFormula', r'\bRecordSelectionFormula\b'),
    ('selection: GroupSelectionFormula', r'\bGroupSelectionFormula\b'),
    ('formulas: FormulaFields', r'\bFormulaFields?\b'),
    ('logon: ConnectionInfo/TableLogOnInfo/SetDatabaseLogon', r'\bTableLogOnInfo\b|\bConnectionInfo\b|\bSetDatabaseLogon\b|\bApplyLogOnInfo\b|\bLogOnInfo\b'),
    ('tables: Database.Tables / Location', r'\bDatabase\.Tables\b|\.Location\b|\bSetTableLocation\b|\bTables\s*\('),
    ('subreports: Subreports / OpenSubreport', r'\bSubreports\b|\bOpenSubreport\b'),
    ('data: SetDataSource', r'\bSetDataSource\b'),
    ('export: ExportToDisk / Export / ExportOptions', r'\bExportToDisk\b|\bExportToStream\b|\bExportOptions\b|\.Export\s*\(|\bExportFormatType\b|\bDiskFileDestinationOptions\b|\bPdfRtfWordFormatOptions\b'),
    ('print: PrintToPrinter / PrintOptions', r'\bPrintToPrinter\b|\bPrintOptions\b|\bPaperSize\b|\bPaperOrientation\b|\bPaperSource\b|\bPrinterDuplex\b'),
    ('viewer: CrystalReportViewer', r'\bCrystalReportViewer\b|\bReportSource\b|\bShowGroupTree\w*\b|\bDisplayToolbar\b|\bToolPanelView\b'),
    ('page count: FormatEngine / GetLastPageNumber', r'\bFormatEngine\b|\bGetLastPageNumber\b|\bTotalPageCount\b'),
    ('rows: Rows / HasRecords / record count', r'\bRows\.Count\b.*\b(report|rpt|bericht)|\bHasRecords\b|\bRecordCount\b'),
    ('refresh/verify: Refresh / VerifyDatabase', r'\.Refresh\s*\(\s*\)|\bVerifyDatabase\b'),
    ('lifecycle: Close / Dispose', r'\.Close\s*\(\s*\).*\b(rpt|report|bericht|doc)|\b(rpt|report|bericht|doc)\w*\.Dispose\s*\('),
    ('summary info / report options', r'\bSummaryInfo\b|\bReportOptions\b|\bReportDefinition\b|\bDataDefinition\b'),
    ('objects at runtime: ReportObjects / Sections', r'\bReportObjects\b|\bSections\b|\bTextObject\b|\bFieldObject\b|\bReportDefinition\.Areas\b'),
    ('import: CrystalDecisions', r'\bImports\s+CrystalDecisions\.[\w.]+'),
]
CATS = [(n, re.compile(p, re.I)) for n, p in CATS]

counts = collections.defaultdict(collections.Counter)
files_with_crystal = collections.defaultdict(set)
pdf_hits = []
lines_out = []
for app in apps:
    for dp, dn, fn in os.walk(os.path.join(root, app)):
        dn[:] = [d for d in dn if d.lower() not in ('bin', 'obj', '.vs', 'packages', 'testresults')]
        for f in fn:
            if not f.lower().endswith(('.vb', '.cs', '.vbproj', '.config', '.props')):
                continue
            p = os.path.join(dp, f)
            rel = os.path.relpath(p, root)
            is_test = os.sep + 'tests' + os.sep in os.sep + rel.lower()
            try:
                text = open(p, encoding='utf-8-sig', errors='replace').read()
            except OSError:
                continue
            uses_crystal = 'crystaldecisions' in text.lower() or 'reportdocument' in text.lower()
            for no, line in enumerate(text.splitlines(), 1):
                code = line.split("'", 1)[0] if f.lower().endswith('.vb') else line   # drop VB comments (approximate)
                if PDF.search(code):
                    pdf_hits.append(f'{rel}:{no}: {line.strip()}')
                if not uses_crystal:
                    continue
                for name, rx in CATS:
                    if rx.search(code):
                        key = app + (' (tests)' if is_test else '')
                        counts[key][name] += 1
                        files_with_crystal[key].add(rel)
                        lines_out.append(f'{key}\t{name}\t{rel}:{no}\t{line.strip()}')

print('PDF libraries / font resolvers:', 'none found' if not pdf_hits else '')
for h in pdf_hits: print('   ', h)
for key in sorted(counts):
    print(f'\n== {key}: {len(files_with_crystal[key])} files with Crystal code')
    for name, _ in CATS:
        if counts[key][name]: print(f'   {counts[key][name]:5}  {name}')
if detail:
    with open(detail, 'w', encoding='utf-8') as w:
        w.write('\n'.join(lines_out) + '\n')
