using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Data.InMemory;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;

namespace SimpleReports.Benchmarks
{
    internal static class SyntheticReports
    {
        public static readonly DateTime FixedNow = new DateTime(2026, 6, 15, 10, 30, 0);
        public static readonly CultureInfo DeCulture = CultureInfo.GetCultureInfo("de-DE");

        public static string FindRepoRoot()
        {
            string? dir = AppContext.BaseDirectory;
            while (!string.IsNullOrEmpty(dir))
            {
                if (File.Exists(Path.Combine(dir!, "SimpleReports.sln"))) return dir!;
                dir = Directory.GetParent(dir)?.FullName;
            }
            dir = Directory.GetCurrentDirectory();
            while (!string.IsNullOrEmpty(dir))
            {
                if (File.Exists(Path.Combine(dir!, "SimpleReports.sln"))) return dir!;
                dir = Directory.GetParent(dir)?.FullName;
            }
            throw new InvalidOperationException("Could not locate repository root containing SimpleReports.sln.");
        }

        public static string FontsFolder => Path.Combine(FindRepoRoot(), "fonts");

        public static ReportDefinition LoadXml(string xml, string name)
        {
            var diagnostics = new DiagnosticBag();
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml)))
            {
                ReportDefinition? def = ReportReader.Load(stream, name, diagnostics);
                if (def != null) ReportValidator.Validate(def, diagnostics);
                diagnostics.ThrowIfErrors();
                return def ?? throw new InvalidOperationException("Failed to load synthetic report: " + name);
            }
        }

        // ------------------------------------------------------------------ T-PERF-02: 1,000-page ledger report

        public const string PerfLedgerXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""urn:simplereports:v1"" name=""PerfLedger"" version=""1"" culture=""de-DE"">
  <Page size=""A4"" orientation=""portrait"" margins=""15mm 12mm 15mm 15mm""/>

  <Data>
    <Table name=""Ledger"" alias=""led"">
      <Field name=""GroupId"" type=""number""/>
      <Field name=""GroupName"" type=""string""/>
      <Field name=""DocNo"" type=""string""/>
      <Field name=""DocDate"" type=""date""/>
      <Field name=""Account"" type=""string""/>
      <Field name=""Description"" type=""string""/>
      <Field name=""Qty"" type=""number""/>
      <Field name=""Amount"" type=""currency""/>
    </Table>
  </Data>

  <Formulas>
    <Formula name=""NetAmount"" type=""currency"">Round({led.Amount} / 1.19, 2)</Formula>
  </Formulas>

  <Styles>
    <Style name=""base"" font=""Liberation Sans"" size=""8.5pt""/>
    <Style name=""heading"" basedOn=""base"" bold=""true""/>
    <Style name=""title"" basedOn=""heading"" size=""13pt""/>
    <Style name=""money"" basedOn=""base"" align=""right"" format=""#,##0.00""/>
    <Style name=""total"" basedOn=""money"" bold=""true""/>
  </Styles>

  <Groups>
    <Group name=""ByGroup"" on=""{led.GroupId}""/>
  </Groups>

  <Summaries>
    <Summary name=""GroupTotal"" fn=""sum"" of=""{led.Amount}"" scope=""ByGroup""/>
    <Summary name=""GrandTotal"" fn=""sum"" of=""{led.Amount}"" scope=""report""/>
    <Summary name=""RowCount"" fn=""count"" of=""{led.DocNo}"" scope=""report""/>
  </Summaries>

  <Sections>
    <ReportHeader height=""12mm"">
      <Text x=""0"" y=""0"" w=""120mm"" h=""7mm"" style=""title"">Synthetic Performance Ledger</Text>
      <Field x=""125mm"" y=""2mm"" w=""55mm"" h=""5mm"" style=""base"" align=""right"" value=""PrintDate"" format=""dd.MM.yyyy""/>
    </ReportHeader>

    <PageHeader height=""10mm"">
      <Text x=""0"" y=""0"" w=""25mm"" h=""5mm"" style=""heading"">Doc No</Text>
      <Text x=""26mm"" y=""0"" w=""20mm"" h=""5mm"" style=""heading"">Date</Text>
      <Text x=""47mm"" y=""0"" w=""22mm"" h=""5mm"" style=""heading"">Account</Text>
      <Text x=""70mm"" y=""0"" w=""52mm"" h=""5mm"" style=""heading"">Description</Text>
      <Text x=""123mm"" y=""0"" w=""15mm"" h=""5mm"" style=""heading"" align=""right"">Qty</Text>
      <Text x=""139mm"" y=""0"" w=""20mm"" h=""5mm"" style=""heading"" align=""right"">Net</Text>
      <Text x=""160mm"" y=""0"" w=""22mm"" h=""5mm"" style=""heading"" align=""right"">Amount</Text>
      <Line x1=""0"" y1=""6mm"" x2=""182mm"" y2=""6mm"" width=""0.5pt""/>
    </PageHeader>

    <GroupHeader group=""ByGroup"" height=""6mm"">
      <Field x=""0"" y=""0.5mm"" w=""120mm"" h=""5mm"" style=""heading"" value=""{led.GroupName}""/>
    </GroupHeader>

    <Details height=""5mm"">
      <Field x=""0"" y=""0"" w=""25mm"" h=""4.5mm"" style=""base"" value=""{led.DocNo}""/>
      <Field x=""26mm"" y=""0"" w=""20mm"" h=""4.5mm"" style=""base"" value=""{led.DocDate}"" format=""dd.MM.yyyy""/>
      <Field x=""47mm"" y=""0"" w=""22mm"" h=""4.5mm"" style=""base"" value=""{led.Account}""/>
      <Field x=""70mm"" y=""0"" w=""52mm"" h=""4.5mm"" style=""base"" value=""{led.Description}""/>
      <Field x=""123mm"" y=""0"" w=""15mm"" h=""4.5mm"" style=""money"" format=""0"" value=""{led.Qty}""/>
      <Field x=""139mm"" y=""0"" w=""20mm"" h=""4.5mm"" style=""money"" value=""{@NetAmount}""/>
      <Field x=""160mm"" y=""0"" w=""22mm"" h=""4.5mm"" style=""money"" value=""{led.Amount}""/>
    </Details>

    <GroupFooter group=""ByGroup"" height=""6.5mm"">
      <Line x1=""139mm"" y1=""0.5mm"" x2=""182mm"" y2=""0.5mm"" width=""0.4pt""/>
      <Text x=""110mm"" y=""1mm"" w=""48mm"" h=""4.5mm"" style=""heading"" align=""right"">Group Subtotal</Text>
      <Field x=""160mm"" y=""1mm"" w=""22mm"" h=""4.5mm"" style=""total"" value=""{#GroupTotal}""/>
    </GroupFooter>

    <PageFooter height=""8mm"">
      <Line x1=""0"" y1=""1mm"" x2=""182mm"" y2=""1mm"" width=""0.4pt""/>
      <Field x=""120mm"" y=""2mm"" w=""62mm"" h=""5mm"" style=""base"" align=""right"" value=""PageNofM""/>
    </PageFooter>

    <ReportFooter height=""10mm"">
      <Line x1=""120mm"" y1=""1mm"" x2=""182mm"" y2=""1mm"" width=""0.8pt""/>
      <Field x=""0"" y=""2mm"" w=""100mm"" h=""5mm"" style=""heading"" value=""'Total rows: ' &amp; ToText({#RowCount}, 0)""/>
      <Field x=""150mm"" y=""2mm"" w=""32mm"" h=""5mm"" style=""total"" value=""{#GrandTotal}""/>
    </ReportFooter>
  </Sections>
</Report>";

        /// <summary>Direct IDataProvider for T-PERF-02 so the harness doesn't duplicate rows in a second buffer.</summary>
        public sealed class LedgerDataProvider : IDataProvider
        {
            private readonly int _rowCount;
            private readonly int _rowsPerGroup;

            public LedgerDataProvider(int rowCount, int rowsPerGroup = 100)
            {
                _rowCount = rowCount;
                _rowsPerGroup = rowsPerGroup;
            }

            public FetchResult Fetch(DataRequest request, CancellationToken cancellationToken)
            {
                IReadOnlyList<RowField> fields = request.Fields;
                var rows = new List<Value[]>(_rowCount);
                DateTime baseDate = new DateTime(2026, 1, 1);

                // Pre-intern repeated strings so we measure realistic engine allocation, not harness churn.
                int groupCount = (_rowCount + _rowsPerGroup - 1) / _rowsPerGroup;
                var groupNames = new string[groupCount];
                for (int g = 0; g < groupCount; g++)
                    groupNames[g] = "Cost Center " + (g + 1).ToString("D4", CultureInfo.InvariantCulture);

                string[] accounts = { "4000-REV", "4100-SVC", "5000-MAT", "6200-OPS", "6800-LOG" };
                string[] descriptions =
                {
                    "Standard monthly service charge",
                    "Material batch delivery",
                    "Maintenance and inspection fee",
                    "Logistics and freight handling",
                    "License renewal allocation"
                };

                for (int i = 0; i < _rowCount; i++)
                {
                    if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                    int g = i / _rowsPerGroup;
                    var row = new Value[fields.Count];
                    for (int c = 0; c < fields.Count; c++)
                    {
                        switch (fields[c].Field.Field)
                        {
                            case "GroupId": row[c] = Value.FromNumber(g + 1); break;
                            case "GroupName": row[c] = Value.FromString(groupNames[g]); break;
                            case "DocNo": row[c] = Value.FromString("DOC-" + (i + 1).ToString("D6", CultureInfo.InvariantCulture)); break;
                            case "DocDate": row[c] = Value.FromDate(baseDate.AddDays(i % 365)); break;
                            case "Account": row[c] = Value.FromString(accounts[i % accounts.Length]); break;
                            case "Description": row[c] = Value.FromString(descriptions[i % descriptions.Length]); break;
                            case "Qty": row[c] = Value.FromNumber((i % 20) + 1); break;
                            case "Amount": row[c] = Value.FromCurrency(((i % 500) + 1) * 12.35m); break;
                            default: throw new InvalidOperationException("Unexpected field: " + fields[c].Field.Name);
                        }
                    }
                    rows.Add(row);
                }

                return new FetchResult(new RowSet(fields, rows), Array.Empty<int>(), false);
            }
        }

        // ------------------------------------------------------------------ T-PERF-04: Largest host report shape
        // 23,000 rows x 30 columns, joined with 500-row lookup table, plus linked subreport (2,000 child rows).

        public static string BuildLargestHostXml()
        {
            var sb = new StringBuilder(8192);
            sb.AppendLine(@"<?xml version=""1.0"" encoding=""utf-8""?>");
            sb.AppendLine(@"<Report xmlns=""urn:simplereports:v1"" name=""PerfLargestHost"" version=""1"" culture=""de-DE"">");
            sb.AppendLine(@"  <Page size=""A4"" orientation=""landscape"" margins=""12mm 12mm 12mm 12mm""/>");
            sb.AppendLine(@"  <Data>");
            sb.AppendLine(@"    <Table name=""Orders"" alias=""ord"">");
            sb.AppendLine(@"      <Field name=""OrderId"" type=""number""/>");
            sb.AppendLine(@"      <Field name=""LookupId"" type=""number""/>");
            sb.AppendLine(@"      <Field name=""GroupId"" type=""number""/>");
            sb.AppendLine(@"      <Field name=""OrderDate"" type=""date""/>");
            sb.AppendLine(@"      <Field name=""Amount"" type=""currency""/>");
            // Remaining 25 columns (total 30 columns on Orders: mix of int/number, currency, date, string)
            for (int c = 6; c <= 30; c++)
            {
                string type = (c % 4) switch
                {
                    0 => "currency",
                    1 => "number",
                    2 => "date",
                    _ => "string"
                };
                sb.Append("      <Field name=\"Col").Append(c.ToString("D2", CultureInfo.InvariantCulture)).Append("\" type=\"").Append(type).AppendLine("\"/>");
            }
            sb.AppendLine(@"    </Table>");
            sb.AppendLine(@"    <Table name=""Lookups"" alias=""lkp"">");
            sb.AppendLine(@"      <Field name=""LookupId"" type=""number""/>");
            sb.AppendLine(@"      <Field name=""LookupCode"" type=""string""/>");
            sb.AppendLine(@"      <Field name=""LookupName"" type=""string""/>");
            sb.AppendLine(@"    </Table>");
            sb.AppendLine(@"    <Link from=""ord.LookupId"" to=""lkp.LookupId"" type=""inner""/>");
            sb.AppendLine(@"  </Data>");
            sb.AppendLine(@"  <Formulas>");
            sb.AppendLine(@"    <Formula name=""NetAmount"" type=""currency"">Round({ord.Amount} / 1.19, 2)</Formula>");
            sb.AppendLine(@"    <Formula name=""Label"" type=""string"">{lkp.LookupCode} &amp; ' - ' &amp; {ord.Col07}</Formula>");
            sb.AppendLine(@"    <Formula name=""Flag"" type=""boolean"">{ord.Amount} &gt; 500</Formula>");
            sb.AppendLine(@"  </Formulas>");
            sb.AppendLine(@"  <Styles>");
            sb.AppendLine(@"    <Style name=""base"" font=""Liberation Sans"" size=""8pt""/>");
            sb.AppendLine(@"    <Style name=""heading"" basedOn=""base"" bold=""true""/>");
            sb.AppendLine(@"    <Style name=""money"" basedOn=""base"" align=""right"" format=""#,##0.00""/>");
            sb.AppendLine(@"  </Styles>");
            sb.AppendLine(@"  <Groups>");
            sb.AppendLine(@"    <Group name=""ByGroup"" on=""{ord.GroupId}""/>");
            sb.AppendLine(@"  </Groups>");
            sb.AppendLine(@"  <Summaries>");
            sb.AppendLine(@"    <Summary name=""GroupSum"" fn=""sum"" of=""{ord.Amount}"" scope=""ByGroup""/>");
            sb.AppendLine(@"    <Summary name=""GrandSum"" fn=""sum"" of=""{ord.Amount}"" scope=""report""/>");
            sb.AppendLine(@"  </Summaries>");
            sb.AppendLine(@"  <Sections>");
            sb.AppendLine(@"    <PageHeader height=""8mm"">");
            sb.AppendLine(@"      <Text x=""0"" y=""0"" w=""25mm"" h=""5mm"" style=""heading"">Order</Text>");
            sb.AppendLine(@"      <Text x=""26mm"" y=""0"" w=""22mm"" h=""5mm"" style=""heading"">Date</Text>");
            sb.AppendLine(@"      <Text x=""50mm"" y=""0"" w=""65mm"" h=""5mm"" style=""heading"">Lookup / Col07</Text>");
            sb.AppendLine(@"      <Text x=""118mm"" y=""0"" w=""60mm"" h=""5mm"" style=""heading"">Col11</Text>");
            sb.AppendLine(@"      <Text x=""180mm"" y=""0"" w=""40mm"" h=""5mm"" style=""heading"">Col15</Text>");
            sb.AppendLine(@"      <Text x=""222mm"" y=""0"" w=""24mm"" h=""5mm"" style=""heading"" align=""right"">Net</Text>");
            sb.AppendLine(@"      <Text x=""248mm"" y=""0"" w=""24mm"" h=""5mm"" style=""heading"" align=""right"">Amount</Text>");
            sb.AppendLine(@"    </PageHeader>");
            sb.AppendLine(@"    <GroupHeader group=""ByGroup"" height=""6mm"">");
            sb.AppendLine(@"      <Field x=""0"" y=""0.5mm"" w=""100mm"" h=""5mm"" style=""heading"" value=""'Group ' &amp; ToText({ord.GroupId}, 0)""/>");
            sb.AppendLine(@"    </GroupHeader>");
            sb.AppendLine(@"    <Details height=""4.5mm"">");
            sb.AppendLine(@"      <Field x=""0"" y=""0"" w=""25mm"" h=""4mm"" style=""base"" value=""{ord.OrderId}"" format=""0""/>");
            sb.AppendLine(@"      <Field x=""26mm"" y=""0"" w=""22mm"" h=""4mm"" style=""base"" value=""{ord.OrderDate}"" format=""dd.MM.yyyy""/>");
            sb.AppendLine(@"      <Field x=""50mm"" y=""0"" w=""65mm"" h=""4mm"" style=""base"" value=""{@Label}""/>");
            sb.AppendLine(@"      <Field x=""118mm"" y=""0"" w=""60mm"" h=""4mm"" style=""base"" value=""{ord.Col11}""/>");
            sb.AppendLine(@"      <Field x=""180mm"" y=""0"" w=""40mm"" h=""4mm"" style=""base"" value=""{ord.Col15}""/>");
            sb.AppendLine(@"      <Field x=""222mm"" y=""0"" w=""24mm"" h=""4mm"" style=""money"" value=""{@NetAmount}""/>");
            sb.AppendLine(@"      <Field x=""248mm"" y=""0"" w=""24mm"" h=""4mm"" style=""money"" value=""{ord.Amount}""/>");
            sb.AppendLine(@"    </Details>");
            sb.AppendLine(@"    <GroupFooter group=""ByGroup"" height=""12mm"">");
            sb.AppendLine(@"      <Field x=""220mm"" y=""0.5mm"" w=""52mm"" h=""4.5mm"" style=""money"" bold=""true"" value=""{#GroupSum}""/>");
            sb.AppendLine(@"      <Subreport name=""OrderNotes"" x=""0"" y=""5.5mm"" w=""200mm"" h=""5mm"" suppressBlank=""true"" keepTogether=""false"" fetch=""shared"">");
            sb.AppendLine(@"        <SubreportLink parentField=""{ord.GroupId}"" parameter=""Pm-ord.GroupId"" field=""{note.GroupId}""/>");
            sb.AppendLine(@"        <Parameters><Parameter name=""Pm-ord.GroupId"" type=""number""/></Parameters>");
            sb.AppendLine(@"        <Data>");
            sb.AppendLine(@"          <Table name=""OrderNotes"" alias=""note"">");
            sb.AppendLine(@"            <Field name=""GroupId"" type=""number""/>");
            sb.AppendLine(@"            <Field name=""NoteSeq"" type=""number""/>");
            sb.AppendLine(@"            <Field name=""NoteText"" type=""string""/>");
            sb.AppendLine(@"          </Table>");
            sb.AppendLine(@"        </Data>");
            sb.AppendLine(@"        <RecordSelection>{note.GroupId} = {?Pm-ord.GroupId}</RecordSelection>");
            sb.AppendLine(@"        <Sections>");
            sb.AppendLine(@"          <Details height=""4mm"">");
            sb.AppendLine(@"            <Field x=""0"" y=""0"" w=""15mm"" h=""3.8mm"" style=""base"" value=""{note.NoteSeq}"" format=""0""/>");
            sb.AppendLine(@"            <Field x=""18mm"" y=""0"" w=""180mm"" h=""3.8mm"" style=""base"" value=""{note.NoteText}""/>");
            sb.AppendLine(@"          </Details>");
            sb.AppendLine(@"        </Sections>");
            sb.AppendLine(@"      </Subreport>");
            sb.AppendLine(@"    </GroupFooter>");
            sb.AppendLine(@"    <PageFooter height=""7mm"">");
            sb.AppendLine(@"      <Field x=""210mm"" y=""1mm"" w=""62mm"" h=""5mm"" style=""base"" align=""right"" value=""PageNofM""/>");
            sb.AppendLine(@"    </PageFooter>");
            sb.AppendLine(@"    <ReportFooter height=""8mm"">");
            sb.AppendLine(@"      <Field x=""220mm"" y=""1mm"" w=""52mm"" h=""5mm"" style=""money"" bold=""true"" value=""{#GrandSum}""/>");
            sb.AppendLine(@"    </ReportFooter>");
            sb.AppendLine(@"  </Sections>");
            sb.AppendLine(@"</Report>");
            return sb.ToString();
        }

        public static TableDataProvider CreateLargestHostProvider(int mainRows = 23_000, int lookupRows = 500, int noteRows = 2_000)
        {
            var provider = new TableDataProvider();
            using (var ordersReader = new SyntheticOrdersReader(mainRows, lookupRows))
                provider.Register("Orders", ordersReader);
            using (var lookupReader = new SyntheticLookupsReader(lookupRows))
                provider.Register("Lookups", lookupReader);
            using (var notesReader = new SyntheticNotesReader(noteRows, 200))
                provider.Register("OrderNotes", notesReader);
            return provider;
        }

        private abstract class StreamingReaderBase : IDataReader
        {
            private readonly string[] _names;
            private readonly int _rowCount;
            protected int RowIndex = -1;

            protected StreamingReaderBase(string[] names, int rowCount)
            {
                _names = names;
                _rowCount = rowCount;
            }

            public int FieldCount => _names.Length;
            public string GetName(int i) => _names[i];
            public bool Read() => ++RowIndex < _rowCount;
            public bool IsDBNull(int i) => false;
            public abstract object GetValue(int i);

            public int Depth => 0;
            public bool IsClosed => false;
            public int RecordsAffected => -1;
            public object this[int i] => GetValue(i);
            public object this[string name] => GetValue(GetOrdinal(name));
            public void Close() { }
            public void Dispose() { }
            public DataTable GetSchemaTable() => throw new NotSupportedException();
            public bool NextResult() => false;
            public int GetOrdinal(string name) => Array.FindIndex(_names, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
            public Type GetFieldType(int i) => typeof(object);
            public string GetDataTypeName(int i) => "object";
            public int GetValues(object[] values) { for (int i = 0; i < _names.Length; i++) values[i] = GetValue(i); return _names.Length; }
            public bool GetBoolean(int i) => Convert.ToBoolean(GetValue(i), CultureInfo.InvariantCulture);
            public byte GetByte(int i) => Convert.ToByte(GetValue(i), CultureInfo.InvariantCulture);
            public long GetBytes(int i, long fieldOffset, byte[]? buffer, int bufferoffset, int length) => throw new NotSupportedException();
            public char GetChar(int i) => Convert.ToChar(GetValue(i), CultureInfo.InvariantCulture);
            public long GetChars(int i, long fieldoffset, char[]? buffer, int bufferoffset, int length) => throw new NotSupportedException();
            public IDataReader GetData(int i) => throw new NotSupportedException();
            public DateTime GetDateTime(int i) => Convert.ToDateTime(GetValue(i), CultureInfo.InvariantCulture);
            public decimal GetDecimal(int i) => Convert.ToDecimal(GetValue(i), CultureInfo.InvariantCulture);
            public double GetDouble(int i) => Convert.ToDouble(GetValue(i), CultureInfo.InvariantCulture);
            public float GetFloat(int i) => Convert.ToSingle(GetValue(i), CultureInfo.InvariantCulture);
            public Guid GetGuid(int i) => (Guid)GetValue(i);
            public short GetInt16(int i) => Convert.ToInt16(GetValue(i), CultureInfo.InvariantCulture);
            public int GetInt32(int i) => Convert.ToInt32(GetValue(i), CultureInfo.InvariantCulture);
            public long GetInt64(int i) => Convert.ToInt64(GetValue(i), CultureInfo.InvariantCulture);
            public string GetString(int i) => Convert.ToString(GetValue(i), CultureInfo.InvariantCulture) ?? "";
        }

        private sealed class SyntheticOrdersReader : StreamingReaderBase
        {
            private readonly int _lookupCount;
            private static readonly DateTime BaseDate = new DateTime(2026, 1, 1);
            private static readonly string[] StringPool = CreateStringPool();

            public SyntheticOrdersReader(int rows, int lookupCount)
                : base(BuildColumns(), rows)
            {
                _lookupCount = lookupCount;
            }

            private static string[] BuildColumns()
            {
                var cols = new string[30];
                cols[0] = "OrderId";
                cols[1] = "LookupId";
                cols[2] = "GroupId";
                cols[3] = "OrderDate";
                cols[4] = "Amount";
                for (int c = 6; c <= 30; c++)
                    cols[c - 1] = "Col" + c.ToString("D2", CultureInfo.InvariantCulture);
                return cols;
            }

            private static string[] CreateStringPool()
            {
                var pool = new string[128];
                for (int i = 0; i < pool.Length; i++)
                    pool[i] = "Synthetic order field text value #" + i.ToString("D3", CultureInfo.InvariantCulture) + " for memory benchmark";
                return pool;
            }

            public override object GetValue(int i)
            {
                int r = RowIndex;
                switch (i)
                {
                    case 0: return r + 1;
                    case 1: return (r % _lookupCount) + 1;
                    case 2: return (r / 115) + 1; // ~200 groups across 23,000 rows
                    case 3: return BaseDate.AddDays(r % 365);
                    case 4: return ((r % 1000) + 1) * 3.45m;
                    default:
                        int colNum = i + 1;
                        return (colNum % 4) switch
                        {
                            0 => ((r + colNum) % 500) * 1.25m,
                            1 => (r + colNum) % 10000,
                            2 => BaseDate.AddDays((r + colNum) % 365),
                            _ => StringPool[(r + colNum) & 127]
                        };
                }
            }
        }

        private sealed class SyntheticLookupsReader : StreamingReaderBase
        {
            public SyntheticLookupsReader(int rows)
                : base(new[] { "LookupId", "LookupCode", "LookupName" }, rows) { }

            public override object GetValue(int i)
            {
                int r = RowIndex + 1;
                return i switch
                {
                    0 => r,
                    1 => "LKP-" + r.ToString("D4", CultureInfo.InvariantCulture),
                    _ => "Synthetic Lookup Category " + r.ToString("D4", CultureInfo.InvariantCulture)
                };
            }
        }

        private sealed class SyntheticNotesReader : StreamingReaderBase
        {
            private readonly int _groupCount;

            public SyntheticNotesReader(int rows, int groupCount)
                : base(new[] { "GroupId", "NoteSeq", "NoteText" }, rows)
            {
                _groupCount = groupCount;
            }

            public override object GetValue(int i)
            {
                int r = RowIndex;
                return i switch
                {
                    0 => (r % _groupCount) + 1,
                    1 => (r / _groupCount) + 1,
                    _ => "Synthetic subreport note entry " + (r + 1).ToString("D4", CultureInfo.InvariantCulture)
                };
            }
        }
    }
}
