using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace SimpleReports.Pdf
{
    /// <summary>
    /// What PDF/A-3b (ISO 19005-3) needs besides the pages: dates, the CC0 sRGB profile, names of attachment relationships
    /// and the XMP metadata (AD47).
    /// </summary>
    internal static class PdfA3Writer
    {
        private const string IccResourceName = "SimpleReports.Pdf.Resources.sRGB-v2-micro.icc";
        private static readonly byte[] SrgbIccBytes = LoadEmbeddedIccProfile();

        /// <summary>The bundled sRGB profile (CC0); not to be changed.</summary>
        internal static byte[] SrgbProfile => SrgbIccBytes;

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

        internal static string RelationshipName(PdfAttachmentRelationship relationship)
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
            string docId = XmpUuid(contentHash, 0);
            string instId = XmpUuid(contentHash, 1);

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

        /// <summary>The n-th XMP UUID (0 = DocumentID, 1 = InstanceID): the two halves of the content hash.</summary>
        private static string XmpUuid(byte[] contentHash, int n)
        {
            string hex = BitConverter.ToString(contentHash, n * 16, 16).Replace("-", "").ToLowerInvariant();
            return "uuid:" + hex.Substring(0, 8) + "-" + hex.Substring(8, 4) + "-" + hex.Substring(12, 4) + "-" + hex.Substring(16, 4) + "-" + hex.Substring(20, 12);
        }
    }
}
