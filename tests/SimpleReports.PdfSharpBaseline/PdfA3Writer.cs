// Frozen copy for WP31 (T-PERF-06), taken from src/SimpleReports.Pdf at 0.4.0. Do not improve or fix it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using PdfSharp.Pdf;
using SimpleReports.PageModel;
using SimpleReports.Pdf;

namespace SimpleReports.PdfSharpBaseline
{
    /// <summary>
    /// Internal helpers for PDF/A-3b conformance (ISO 19005-3), embedded associated files (<c>/AF</c>),
    /// CC0 sRGB OutputIntent, deterministic XMP generation, and post-save incremental XMP updates (AD47).
    /// </summary>
    internal static class PdfA3Writer
    {
        private const string IccResourceName = "SimpleReports.Pdf.Resources.sRGB-v2-micro.icc";
        private static readonly Encoding Latin1 = Encoding.GetEncoding(28591);
        private static readonly byte[] SrgbIccBytes = LoadEmbeddedIccProfile();

        private static byte[] LoadEmbeddedIccProfile()
        {
            Assembly asm = typeof(PdfA3Writer).Assembly;
            using (Stream? stream = asm.GetManifestResourceStream(IccResourceName))
            {
                if (stream == null)
                    throw new InvalidOperationException("Missing embedded sRGB ICC profile resource '" + IccResourceName + "'.");
                using (var ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }

        /// <summary>Formats a PDF date string (<c>D:yyyyMMddHHmmssZ</c> or <c>D:yyyyMMddHHmmss±HH'mm'</c>) without reading <see cref="TimeZoneInfo.Local"/>.</summary>
        public static string FormatPdfDate(DateTime dt, TimeSpan? utcOffset)
        {
            string core = "D:" + dt.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
            if (!utcOffset.HasValue) return core + "Z";
            TimeSpan off = utcOffset.Value;
            char sign = off < TimeSpan.Zero ? '-' : '+';
            TimeSpan abs = off < TimeSpan.Zero ? off.Negate() : off;
            return core + sign + abs.Hours.ToString("00", CultureInfo.InvariantCulture) + "'" + abs.Minutes.ToString("00", CultureInfo.InvariantCulture) + "'";
        }

        /// <summary>Formats an ISO-8601 XMP date string (<c>yyyy-MM-ddTHH:mm:ssZ</c> or <c>±HH:mm</c>) matching <see cref="FormatPdfDate"/>.</summary>
        public static string FormatXmpDate(DateTime dt, TimeSpan? utcOffset)
        {
            string core = dt.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
            if (!utcOffset.HasValue) return core + "Z";
            TimeSpan off = utcOffset.Value;
            char sign = off < TimeSpan.Zero ? '-' : '+';
            TimeSpan abs = off < TimeSpan.Zero ? off.Negate() : off;
            return core + sign + abs.Hours.ToString("00", CultureInfo.InvariantCulture) + ":" + abs.Minutes.ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Computes a deterministic SHA-256 hash over the Page Model JSON plus all PDF/A-3b options and attachment payloads
        /// so <c>/ID</c>, <c>xmpMM:DocumentID</c>, and <c>xmpMM:InstanceID</c> reflect both layout and embedded files (G5).
        /// </summary>
        public static byte[] ComputeContentHash(PageModelDocument model, PdfOptions options, string? resolvedFacturXLevel)
        {
            using (var ms = new MemoryStream())
            {
                WriteLengthPrefixedUtf8(ms, PageModelJsonWriter.Write(model));
                WriteLengthPrefixedUtf8(ms, ((int)options.Conformance).ToString(CultureInfo.InvariantCulture));
                WriteLengthPrefixedUtf8(ms, options.Title ?? string.Empty);
                WriteLengthPrefixedUtf8(ms, options.Author ?? string.Empty);
                WriteLengthPrefixedUtf8(ms, options.UtcOffset.HasValue ? options.UtcOffset.Value.Ticks.ToString(CultureInfo.InvariantCulture) : "Z");

                PdfAttachment[] attachments = options.Attachments ?? Array.Empty<PdfAttachment>();
                WriteLengthPrefixedUtf8(ms, attachments.Length.ToString(CultureInfo.InvariantCulture));
                for (int i = 0; i < attachments.Length; i++)
                {
                    PdfAttachment att = attachments[i];
                    WriteLengthPrefixedUtf8(ms, att.FileName);
                    WriteLengthPrefixedUtf8(ms, att.MimeType);
                    WriteLengthPrefixedUtf8(ms, ((int)att.Relationship).ToString(CultureInfo.InvariantCulture));
                    WriteLengthPrefixedUtf8(ms, att.Description);
                    WriteLengthPrefixedBytes(ms, att.Content);
                }

                if (options.FacturX != null)
                {
                    WriteLengthPrefixedUtf8(ms, options.FacturX.FileName);
                    WriteLengthPrefixedUtf8(ms, resolvedFacturXLevel ?? options.FacturX.ConformanceLevel);
                    WriteLengthPrefixedUtf8(ms, options.FacturX.Version);
                }

                ms.Position = 0;
                using (SHA256 sha = SHA256.Create())
                    return sha.ComputeHash(ms);
            }
        }

        private static void WriteLengthPrefixedUtf8(MemoryStream ms, string value) =>
            WriteLengthPrefixedBytes(ms, Encoding.UTF8.GetBytes(value));

        private static void WriteLengthPrefixedBytes(MemoryStream ms, byte[] data)
        {
            byte[] len = BitConverter.GetBytes(data.Length);
            ms.Write(len, 0, len.Length);
            ms.Write(data, 0, data.Length);
        }

        /// <summary>Adds the CC0 sRGB v2 ICC profile and <c>/GTS_PDFA1</c> <c>/OutputIntents</c> to the document catalog.</summary>
        public static void AddOutputIntent(PdfDocument document)
        {
            var iccStream = new PdfDictionary(document);
            iccStream.Elements.SetInteger("/N", 3);
            iccStream.CreateStream(SrgbIccBytes);
            document.Internals.AddObject(iccStream);

            var oi = new PdfDictionary(document);
            oi.Elements.SetName("/Type", "/OutputIntent");
            oi.Elements.SetName("/S", "/GTS_PDFA1");
            oi.Elements.SetString("/OutputConditionIdentifier", "sRGB");
            oi.Elements.SetString("/Info", "sRGB");
            oi.Elements.SetReference("/DestOutputProfile", iccStream);

            var ois = new PdfArray(document);
            ois.Elements.Add(oi);
            document.Internals.Catalog.Elements["/OutputIntents"] = ois;
        }

        /// <summary>Adds <c>/Group &lt;&lt; /Type /Group /S /Transparency /CS /DeviceRGB &gt;&gt;</c> to a PDF/A-3b page.</summary>
        public static void AddPageTransparencyGroup(PdfDocument document, PdfPage page)
        {
            var grp = new PdfDictionary(document);
            grp.Elements.SetName("/Type", "/Group");
            grp.Elements.SetName("/S", "/Transparency");
            grp.Elements.SetName("/CS", "/DeviceRGB");
            page.Elements["/Group"] = grp;
        }

        /// <summary>
        /// Embeds <paramref name="attachments"/> into <c>/Names /EmbeddedFiles</c> (sorted by file name per PDF §7.9.6)
        /// and catalog <c>/AF</c> (preserving caller order).
        /// </summary>
        public static void AddAttachments(PdfDocument document, PdfAttachment[] attachments, string pdfDate)
        {
            if (attachments.Length == 0) return;

            var catalog = document.Internals.Catalog;
            var afArray = new PdfArray(document);
            var specsByName = new List<KeyValuePair<string, PdfDictionary>>(attachments.Length);

            for (int i = 0; i < attachments.Length; i++)
            {
                PdfAttachment att = attachments[i];

                var efStream = new PdfDictionary(document);
                efStream.Elements.SetName("/Type", "/EmbeddedFile");
                efStream.Elements.SetName("/Subtype", "/" + att.MimeType);
                var prms = new PdfDictionary(document);
                prms.Elements.SetInteger("/Size", att.Content.Length);
                prms.Elements.SetString("/ModDate", pdfDate);
                efStream.Elements["/Params"] = prms;
                efStream.CreateStream(att.Content);
                document.Internals.AddObject(efStream);

                var efDict = new PdfDictionary(document);
                efDict.Elements.SetReference("/F", efStream);
                efDict.Elements.SetReference("/UF", efStream);

                var fileSpec = new PdfDictionary(document);
                fileSpec.Elements.SetName("/Type", "/Filespec");
                fileSpec.Elements.SetString("/F", att.FileName);
                fileSpec.Elements.SetString("/UF", att.FileName);
                if (!string.IsNullOrEmpty(att.Description))
                    fileSpec.Elements.SetString("/Desc", att.Description);
                fileSpec.Elements["/EF"] = efDict;
                fileSpec.Elements.SetName("/AFRelationship", "/" + RelationshipName(att.Relationship));
                document.Internals.AddObject(fileSpec);

                afArray.Elements.Add(fileSpec.Reference!);
                specsByName.Add(new KeyValuePair<string, PdfDictionary>(att.FileName, fileSpec));
            }

            catalog.Elements["/AF"] = afArray;

            specsByName.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            var namesArray = new PdfArray(document);
            for (int i = 0; i < specsByName.Count; i++)
            {
                namesArray.Elements.Add(new PdfString(specsByName[i].Key));
                namesArray.Elements.Add(specsByName[i].Value.Reference!);
            }

            var embeddedFilesDict = new PdfDictionary(document);
            embeddedFilesDict.Elements["/Names"] = namesArray;

            var namesDict = new PdfDictionary(document);
            namesDict.Elements["/EmbeddedFiles"] = embeddedFilesDict;
            catalog.Elements["/Names"] = namesDict;
        }

        private static string RelationshipName(PdfAttachmentRelationship relationship)
        {
            switch (relationship)
            {
                case PdfAttachmentRelationship.Alternative: return "Alternative";
                case PdfAttachmentRelationship.Data: return "Data";
                case PdfAttachmentRelationship.Source: return "Source";
                case PdfAttachmentRelationship.Supplement: return "Supplement";
                default: return "Unspecified";
            }
        }

        /// <summary>Builds an uncompressed UTF-8 PDF/A-3b XMP packet matching <c>/Info</c> and optional Factur-X metadata.</summary>
        public static byte[] BuildXmp(PdfOptions options, string title, string producer, byte[] contentHash, string? resolvedFacturXLevel)
        {
            string xmpDate = FormatXmpDate(options.CreationDate, options.UtcOffset);
            string docId = PdfPostProcessor.XmpUuid(contentHash, 0);
            string instId = PdfPostProcessor.XmpUuid(contentHash, 1);

            var sb = new StringBuilder(2048);
            sb.Append("<?xpacket begin=\"\uFEFF\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>\n");
            sb.Append("<x:xmpmeta xmlns:x=\"adobe:ns:meta/\">\n");
            sb.Append(" <rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">\n");
            sb.Append("  <rdf:Description rdf:about=\"\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\">\n");
            sb.Append("   <pdfaid:part>3</pdfaid:part>\n");
            sb.Append("   <pdfaid:conformance>B</pdfaid:conformance>\n");
            sb.Append("  </rdf:Description>\n");

            if (!string.IsNullOrEmpty(title) || !string.IsNullOrEmpty(options.Author))
            {
                sb.Append("  <rdf:Description rdf:about=\"\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\">\n");
                if (!string.IsNullOrEmpty(title))
                {
                    sb.Append("   <dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">");
                    AppendXmlEscaped(sb, title);
                    sb.Append("</rdf:li></rdf:Alt></dc:title>\n");
                }
                if (!string.IsNullOrEmpty(options.Author))
                {
                    sb.Append("   <dc:creator><rdf:Seq><rdf:li>");
                    AppendXmlEscaped(sb, options.Author!);
                    sb.Append("</rdf:li></rdf:Seq></dc:creator>\n");
                }
                sb.Append("  </rdf:Description>\n");
            }

            sb.Append("  <rdf:Description rdf:about=\"\" xmlns:pdf=\"http://ns.adobe.com/pdf/1.3/\">\n");
            sb.Append("   <pdf:Producer>");
            AppendXmlEscaped(sb, producer);
            sb.Append("</pdf:Producer>\n");
            sb.Append("  </rdf:Description>\n");

            sb.Append("  <rdf:Description rdf:about=\"\" xmlns:xmp=\"http://ns.adobe.com/xap/1.0/\">\n");
            sb.Append("   <xmp:CreatorTool>SimpleReports</xmp:CreatorTool>\n");
            sb.Append("   <xmp:CreateDate>").Append(xmpDate).Append("</xmp:CreateDate>\n");
            sb.Append("   <xmp:ModifyDate>").Append(xmpDate).Append("</xmp:ModifyDate>\n");
            sb.Append("  </rdf:Description>\n");

            sb.Append("  <rdf:Description rdf:about=\"\" xmlns:xmpMM=\"http://ns.adobe.com/xap/1.0/mm/\">\n");
            sb.Append("   <xmpMM:DocumentID>").Append(docId).Append("</xmpMM:DocumentID>\n");
            sb.Append("   <xmpMM:InstanceID>").Append(instId).Append("</xmpMM:InstanceID>\n");
            sb.Append("  </rdf:Description>\n");

            if (options.FacturX != null)
            {
                string level = resolvedFacturXLevel ?? options.FacturX.ConformanceLevel;
                sb.Append("  <rdf:Description rdf:about=\"\" xmlns:fx=\"urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#\">\n");
                sb.Append("   <fx:DocumentType>INVOICE</fx:DocumentType>\n");
                sb.Append("   <fx:DocumentFileName>");
                AppendXmlEscaped(sb, options.FacturX.FileName);
                sb.Append("</fx:DocumentFileName>\n");
                sb.Append("   <fx:Version>");
                AppendXmlEscaped(sb, options.FacturX.Version);
                sb.Append("</fx:Version>\n");
                sb.Append("   <fx:ConformanceLevel>");
                AppendXmlEscaped(sb, level);
                sb.Append("</fx:ConformanceLevel>\n");
                sb.Append("  </rdf:Description>\n");

                sb.Append("  <rdf:Description rdf:about=\"\" xmlns:pdfaExtension=\"http://www.aiim.org/pdfa/ns/extension/\" xmlns:pdfaSchema=\"http://www.aiim.org/pdfa/ns/schema#\" xmlns:pdfaProperty=\"http://www.aiim.org/pdfa/ns/property#\">\n");
                sb.Append("   <pdfaExtension:schemas><rdf:Bag><rdf:li rdf:parseType=\"Resource\">\n");
                sb.Append("    <pdfaSchema:schema>Factur-X PDFA Extension Schema</pdfaSchema:schema>\n");
                sb.Append("    <pdfaSchema:namespaceURI>urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#</pdfaSchema:namespaceURI>\n");
                sb.Append("    <pdfaSchema:prefix>fx</pdfaSchema:prefix>\n");
                sb.Append("    <pdfaSchema:property><rdf:Seq>\n");
                AppendFxProperty(sb, "DocumentFileName", "The name of the embedded XML document");
                AppendFxProperty(sb, "DocumentType", "The type of the hybrid document in capital letters, e.g. INVOICE or ORDER");
                AppendFxProperty(sb, "Version", "The actual version of the standard applying to the embedded XML document");
                AppendFxProperty(sb, "ConformanceLevel", "The conformance level of the embedded XML document");
                sb.Append("    </rdf:Seq></pdfaSchema:property>\n");
                sb.Append("   </rdf:li></rdf:Bag></pdfaExtension:schemas>\n");
                sb.Append("  </rdf:Description>\n");
            }

            sb.Append(" </rdf:RDF>\n");
            sb.Append("</x:xmpmeta>\n");
            sb.Append("<?xpacket end=\"w\"?>");
            return new UTF8Encoding(false).GetBytes(sb.ToString());
        }

        private static void AppendFxProperty(StringBuilder sb, string name, string desc)
        {
            sb.Append("     <rdf:li rdf:parseType=\"Resource\"><pdfaProperty:name>")
              .Append(name)
              .Append("</pdfaProperty:name><pdfaProperty:valueType>Text</pdfaProperty:valueType><pdfaProperty:category>external</pdfaProperty:category><pdfaProperty:description>")
              .Append(desc)
              .Append("</pdfaProperty:description></rdf:li>\n");
        }

        private static void AppendXmlEscaped(StringBuilder sb, string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '&': sb.Append("&amp;"); break;
                    case '<': sb.Append("&lt;"); break;
                    case '>': sb.Append("&gt;"); break;
                    case '"': sb.Append("&quot;"); break;
                    case '\'': sb.Append("&apos;"); break;
                    default: sb.Append(c); break;
                }
            }
        }

        /// <summary>
        /// Appends a standard PDF incremental update containing our uncompressed PDF/A-3b XMP object and a new catalog
        /// revision pointing <c>/Metadata</c> to it (AD23, AD47, K1b).
        /// </summary>
        public static byte[] AppendXmpUpdate(byte[] pdf, byte[] xmpBytes)
        {
            string s = Latin1.GetString(pdf);

            Match startXrefMatch = Regex.Match(s, @"startxref\s+(\d+)", RegexOptions.RightToLeft | RegexOptions.CultureInvariant);
            if (!startXrefMatch.Success)
                throw new InvalidOperationException("Could not locate startxref in PDFsharp output.");
            int prevStartXref = int.Parse(startXrefMatch.Groups[1].Value, CultureInfo.InvariantCulture);

            Match trailerMatch = Regex.Match(s, @"trailer\s*(<<.*?>>)\s*(?:%[^\n]*)?\s*startxref", RegexOptions.Singleline | RegexOptions.RightToLeft | RegexOptions.CultureInvariant);
            if (!trailerMatch.Success)
                throw new InvalidOperationException("Could not locate trailer dictionary in PDFsharp output.");
            string trailer = trailerMatch.Groups[1].Value;

            int size = int.Parse(Regex.Match(trailer, @"/Size\s+(\d+)", RegexOptions.CultureInvariant).Groups[1].Value, CultureInfo.InvariantCulture);
            int root = int.Parse(Regex.Match(trailer, @"/Root\s+(\d+)\s+0\s+R", RegexOptions.CultureInvariant).Groups[1].Value, CultureInfo.InvariantCulture);
            string info = Regex.Match(trailer, @"/Info\s+(\d+)\s+0\s+R", RegexOptions.CultureInvariant).Groups[1].Value;
            string ids = Regex.Match(trailer, @"/ID\s*(\[.*?\])", RegexOptions.Singleline | RegexOptions.CultureInvariant).Groups[1].Value;

            Match catMatch = Regex.Match(
                s,
                @"(?:^|\r?\n)" + root.ToString(CultureInfo.InvariantCulture) + @" 0 obj\r?\n(.*?)\r?\nendobj",
                RegexOptions.Singleline | RegexOptions.CultureInvariant);
            if (!catMatch.Success)
                throw new InvalidOperationException("Could not locate root catalog object " + root.ToString(CultureInfo.InvariantCulture) + " in PDFsharp output.");

            string cat = catMatch.Groups[1].Value;
            string metaRef = "/Metadata " + size.ToString(CultureInfo.InvariantCulture) + " 0 R";
            string newCat = Regex.IsMatch(cat, @"/Metadata\s+\d+\s+0\s+R", RegexOptions.CultureInvariant)
                ? Regex.Replace(cat, @"/Metadata\s+\d+\s+0\s+R", metaRef, RegexOptions.CultureInvariant)
                : cat.Substring(0, cat.LastIndexOf(">>", StringComparison.Ordinal)) + metaRef + ">>";

            using (var ms = new MemoryStream(pdf.Length + xmpBytes.Length + 512))
            {
                ms.Write(pdf, 0, pdf.Length);
                if (pdf.Length == 0 || pdf[pdf.Length - 1] != (byte)'\n')
                    ms.WriteByte((byte)'\n');

                long offMeta = ms.Position;
                WriteLatin1(ms, size.ToString(CultureInfo.InvariantCulture) + " 0 obj\n<</Type/Metadata/Subtype/XML/Length " + xmpBytes.Length.ToString(CultureInfo.InvariantCulture) + ">>\nstream\n");
                ms.Write(xmpBytes, 0, xmpBytes.Length);
                WriteLatin1(ms, "\nendstream\nendobj\n");

                long offCat = ms.Position;
                WriteLatin1(ms, root.ToString(CultureInfo.InvariantCulture) + " 0 obj\n" + newCat + "\nendobj\n");

                long offXref = ms.Position;
                WriteLatin1(ms,
                    "xref\n0 1\n0000000000 65535 f\r\n" +
                    root.ToString(CultureInfo.InvariantCulture) + " 1\n" + offCat.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n\r\n" +
                    size.ToString(CultureInfo.InvariantCulture) + " 1\n" + offMeta.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n\r\n" +
                    "trailer\n<</Size " + (size + 1).ToString(CultureInfo.InvariantCulture) +
                    "/Root " + root.ToString(CultureInfo.InvariantCulture) + " 0 R" +
                    "/Info " + info + " 0 R" +
                    "/ID" + ids +
                    "/Prev " + prevStartXref.ToString(CultureInfo.InvariantCulture) + ">>\n" +
                    "startxref\n" + offXref.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n");

                return ms.ToArray();
            }
        }

        private static void WriteLatin1(MemoryStream ms, string text)
        {
            byte[] bytes = Latin1.GetBytes(text);
            ms.Write(bytes, 0, bytes.Length);
        }
    }
}
