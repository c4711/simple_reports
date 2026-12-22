using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using SimpleReports.PageModel;
using SimpleReports.Tests;
using UglyToad.PdfPig;
using Xunit;

namespace SimpleReports.Pdf.Tests
{
    /// <summary>PDF/A-3b and attachments of the own PDF writer (PW-F03, PW-F05). veraPDF checks them in <see cref="EInvoiceConformanceTests"/>.</summary>
    public sealed class PdfWriterPdfATests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 22, 10, 0, 0);

        private static byte[] Render(PageModelDocument model, PdfOptions options) => PdfChecks.Render(model, options, PdfChecks.Writer);

        private static string Raw(PdfOptions options, int pages = 1) => PdfChecks.Latin1.GetString(Render(PdfA3Tests.MinimalModel(pages), options));

        private static PdfOptions Invoice() => PdfOptions.ForFacturX(Now, PdfA3Tests.SampleFacturXXml());

        private static PdfAttachment File(string name, params byte[] content) => new PdfAttachment(name, content, "text/plain", PdfAttachmentRelationship.Data, "about " + name);

        [Fact]
        public void TheFileIsWrittenOnceWithoutAnUpdate()
        {
            byte[] pdf = Render(PdfA3Tests.MinimalModel(3), Invoice());
            string raw = PdfChecks.Latin1.GetString(pdf);
            Assert.Empty(PdfChecks.XrefProblems(pdf));
            Assert.Equal(8, PdfChecks.CheckStreamLengths(pdf));   // 3 pages, font, ToUnicode, colour profile, attachment, metadata
            Assert.Single(Regex.Matches(raw, "startxref").Cast<Match>());
            Assert.Single(Regex.Matches(raw, "%%EOF").Cast<Match>());
            Assert.DoesNotContain("/Prev", raw);
            Assert.DoesNotContain("PDFsharp", raw);
            Assert.Equal(3, Regex.Matches(raw, "/Group<</Type/Group/S/Transparency/CS/DeviceRGB>>").Count);
        }

        [Fact]
        public void TheMetadataIsTheOnePdfSharpFilesHave()
        {
            PdfOptions options = Invoice();
            options.Title = "\u00DCbersicht <1> & mehr";
            options.Author = "\u0141ukasz";
            options.UtcOffset = TimeSpan.FromMinutes(-210);
            string Metadata(string renderer)
            {
                string raw = PdfChecks.Latin1.GetString(PdfChecks.Render(PdfA3Tests.MinimalModel(), options, renderer));
                int start = raw.LastIndexOf("<?xpacket begin", StringComparison.Ordinal), end = raw.IndexOf("<?xpacket end=\"w\"?>", start, StringComparison.Ordinal);
                string text = Encoding.UTF8.GetString(PdfChecks.Latin1.GetBytes(raw.Substring(start, end - start)));
                return Regex.Replace(Regex.Replace(text, "uuid:[0-9a-f-]{36}", "uuid"), "<pdf:Producer>[^<]*<", "<pdf:Producer><");
            }
            string ours = Metadata(PdfChecks.Writer);
            Assert.Equal(Metadata(PdfChecks.Product), ours);
            Assert.Contains("\u00DCbersicht &lt;1&gt; &amp; mehr", ours);
            string file = Raw(options);
            Assert.Contains("<pdf:Producer>SimpleReports</pdf:Producer>", file);
            Assert.Contains("/CreationDate(D:20261222100000-03'30')", file);
        }

        [Fact]
        public void TheMetadataNamesTheDocumentId()
        {
            string raw = Raw(Invoice());
            string id = Regex.Match(raw, @"/ID\[<([0-9A-F]{32})>").Groups[1].Value;
            Assert.Equal("B1415B8ADC78BA124012A308CB5D23C9", id);   // the same on both runtimes (PW-F06)
            string uuid = Regex.Match(raw, "<xmpMM:DocumentID>uuid:([0-9a-f-]+)<").Groups[1].Value;
            Assert.Equal(id, uuid.Replace("-", "").ToUpperInvariant());
        }

        [Fact]
        public void EveryPropertyOfAnAttachmentIsPartOfTheDocumentId()
        {
            string Id(PdfConformance conformance, params PdfAttachment[] files) =>
                Regex.Match(Raw(new PdfOptions(Now) { Conformance = conformance, Attachments = files }), @"/ID\[<([0-9A-F]+)>").Groups[1].Value;
            PdfAttachment With(string name = "a.txt", byte content = 1, string mime = "text/plain", PdfAttachmentRelationship relationship = PdfAttachmentRelationship.Data, string description = "d") =>
                new PdfAttachment(name, new[] { content }, mime, relationship, description);
            const PdfConformance A = PdfConformance.PdfA3b, Plain = PdfConformance.Standard;
            var ids = new List<string>
            {
                Id(Plain), Id(A), Id(Plain, With()), Id(A, With()), Id(A, With("b.txt")), Id(A, With(content: 2)), Id(A, With(mime: "text/csv")),
                Id(A, With(relationship: PdfAttachmentRelationship.Source)), Id(A, With(description: "e")), Id(A, With(), With("b.txt")), Id(A, With("b.txt"), With()),
            };
            Assert.Equal(ids.Count, ids.Distinct().Count());
            Assert.Equal(Regex.Match(Raw(new PdfOptions(Now)), @"/ID\[<([0-9A-F]+)>").Groups[1].Value, Regex.Match(Raw(new PdfOptions(Now.AddDays(1))), @"/ID\[<([0-9A-F]+)>").Groups[1].Value);
        }

        [Theory]
        [InlineData(PdfConformance.Standard)]
        [InlineData(PdfConformance.PdfA3b)]
        public void AttachmentsComeOutAsTheyWentIn(PdfConformance conformance)
        {
            byte[] large = Enumerable.Range(0, 200000).Select(i => (byte)(i * 31 >> 3)).ToArray();
            string umlaut = "\u00C4nderung (1).txt";
            var options = new PdfOptions(Now) { Conformance = conformance, Attachments = new[] { File("z.txt", 1, 2, 3), File(umlaut, 4), File("a.bin", large) } };
            byte[] pdf = Render(PdfA3Tests.MinimalModel(), options);
            Assert.Empty(PdfChecks.XrefProblems(pdf));
            using (PdfDocument document = PdfDocument.Open(pdf))
            {
                Assert.True(document.Advanced.TryGetEmbeddedFiles(out var files));
                Assert.Equal(new[] { "a.bin", "z.txt", umlaut }, files!.Select(f => f.Name));   // in the order of their bytes
                Assert.Equal(large, files![0].Memory.ToArray());
                Assert.Equal(new byte[] { 1, 2, 3 }, files[1].Memory.ToArray());
                Assert.Equal(new byte[] { 4 }, files[2].Memory.ToArray());
            }
            string raw = PdfChecks.Latin1.GetString(pdf);
            Assert.Equal(3, Regex.Match(raw, @"/AF\[([^\]]*)\]").Groups[1].Value.Split('R').Length - 1);
            Assert.Contains("/Params<</Size 200000/ModDate(D:20261222100000" + (conformance == PdfConformance.PdfA3b ? "Z" : "") + ")>>", raw);
            Assert.Equal(conformance == PdfConformance.PdfA3b, raw.Contains("/OutputIntents"));
            Assert.Equal(conformance == PdfConformance.PdfA3b, raw.Contains("/Metadata"));
        }

        [Fact]
        public void ImagesAreNotSmoothedInPdfA()
        {
            string path = Path.Combine(TestPaths.Root, "tests", "layout", "golden", "logo.png");
            var model = new PageModelDocument("image", new FontEntry[0], new[] { new ImageEntry("i", path, PdfChecks.HashOf(path), 8, 4) },
                new[] { new SimpleReports.PageModel.Page(1, 1, 100, 100, false, new PageItem[] { new ImageItem(10, 10, 40, 20, "i", "stretch", null, null) }) });
            Assert.Contains("/Interpolate true", PdfChecks.Latin1.GetString(Render(model, new PdfOptions(Now))));
            Assert.DoesNotContain("/Interpolate", PdfChecks.Latin1.GetString(Render(model, new PdfOptions(Now) { Conformance = PdfConformance.PdfA3b })));
        }

        [Fact]
        public void NothingIsWrittenWhenThePageModelCannotBeUsed()
        {
            PageModelDocument good = PdfA3Tests.MinimalModel();
            var bad = new Dictionary<string, PageModelDocument>
            {
                { "SR5003", new PageModelDocument("empty", good.Fonts, new SimpleReports.PageModel.Page[0]) },
                { "SR5010", new PageModelDocument("99.0", "future", good.Fonts, good.Images, good.Pages) },
                { "SR5012", new PageModelDocument("font", new[] { new FontEntry("f1", "x", false, false, good.Fonts[0].Path, "sha256:other") }, good.Pages) },
            };
            foreach (KeyValuePair<string, PageModelDocument> pair in bad)
                foreach (string renderer in pair.Key == "SR5012" ? new[] { PdfChecks.Writer } : new[] { PdfChecks.Writer, PdfChecks.Product })
                    using (var output = new MemoryStream())
                    {
                        var e = Assert.Throws<Diagnostics.ReportException>(() => PdfChecks.Render(pair.Value, new PdfOptions(Now), renderer, output));
                        Assert.Equal(pair.Key, Assert.Single(e.Diagnostics).Code);
                        Assert.Equal(0, output.Length);
                    }
        }
    }
}
