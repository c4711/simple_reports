// Frozen copy for WP31 (T-PERF-06), taken from src/SimpleReports.Pdf at 0.4.0. Do not improve or fix it.
using System;
using System.Collections.Generic;
using System.Globalization;
using SimpleReports.Diagnostics;
using SimpleReports.Pdf;

namespace SimpleReports.PdfSharpBaseline
{
    /// <summary>Validates <see cref="PdfOptions"/> upfront before rendering so invalid options fail fast (AD47).</summary>
    internal static class PdfOptionsValidator
    {
        private static readonly TimeSpan MinOffset = TimeSpan.FromHours(-14);
        private static readonly TimeSpan MaxOffset = TimeSpan.FromHours(14);

        public static Diagnostic[] Validate(PdfOptions? options, out string? resolvedFacturXLevel)
        {
            resolvedFacturXLevel = null;
            if (options == null)
                return new[] { new Diagnostic(DiagnosticCodes.ConflictingPdfOptions, DiagnosticSeverity.Error, "PdfOptions must not be null.", SourceLocation.None) };

            var errors = new List<Diagnostic>();

            if (options.UtcOffset.HasValue)
            {
                TimeSpan off = options.UtcOffset.Value;
                if (off < MinOffset || off > MaxOffset || (off.Ticks % TimeSpan.TicksPerMinute) != 0)
                {
                    errors.Add(new Diagnostic(
                        DiagnosticCodes.ConflictingPdfOptions,
                        DiagnosticSeverity.Error,
                        "PdfOptions.UtcOffset (" + off.ToString() + ") must be between -14:00 and +14:00 in whole minutes.",
                        SourceLocation.None));
                }
            }

            PdfAttachment[] attachments = options.Attachments ?? Array.Empty<PdfAttachment>();
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var byExactName = new Dictionary<string, PdfAttachment>(StringComparer.Ordinal);

            for (int i = 0; i < attachments.Length; i++)
            {
                PdfAttachment? att = attachments[i];
                if (att == null)
                {
                    errors.Add(new Diagnostic(
                        DiagnosticCodes.EmptyAttachmentContent,
                        DiagnosticSeverity.Error,
                        "Attachment at index " + i.ToString(CultureInfo.InvariantCulture) + " is null.",
                        SourceLocation.None));
                    continue;
                }

                if (!IsValidFileName(att.FileName))
                {
                    errors.Add(new Diagnostic(
                        DiagnosticCodes.InvalidAttachmentName,
                        DiagnosticSeverity.Error,
                        "Attachment file name '" + att.FileName + "' is empty or contains path separators or control characters.",
                        SourceLocation.None));
                }
                else if (!seenNames.Add(att.FileName))
                {
                    errors.Add(new Diagnostic(
                        DiagnosticCodes.InvalidAttachmentName,
                        DiagnosticSeverity.Error,
                        "Duplicate attachment file name '" + att.FileName + "'.",
                        SourceLocation.None));
                }
                else
                {
                    byExactName[att.FileName] = att;
                }

                if (att.Content == null || att.Content.Length == 0)
                {
                    errors.Add(new Diagnostic(
                        DiagnosticCodes.EmptyAttachmentContent,
                        DiagnosticSeverity.Error,
                        "Attachment '" + att.FileName + "' has no content (null or 0 bytes).",
                        SourceLocation.None));
                }

                if (!IsValidMimeType(att.MimeType))
                {
                    errors.Add(new Diagnostic(
                        DiagnosticCodes.InvalidAttachmentMimeType,
                        DiagnosticSeverity.Error,
                        "Attachment '" + att.FileName + "' has invalid MIME type '" + att.MimeType + "'. Expected a 'type/subtype' token.",
                        SourceLocation.None));
                }
            }

            if (options.FacturX != null)
            {
                if (options.Conformance != PdfConformance.PdfA3b)
                {
                    errors.Add(new Diagnostic(
                        DiagnosticCodes.ConflictingPdfOptions,
                        DiagnosticSeverity.Error,
                        "FacturX metadata requires PdfConformance.PdfA3b (found " + options.Conformance.ToString() + ").",
                        SourceLocation.None));
                }

                if (string.IsNullOrWhiteSpace(options.FacturX.Version))
                {
                    errors.Add(new Diagnostic(
                        DiagnosticCodes.ConflictingPdfOptions,
                        DiagnosticSeverity.Error,
                        "FacturX.Version must not be empty.",
                        SourceLocation.None));
                }

                if (string.IsNullOrEmpty(options.FacturX.FileName) || !byExactName.TryGetValue(options.FacturX.FileName, out PdfAttachment? fxAttachment))
                {
                    errors.Add(new Diagnostic(
                        DiagnosticCodes.ConflictingPdfOptions,
                        DiagnosticSeverity.Error,
                        "FacturX.FileName '" + options.FacturX.FileName + "' is not present in PdfOptions.Attachments.",
                        SourceLocation.None));
                }
                else if (fxAttachment.Content != null && fxAttachment.Content.Length > 0)
                {
                    FacturXInspector.Inspect(fxAttachment.Content, options.FacturX.ConformanceLevel, out string? detectedLevel, out Diagnostic? fxError);
                    if (fxError != null)
                        errors.Add(fxError);
                    else
                        resolvedFacturXLevel = detectedLevel;
                }
            }

            return errors.ToArray();
        }

        private static bool IsValidFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            if (name == "." || name == "..") return false;
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == '/' || c == '\\' || c < 0x20 || c == 0x7F) return false;
            }
            return true;
        }

        private static bool IsValidMimeType(string mime)
        {
            if (string.IsNullOrEmpty(mime)) return false;
            int slash = mime.IndexOf('/');
            if (slash <= 0 || slash >= mime.Length - 1) return false;
            if (mime.IndexOf('/', slash + 1) >= 0) return false;
            return IsToken(mime, 0, slash) && IsToken(mime, slash + 1, mime.Length - slash - 1);
        }

        private static bool IsToken(string s, int start, int length)
        {
            if (length <= 0) return false;
            for (int i = start; i < start + length; i++)
            {
                char c = s[i];
                if (c <= 0x20 || c >= 0x7F) return false;
                if (c == '(' || c == ')' || c == '<' || c == '>' || c == '@' ||
                    c == ',' || c == ';' || c == ':' || c == '\\' || c == '"' ||
                    c == '/' || c == '[' || c == ']' || c == '?' || c == '=')
                    return false;
            }
            return true;
        }
    }
}
