using System;
using System.IO;

namespace SimpleReports.Pdf
{
    /// <summary>PDF conformance level emitted by <see cref="PdfRenderer"/> (AD47).</summary>
    public enum PdfConformance
    {
        /// <summary>Standard PDF (default; preserves existing byte-identical output).</summary>
        Standard = 0,

        /// <summary>PDF/A-3b (ISO 19005-3) with sRGB OutputIntent, /AF associated files, and deterministic XMP.</summary>
        PdfA3b = 1,
    }

    /// <summary>PDF/A-3 <c>/AFRelationship</c> value for an embedded associated file.</summary>
    public enum PdfAttachmentRelationship
    {
        /// <summary>Alternative representation of the document (standard for Factur-X / ZUGFeRD XML).</summary>
        Alternative = 0,

        /// <summary>Source data used to derive the visual representation.</summary>
        Data = 1,

        /// <summary>Original source document.</summary>
        Source = 2,

        /// <summary>Supplemental information.</summary>
        Supplement = 3,

        /// <summary>Relationship is not known or does not fit the other values.</summary>
        Unspecified = 4,
    }

    /// <summary>An embedded file attached to a PDF document (AD47).</summary>
    public sealed class PdfAttachment
    {
        /// <summary>Creates an immutable PDF attachment descriptor.</summary>
        public PdfAttachment(
            string fileName,
            byte[] content,
            string mimeType,
            PdfAttachmentRelationship relationship,
            string description)
        {
            FileName = fileName ?? string.Empty;
            Content = content == null ? Array.Empty<byte>() : (byte[])content.Clone();
            MimeType = mimeType ?? string.Empty;
            Relationship = relationship;
            Description = description ?? string.Empty;
        }

        /// <summary>Bare file name stored in <c>/F</c> and <c>/UF</c> (e.g. <c>factur-x.xml</c>).</summary>
        public string FileName { get; }

        /// <summary>Attachment payload bytes.</summary>
        public byte[] Content { get; }

        /// <summary>MIME media type (e.g. <c>text/xml</c>).</summary>
        public string MimeType { get; }

        /// <summary>Associated-file relationship (<c>/AFRelationship</c>).</summary>
        public PdfAttachmentRelationship Relationship { get; }

        /// <summary>Human-readable description stored in <c>/Desc</c>.</summary>
        public string Description { get; }
    }

    /// <summary>Factur-X / ZUGFeRD XMP extension metadata for a PDF/A-3b hybrid invoice (AD47).</summary>
    public sealed class FacturXMetadata
    {
        /// <summary>Creates immutable Factur-X XMP metadata.</summary>
        public FacturXMetadata(string fileName, string conformanceLevel, string version)
        {
            FileName = fileName ?? string.Empty;
            ConformanceLevel = conformanceLevel ?? string.Empty;
            Version = version ?? string.Empty;
        }

        /// <summary>Name of the embedded XML attachment (typically <c>factur-x.xml</c>).</summary>
        public string FileName { get; }

        /// <summary>Factur-X conformance level (e.g. <c>EN 16931</c>, <c>BASIC</c>, <c>XRECHNUNG</c>).</summary>
        public string ConformanceLevel { get; }

        /// <summary>Factur-X schema version (e.g. <c>1.0</c>).</summary>
        public string Version { get; }
    }

    /// <summary>
    /// Options for <see cref="PdfRenderer.Render"/> and <c>Report.RenderPdf</c> / <c>TryRenderPdf</c> (AD47).
    /// </summary>
    public sealed class PdfOptions
    {
        /// <summary>
        /// Creates options whose <see cref="CreationDate"/> is left at <c>default</c>; when passed to
        /// <c>Report.RenderPdf</c> / <c>TryRenderPdf</c> / <c>PreviewOptions.PdfOptions</c>, the facade stamps
        /// the report's prepared timestamp automatically.
        /// </summary>
        public PdfOptions()
        {
        }

        /// <summary>Creates options with an explicit creation/modification timestamp (no clock reads, G5).</summary>
        public PdfOptions(DateTime creationDate)
        {
            CreationDate = creationDate;
        }

        /// <summary>Written as the document's creation and modification date (no clock reads, G5).</summary>
        public DateTime CreationDate { get; }

        /// <summary>
        /// Optional explicit UTC offset for PDF/A-3b timestamps (null formats as UTC <c>Z</c>; never reads
        /// <see cref="TimeZoneInfo.Local"/>).
        /// </summary>
        public TimeSpan? UtcOffset { get; set; }

        /// <summary>Optional document title override (defaults to the Page Model's report name).</summary>
        public string? Title { get; set; }

        /// <summary>Optional document author written to <c>/Info /Author</c> and XMP <c>dc:creator</c>.</summary>
        public string? Author { get; set; }

        /// <summary>Target PDF conformance level. Default: <see cref="PdfConformance.Standard"/>.</summary>
        public PdfConformance Conformance { get; set; } = PdfConformance.Standard;

        /// <summary>Files to embed and associate via <c>/AF</c> (VB.NET-friendly array).</summary>
        public PdfAttachment[] Attachments { get; set; } = Array.Empty<PdfAttachment>();

        /// <summary>Optional Factur-X / ZUGFeRD metadata written to the PDF/A-3b XMP extension schema.</summary>
        public FacturXMetadata? FacturX { get; set; }

        /// <summary>
        /// Configures PDF/A-3b with <paramref name="xmlPath"/> embedded as <c>factur-x.xml</c> and auto-detected
        /// Factur-X conformance level. Uses the report's prepared timestamp when passed to <c>Report</c>.
        /// </summary>
        public static PdfOptions ForFacturX(string xmlPath) => ForFacturX(default(DateTime), xmlPath, null);

        /// <summary>
        /// Configures PDF/A-3b with <paramref name="xmlPath"/> embedded as <c>factur-x.xml</c> and an explicit
        /// (or null for auto-detected) conformance level. Uses the report's prepared timestamp when passed to <c>Report</c>.
        /// </summary>
        public static PdfOptions ForFacturX(string xmlPath, string? conformanceLevel) => ForFacturX(default(DateTime), xmlPath, conformanceLevel);

        /// <summary>
        /// Configures PDF/A-3b with <paramref name="xmlBytes"/> embedded as <c>factur-x.xml</c> and auto-detected
        /// Factur-X conformance level. Uses the report's prepared timestamp when passed to <c>Report</c>.
        /// </summary>
        public static PdfOptions ForFacturX(byte[] xmlBytes) => ForFacturX(default(DateTime), xmlBytes, null);

        /// <summary>
        /// Configures PDF/A-3b with <paramref name="xmlBytes"/> embedded as <c>factur-x.xml</c> and an explicit
        /// (or null for auto-detected) conformance level. Uses the report's prepared timestamp when passed to <c>Report</c>.
        /// </summary>
        public static PdfOptions ForFacturX(byte[] xmlBytes, string? conformanceLevel) => ForFacturX(default(DateTime), xmlBytes, conformanceLevel);

        /// <summary>
        /// Configures PDF/A-3b with <paramref name="xmlPath"/> embedded as <c>factur-x.xml</c> and auto-detected
        /// Factur-X conformance level, stamped with <paramref name="creationDate"/>.
        /// </summary>
        public static PdfOptions ForFacturX(DateTime creationDate, string xmlPath) => ForFacturX(creationDate, xmlPath, null);

        /// <summary>
        /// Configures PDF/A-3b with <paramref name="xmlPath"/> embedded as <c>factur-x.xml</c> and an explicit
        /// (or null for auto-detected) conformance level, stamped with <paramref name="creationDate"/>.
        /// </summary>
        public static PdfOptions ForFacturX(DateTime creationDate, string xmlPath, string? conformanceLevel)
        {
            if (xmlPath == null) throw new ArgumentNullException(nameof(xmlPath));
            return ForFacturX(creationDate, File.ReadAllBytes(xmlPath), conformanceLevel);
        }

        /// <summary>
        /// Configures PDF/A-3b with <paramref name="xmlBytes"/> embedded as <c>factur-x.xml</c> and auto-detected
        /// Factur-X conformance level, stamped with <paramref name="creationDate"/>.
        /// </summary>
        public static PdfOptions ForFacturX(DateTime creationDate, byte[] xmlBytes) => ForFacturX(creationDate, xmlBytes, null);

        /// <summary>
        /// Configures PDF/A-3b with <paramref name="xmlBytes"/> embedded as <c>factur-x.xml</c> and an explicit
        /// (or null for auto-detected) conformance level, stamped with <paramref name="creationDate"/>.
        /// </summary>
        public static PdfOptions ForFacturX(DateTime creationDate, byte[] xmlBytes, string? conformanceLevel)
        {
            string resolvedLevel = conformanceLevel ?? string.Empty;
            if (conformanceLevel == null && xmlBytes != null && xmlBytes.Length > 0)
            {
                string? detected = FacturXInspector.TryDetectLevel(xmlBytes);
                if (detected != null) resolvedLevel = detected;
            }

            return new PdfOptions(creationDate)
            {
                Conformance = PdfConformance.PdfA3b,
                Attachments = new[]
                {
                    new PdfAttachment(
                        "factur-x.xml",
                        xmlBytes ?? Array.Empty<byte>(),
                        "text/xml",
                        PdfAttachmentRelationship.Alternative,
                        "Factur-X/ZUGFeRD electronic invoice"),
                },
                FacturX = new FacturXMetadata("factur-x.xml", resolvedLevel, "1.0"),
            };
        }

        /// <summary>Returns a shallow copy with <see cref="CreationDate"/> replaced by <paramref name="creationDate"/>.</summary>
        public PdfOptions WithCreationDate(DateTime creationDate)
        {
            return new PdfOptions(creationDate)
            {
                UtcOffset = UtcOffset,
                Title = Title,
                Author = Author,
                Conformance = Conformance,
                Attachments = Attachments == null || Attachments.Length == 0 ? Array.Empty<PdfAttachment>() : (PdfAttachment[])Attachments.Clone(),
                FacturX = FacturX,
            };
        }
    }
}
