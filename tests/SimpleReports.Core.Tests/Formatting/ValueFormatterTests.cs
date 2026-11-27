using System.Globalization;
using SimpleReports.Data;
using SimpleReports.Formatting;
using Xunit;

namespace SimpleReports.Core.Tests.Formatting
{
    /// <summary>The display formats of Field elements (spec §3.6), as the XSD documents them.</summary>
    public sealed class ValueFormatterTests
    {
        [Theory]
        [InlineData(true, "Yes;No", "Yes")]
        [InlineData(false, "Yes;No", "No")]
        [InlineData(true, "1;0", "1")]
        [InlineData(false, "X;", "")]
        [InlineData(true, "Ja", "Wahr")]
        [InlineData(false, "", "Falsch")]
        public void BooleanFormatIsTheTextForTrueAndForFalse(bool value, string format, string expected)
        {
            var formatter = new ValueFormatter(CultureInfo.GetCultureInfo("de-DE"));
            Assert.Equal(expected, formatter.Format(Value.FromBoolean(value), format));
        }

        [Fact]
        public void WithoutAFormatABooleanShowsTheCultureWords()
        {
            Assert.Equal("True", new ValueFormatter(CultureInfo.GetCultureInfo("en-US")).Format(Value.FromBoolean(true), null));
            Assert.Equal("Falsch", new ValueFormatter(CultureInfo.GetCultureInfo("de-DE")).Format(Value.FromBoolean(false), null));
        }
    }
}
