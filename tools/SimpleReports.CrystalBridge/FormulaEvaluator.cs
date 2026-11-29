using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using CrystalDecisions.ReportAppServer.ClientDoc;
using CrystalDecisions.ReportAppServer.Controllers;
using CrystalDecisions.ReportAppServer.DataDefModel;
using CrystalDecisions.ReportAppServer.DataSetConversion;
using CrystalDecisions.ReportAppServer.ReportDefModel;
using CrystalDecisions.Shared;
using DataSet = System.Data.DataSet;
using FieldObject = CrystalDecisions.ReportAppServer.ReportDefModel.FieldObject;
using RasFont = CrystalDecisions.ReportAppServer.ReportDefModel.Font;
using ReportDocument = CrystalDecisions.CrystalReports.Engine.ReportDocument;

namespace SimpleReports.CrystalBridge
{
    /// <summary>
    /// Lets Crystal evaluate the cases of the formula conformance suite (K5, K8): a report generated through RAS from SAP's
    /// blank template, one record, one column per case in a CSV export. One process per run, because Crystal takes the culture
    /// of the process; a failing report is halved until the failing case is found.
    /// </summary>
    internal sealed class FormulaEvaluator
    {
        private const int ChunkSize = 30;

        private readonly string _template, _work;
        private readonly ConformanceRecord _record;
        private readonly ConformanceRun _run;
        private readonly IReadOnlyList<ConformanceCase> _cases;

        public FormulaEvaluator(string template, ConformanceRecord record, ConformanceRun run, IReadOnlyList<ConformanceCase> cases, string work)
        {
            _template = template;
            _record = record;
            _run = run;
            _cases = cases;
            _work = work;
        }

        /// <summary>The text Crystal shows per case; "#ERROR message" when it fails.</summary>
        public Dictionary<string, string> Evaluate()
        {
            CultureInfo culture = CultureInfo.GetCultureInfo(_run.Culture);
            Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = culture;
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
            Directory.CreateDirectory(_work);
            var results = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < _cases.Count; i += ChunkSize) Evaluate(_cases.Skip(i).Take(ChunkSize).ToList(), results);
            return results;
        }

        private void Evaluate(List<ConformanceCase> cases, Dictionary<string, string> results)
        {
            string? error = Run(cases, results);
            if (error == null) return;
            if (cases.Count == 1)
            {
                results[cases[0].Id] = "#ERROR " + error;
                return;
            }
            Evaluate(cases.Take(cases.Count / 2).ToList(), results);
            Evaluate(cases.Skip(cases.Count / 2).ToList(), results);
        }

        private DataSet Data()
        {
            var set = new DataSet("Conformance");
            set.Tables.Add(_record.Table.Copy());
            return set;
        }

        private string? Run(List<ConformanceCase> cases, Dictionary<string, string> results)
        {
            DataSet data = Data();
            var doc = new ReportDocument();
            try
            {
                doc.Load(_template);
                ISCDReportClientDocument rcd = doc.ReportClientDocument;
                var options = (ReportOptions)rcd.ReportOptions.Clone(true);   // only a changed clone takes effect (K8)
                options.ConvertNullFieldToDefault = _run.NullToDefault;
                options.ConvertOtherNullsToDefault = _run.OtherNullsToDefault;
                options.EnableUseCaseInsensitiveSQLData = _run.CaseInsensitive;
                rcd.ModifyReportOptions(options);
                rcd.DatabaseController.AddDataSource(DataSetConverter.Convert(data));
                Section detail = rcd.ReportDefinition.DetailArea.Sections[0];

                // first column: a row whose other cells are all null would otherwise export as an empty line
                AddFormula(rcd, "zzSentinel", "string", "\"|\"");
                Place(rcd, detail, "zzSentinel", "{@zzSentinel}", CrFieldValueTypeEnum.crFieldValueTypeStringField, 0);
                int top = 260;
                var placed = new List<ConformanceCase>();
                var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (ConformanceCase c in cases)
                {
                    string? error = Add(rcd, detail, c, data, added, top);
                    if (error != null)
                    {
                        results[c.Id] = "#ERROR " + error;
                        continue;
                    }
                    placed.Add(c);
                    top += 260;
                }
                if (placed.Count == 0) return null;
                rcd.ReportDefController.ReportSectionController.SetProperty(detail, CrReportSectionPropertyEnum.crReportSectionPropertyHeight, top + 100);

                string csv = Path.Combine(_work, placed[0].Id + "_" + placed.Count + ".csv"), rpt = Path.ChangeExtension(csv, ".rpt");
                doc.SaveAs(rpt);   // a saved and reopened report: option changes on an open document do not take effect (K8)
                doc.Close();
                doc = new ReportDocument();
                doc.Load(rpt);
                doc.SetDataSource(data);
                CrystalDecisions.Shared.ExportOptions export = doc.ExportOptions;
                export.ExportDestinationType = ExportDestinationType.DiskFile;
                export.ExportFormatType = ExportFormatType.CharacterSeparatedValues;
                export.DestinationOptions = new DiskFileDestinationOptions { DiskFileName = csv };
                export.ExportFormatOptions = new CharacterSeparatedValuesFormatOptions { SeparatorText = "\t", Delimiter = "", ExportMode = CsvExportMode.Standard };
                doc.Export();

                List<string> lines = File.ReadAllLines(csv, Encoding.UTF8).Where(l => l.Length > 0).ToList();
                string[] cells = lines.Count == 1 ? lines[0].Split('\t') : new string[0];
                if (cells.Length == placed.Count + 1 && cells[0] == "|")
                    for (int i = 0; i < placed.Count; i++) results[placed[i].Id] = cells[i + 1];
                else if (placed.Count > 1) return "unreadable export";   // a line break or tab in a value: evaluate the cases alone
                else results[placed[0].Id] = cells.Length == 0 && lines.Count > 1 && lines[0].StartsWith("|\t", StringComparison.Ordinal)
                    ? string.Join("\n", lines).Substring(2) : "#ERROR unreadable export";
                return null;
            }
            catch (Exception ex)
            {
                return Clean(ex.Message);
            }
            finally
            {
                CrystalDump.Close(doc);
            }
        }

        /// <summary>Adds a case and the cases its formula refers to; the error when Crystal rejects it.</summary>
        private string? Add(ISCDReportClientDocument rcd, Section detail, ConformanceCase c, DataSet data, HashSet<string> added, int top)
        {
            try
            {
                if (c.Field != null)
                {
                    PlaceField(rcd, detail, c, data, top);
                    return null;
                }
                AddWithReferences(rcd, c, added);
                Place(rcd, detail, c.Id, "{@" + c.Id + "}", TypeOf(c.Type!), top);
                return null;
            }
            catch (Exception ex)
            {
                return Clean(ex.Message);
            }
        }

        private void AddWithReferences(ISCDReportClientDocument rcd, ConformanceCase c, HashSet<string> added)
        {
            if (!added.Add(c.Id)) return;
            foreach (string reference in FormulaText.References(c.Formula!).Where(r => r.StartsWith("@", StringComparison.Ordinal)))
            {
                ConformanceCase? other = _cases.FirstOrDefault(x => string.Equals(x.Id, reference.Substring(1), StringComparison.OrdinalIgnoreCase) && x.Formula != null);
                if (other != null) AddWithReferences(rcd, other, added);
            }
            AddFormula(rcd, c.Id, c.Type!, c.Formula!);
        }

        private static void AddFormula(ISCDReportClientDocument rcd, string name, string type, string text) =>
            rcd.DataDefController.FormulaFieldController.Add(new FormulaField { Name = name, Text = text, Syntax = CrFormulaSyntaxEnum.crFormulaSyntaxCrystal, Type = TypeOf(type) });

        private static void Place(ISCDReportClientDocument rcd, Section detail, string name, string source, CrFieldValueTypeEnum type, int top) =>
            rcd.ReportDefController.ReportObjectController.Add(new FieldObject
            {
                Name = "F_" + name, DataSourceName = source, FieldValueType = type, Left = 0, Top = top, Width = 11000, Height = 240,
                FontColor = new FontColor { Font = new RasFont { Name = "Arial", Size = 8 } },
            }, detail, -1);

        /// <summary>A database field shown directly. RAS wants the exact kind of number a column is.</summary>
        private static void PlaceField(ISCDReportClientDocument rcd, Section detail, ConformanceCase c, DataSet data, int top)
        {
            string column = c.Field!.Substring(c.Field.IndexOf('.') + 1);
            Type type = data.Tables[0].Columns[column].DataType;
            CrFieldValueTypeEnum kind = type == typeof(string) ? CrFieldValueTypeEnum.crFieldValueTypeStringField
                : type == typeof(DateTime) ? CrFieldValueTypeEnum.crFieldValueTypeDateTimeField
                : type == typeof(bool) ? CrFieldValueTypeEnum.crFieldValueTypeBooleanField
                : type == typeof(int) ? CrFieldValueTypeEnum.crFieldValueTypeInt32sField
                : type == typeof(short) ? CrFieldValueTypeEnum.crFieldValueTypeInt16sField
                : CrFieldValueTypeEnum.crFieldValueTypeNumberField;
            try
            {
                Place(rcd, detail, c.Id, "{" + c.Field + "}", kind, top);
            }
            catch (Exception) when (kind == CrFieldValueTypeEnum.crFieldValueTypeNumberField)
            {
                Place(rcd, detail, c.Id, "{" + c.Field + "}", CrFieldValueTypeEnum.crFieldValueTypeCurrencyField, top);
            }
        }

        private static CrFieldValueTypeEnum TypeOf(string type)
        {
            switch (type)
            {
                case "number": return CrFieldValueTypeEnum.crFieldValueTypeNumberField;
                case "currency": return CrFieldValueTypeEnum.crFieldValueTypeCurrencyField;
                case "boolean": return CrFieldValueTypeEnum.crFieldValueTypeBooleanField;
                case "date": return CrFieldValueTypeEnum.crFieldValueTypeDateField;
                case "datetime": return CrFieldValueTypeEnum.crFieldValueTypeDateTimeField;
                case "time": return CrFieldValueTypeEnum.crFieldValueTypeTimeField;
                default: return CrFieldValueTypeEnum.crFieldValueTypeStringField;
            }
        }

        /// <summary>Crystal's message without the temporary file name and the formula text.</summary>
        private static string Clean(string message)
        {
            message = message.Replace("\r", " ").Replace("\n", " ").Trim();
            Match m = Regex.Match(message, @"^.*?(?:Fehler in Formel|Error in formula) [^:]+:\s+'.*'\s+(.*?)\s*Details:.*$");
            return m.Success ? m.Groups[1].Value : message;
        }
    }
}
