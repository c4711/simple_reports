using System.Globalization;
using System.Reflection;
using System.Runtime.Versioning;
using Xunit;

namespace SimpleReports.Core.Tests
{
    /// <summary>Checks that the build wires up the target frameworks and runtime options as intended.</summary>
    public sealed class BuildSetupTests
    {
        [Fact]
        public void TestsRunAgainstTheIntendedCoreBuild()
        {
            Assembly core = Assembly.Load(new AssemblyName("SimpleReports.Core"));
            string? framework = core.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName;
#if NETFRAMEWORK
            Assert.Equal(".NETStandard,Version=v2.0", framework);
#else
            Assert.Equal(".NETCoreApp,Version=v10.0", framework);
#endif
        }

        [Fact]
        public void CultureDataComesFromNls()
        {
            // AD18. NLS sorts sharp s equal to "ss" and "a-b" after "ab"; ICU does neither.
            CompareInfo german = CultureInfo.GetCultureInfo("de-DE").CompareInfo;
            Assert.Equal(0, german.Compare("ß", "ss"));
            Assert.True(german.Compare("a-b", "ab") > 0);
        }
    }
}
