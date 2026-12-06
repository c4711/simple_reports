using System.IO;
using System.Threading;
using BenchmarkDotNet.Attributes;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Expressions;
using SimpleReports.Pdf;
using SimpleReports.Processing;

namespace SimpleReports.Benchmarks
{
    [MemoryDiagnoser]
    public class ReportBenchmarks
    {
        private ReportDefinition _ledgerDef = null!;
        private ReportProcessor _processor = null!;
        private RenderRequest _request = null!;
        private SyntheticReports.LedgerDataProvider _provider = null!;
        private CompiledFormula[] _formulas = null!;
        private Value[][] _formulaRows = null!;

        [GlobalSetup]
        public void Setup()
        {
            _ledgerDef = SyntheticReports.LoadXml(SyntheticReports.PerfLedgerXml, "PerfLedger.report.xml");
            _processor = new ReportProcessor(new ProcessorOptions(new[] { SyntheticReports.FontsFolder }));
            _request = new RenderRequest(SyntheticReports.DeCulture, SyntheticReports.FixedNow);
            _provider = new SyntheticReports.LedgerDataProvider(4_800, rowsPerGroup: 100);
            _formulas = FormulaWorkload.CompileAll(SyntheticReports.DeCulture);
            _formulaRows = FormulaWorkload.CreateRows(10_000);
        }

        [Benchmark]
        public long Ledger100PagesEndToEnd()
        {
            RenderResult res = _processor.Render(_ledgerDef, _request, _provider, CancellationToken.None);
            using var ms = new MemoryStream(1024 * 1024);
            PdfRenderer.Render(res.PageModel!, ms, new PdfOptions(SyntheticReports.FixedNow));
            return ms.Length;
        }

        [Benchmark]
        public int Formulas10kRowsX30() => FormulaWorkload.EvaluateAll(_formulas, _formulaRows);
    }
}
