using System;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Diagnostics;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Facade.Tests
{
    /// <summary>T-API-06 (AD45): <see cref="Report.Parameters"/>, <see cref="Report.HasTable"/> and <see cref="Report.SetParameterFromText"/>.</summary>
    public sealed class ParameterTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "sr-param-" + Guid.NewGuid().ToString("N"));

        public ParameterTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            Directory.Delete(_folder, true);
        }

        private static ReportEngine Engine() => new ReportEngine(new ReportEngineOptions(new[] { TestPaths.Fonts }, false, 1000));

        private Report Load(string xml)
        {
            string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".report.xml");
            File.WriteAllText(path, xml, new UTF8Encoding(false));
            return Engine().Load(path);
        }

        /// <summary>One parameter, printed in a notation that shows its exact value.</summary>
        private Report One(string type, string? defaultValue = null)
        {
            string shown;
            switch (type)
            {
                case "date": shown = "ToText({?P}, 'yyyy-MM-dd')"; break;
                case "datetime": shown = "ToText({?P}, 'yyyy-MM-dd HH:mm:ss')"; break;
                case "time": shown = "ToText({?P}, 'HH:mm:ss')"; break;
                case "boolean": shown = "IIf({?P}, 'yes', 'no')"; break;
                case "string": shown = "{?P}"; break;
                case "currency": shown = "ToText(ToNumber({?P}), 4, '', '.')"; break;
                default: shown = "ToText({?P}, 4, '', '.')"; break;
            }
            return Load("<Report xmlns=\"urn:simplereports:v1\" name=\"P\"><Parameters><Parameter name=\"P\" type=\"" + type + "\""
                + (defaultValue == null ? "" : " default=\"" + defaultValue + "\"") + "/></Parameters><Sections><ReportHeader height=\"20\">"
                + "<Field name=\"F\" x=\"0\" y=\"0\" w=\"500\" h=\"14\" font=\"Liberation Sans\" size=\"9\" value=\"'[' &amp; " + shown + " &amp; ']'\"/>"
                + "</ReportHeader></Sections></Report>");
        }

        /// <summary>The printed value, or the code of the error.</summary>
        private static string Shown(Report report)
        {
            try
            {
                string json = report.DumpLayout();
                int start = json.IndexOf("\"[", StringComparison.Ordinal) + 2;
                return json.Substring(start, json.IndexOf("]\"", start, StringComparison.Ordinal) - start);
            }
            catch (ReportException ex)
            {
                return ex.Diagnostics.Single(d => d.Severity == DiagnosticSeverity.Error).Code;
            }
        }

        [Fact]
        public void ParametersHaveNameTypeAndDefault()
        {
            Report report = Load("<Report xmlns=\"urn:simplereports:v1\" name=\"P\"><Parameters><Parameter name=\"From\" type=\"date\"/>"
                + "<Parameter name=\"Min\" type=\"number\" default=\"0\"/><Parameter name=\"Text\" type=\"string\" default=\"\"/></Parameters><Sections><Details height=\"20\"/></Sections></Report>");
            ReportParameter[] p = report.Parameters;
            Assert.Equal(new[] { "From", "Min", "Text" }, p.Select(x => x.Name).ToArray());
            Assert.Equal(new[] { FieldType.Date, FieldType.Number, FieldType.String }, p.Select(x => x.Type).ToArray());
            Assert.Equal(new[] { false, true, true }, p.Select(x => x.HasDefault).ToArray());
        }

        [Fact]
        public void HasTableLooksIntoSubreports()
        {
            Report report = Engine().Load(Path.Combine(TestPaths.Root, "samples", "features", "04_invoice_subreport.report.xml"));
            Assert.True(report.HasTable("INVOICES"));
            Assert.True(report.HasTable("products"));      // the subreport's
            Assert.False(report.HasTable("inv"));          // an alias, not a table
            report.ReplaceTable("products", "products_old");
            Assert.True(report.HasTable("products"));
        }

        [Theory]
        [InlineData("string", "01067", "01067")]
        [InlineData("string", " 24.12.2026 ", " 24.12.2026 ")]
        [InlineData("number", "1.234,5", "1234.5000")]
        [InlineData("number", " -1234,5 ", "-1234.5000")]
        [InlineData("number", "+7", "7.0000")]
        [InlineData("number", ",5", "0.5000")]
        [InlineData("number", "1.234.567", "1234567.0000")]
        [InlineData("number", "12.50", "SR1105")]
        [InlineData("number", "1234.567", "SR1105")]
        [InlineData("number", "1,234,567", "SR1105")]
        [InlineData("number", "12.5", "SR1105")]
        [InlineData("number", "12 €", "SR1105")]
        [InlineData("number", "1e3", "SR1105")]
        [InlineData("number", "٣", "SR1105")]
        [InlineData("currency", "1.234,56", "1234.5600")]
        [InlineData("currency", "99999999999999999999999999999999", "SR1105")]
        [InlineData("date", "24.12.2026", "2026-12-24")]
        [InlineData("date", "1.2.26", "2026-02-01")]
        [InlineData("date", "1.2.49", "2049-02-01")]
        [InlineData("date", "1.2.50", "1950-02-01")]
        [InlineData("date", "2026-12-24", "2026-12-24")]
        [InlineData("date", "24.12.2026 08:30", "2026-12-24")]
        [InlineData("date", "29.02.2026", "SR1105")]
        [InlineData("date", "12/24/2026", "SR1105")]
        [InlineData("date", "24.12.", "SR1105")]
        [InlineData("date", "24.12.2026 25:00", "SR1105")]
        [InlineData("datetime", "24.12.2026 8:30:15", "2026-12-24 08:30:15")]
        [InlineData("datetime", "2026-12-24T08:30", "2026-12-24 08:30:00")]
        [InlineData("datetime", "24.12.2026", "2026-12-24 00:00:00")]
        [InlineData("time", "8:30", "08:30:00")]
        [InlineData("time", "23:59:59", "23:59:59")]
        [InlineData("time", "24:00", "SR1105")]
        [InlineData("time", "8", "SR1105")]
        [InlineData("boolean", "wahr", "yes")]
        [InlineData("boolean", "TRUE", "yes")]
        [InlineData("boolean", "-1", "yes")]
        [InlineData("boolean", "1", "yes")]
        [InlineData("boolean", "Falsch", "no")]
        [InlineData("boolean", "false", "no")]
        [InlineData("boolean", "0", "no")]
        [InlineData("boolean", "ja", "SR1105")]
        public void TextsInGerman(string type, string text, string expected) => Check("de-DE", type, text, expected);

        [Theory]
        [InlineData("string", "12.5", "12.5")]
        [InlineData("number", "1,234.5", "1234.5000")]
        [InlineData("number", "12.50", "12.5000")]
        [InlineData("number", "1.234,5", "SR1105")]
        [InlineData("number", "12,50", "SR1105")]
        [InlineData("currency", "1,234.56", "1234.5600")]
        [InlineData("date", "12/24/2026", "2026-12-24")]
        [InlineData("date", "2/1/26", "2026-02-01")]
        [InlineData("date", "2026-12-24", "2026-12-24")]
        [InlineData("date", "24.12.2026", "SR1105")]
        [InlineData("datetime", "12/24/2026 08:30", "2026-12-24 08:30:00")]
        [InlineData("time", "8:30:05", "08:30:05")]
        [InlineData("boolean", "Wahr", "yes")]
        public void TextsInEnglish(string type, string text, string expected) => Check("en-US", type, text, expected);

        private void Check(string culture, string type, string text, string expected)
        {
            Report report = One(type);
            report.SetParameterFromText(0, text);
            report.Culture = CultureInfo.GetCultureInfo(culture);   // after the text: the culture of the call counts
            Assert.Equal(expected, Shown(report));
            PdfResult result = report.TryRenderPdf(new MemoryStream());
            Assert.Equal(expected != "SR1105", result.Succeeded);
            if (expected == "SR1105") Assert.Contains("'" + text + "'", result.ErrorMessage);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("  ")]
        public void EmptyTextsSetNoValue(string? text)
        {
            Report report = One("number", "7");
            report.SetParameterFromText(0, text);
            Assert.Equal("7.0000", Shown(report));      // the default
            report.SetParameter(0, 8);
            report.SetParameterFromText(0, text);
            Assert.Equal("8.0000", Shown(report));      // a value set before
            report.SetParameterFromText(0, "9");
            report.SetParameterFromText(0, text);
            Assert.Equal("9.0000", Shown(report));

            Report required = One("string");
            required.SetParameterFromText(0, text);
            Assert.Equal("SR1108", Shown(required));
        }

        [Fact]
        public void TheLastSetterWins()
        {
            Report report = One("number");
            report.SetParameterFromText(0, "1");
            report.SetParameter("p", 2);
            Assert.Equal("2.0000", Shown(report));
            report.SetParameterFromText(0, "x");
            Assert.Equal("SR1105", Shown(report));
            report.SetParameter(0, 3);
            Assert.Equal("3.0000", Shown(report));
            Assert.Throws<ArgumentOutOfRangeException>(() => report.SetParameterFromText(1, "1"));
            Assert.Throws<ArgumentOutOfRangeException>(() => report.SetParameterFromText(-1, null));
        }

        [Fact]
        public void TheSettingsOfThePcDoNotCount()
        {
            // A user who changed separators and date format in the Windows settings: the same culture name, other values.
            var changed = (CultureInfo)CultureInfo.GetCultureInfo("de-DE").Clone();
            changed.NumberFormat.NumberDecimalSeparator = ".";
            changed.NumberFormat.NumberGroupSeparator = ",";
            changed.DateTimeFormat.ShortDatePattern = "yyyy/MM/dd";
            changed.DateTimeFormat.Calendar.TwoDigitYearMax = 2099;
            CultureInfo before = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = changed;
                Report number = One("number"), date = One("date");
                number.SetParameterFromText(0, "1.234,5");
                date.SetParameterFromText(0, "1.2.60");
                Assert.Equal("1234.5000", Shown(number));
                Assert.Equal("1960-02-01", Shown(date));
                number.Culture = date.Culture = changed;
                Assert.Equal("1234.5000", Shown(number));
                Assert.Equal("1960-02-01", Shown(date));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = before;
            }
        }
    }
}
