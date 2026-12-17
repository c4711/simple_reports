using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Core.Tests.PageModels
{
    /// <summary>
    /// The Page Model JSON reader (WP9, Appendix A): every golden file reads back to the same text, its files resolve by
    /// name and hash, and broken documents give SR5010, SR5011 or SR5012 naming the place.
    /// </summary>
    public sealed class PageModelReaderTests
    {
        private static string Golden => Path.Combine(TestPaths.Root, "tests", "layout", "golden");

        public static IEnumerable<object[]> GoldenFiles() =>
            Directory.GetFiles(Golden, "*.pagemodel.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => new object[] { Path.GetFileName(f) });

        private static string Text(string name) => File.ReadAllText(Path.Combine(Golden, name)).Replace("\r\n", "\n");

        [Theory]
        [MemberData(nameof(GoldenFiles))]
        public void GoldenFilesReadBackToTheSameText(string name)
        {
            string json = Text(name);
            Assert.Equal(json, PageModelJsonWriter.Write(PageModelJsonReader.Read(json)));
        }

        [Theory]
        [MemberData(nameof(GoldenFiles))]
        public void GoldenFilesResolveTheirFontsAndImages(string name)
        {
            PageModelDocument model = PageModelJsonReader.ReadFile(Path.Combine(Golden, name), new[] { TestPaths.Fonts });
            Assert.NotEmpty(model.Fonts);
            Assert.All(model.Fonts, f => Assert.True(File.Exists(f.Path), f.Path));
            Assert.All(model.Images, m => Assert.Equal(Path.Combine(Golden, Path.GetFileName(m.Path)), m.Path));
            Assert.Equal(Text(name), PageModelJsonWriter.Write(model));
        }

        private const string Font = "{ \"id\": \"f1\", \"family\": \"Liberation Sans\", \"bold\": false, \"italic\": false, \"file\": \"LiberationSans-Regular.ttf\", \"hash\": \"sha256:76d04c18ea243f426b7de1f3ad208e927008f961dc5945e5aad352d0dfde8ee8\" }";

        private static string Doc(string version, string item, string font = Font) =>
            "{ \"pageModelVersion\": \"" + version + "\", \"report\": \"r\", \"fonts\": [" + font + "], \"pages\": [ { \"number\": 1, \"logicalNumber\": 1, "
            + "\"width\": 595.28, \"height\": 841.89, \"orientation\": \"portrait\", \"items\": [" + item + "] } ] }";

        private const string GoodText = "{ \"kind\": \"text\", \"x\": 10, \"baseline\": 20.5, \"font\": \"f1\", \"size\": 10, \"color\": \"#000000\", \"text\": \"Hi\", \"width\": 9.45 }";

        private static Diagnostic Fails(string json, IEnumerable<string>? folders = null)
        {
            var ex = Assert.Throws<ReportException>(() => PageModelJsonReader.Read(json, folders));
            return Assert.Single(ex.Diagnostics);
        }

        [Fact]
        public void AMinimalDocumentReads()
        {
            PageModelDocument model = PageModelJsonReader.Read(Doc("1.2", GoodText));
            Assert.Equal("1.2", model.Version);
            var text = Assert.IsType<TextItem>(Assert.Single(Assert.Single(model.Pages).Items));
            Assert.Equal(20.5, text.Baseline);
            Assert.Equal("LiberationSans-Regular.ttf", model.Fonts[0].Path);
        }

        [Fact]
        public void AnotherMajorVersionIsSR5010()
        {
            Diagnostic d = Fails(Doc("2.0", GoodText));
            Assert.Equal("SR5010", d.Code);
            Assert.Contains("2.0", d.Message);
        }

        [Theory]
        [InlineData("1.2", "{ \"kind\": \"text\", \"x\": 10, \"baseline\": 20, \"font\": \"f1\", \"size\": 10, \"color\": \"#000000\", \"text\": \"Hi\", \"width\": 9, \"glow\": 1 }", "pages[0].items[0]: unknown property 'glow'")]
        [InlineData("1.0", "{ \"kind\": \"circle\", \"x\": 10 }", "pages[0].items[0]: unknown kind 'circle'")]
        [InlineData("1.2", "{ \"kind\": \"text\", \"x\": \"10\", \"baseline\": 20, \"font\": \"f1\", \"size\": 10, \"color\": \"#000000\", \"text\": \"Hi\", \"width\": 9 }", "pages[0].items[0].x must be a number")]
        [InlineData("1.2", "{ \"kind\": \"text\", \"x\": 10, \"baseline\": 20, \"font\": \"f9\", \"size\": 10, \"color\": \"#000000\", \"text\": \"Hi\", \"width\": 9 }", "pages[0].items[0].font 'f9' is not in fonts")]
        [InlineData("1.2", "{ \"kind\": \"text\", \"x\": 10, \"baseline\": 20, \"font\": \"f1\", \"size\": 10, \"color\": \"black\", \"text\": \"Hi\", \"width\": 9 }", "pages[0].items[0].color must be a color")]
        [InlineData("1.2", "{ \"kind\": \"text\", \"x\": 10, \"baseline\": 20, \"font\": \"f1\", \"size\": 10, \"color\": \"#000000\", \"text\": \"Hi\" }", "pages[0].items[0]: missing property 'width'")]
        [InlineData("1.2", "{ \"kind\": \"text\", \"x\": 10, \"baseline\": 20, \"font\": \"f1\", \"size\": 10, \"color\": \"#000000\", \"text\": \"Hi\", \"width\": 9, \"rotation\": 90 }", "rotated text is not supported")]
        [InlineData("1.2", "{ \"kind\": \"line\", \"x1\": 0, \"y1\": 0, \"x2\": 9, \"y2\": 0, \"width\": 1, \"color\": \"#000000\", \"style\": \"wavy\" }", "pages[0].items[0].style must be solid, dash or dot")]
        [InlineData("1.2", "{ \"kind\": \"rect\", \"x\": 0, \"y\": 0, \"w\": 9, \"h\": 9, \"strokeWidth\": 1 }", "strokeWidth and strokeStyle need a stroke")]
        [InlineData("1.2", "{ \"kind\": \"image\", \"x\": 0, \"y\": 0, \"w\": 9, \"h\": 9, \"image\": \"i1\", \"fit\": \"none\" }", "pages[0].items[0].image 'i1' is not in images")]
        [InlineData("1.2", "{ \"kind\": \"text\", \"x\": 10, \"baseline\": 20, \"font\": \"f1\", \"size\": 10, \"color\": \"#000000\", \"text\": \"Hi\", \"width\": 9, \"clip\": [1, 2, 3] }", "pages[0].items[0].clip must be [x, y, w, h]")]
        public void StructuralErrorsAreSR5011WithThePlace(string version, string item, string expected)
        {
            Diagnostic d = Fails(Doc(version, item));
            Assert.Equal("SR5011", d.Code);
            Assert.Contains(expected, d.Message);
        }

        [Fact]
        public void ALaterMinorVersionSkipsWhatThisReaderDoesNotKnow()
        {
            // Appendix A.4: new optional fields and new primitives are minor changes that readers may ignore.
            string items = "{ \"kind\": \"circle\", \"r\": 3 }, { \"kind\": \"text\", \"x\": 10, \"baseline\": 20, \"font\": \"f1\", \"size\": 10, \"color\": \"#000000\", \"text\": \"Hi\", \"width\": 9, \"glow\": 1 }";
            PageModelDocument model = PageModelJsonReader.Read(Doc("1.9", items));
            Assert.Equal("1.9", model.Version);
            Assert.IsType<TextItem>(Assert.Single(model.Pages[0].Items));
        }

        [Theory]
        [InlineData("{ \"pageModelVersion\": \"1.2\", ")]
        [InlineData("{ \"pageModelVersion\": \"1.2\", \"pageModelVersion\": \"1.2\" }")]
        [InlineData("[]")]
        [InlineData("{ \"report\": \"r\" }")]
        [InlineData("{ \"pageModelVersion\": \"one\" }")]
        public void BrokenDocumentsAreSR5011(string json)
        {
            Assert.Equal("SR5011", Fails(json).Code);
        }

        [Theory]
        [InlineData("../LiberationSans-Regular.ttf")]
        [InlineData("C:\\\\Windows\\\\Fonts\\\\arial.ttf")]
        public void FileNamesMustBeBare(string file)
        {
            string font = Font.Replace("LiberationSans-Regular.ttf", file);
            Diagnostic d = Fails(Doc("1.2", GoodText, font));
            Assert.Equal("SR5011", d.Code);
            Assert.Contains("must be a bare file name", d.Message);
        }

        [Fact]
        public void FontsResolveInTheFoldersInOrder()
        {
            string empty = Path.Combine(Path.GetTempPath(), "sr-pm-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(empty);
            try
            {
                PageModelDocument model = PageModelJsonReader.Read(Doc("1.2", GoodText), new[] { empty, TestPaths.Fonts });
                Assert.Equal(Path.Combine(TestPaths.Fonts, "LiberationSans-Regular.ttf"), model.Fonts[0].Path);
            }
            finally
            {
                Directory.Delete(empty, true);
            }
        }

        [Fact]
        public void AMissingFileIsSR5012()
        {
            string font = Font.Replace("LiberationSans-Regular.ttf", "NoSuchFont.ttf");
            Diagnostic d = Fails(Doc("1.2", GoodText, font), new[] { TestPaths.Fonts });
            Assert.Equal("SR5012", d.Code);
            Assert.Contains("'NoSuchFont.ttf' is not in " + TestPaths.Fonts, d.Message);
        }

        [Fact]
        public void AFileWithAnotherHashIsSR5012()
        {
            // Another version of the font under the same name: the Page Model's positions belong to the first one.
            string folder = Path.Combine(Path.GetTempPath(), "sr-pm-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                byte[] data = File.ReadAllBytes(Path.Combine(TestPaths.Fonts, "LiberationSans-Regular.ttf"));
                Array.Resize(ref data, data.Length + 4);
                File.WriteAllBytes(Path.Combine(folder, "LiberationSans-Regular.ttf"), data);
                Diagnostic d = Fails(Doc("1.2", GoodText), new[] { folder });
                Assert.Equal("SR5012", d.Code);
                Assert.Contains("differs from the one the Page Model was made with", d.Message);

                // The right file in a later folder wins over the changed one.
                PageModelDocument model = PageModelJsonReader.Read(Doc("1.2", GoodText), new[] { folder, TestPaths.Fonts });
                Assert.StartsWith(TestPaths.Fonts, model.Fonts[0].Path);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ReadFileNamesTheFileInDiagnostics()
        {
            string path = Path.Combine(Path.GetTempPath(), "sr-pm-" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(path, Doc("1.2", "{ \"kind\": \"blob\" }"), new UTF8Encoding(false));
            try
            {
                var ex = Assert.Throws<ReportException>(() => PageModelJsonReader.ReadFile(path, new[] { TestPaths.Fonts }));
                Assert.Equal(path, ex.Diagnostics[0].Location.File);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void UnpairedUtf16SurrogateInJsonReturnsSR5011InsteadOfThrowingInvalidOperation()
        {
            var ex = Assert.Throws<ReportException>(() => PageModelJsonReader.Read("{\"version\":\"1.2\",\"report\":\"\\uD800\"}"));
            Assert.Equal(DiagnosticCodes.InvalidPageModel, ex.Diagnostics[0].Code);
        }
    }
}
