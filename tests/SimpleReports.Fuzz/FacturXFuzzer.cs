using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;
using SimpleReports.Pdf;

namespace SimpleReports.Fuzz
{
    /// <summary>
    /// Fuzzer for WP28 PDF/A-3b options validation and Factur-X XML inspection (<see cref="PdfOptions.ForFacturX(DateTime, byte[], string?)"/>
    /// and <see cref="PdfRenderer.Render(PageModelDocument, Stream, PdfOptions)"/>).
    /// Contract: invalid XML, DTDs, attachment names, MIME types, or offsets must only throw <see cref="ReportException"/> (SR5050–SR5055);
    /// never an unhandled exception.
    /// </summary>
    internal static class FacturXFuzzer
    {
        private static readonly DateTime FixedNow = new DateTime(2026, 12, 16, 10, 30, 0);

        private static readonly string[] XmlSeeds =
        {
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><rsm:CrossIndustryInvoice xmlns:rsm=\"urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100\" xmlns:ram=\"urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100\"><rsm:ExchangedDocumentContext><ram:GuidelineSpecifiedDocumentContextParameter><ram:ID>urn:cen.eu:en16931:2017</ram:ID></ram:GuidelineSpecifiedDocumentContextParameter></rsm:ExchangedDocumentContext></rsm:CrossIndustryInvoice>",
            "<?xml version=\"1.0\"?><!DOCTYPE foo [<!ENTITY xxe SYSTEM \"file:///etc/passwd\">]><rsm:CrossIndustryInvoice xmlns:rsm=\"urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100\">&xxe;</rsm:CrossIndustryInvoice>",
            "<?xml version=\"1.0\"?><WrongRoot/>",
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><!-- comment --><rsm:CrossIndustryInvoice xmlns:rsm=\"urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100\" xmlns:ram=\"urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100\"><?pi test?><rsm:ExchangedDocumentContext><ram:GuidelineSpecifiedDocumentContextParameter><ram:ID><![CDATA[urn:cen.eu:en16931:2017]]></ram:ID></ram:GuidelineSpecifiedDocumentContextParameter></rsm:ExchangedDocumentContext></rsm:CrossIndustryInvoice>",
            "<rsm:CrossIndustryInvoice xmlns:rsm=\"urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100\"/>",
            "not xml at all",
            "",
        };

        private static readonly string?[] ProfileInputs =
        {
            null, "", "   ", "EN 16931", "BASIC", "BASIC WL", "MINIMUM", "EXTENDED", "XRECHNUNG", "UNKNOWN", "\0", "<script>",
        };

        private static readonly string[] FileNames =
        {
            "factur-x.xml", "", "   ", "../evil.xml", "a/b.xml", "a\\b.xml", "bad\0name.xml", "ctrl\x07.xml", "notes.txt",
        };

        private static readonly string[] MimeTypes =
        {
            "text/xml", "application/xml", "", "text", "text/", "/xml", "text/xml/extra", "text/xml\r\n", "application/octet-stream",
        };

        public static long Run(TimeSpan duration, ulong seed, out string? failure)
        {
            PageModelDocument model = BuildMinimalModel();
            var rng = new SplitMix64(seed);
            var sw = Stopwatch.StartNew();
            long iterations = 0;

            while (sw.Elapsed < duration)
            {
                iterations++;
                PdfOptions options;
                string summary;

                if (rng.NextBool(65))
                {
                    byte[] xmlBytes = GenerateXmlBytes(ref rng);
                    string? level = rng.Pick(ProfileInputs);
                    options = PdfOptions.ForFacturX(FixedNow, xmlBytes, level);
                    if (rng.NextBool(20))
                    {
                        options.UtcOffset = TimeSpan.FromHours(rng.NextInt(-24, 25));
                    }
                    summary = $"ForFacturX level={level ?? "<null>"} offset={options.UtcOffset} xmlLen={xmlBytes.Length}\n"
                        + Encoding.UTF8.GetString(xmlBytes, 0, Math.Min(xmlBytes.Length, 512));
                }
                else
                {
                    string fileName = rng.Pick(FileNames);
                    string mime = rng.Pick(MimeTypes);
                    byte[] payload = rng.NextBool(25) ? Array.Empty<byte>() : GenerateXmlBytes(ref rng);
                    options = new PdfOptions(FixedNow)
                    {
                        Conformance = rng.NextBool() ? PdfConformance.PdfA3b : PdfConformance.Standard,
                        UtcOffset = rng.NextBool(30) ? TimeSpan.FromMinutes(rng.NextInt(-1200, 1200)) : (TimeSpan?)null,
                        Attachments = new[]
                        {
                            new PdfAttachment(fileName, payload, mime, (PdfAttachmentRelationship)rng.NextInt(5), "fuzz"),
                        },
                        FacturX = rng.NextBool(50)
                            ? new FacturXMetadata(rng.Pick(FileNames), rng.Pick(ProfileInputs) ?? "", "1.0")
                            : null,
                    };
                    summary = $"CustomOptions conf={options.Conformance} file={fileName} mime={mime} len={payload.Length}";
                }

                try
                {
                    using (var ms = new MemoryStream())
                    {
                        PdfRenderer.Render(model, ms, options);
                    }
                }
                catch (ReportException)
                {
                    // Expected diagnostic failure (SR5050–SR5055).
                }
                catch (Exception ex)
                {
                    string path = FuzzSupport.WriteCrashArtifact("facturx", seed, iterations, summary, ex);
                    failure = $"FacturXFuzzer crashed at iteration {iterations} (seed=0x{seed:X16}): {ex.GetType().Name}: {ex.Message}. Saved to {path}";
                    return iterations;
                }
            }

            failure = null;
            return iterations;
        }

        private static byte[] GenerateXmlBytes(ref SplitMix64 rng)
        {
            int mode = rng.NextInt(100);
            if (mode < 70)
            {
                string seed = rng.Pick(XmlSeeds);
                var sb = new StringBuilder(seed);
                int ops = rng.NextInt(0, 6);
                for (int i = 0; i < ops && sb.Length > 0; i++)
                {
                    int pos = rng.NextInt(sb.Length);
                    switch (rng.NextInt(4))
                    {
                        case 0: sb.Remove(pos, Math.Min(rng.NextInt(1, 25), sb.Length - pos)); break;
                        case 1: sb.Insert(pos, rng.Pick(new[] { "<", ">", "/", "<!DOCTYPE x>", "urn:factur-x.eu:1p0:basic", "\0", "&amp;", "]]>" })); break;
                        case 2: sb[pos] = (char)rng.NextInt(0, 128); break;
                        case 3: sb.Length = pos; break;
                    }
                }
                return Encoding.UTF8.GetBytes(sb.ToString());
            }

            int len = rng.NextInt(0, 128);
            var raw = new byte[len];
            for (int i = 0; i < len; i++) raw[i] = (byte)rng.NextInt(0, 256);
            return raw;
        }

        private static PageModelDocument BuildMinimalModel()
        {
            string fontPath = Path.Combine(FuzzSupport.FindRepoRoot(), "fonts", "LiberationSans-Regular.ttf");
            return new PageModelDocument(
                PageModelDocument.CurrentVersion,
                "Fuzz",
                new[] { new FontEntry("f1", "Liberation Sans", false, false, fontPath, 0, BinaryFuzz.HashOf(File.ReadAllBytes(fontPath))) },
                Array.Empty<ImageEntry>(),
                new[]
                {
                    new Page(1, 1, 595.28, 841.89, false, new PageItem[]
                    {
                        new TextItem(50, 50, "f1", 10, "#000000", "Fuzz", 40, false, false, null, "t1"),
                    }),
                });
        }
    }
}
