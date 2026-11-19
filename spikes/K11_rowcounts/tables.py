# K11: list the database tables used by the host reports (main reports and subreports) from the K7 XML dump,
# with the number of columns each report uses per table, and write
#   <out>/report_tables.tsv   report, part, alias, qualified table, used columns
#   <out>/k11_rowcounts.sql   read-only metadata query (row and column counts only) for these tables
# Output contains corpus table names -> write it under /local only.
# usage: python tables.py <k7 xml dir> <used_reports.txt> <out dir>
import sys, os, glob, re, collections
import xml.etree.ElementTree as ET

NS = '{http://www.crystaldecisions.com/report}'
xml_dir, used_file, out = sys.argv[1:4]
os.makedirs(out, exist_ok=True)
used = {l.strip().lower()[:-4] for l in open(used_file, encoding='utf-8') if l.strip().lower().endswith('.rpt') and len(l.strip()) > 4}

rows = []
tables = collections.OrderedDict()
for d in sorted(glob.glob(os.path.join(xml_dir, '*', ''))):
    rep = os.path.basename(os.path.normpath(d))
    if rep.lower() not in used:
        continue
    for f in sorted(glob.glob(os.path.join(d, '*.Database.xml'))):
        part = os.path.basename(f).split('.')[0]
        root = ET.parse(f).getroot()
        for t in root.iter(NS + 'Table'):
            alias = t.findtext(NS + 'Alias') or t.findtext(NS + 'Name')
            qn = t.findtext(NS + 'QualifiedName') or ''
            fields = [x for x in t.iter(NS + 'Field') if int(x.findtext(NS + 'UseCount') or '0') > 0]
            # qualified name is database.owner.table; the table name is the last part
            name = qn.split('.')[-1] if qn else (t.findtext(NS + 'Name') or '')
            rows.append((rep, part, alias, qn, name, len(fields)))
            tables[name.lower()] = name

with open(os.path.join(out, 'report_tables.tsv'), 'w', encoding='utf-8') as w:
    w.write('report\tpart\talias\tqualified\ttable\tusedColumns\n')
    for r in rows:
        w.write('\t'.join(str(x) for x in r) + '\n')

names = ',\n    '.join("(N'" + n.replace("'", "''") + "')" for n in tables.values())
sql = f"""-- K11: row and column counts of the tables used by the host reports.
-- Read-only: reads only catalog metadata (sys.tables, sys.partitions, sys.columns). It reads no table data.
-- Run it in the production database of the host applications. Output: one tab-separated line per table.
SET NOCOUNT ON;
DECLARE @t TABLE (name sysname PRIMARY KEY);
INSERT @t (name) VALUES
    {names};
SELECT t.name                                   AS table_name,
       SUM(p.rows)                              AS row_count,
       (SELECT COUNT(*) FROM sys.columns c WHERE c.object_id = t.object_id) AS column_count,
       DB_NAME()                                AS database_name,
       CONVERT(varchar(19), SYSDATETIME(), 126) AS measured_at
FROM sys.tables t
JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
WHERE t.name IN (SELECT name FROM @t)
GROUP BY t.name, t.object_id
UNION ALL
SELECT name, NULL, NULL, DB_NAME(), 'not found' FROM @t x WHERE NOT EXISTS (SELECT 1 FROM sys.tables t WHERE t.name = x.name)
ORDER BY 1;
"""
with open(os.path.join(out, 'k11_rowcounts.sql'), 'w', encoding='utf-8') as w:
    w.write(sql)
print(f'{len(used)} host report names, {len({r[0] for r in rows})} reports found, {len(rows)} table uses, {len(tables)} distinct tables')
