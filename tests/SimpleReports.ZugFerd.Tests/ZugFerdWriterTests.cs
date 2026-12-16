using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Schema;
using SimpleReports.Pdf;
using Xunit;

namespace SimpleReports.ZugFerd.Tests
{
    /// <summary>
    /// T-EI-04 (XSD &amp; CII structure) and determinism tests for <see cref="ZugFerdWriter"/> and <see cref="ZugFerdTotals"/>.
    /// Runs on both net48 and net10.0 without external Java validators.
    /// </summary>
    public sealed class ZugFerdWriterTests
    {
        private static readonly XmlSchemaSet En16931Schemas = LoadEn16931Schemas();

        public static IEnumerable<object[]> En16931SchemaScenarios()
        {
            yield return new object[] { "StandardB2B", ZugFerdTestFixtures.StandardB2B(), 1190.00m };
            yield return new object[] { "CreditNote", ZugFerdTestFixtures.CreditNote(), 297.50m };
            yield return new object[] { "MultiVatRates", ZugFerdTestFixtures.MultiVatRates(), 304.70m };
            yield return new object[] { "OutsideScopeVatO", ZugFerdTestFixtures.OutsideScopeVatO(), 50.00m };
            yield return new object[] { "SepaDirectDebit", ZugFerdTestFixtures.SepaDirectDebit(), 355.81m };
            yield return new object[] { "AllowancesAndCharges", ZugFerdTestFixtures.AllowancesAndCharges(), 282.63m };
            yield return new object[] { "BasicProfile", ZugFerdTestFixtures.BasicProfile(), 1190.00m };
            yield return new object[] { "XRechnung30", ZugFerdTestFixtures.XRechnung30(), 1190.00m };
        }

        [Theory]
        [MemberData(nameof(En16931SchemaScenarios))]
        public void AllLineScenariosValidateAgainstOfficialCiiD16BXsd(string name, ZugFerdInvoice invoice, decimal expectedGrandTotal)
        {
            byte[] xmlBytes = ZugFerdWriter.WriteXml(invoice, expectedGrandTotal);
            AssertNoUtf8BomAndUnixNewlines(xmlBytes);

            List<string> schemaErrors = ValidateAgainstXsd(xmlBytes);
            Assert.True(schemaErrors.Count == 0, name + " failed CII D16B XSD validation:\n" + string.Join("\n", schemaErrors));

            ZugFerdTotals totals = ZugFerdTotals.Calculate(invoice);
            Assert.Equal(expectedGrandTotal, totals.GrandTotalAmount);
        }

        [Fact]
        public void BasicWLProfileWritesWellFormedCiiWithoutLineItems()
        {
            ZugFerdInvoice invoice = ZugFerdTestFixtures.BasicWLProfile();
            byte[] xmlBytes = ZugFerdWriter.WriteXml(invoice, 119.00m);
            AssertNoUtf8BomAndUnixNewlines(xmlBytes);

            string xml = Encoding.UTF8.GetString(xmlBytes);
            Assert.Contains("urn:factur-x.eu:1p0:basicwl", xml);
            Assert.DoesNotContain("IncludedSupplyChainTradeLineItem", xml);
            Assert.Contains("<ram:LineTotalAmount>100.00</ram:LineTotalAmount>", xml);
            Assert.Contains("<ram:TaxBasisTotalAmount>100.00</ram:TaxBasisTotalAmount>", xml);
            Assert.Contains("<ram:GrandTotalAmount>119.00</ram:GrandTotalAmount>", xml);
        }

        [Fact]
        public void OutsideScopeVatCategoryOmitsRateApplicablePercent()
        {
            byte[] xmlBytes = ZugFerdWriter.WriteXml(ZugFerdTestFixtures.OutsideScopeVatO());
            var doc = new XmlDocument();
            doc.Load(new MemoryStream(xmlBytes));
            var nsmgr = new XmlNamespaceManager(doc.NameTable);
            nsmgr.AddNamespace("ram", "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100");

            XmlNodeList? oTaxes = doc.SelectNodes("//ram:ApplicableTradeTax[ram:CategoryCode='O']", nsmgr);
            Assert.NotNull(oTaxes);
            Assert.Equal(2, oTaxes!.Count); // 1 line + 1 header breakdown
            foreach (XmlNode node in oTaxes)
            {
                Assert.Null(node.SelectSingleNode("ram:RateApplicablePercent", nsmgr));
            }
        }

        [Fact]
        public void WriteXmlIsByteIdenticalAcrossRepeatedCalls()
        {
            ZugFerdInvoice invoice = ZugFerdTestFixtures.MultiVatRates();
            byte[] first = ZugFerdWriter.WriteXml(invoice);
            byte[] second = ZugFerdWriter.WriteXml(invoice);
            Assert.Equal(first, second);
        }

        [Fact]
        public void ToPdfOptionsProducesValidFacturXPdfA3bOptions()
        {
            ZugFerdInvoice invoice = ZugFerdTestFixtures.StandardB2B();
            var fixedNow = new DateTime(2026, 12, 16, 10, 30, 0);

            PdfOptions noDate = ZugFerdWriter.ToPdfOptions(invoice);
            Assert.Equal(default(DateTime), noDate.CreationDate);
            Assert.Equal(PdfConformance.PdfA3b, noDate.Conformance);
            Assert.NotNull(noDate.FacturX);
            Assert.Equal("EN 16931", noDate.FacturX!.ConformanceLevel);
            Assert.Single(noDate.Attachments);
            Assert.Equal("factur-x.xml", noDate.Attachments[0].FileName);

            PdfOptions withDate = ZugFerdWriter.ToPdfOptions(invoice, fixedNow, 1190.00m);
            Assert.Equal(fixedNow, withDate.CreationDate);
            Assert.Equal(noDate.Attachments[0].Content, withDate.Attachments[0].Content);
        }

        private static void AssertNoUtf8BomAndUnixNewlines(byte[] bytes)
        {
            Assert.True(bytes.Length > 50);
            Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "XML must not contain UTF-8 BOM.");
            string text = Encoding.UTF8.GetString(bytes);
            Assert.DoesNotContain("\r", text);
        }

        private static List<string> ValidateAgainstXsd(byte[] xmlBytes)
        {
            var errors = new List<string>();
            var settings = new XmlReaderSettings
            {
                ValidationType = ValidationType.Schema,
                Schemas = En16931Schemas,
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
            };
            settings.ValidationEventHandler += (_, e) => errors.Add(e.Severity + ": " + e.Message);

            using (var ms = new MemoryStream(xmlBytes))
            using (XmlReader reader = XmlReader.Create(ms, settings))
            {
                while (reader.Read()) { }
            }
            return errors;
        }

        private static XmlSchemaSet LoadEn16931Schemas()
        {
            string schemaDir = Path.Combine(ZugFerdTestFixtures.RepositoryRoot, "tests", "SimpleReports.ZugFerd.Tests", "Schemas");
            string mainXsd = Path.Combine(schemaDir, "Factur-X_EN16931.xsd");
            Assert.True(File.Exists(mainXsd), "Missing CII D16B XSD at " + mainXsd);

            var set = new XmlSchemaSet { XmlResolver = new XmlUrlResolver() };
            set.Add(null, mainXsd);
            set.Compile();
            return set;
        }
    }
}
