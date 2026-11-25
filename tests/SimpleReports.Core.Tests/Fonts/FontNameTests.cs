using System.IO;
using SimpleReports.Fonts;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Core.Tests.Fonts
{
    /// <summary>The full-name rewrite the PDF writer uses for two fonts with the same full name in one process (AD15, T-PDF-04).</summary>
    public sealed class FontNameTests
    {
        [Fact]
        public void TheFullNameChangesAndNothingElse()
        {
            byte[] original = File.ReadAllBytes(Path.Combine(TestPaths.Fonts, "LiberationSerif-Bold.ttf"));
            Assert.Equal("Liberation Serif Bold", FontFiles.FullName(original));

            byte[] renamed = FontFiles.WithFullName(original, "Liberation Serif Bold 1a2b3c4d");
            Assert.Equal("Liberation Serif Bold 1a2b3c4d", FontFiles.FullName(renamed));

            TrueTypeFont before = TrueTypeFont.Load(original);
            TrueTypeFont after = TrueTypeFont.Load(renamed);
            Assert.Equal(before.Names.Family, after.Names.Family);
            Assert.Equal(before.Names.Bold, after.Names.Bold);
            Assert.Equal(before.Measure("Wolkenkratzer 123", 11), after.Measure("Wolkenkratzer 123", 11));
            Assert.Equal(before.LineMetrics(11), after.LineMetrics(11));
        }
    }
}
