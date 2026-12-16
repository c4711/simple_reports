using System;
using SimpleReports.Diagnostics;
using SimpleReports.Pdf;

namespace SimpleReports.ZugFerd
{
    /// <summary>Non-throwing result of <see cref="ZugFerdWriter.TryWriteXml(ZugFerdInvoice)"/> (EI-Q13).</summary>
    public sealed class ZugFerdXmlResult
    {
        internal ZugFerdXmlResult(bool succeeded, byte[] xmlBytes, Diagnostic[] diagnostics)
        {
            Succeeded = succeeded;
            XmlBytes = xmlBytes ?? Array.Empty<byte>();
            Diagnostics = diagnostics ?? Array.Empty<Diagnostic>();
        }

        /// <summary>True when validation succeeded and <see cref="XmlBytes"/> contains valid CII XML.</summary>
        public bool Succeeded { get; }

        /// <summary>Generated UTF-8 (no BOM) CII XML bytes, or an empty array when <see cref="Succeeded"/> is false.</summary>
        public byte[] XmlBytes { get; }

        /// <summary>Diagnostics emitted during validation/serialization (empty on success).</summary>
        public Diagnostic[] Diagnostics { get; }
    }

    /// <summary>Non-throwing result of <see cref="ZugFerdWriter.TryToPdfOptions(ZugFerdInvoice)"/> (EI-Q13).</summary>
    public sealed class ZugFerdPdfOptionsResult
    {
        internal ZugFerdPdfOptionsResult(bool succeeded, PdfOptions? pdfOptions, Diagnostic[] diagnostics)
        {
            Succeeded = succeeded;
            PdfOptions = pdfOptions;
            Diagnostics = diagnostics ?? Array.Empty<Diagnostic>();
        }

        /// <summary>True when validation succeeded and <see cref="PdfOptions"/> is ready for <c>Report.RenderPdf</c>.</summary>
        public bool Succeeded { get; }

        /// <summary>Configured PDF/A-3b <see cref="Pdf.PdfOptions"/> with embedded <c>factur-x.xml</c>, or null on failure.</summary>
        public PdfOptions? PdfOptions { get; }

        /// <summary>Diagnostics emitted during validation/serialization (empty on success).</summary>
        public Diagnostic[] Diagnostics { get; }
    }
}
