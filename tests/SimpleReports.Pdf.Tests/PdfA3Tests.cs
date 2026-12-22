using System;
using System.IO;
using System.Linq;
using System.Text;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;
using Xunit;

namespace SimpleReports.Pdf.Tests
{
    /// <summary>
    /// B1 PDF/A-3b determinism (T-EI-02), XMP/attachment structure, Factur-X profile inspection,
    /// and option validation error handling (T-EI-03, SR5050–SR5055).
    /// </summary>
    public sealed class PdfA3Tests
    {
        private static readonly DateTime FixedNow = new DateTime(2026, 12, 16, 10, 30, 0);

        internal static byte[] SampleFacturXXml(string guidelineUrn = "urn:cen.eu:en16931:2017") =>
            Encoding.UTF8.GetBytes(
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
                "<rsm:CrossIndustryInvoice " +
                "xmlns:rsm=\"urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100\" " +
                "xmlns:ram=\"urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100\">\n" +
                "  <rsm:ExchangedDocumentContext>\n" +
                "    <ram:GuidelineSpecifiedDocumentContextParameter>\n" +
                "      <ram:ID>" + guidelineUrn + "</ram:ID>\n" +
                "    </ram:GuidelineSpecifiedDocumentContextParameter>\n" +
                "  </rsm:ExchangedDocumentContext>\n" +
                "  <rsm:ExchangedDocument><ram:ID>INV-2026-001</ram:ID><ram:TypeCode>380</ram:TypeCode></rsm:ExchangedDocument>\n" +
                "</rsm:CrossIndustryInvoice>\n");

        internal static PageModelDocument MinimalModel(int pageCount = 1)
        {
            string fontPath = Path.Combine(RepositoryRoot, "fonts", "LiberationSans-Regular.ttf");
            var pages = new Page[pageCount];
            for (int p = 0; p < pageCount; p++)
            {
                pages[p] = new Page(
                    p + 1,
                    p + 1,
                    595.28,
                    841.89,
                    false,
                    new PageItem[]
                    {
                        new TextItem(56, 80, "f1", 12, "#000000", "Rechnung INV-2026-001 (Seite " + (p + 1) + ")", 200, false, false, null, "t1"),
                        new LineItem(56, 95, 540, 95, 0.5, "#000000", "solid", "l1"),
                        new RectItem(56, 110, 484, 36, "#000000", 0.5, "solid", "#F4F4F4", 0, "r1"),
                    });
            }
            return new PageModelDocument(
                PageModelDocument.CurrentVersion,
                "Invoice",
                new[] { new FontEntry("f1", "Liberation Sans", false, false, fontPath, 0, PdfChecks.HashOf(fontPath)) },
                Array.Empty<ImageEntry>(),
                pages);
        }

        internal static byte[] Render(PageModelDocument model, PdfOptions options, string renderer) => PdfChecks.Render(model, options, renderer);

        [Theory]
        [InlineData(PdfChecks.Product)]
        [InlineData(PdfChecks.Writer)]
        public void PdfA3bWithFacturXIsByteIdenticalAcrossRunsAndContainsExpectedMetadata(string renderer)
        {
            PageModelDocument model = MinimalModel();
            PdfOptions options = PdfOptions.ForFacturX(FixedNow, SampleFacturXXml());
            options.Author = "SimpleReports Test & Co.";
            options.UtcOffset = TimeSpan.FromHours(1);

            byte[] run1 = Render(model, options, renderer);
            byte[] run2 = Render(model, options, renderer);

            Assert.Equal(run1, run2);

            string raw = PdfChecks.Latin1.GetString(run1);
            Assert.Contains("<pdfaid:part>3</pdfaid:part>", raw);
            Assert.Contains("<pdfaid:conformance>B</pdfaid:conformance>", raw);
            Assert.Contains("<fx:DocumentType>INVOICE</fx:DocumentType>", raw);
            Assert.Contains("<fx:DocumentFileName>factur-x.xml</fx:DocumentFileName>", raw);
            Assert.Contains("<fx:ConformanceLevel>EN 16931</fx:ConformanceLevel>", raw);
            Assert.Contains("pdfaExtension:schemas", raw);
            Assert.Contains("<dc:creator><rdf:Seq><rdf:li>SimpleReports Test &amp; Co.</rdf:li></rdf:Seq></dc:creator>", raw);
            Assert.Contains("<xmp:CreateDate>2026-12-16T10:30:00+01:00</xmp:CreateDate>", raw);
            Assert.Contains("D:20261216103000+01'00'", raw);
            Assert.Contains("/GTS_PDFA1", raw);
            Assert.Contains("/AFRelationship/Alternative", raw);
            Assert.Contains("/Subtype/text#2Fxml", raw);
            Assert.Contains("/S/Transparency", raw);
            Assert.Contains("factur-x.xml", raw);
        }

        [Theory]
        [InlineData(PdfChecks.Product)]
        [InlineData(PdfChecks.Writer)]
        public void ChangingAttachmentBytesChangesDocumentIdAndXmpUuids(string renderer)
        {
            PageModelDocument model = MinimalModel();
            byte[] xml1 = SampleFacturXXml();
            byte[] xml2 = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(xml1).Replace("INV-2026-001", "INV-2026-002"));

            string raw1 = PdfChecks.Latin1.GetString(Render(model, PdfOptions.ForFacturX(FixedNow, xml1), renderer));
            string raw2 = PdfChecks.Latin1.GetString(Render(model, PdfOptions.ForFacturX(FixedNow, xml2), renderer));

            string docId1 = ExtractTag(raw1, "xmpMM:DocumentID");
            string docId2 = ExtractTag(raw2, "xmpMM:DocumentID");
            string instId1 = ExtractTag(raw1, "xmpMM:InstanceID");
            string instId2 = ExtractTag(raw2, "xmpMM:InstanceID");

            Assert.NotEqual(docId1, docId2);
            Assert.NotEqual(instId1, instId2);
        }

        [Theory]
        [InlineData("urn:factur-x.eu:1p0:minimum", "MINIMUM")]
        [InlineData("urn:factur-x.eu:1p0:basicwl", "BASIC WL")]
        [InlineData("urn:cen.eu:en16931:2017#compliant#urn:factur-x.eu:1p0:basic", "BASIC")]
        [InlineData("urn:cen.eu:en16931:2017", "EN 16931")]
        [InlineData("urn:cen.eu:en16931:2017#conformant#urn:factur-x.eu:1p0:extended", "EXTENDED")]
        [InlineData("urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0", "XRECHNUNG")]
        public void ForFacturXAutoDetectsAllOfficialProfiles(string urn, string expectedLevel)
        {
            PdfOptions options = PdfOptions.ForFacturX(FixedNow, SampleFacturXXml(urn));
            Assert.NotNull(options.FacturX);
            Assert.Equal(expectedLevel, options.FacturX!.ConformanceLevel);
            Assert.Empty(PdfRenderer.ValidateOptions(options));
        }

        [Theory]
        [InlineData(PdfChecks.Product)]
        [InlineData(PdfChecks.Writer)]
        public void InvalidAttachmentNamesReportSR5050AndWriteZeroBytes(string renderer)
        {
            foreach (string badName in new[] { "", " ", "sub/file.xml", @"sub\file.xml", "bad\0name.xml", "bad\nname.xml" })
            {
                var options = new PdfOptions(FixedNow)
                {
                    Conformance = PdfConformance.PdfA3b,
                    Attachments = new[] { new PdfAttachment(badName, new byte[] { 1, 2 }, "text/plain", PdfAttachmentRelationship.Supplement, "desc") },
                };
                AssertRenderFailsWithCode(options, DiagnosticCodes.InvalidAttachmentName, renderer);
            }

            var dup = new PdfOptions(FixedNow)
            {
                Conformance = PdfConformance.PdfA3b,
                Attachments = new[]
                {
                    new PdfAttachment("notes.txt", new byte[] { 1 }, "text/plain", PdfAttachmentRelationship.Supplement, "a"),
                    new PdfAttachment("NOTES.TXT", new byte[] { 2 }, "text/plain", PdfAttachmentRelationship.Supplement, "b"),
                },
            };
            AssertRenderFailsWithCode(dup, DiagnosticCodes.InvalidAttachmentName, renderer);
        }

        [Theory]
        [InlineData(PdfChecks.Product)]
        [InlineData(PdfChecks.Writer)]
        public void EmptyAttachmentContentReportsSR5051(string renderer)
        {
            var options = new PdfOptions(FixedNow)
            {
                Conformance = PdfConformance.PdfA3b,
                Attachments = new[] { new PdfAttachment("empty.xml", Array.Empty<byte>(), "text/xml", PdfAttachmentRelationship.Data, "empty") },
            };
            AssertRenderFailsWithCode(options, DiagnosticCodes.EmptyAttachmentContent, renderer);
        }

        [Theory]
        [InlineData(PdfChecks.Product)]
        [InlineData(PdfChecks.Writer)]
        public void InvalidMimeTypeReportsSR5052(string renderer)
        {
            foreach (string badMime in new[] { "", "text", "text/", "/xml", "text/xml/extra", "text/x ml", "text/(xml)" })
            {
                var options = new PdfOptions(FixedNow)
                {
                    Conformance = PdfConformance.PdfA3b,
                    Attachments = new[] { new PdfAttachment("a.txt", new byte[] { 65 }, badMime, PdfAttachmentRelationship.Supplement, "a") },
                };
                AssertRenderFailsWithCode(options, DiagnosticCodes.InvalidAttachmentMimeType, renderer);
            }
        }

        [Theory]
        [InlineData(PdfChecks.Product)]
        [InlineData(PdfChecks.Writer)]
        public void MalformedOrDtdOrWrongRootFacturXXmlReportsSR5053(string renderer)
        {
            byte[] malformed = Encoding.UTF8.GetBytes("<not-closed>");
            byte[] dtd = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><!DOCTYPE foo [<!ENTITY x \"1\">]><foo/>");
            byte[] wrongRoot = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><Invoice/>");

            AssertRenderFailsWithCode(PdfOptions.ForFacturX(FixedNow, malformed), DiagnosticCodes.InvalidFacturXXml, renderer);
            AssertRenderFailsWithCode(PdfOptions.ForFacturX(FixedNow, dtd), DiagnosticCodes.InvalidFacturXXml, renderer);
            AssertRenderFailsWithCode(PdfOptions.ForFacturX(FixedNow, wrongRoot), DiagnosticCodes.InvalidFacturXXml, renderer);
        }

        [Theory]
        [InlineData(PdfChecks.Product)]
        [InlineData(PdfChecks.Writer)]
        public void FacturXProfileMismatchOrUnknownUrnReportsSR5054(string renderer)
        {
            AssertRenderFailsWithCode(PdfOptions.ForFacturX(FixedNow, SampleFacturXXml("urn:cen.eu:en16931:2017"), "BASIC"), DiagnosticCodes.FacturXProfileMismatch, renderer);
            AssertRenderFailsWithCode(PdfOptions.ForFacturX(FixedNow, SampleFacturXXml("urn:example:unknown:profile")), DiagnosticCodes.FacturXProfileMismatch, renderer);
        }

        [Theory]
        [InlineData(PdfChecks.Product)]
        [InlineData(PdfChecks.Writer)]
        public void ConflictingPdfOptionsReportSR5055(string renderer)
        {
            // FacturX with Standard conformance
            PdfOptions standardWithFx = PdfOptions.ForFacturX(FixedNow, SampleFacturXXml());
            standardWithFx.Conformance = PdfConformance.Standard;
            AssertRenderFailsWithCode(standardWithFx, DiagnosticCodes.ConflictingPdfOptions, renderer);

            // FacturX.FileName missing from Attachments
            var missingAtt = new PdfOptions(FixedNow)
            {
                Conformance = PdfConformance.PdfA3b,
                FacturX = new FacturXMetadata("factur-x.xml", "EN 16931", "1.0"),
            };
            AssertRenderFailsWithCode(missingAtt, DiagnosticCodes.ConflictingPdfOptions, renderer);

            // UtcOffset out of range
            var badOffset = new PdfOptions(FixedNow)
            {
                Conformance = PdfConformance.PdfA3b,
                UtcOffset = TimeSpan.FromHours(15),
            };
            AssertRenderFailsWithCode(badOffset, DiagnosticCodes.ConflictingPdfOptions, renderer);
        }

        private static void AssertRenderFailsWithCode(PdfOptions options, string expectedCode, string renderer)
        {
            PageModelDocument model = MinimalModel();
            using (var ms = new MemoryStream())
            {
                var ex = Assert.Throws<ReportException>(() => PdfChecks.Render(model, options, renderer, ms));
                Assert.Contains(ex.Diagnostics, d => d.Code == expectedCode);
                Assert.Equal(0, ms.Length);
            }
        }

        private static string ExtractTag(string text, string tag)
        {
            string open = "<" + tag + ">";
            string close = "</" + tag + ">";
            int start = text.IndexOf(open, StringComparison.Ordinal);
            Assert.True(start >= 0, "Missing tag " + tag);
            start += open.Length;
            int end = text.IndexOf(close, start, StringComparison.Ordinal);
            Assert.True(end > start, "Missing closing tag " + tag);
            return text.Substring(start, end - start);
        }

        internal static string RepositoryRoot
        {
            get
            {
                string? dir = AppContext.BaseDirectory;
                while (dir != null && !File.Exists(Path.Combine(dir, "SimpleReports.sln"))) dir = Path.GetDirectoryName(dir);
                return dir ?? throw new InvalidOperationException("Repository root not found.");
            }
        }
    }
}
