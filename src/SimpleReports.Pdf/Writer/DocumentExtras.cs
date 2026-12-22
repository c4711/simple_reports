using System;
using System.Collections.Generic;
using System.Globalization;

namespace SimpleReports.Pdf.Writer
{
    /// <summary>
    /// What a file has beside its pages (PW-F03, AD47): attached files, and for PDF/A-3b the colour profile and the XMP
    /// metadata. The catalog entries are collected while the objects are written.
    /// </summary>
    internal sealed class DocumentExtras
    {
        private readonly PdfOptions _options;
        private readonly string? _facturXLevel;
        private readonly PdfAttachment[] _attachments;
        private readonly PdfBuffer _catalog = new PdfBuffer(512);
        private int _metadata;

        public DocumentExtras(PdfOptions options, string? facturXLevel)
        {
            _options = options;
            _facturXLevel = facturXLevel;
            _attachments = options.Attachments ?? Array.Empty<PdfAttachment>();
            IsPdfA = options.Conformance == PdfConformance.PdfA3b;
            Date = IsPdfA ? PdfA3Writer.FormatPdfDate(options.CreationDate, options.UtcOffset)
                : "D:" + options.CreationDate.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        }

        public bool IsPdfA { get; }

        /// <summary>The creation date as PDF writes it.</summary>
        public string Date { get; }

        /// <summary>Entries of the document catalog; complete after <see cref="Write"/>.</summary>
        public PdfBuffer Catalog => _catalog;

        public void Write(PdfFileWriter file, ContentHash hash)
        {
            // A plain file keeps the ID it had without this part.
            if (!IsPdfA && _attachments.Length == 0) return;
            hash.Add(IsPdfA ? "PDF/A-3b" : "");
            hash.Add(_options.UtcOffset.HasValue ? _options.UtcOffset.Value.Ticks.ToString(CultureInfo.InvariantCulture) : "Z");
            hash.Add(_attachments.Length.ToString(CultureInfo.InvariantCulture));
            if (IsPdfA) OutputIntent(file);
            if (_attachments.Length > 0) Attachments(file, hash);
            if (_options.FacturX != null)
            {
                hash.Add(_options.FacturX.FileName);
                hash.Add(_facturXLevel ?? _options.FacturX.ConformanceLevel);
                hash.Add(_options.FacturX.Version);
            }
            if (!IsPdfA) return;
            _metadata = file.NewObject();
            _catalog.Text("/Metadata ").Reference(_metadata);
        }

        /// <summary>The metadata holds the document's ID, so it comes after everything the ID covers.</summary>
        public void WriteMetadata(PdfFileWriter file, string title, byte[] contentHash)
        {
            if (_metadata == 0) return;
            byte[] xmp = PdfA3Writer.BuildXmp(_options, title, PageModelPdfWriter.Producer, contentHash, _facturXLevel);
            file.Stream(_metadata, new PdfBuffer(64).Text("/Type/Metadata/Subtype/XML"), xmp);
        }

        private void OutputIntent(PdfFileWriter file)
        {
            int profile = file.NewObject();
            file.Stream(profile, new PdfBuffer(16).Text("/N 3"), PdfA3Writer.SrgbProfile);
            _catalog.Text("/OutputIntents[<</Type/OutputIntent/S/GTS_PDFA1/OutputConditionIdentifier(sRGB)/Info(sRGB)/DestOutputProfile ").Reference(profile).Text(">>]");
        }

        /// <summary>Attached files are stored as they are, so writing them costs no time and any tool can read them.</summary>
        private void Attachments(PdfFileWriter file, ContentHash hash)
        {
            var specifications = new int[_attachments.Length];
            for (int i = 0; i < _attachments.Length; i++)
            {
                PdfAttachment a = _attachments[i];
                string relationship = PdfA3Writer.RelationshipName(a.Relationship);
                hash.Add(a.FileName);
                hash.Add(a.MimeType);
                hash.Add(relationship);
                hash.Add(a.Description);
                hash.Add(a.Content, a.Content.Length);

                int content = file.NewObject();
                file.Stream(content, new PdfBuffer(256).Text("/Type/EmbeddedFile/Subtype").Name(a.MimeType)
                    .Text("/Params<</Size ").Integer(a.Content.Length).Text("/ModDate").TextString(Date).Text(">>"), a.Content);

                specifications[i] = file.NewObject();
                PdfBuffer b = file.Begin(specifications[i]).Text("<</Type/Filespec/F").TextString(a.FileName).Text("/UF").TextString(a.FileName);
                if (a.Description.Length > 0) b.Text("/Desc").TextString(a.Description);
                b.Text("/EF<</F ").Reference(content).Text("/UF ").Reference(content).Text(">>/AFRelationship/").Text(relationship).Text(">>");
                file.End();
            }

            _catalog.Text("/AF[");
            foreach (int id in specifications) _catalog.Reference(id).Text(" ");
            _catalog.Text("]/Names<</EmbeddedFiles<</Names[");
            foreach (int i in InNameOrder()) _catalog.TextString(_attachments[i].FileName).Reference(specifications[i]).Text(" ");
            _catalog.Text("]>>>>");
        }

        /// <summary>
        /// The order of the names' bytes in the file, by which readers search: names in UTF-16 (from the byte FE on) come
        /// after those in ASCII.
        /// </summary>
        private List<int> InNameOrder()
        {
            var order = new List<int>(_attachments.Length);
            for (int i = 0; i < _attachments.Length; i++) order.Add(i);
            order.Sort((x, y) =>
            {
                string a = _attachments[x].FileName, b = _attachments[y].FileName;
                bool asciiA = PdfBuffer.IsAscii(a);
                return asciiA != PdfBuffer.IsAscii(b) ? (asciiA ? -1 : 1) : string.CompareOrdinal(a, b);
            });
            return order;
        }
    }
}
