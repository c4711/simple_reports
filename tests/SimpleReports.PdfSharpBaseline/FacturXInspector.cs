// Frozen copy for WP31 (T-PERF-06), taken from src/SimpleReports.Pdf at 0.4.0. Do not improve or fix it.
using System;
using System.IO;
using System.Xml;
using SimpleReports.Diagnostics;
using SimpleReports.Pdf;

namespace SimpleReports.PdfSharpBaseline
{
    /// <summary>
    /// Inspects a Factur-X / ZUGFeRD UN/CEFACT CII XML payload without executing DTDs or external resolvers (AD47).
    /// </summary>
    internal static class FacturXInspector
    {
        private const string RsmNamespace = "urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100";
        private const string RamNamespace = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";

        /// <summary>Best-effort profile detection used by <see cref="PdfOptions.ForFacturX(DateTime, byte[], string?)"/>.</summary>
        public static string? TryDetectLevel(byte[] xmlBytes)
        {
            Inspect(xmlBytes, null, out string? detected, out Diagnostic? error);
            return error == null ? detected : null;
        }

        /// <summary>
        /// Validates that <paramref name="xmlBytes"/> is well-formed CII XML (no DTD, <c>CrossIndustryInvoice</c> root)
        /// and resolves or cross-checks <paramref name="explicitLevel"/> against
        /// <c>ram:GuidelineSpecifiedDocumentContextParameter/ram:ID</c>.
        /// </summary>
        public static void Inspect(byte[] xmlBytes, string? explicitLevel, out string? resolvedLevel, out Diagnostic? error)
        {
            resolvedLevel = null;
            error = null;

            string? guidelineId = null;
            bool sawRoot = false;
            int depthContext = -1;
            int depthGuideline = -1;

            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreWhitespace = true,
            };

            try
            {
                using (var ms = new MemoryStream(xmlBytes, writable: false))
                using (XmlReader reader = XmlReader.Create(ms, settings))
                {
                    while (reader.Read())
                    {
                        if (reader.NodeType == XmlNodeType.Element)
                        {
                            if (!sawRoot)
                            {
                                sawRoot = true;
                                if (!string.Equals(reader.LocalName, "CrossIndustryInvoice", StringComparison.Ordinal) ||
                                    !string.Equals(reader.NamespaceURI, RsmNamespace, StringComparison.Ordinal))
                                {
                                    error = new Diagnostic(
                                        DiagnosticCodes.InvalidFacturXXml,
                                        DiagnosticSeverity.Error,
                                        "Factur-X XML root element must be CrossIndustryInvoice in namespace '" + RsmNamespace + "', found '" + reader.LocalName + "' in '" + reader.NamespaceURI + "'.",
                                        SourceLocation.None);
                                    return;
                                }
                            }
                            else if (reader.Depth == 1 &&
                                     string.Equals(reader.LocalName, "ExchangedDocumentContext", StringComparison.Ordinal) &&
                                     string.Equals(reader.NamespaceURI, RsmNamespace, StringComparison.Ordinal))
                            {
                                depthContext = reader.Depth;
                            }
                            else if (depthContext >= 0 && reader.Depth == depthContext + 1 &&
                                     string.Equals(reader.LocalName, "GuidelineSpecifiedDocumentContextParameter", StringComparison.Ordinal) &&
                                     string.Equals(reader.NamespaceURI, RamNamespace, StringComparison.Ordinal))
                            {
                                depthGuideline = reader.Depth;
                            }
                            else if (depthGuideline >= 0 && reader.Depth == depthGuideline + 1 &&
                                     string.Equals(reader.LocalName, "ID", StringComparison.Ordinal) &&
                                     string.Equals(reader.NamespaceURI, RamNamespace, StringComparison.Ordinal))
                            {
                                guidelineId = reader.ReadElementContentAsString().Trim();
                            }
                        }
                        else if (reader.NodeType == XmlNodeType.EndElement)
                        {
                            if (depthGuideline >= 0 && reader.Depth <= depthGuideline) depthGuideline = -1;
                            if (depthContext >= 0 && reader.Depth <= depthContext) depthContext = -1;
                        }
                    }
                }
            }
            catch (XmlException ex)
            {
                error = new Diagnostic(
                    DiagnosticCodes.InvalidFacturXXml,
                    DiagnosticSeverity.Error,
                    "Factur-X XML is not well-formed or contains a prohibited DTD: " + ex.Message,
                    SourceLocation.None);
                return;
            }

            if (!sawRoot)
            {
                error = new Diagnostic(
                    DiagnosticCodes.InvalidFacturXXml,
                    DiagnosticSeverity.Error,
                    "Factur-X XML has no root element.",
                    SourceLocation.None);
                return;
            }

            string? detected = MapGuidelineToLevel(guidelineId);
            if (string.IsNullOrEmpty(explicitLevel))
            {
                if (detected == null)
                {
                    error = new Diagnostic(
                        DiagnosticCodes.FacturXProfileMismatch,
                        DiagnosticSeverity.Error,
                        string.IsNullOrEmpty(guidelineId)
                            ? "Factur-X XML is missing ram:GuidelineSpecifiedDocumentContextParameter/ram:ID and no conformance level was specified."
                            : "Unrecognized Factur-X guideline URN '" + guidelineId + "' when auto-detecting conformance level.",
                        SourceLocation.None);
                    return;
                }
                resolvedLevel = detected;
                return;
            }

            if (detected != null && !string.Equals(explicitLevel, detected, StringComparison.Ordinal))
            {
                error = new Diagnostic(
                    DiagnosticCodes.FacturXProfileMismatch,
                    DiagnosticSeverity.Error,
                    "Factur-X conformance level '" + explicitLevel + "' contradicts the XML guideline URN '" + guidelineId + "' (detected '" + detected + "').",
                    SourceLocation.None);
                return;
            }

            if (!IsKnownConformanceLevel(explicitLevel!))
            {
                error = new Diagnostic(
                    DiagnosticCodes.FacturXProfileMismatch,
                    DiagnosticSeverity.Error,
                    "Unrecognized Factur-X conformance level '" + explicitLevel + "'. Expected one of: MINIMUM, BASIC WL, BASIC, EN 16931, EXTENDED, XRECHNUNG.",
                    SourceLocation.None);
                return;
            }

            resolvedLevel = explicitLevel;
        }

        private static string? MapGuidelineToLevel(string? urn)
        {
            if (string.IsNullOrEmpty(urn)) return null;
            string u = urn!.Trim();
            if (string.Equals(u, "urn:factur-x.eu:1p0:minimum", StringComparison.Ordinal)) return "MINIMUM";
            if (string.Equals(u, "urn:factur-x.eu:1p0:basicwl", StringComparison.Ordinal)) return "BASIC WL";
            if (string.Equals(u, "urn:cen.eu:en16931:2017#compliant#urn:factur-x.eu:1p0:basic", StringComparison.Ordinal)) return "BASIC";
            if (string.Equals(u, "urn:cen.eu:en16931:2017", StringComparison.Ordinal)) return "EN 16931";
            if (string.Equals(u, "urn:cen.eu:en16931:2017#conformant#urn:factur-x.eu:1p0:extended", StringComparison.Ordinal)) return "EXTENDED";
            if (u.IndexOf("urn:xeinkauf.de:kosit:xrechnung_", StringComparison.Ordinal) >= 0) return "XRECHNUNG";
            return null;
        }

        private static bool IsKnownConformanceLevel(string level) =>
            level == "MINIMUM" ||
            level == "BASIC WL" ||
            level == "BASIC" ||
            level == "EN 16931" ||
            level == "EXTENDED" ||
            level == "XRECHNUNG";
    }
}
