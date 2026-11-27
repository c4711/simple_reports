using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.PageModel;
using SimpleReports.Processing;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Core.Tests.Layout
{
    /// <summary>
    /// Golden tests on the Page Model JSON (test plan §4.4): every tests/layout/golden/*.report.xml is rendered with the
    /// Liberation fonts and its rows from name.data.json (and name.Subreport.json for a subreport's provider); the dump
    /// must equal name.pagemodel.json. A golden file is reviewed once when approved (test plan §4.4). To write them anew
    /// after an intended change, set SR_UPDATE_GOLDEN=1 and review the diff.
    /// </summary>
    public sealed class GoldenTests
    {
        private static string Folder => Path.Combine(TestPaths.Root, "tests", "layout", "golden");

        public static IEnumerable<object[]> Reports() =>
            Directory.GetFiles(Folder, "*.report.xml").Select(f => new object[] { Path.GetFileName(f).Replace(".report.xml", "") }).OrderBy(o => (string)o[0], StringComparer.Ordinal);

        [Theory]
        [MemberData(nameof(Reports))]
        public void PageModelEqualsTheApprovedGoldenFile(string name)
        {
            string json = PageModelJsonWriter.Write(Render(name));
            string golden = Path.Combine(Folder, name + ".pagemodel.json");
            if (Environment.GetEnvironmentVariable("SR_UPDATE_GOLDEN") == "1")
            {
                File.WriteAllText(golden, json, new UTF8Encoding(false));
                return;
            }
            Assert.True(File.Exists(golden), "No golden file " + golden + "; render it with SR_UPDATE_GOLDEN=1 and review it.");
            Assert.Equal(File.ReadAllText(golden).Replace("\r\n", "\n"), json);
        }

        [Theory]
        [MemberData(nameof(Reports))]
        public void ElementFramesLeaveTheLayoutAsItIs(string name)
        {
            // WP12, sr render --overlay: recording the frames changes neither the layout nor the Page Model, and every
            // page has the frames of its sections; every element frame lies on its page.
            PageModelDocument plain = Render(name);
            PageModelDocument framed = Render(name, frames: true);
            Assert.Equal(PageModelJsonWriter.Write(plain), PageModelJsonWriter.Write(framed));
            Assert.All(plain.Pages, p => Assert.Empty(p.Frames));
            foreach (Page page in framed.Pages)
            {
                Assert.Contains(page.Frames, f => f.IsSection);
                foreach (ElementFrame f in page.Frames)
                {
                    Assert.True(f.X >= -0.01 && f.Y >= -0.01 && f.X + f.W <= page.Width + 0.01 && f.W >= 0 && f.H >= 0,
                        name + " page " + page.Number + ": frame of " + f.Source + " at " + f.X + "," + f.Y + " " + f.W + "x" + f.H + " is not on the page.");
                }
            }
        }

        public static PageModelDocument Render(string name, bool frames = false)
        {
            var processor = new ReportProcessor(new ProcessorOptions(new[] { TestPaths.Fonts }));
            ReportDefinition definition = processor.Load(Path.Combine(Folder, name + ".report.xml"));
            var request = new RenderRequest(LayoutKit.German, LayoutKit.Now) { ElementFrames = frames };
            foreach (string file in Directory.GetFiles(Folder, name + ".*.json").Where(f => !f.EndsWith(".data.json", StringComparison.Ordinal) && !f.EndsWith(".pagemodel.json", StringComparison.Ordinal)))
            {
                string subreport = Path.GetFileName(file).Substring(name.Length + 1).Replace(".json", "");
                request.SubreportProviders[subreport] = new JsonProvider(file);
            }
            string data = Path.Combine(Folder, name + ".data.json");
            IDataProvider provider = File.Exists(data) ? new JsonProvider(data) : (IDataProvider)new InMemoryDataProvider(new RowSet(Array.Empty<RowField>(), new List<Value[]>()));
            RenderResult result = processor.Render(definition, request, provider, CancellationToken.None);
            Assert.True(result.PageModel != null, string.Join("\n", result.Diagnostics));
            Assert.DoesNotContain(result.Diagnostics, d => d.Severity == Diagnostics.DiagnosticSeverity.Warning);
            return result.PageModel!;
        }

        /// <summary>Rows from a JSON file whose keys are "alias.field".</summary>
        private sealed class JsonProvider : IDataProvider
        {
            private readonly RowSource _source;

            public JsonProvider(string path)
            {
                _source = RowSource.FromJson(File.ReadAllText(path));
            }

            public FetchResult Fetch(DataRequest request, CancellationToken cancellationToken) =>
                new FetchResult(_source.ToRowSet(request.Fields, request.RowLimit, cancellationToken), Array.Empty<int>());
        }
    }
}
