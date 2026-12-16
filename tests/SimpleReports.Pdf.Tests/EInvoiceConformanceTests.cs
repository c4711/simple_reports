using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using SimpleReports.PageModel;
using Xunit;

namespace SimpleReports.Pdf.Tests
{
    /// <summary>
    /// T-EI-01: External veraPDF 3b validation for PDF/A-3b documents (minimal, multi-page, RGBA/RGB PNG + JPEG + BMP,
    /// Factur-X XML, multi-attachment). Runs under <c>Category=EInvoice</c> (dev-only; configured via <c>local/einvoice.json</c>
    /// or <c>SR_VERAPDF</c> / <c>SR_JAVA_HOME</c>, enforceable via <c>build.ps1 -RequireEInvoice</c>).
    /// </summary>
    [Trait("Category", "EInvoice")]
    public sealed class EInvoiceConformanceTests : IDisposable
    {
        private static readonly DateTime FixedNow = new DateTime(2026, 12, 16, 10, 30, 0);
        private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "sr-einvoice-" + Guid.NewGuid().ToString("N"));

        public EInvoiceConformanceTests()
        {
            Directory.CreateDirectory(_tempDir);
        }

        public void Dispose()
        {
            try { Directory.Delete(_tempDir, true); } catch (IOException) { }
        }

        [Fact]
        public void MinimalPdfA3bPassesVeraPdf3b()
        {
            byte[] pdf = PdfA3Tests.Render(PdfA3Tests.MinimalModel(), new PdfOptions(FixedNow)
            {
                Conformance = PdfConformance.PdfA3b,
            });
            AssertPassesVeraPdf3b("minimal.pdf", pdf);
        }

        [Fact]
        public void MultiPageWithAuthorAndUtcOffsetPassesVeraPdf3b()
        {
            byte[] pdf = PdfA3Tests.Render(PdfA3Tests.MinimalModel(pageCount: 3), new PdfOptions(FixedNow)
            {
                Conformance = PdfConformance.PdfA3b,
                Title = "Multi-Page Archive & Invoice",
                Author = "SimpleReports Billing",
                UtcOffset = TimeSpan.FromHours(1),
            });
            AssertPassesVeraPdf3b("multipage.pdf", pdf);
        }

        private const string RgbaPngBase64 = "iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAAXSURBVBhXY7ijodHAgA40NO78RxfDDQDNLQPYcbEGwQAAAABJRU5ErkJggg==";
        private const string RgbPngBase64 = "iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAIAAAAmkwkpAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAAPSURBVBhXY9CouMNAIgAASbgBfSTSRYsAAAAASUVORK5CYII=";
        private const string JpegBase64 = "/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4RDgsLEBYQERMUFRUVDA8XGBYUGBIUFRT/2wBDAQMEBAUEBQkFBQkUDQsNFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBT/wAARCAAEAAQDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwD8rrm5mvbmW4uJXnuJXMkksrFndicliTySTzk0UUU223diStoj/9k=";
        private const string BmpBase64 = "Qk1mAAAAAAAAADYAAAAoAAAABAAAAAQAAAABABgAAAAAAAAAAADEDgAAxA4AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA3HgoAAAAAAAAAAAA";

        [Fact]
        public void ImagesRgbaPngRgbPngJpegAndBmpPassVeraPdf3b()
        {
            string rgbaPath = Path.Combine(_tempDir, "rgba.png");
            string rgbPath = Path.Combine(_tempDir, "rgb.png");
            string jpgPath = Path.Combine(_tempDir, "photo.jpg");
            string bmpPath = Path.Combine(_tempDir, "logo.bmp");

            File.WriteAllBytes(rgbaPath, Convert.FromBase64String(RgbaPngBase64));
            File.WriteAllBytes(rgbPath, Convert.FromBase64String(RgbPngBase64));
            File.WriteAllBytes(jpgPath, Convert.FromBase64String(JpegBase64));
            File.WriteAllBytes(bmpPath, Convert.FromBase64String(BmpBase64));

            string fontPath = Path.Combine(PdfA3Tests.RepositoryRoot, "fonts", "LiberationSans-Regular.ttf");
            var model = new PageModelDocument(
                PageModelDocument.CurrentVersion,
                "ImagesPdfA3b",
                new[] { new FontEntry("f1", "Liberation Sans", false, false, fontPath, 0, "sha256:hash") },
                new[]
                {
                    new ImageEntry("i1", rgbaPath, "sha256:h1", 4, 4),
                    new ImageEntry("i2", rgbPath, "sha256:h2", 4, 4),
                    new ImageEntry("i3", jpgPath, "sha256:h3", 4, 4),
                    new ImageEntry("i4", bmpPath, "sha256:h4", 4, 4),
                },
                new[]
                {
                    new Page(1, 1, 595.28, 841.89, false, new PageItem[]
                    {
                        new TextItem(56, 80, "f1", 12, "#000000", "PDF/A-3b Image Test", 150, false, false, null, "t1"),
                        new ImageItem(56, 120, 64, 64, "i1", "stretch", null, "img1"),
                        new ImageItem(140, 120, 64, 64, "i2", "stretch", null, "img2"),
                        new ImageItem(224, 120, 64, 64, "i3", "stretch", null, "img3"),
                        new ImageItem(308, 120, 64, 64, "i4", "stretch", null, "img4"),
                    }),
                });

            byte[] pdf = PdfA3Tests.Render(model, PdfOptions.ForFacturX(FixedNow, PdfA3Tests.SampleFacturXXml()));
            AssertPassesVeraPdf3b("images.pdf", pdf);
        }

        [Fact]
        public void FacturXAndMultipleAttachmentsPassVeraPdf3b()
        {
            PdfOptions options = PdfOptions.ForFacturX(FixedNow, PdfA3Tests.SampleFacturXXml());
            options.Attachments = new[]
            {
                options.Attachments[0],
                new PdfAttachment("terms.txt", Encoding.UTF8.GetBytes("Payment due in 14 days.\n"), "text/plain", PdfAttachmentRelationship.Supplement, "Terms and conditions"),
                new PdfAttachment("data.csv", Encoding.UTF8.GetBytes("Pos;Amount\n1;100.00\n"), "text/csv", PdfAttachmentRelationship.Data, "Line items CSV"),
            };

            byte[] pdf = PdfA3Tests.Render(PdfA3Tests.MinimalModel(), options);
            AssertPassesVeraPdf3b("multi_attach.pdf", pdf);
        }

        private void AssertPassesVeraPdf3b(string fileName, byte[] pdf)
        {
            (string veraPdf, string? javaHome) = ResolveVeraPdf();
            string path = Path.Combine(_tempDir, fileName);
            File.WriteAllBytes(path, pdf);

            var psi = new ProcessStartInfo
            {
                FileName = veraPdf,
                Arguments = "-f 3b --format text -v \"" + path + "\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            if (!string.IsNullOrEmpty(javaHome))
            {
                psi.Environment["JAVA_HOME"] = javaHome!;
                string currentPath = psi.Environment.TryGetValue("PATH", out string? p) && p != null ? p : (Environment.GetEnvironmentVariable("PATH") ?? string.Empty);
                psi.Environment["PATH"] = Path.Combine(javaHome!, "bin") + ";" + currentPath;
            }

            using (Process proc = Process.Start(psi)!)
            {
                string stdout = proc.StandardOutput.ReadToEnd();
                string stderr = proc.StandardError.ReadToEnd();
                Assert.True(proc.WaitForExit(60000), "veraPDF timed out on " + fileName);
                Assert.True(proc.ExitCode == 0, "veraPDF 3b failed for " + fileName + " (exit " + proc.ExitCode + "):\n" + stdout + "\n" + stderr);
                Assert.Contains("PASS", stdout);
            }
        }

        private static (string VeraPdf, string? JavaHome) ResolveVeraPdf()
        {
            string? veraPdf = Environment.GetEnvironmentVariable("SR_VERAPDF");
            string? javaHome = Environment.GetEnvironmentVariable("SR_JAVA_HOME");

            string configPath = Path.Combine(PdfA3Tests.RepositoryRoot, "local", "einvoice.json");
            if (File.Exists(configPath))
            {
                string json = File.ReadAllText(configPath, Encoding.UTF8);
                if (string.IsNullOrEmpty(veraPdf)) veraPdf = ReadJsonString(json, "veraPdf");
                if (string.IsNullOrEmpty(javaHome)) javaHome = ReadJsonString(json, "javaHome");
            }

            Assert.True(!string.IsNullOrEmpty(veraPdf) && File.Exists(veraPdf),
                "veraPDF executable not configured or not found. Configure local/einvoice.json or set SR_VERAPDF (test plan §11.2).");
            return (veraPdf!, javaHome);
        }

        private static string? ReadJsonString(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? Regex.Unescape(m.Groups[1].Value) : null;
        }
    }
}
