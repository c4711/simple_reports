using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace SimpleReports.Architecture.Tests
{
    /// <summary>
    /// The structure rules of architecture §2, §3 and §12, checked on the built assemblies and on the
    /// Core sources. A failing test means the code moved away from the architecture: fix the code, or
    /// change the architecture document and this test together.
    /// </summary>
    public sealed class ArchitectureTests
    {
        private static readonly Assembly Core = typeof(SimpleReports.Processing.ReportProcessor).Assembly;
        private static readonly Assembly Pdf = typeof(SimpleReports.Pdf.PdfRenderer).Assembly;
        private static readonly Assembly DataSql = Assembly.Load(new AssemblyName("SimpleReports.Data.Sql"));
        private static readonly Assembly DataSqlServer = typeof(SimpleReports.Data.SqlServer.ReportConnection).Assembly;
        private static readonly Assembly DataInMemory = typeof(SimpleReports.Data.InMemory.CsvDataProvider).Assembly;
        private static readonly Assembly WinForms = typeof(SimpleReports.WinForms.PageModelPrinter).Assembly;
        private static readonly Assembly ZugFerd = typeof(SimpleReports.ZugFerd.ZugFerdInvoice).Assembly;
        private static readonly Assembly Facade = typeof(SimpleReports.ReportEngine).Assembly;

        private static readonly Assembly[] Product = { Core, Pdf, DataSql, DataSqlServer, DataInMemory, WinForms, ZugFerd, Facade };

        /// <summary>Architecture §2: allowed references to our own assemblies and to third-party packages.</summary>
        public static IEnumerable<object[]> AssemblyRules() => new[]
        {
            new object[] { "SimpleReports.Core", new string[0] },
            new object[] { "SimpleReports.Pdf", new[] { "SimpleReports.Core", "PdfSharp*" } },
            new object[] { "SimpleReports.Data.Sql", new[] { "SimpleReports.Core" } },
            new object[] { "SimpleReports.Data.SqlServer", new[] { "SimpleReports.Core", "SimpleReports.Data.Sql", "Microsoft.Data.SqlClient" } },
            new object[] { "SimpleReports.Data.InMemory", new[] { "SimpleReports.Core" } },   // AD44
            new object[] { "SimpleReports.WinForms", new[] { "SimpleReports.Core", "SimpleReports.Pdf" } },
            new object[] { "SimpleReports.ZugFerd", new[] { "SimpleReports.Core", "SimpleReports.Pdf" } },
            new object[] { "SimpleReports", new[] { "SimpleReports.Core", "SimpleReports.Pdf", "SimpleReports.Data.Sql", "SimpleReports.Data.SqlServer", "SimpleReports.WinForms" } },
        };

        [Theory]
        [MemberData(nameof(AssemblyRules))]
        public void AssemblyReferencesFollowTheDependencyGraph(string assembly, string[] allowed)
        {
            Assembly subject = Product.Single(a => a.GetName().Name == assembly);
            var violations = new List<string>();
            foreach (AssemblyName reference in subject.GetReferencedAssemblies())
            {
                string name = reference.Name!;
                if (IsPlatform(name)) continue;
                bool ok = allowed.Any(a => a.EndsWith("*", StringComparison.Ordinal)
                    ? name.StartsWith(a.TrimEnd('*'), StringComparison.Ordinal)
                    : name == a);
                if (!ok) violations.Add(name);
            }
            Assert.True(violations.Count == 0, assembly + " must not reference: " + string.Join(", ", violations));
        }

        private static bool IsPlatform(string name) =>
            name == "mscorlib" || name == "netstandard" || name == "System" || name.StartsWith("System.", StringComparison.Ordinal)
            || name.StartsWith("Microsoft.Win32.", StringComparison.Ordinal) || name == "Microsoft.CSharp";

        /// <summary>Architecture §3: which Core modules a module may use (Diagnostics is open to all).</summary>
        private static readonly IReadOnlyDictionary<string, string[]> ModuleRules = new Dictionary<string, string[]>
        {
            ["Diagnostics"] = new string[0],
            ["Data"] = new string[0],
            ["Formatting"] = new[] { "Data" },
            ["Expressions"] = new[] { "Data", "Formatting" },
            ["Definition"] = new[] { "Data", "Expressions" },
            ["Fonts"] = new string[0],
            ["PageModel"] = new[] { "Data" },   // the JSON reader of AD5 (WP9)
            ["Engine"] = new[] { "Definition", "Expressions", "Data", "Formatting" },
            ["Layout"] = new[] { "Engine", "Definition", "Expressions", "Data", "Formatting", "Fonts", "PageModel" },
            ["Processing"] = new[] { "Definition", "Expressions", "Data", "Formatting", "Engine", "Layout", "Fonts", "PageModel" },
        };

        [Fact]
        public void CoreModulesFollowTheModuleGraph()
        {
            string coreDir = Path.Combine(RepositoryRoot, "src", "SimpleReports.Core");
            var reference = new Regex(@"\bSimpleReports\.(?<module>[A-Z][A-Za-z]*)\b");
            var violations = new List<string>();
            var modules = new HashSet<string>();
            foreach (string file in Directory.EnumerateFiles(coreDir, "*.cs", SearchOption.AllDirectories))
            {
                string relative = file.Substring(coreDir.Length + 1);
                string module = relative.Split(Path.DirectorySeparatorChar)[0];
                if (module == "bin" || module == "obj" || module == "Properties") continue;
                modules.Add(module);
                Assert.True(ModuleRules.ContainsKey(module), "Core folder '" + module + "' is not a module of architecture §3.");
                string text = StripComments(File.ReadAllText(file));
                foreach (Match m in reference.Matches(text))
                {
                    string used = m.Groups["module"].Value;
                    if (used == module || used == "Diagnostics" || !ModuleRules.ContainsKey(used)) continue;
                    if (Array.IndexOf(ModuleRules[module], used) < 0) violations.Add(relative + ": " + module + " -> " + used);
                }
            }
            Assert.Contains("Definition", modules);
            Assert.True(violations.Count == 0, string.Join("\n", violations.Distinct()));
        }

        private static string StripComments(string source) =>
            Regex.Replace(source, @"//[^\n]*|/\*.*?\*/", "", RegexOptions.Singleline);

        /// <summary>
        /// Allowed process-wide state (architecture §12): PDFsharp's font resolver registry (AD15), which the new writer's
        /// cache of parsed fonts replaces with WP31.10 (AD49), and the font files
        /// loaded into the process for printing (AD16 G2).
        /// </summary>
        private static readonly HashSet<string> AllowedStatics = new HashSet<string>
        {
            "SimpleReports.WinForms.GdiFonts.Registered",
            "SimpleReports.Pdf.ContentFontResolver.Fonts",
            "SimpleReports.Pdf.ContentFontResolver.KeyByPath",
            "SimpleReports.Pdf.ContentFontResolver.KeyByFullName",
            "SimpleReports.Pdf.Writer.FontCache.Fonts",
        };

        [Fact]
        public void NoStaticMutableState()
        {
            // Q28, T-API-03: only readonly or const statics, and no static mutable collections.
            var violations = new List<string>();
            foreach (Assembly assembly in Product)
            {
                foreach (Type type in assembly.GetTypes())
                {
                    if (type.IsDefined(typeof(CompilerGeneratedAttribute), false) || type.Name.Contains("<")) continue;
                    foreach (FieldInfo field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (field.IsLiteral || field.IsDefined(typeof(CompilerGeneratedAttribute), false) || field.Name.Contains("<")) continue;
                        string id = type.FullName + "." + field.Name;
                        if (AllowedStatics.Contains(id)) continue;
                        if (!field.IsInitOnly) violations.Add(id + " is not readonly");
                        else if (IsMutableCollection(field.FieldType)) violations.Add(id + " is a mutable collection");
                    }
                }
            }
            Assert.True(violations.Count == 0, string.Join("\n", violations));
        }

        private static bool IsMutableCollection(Type type)
        {
            if (!type.IsGenericType) return false;
            string name = type.GetGenericTypeDefinition().FullName!;
            return name.StartsWith("System.Collections.Generic.Dictionary", StringComparison.Ordinal)
                || name.StartsWith("System.Collections.Generic.List", StringComparison.Ordinal)
                || name.StartsWith("System.Collections.Generic.HashSet", StringComparison.Ordinal)
                || name.StartsWith("System.Collections.Generic.Queue", StringComparison.Ordinal)
                || name.StartsWith("System.Collections.Generic.Stack", StringComparison.Ordinal)
                || name.StartsWith("System.Collections.Concurrent.", StringComparison.Ordinal);
        }

        [Fact]
        public void BannedApiListIsWiredToTheLibraries()
        {
            // Architecture §12: the analyzer itself fails the build; this test guards the wiring and the key entries.
            string targets = File.ReadAllText(Path.Combine(RepositoryRoot, "Directory.Build.targets"));
            foreach (string project in new[] { "SimpleReports.Core", "SimpleReports.Pdf", "SimpleReports.Data.Sql", "SimpleReports.Data.SqlServer", "SimpleReports.Data.InMemory", "SimpleReports.WinForms", "SimpleReports.ZugFerd" })
                Assert.Contains("'$(MSBuildProjectName)' == '" + project + "'", targets);
            Assert.Contains("BannedSymbols.txt", targets);

            string banned = File.ReadAllText(Path.Combine(RepositoryRoot, "src", "BannedSymbols.txt"));
            foreach (string entry in new[]
            {
                "P:System.DateTime.Now;", "P:System.Globalization.CultureInfo.CurrentCulture;", "M:System.Double.ToString;",
                "M:System.Double.ToString(System.IFormatProvider);", "M:System.Char.GetUnicodeCategory(System.Char);", "T:System.Random;",
                "M:System.Guid.NewGuid;", "P:System.TimeZoneInfo.Local;", "M:System.DateTime.ToLocalTime;", "M:System.Single.ToString;", "M:System.Char.IsLetter(System.Char);",
            })
                Assert.Contains(entry, banned);
        }

        [Fact]
        public void ProductAssembliesArePureManagedAnyCpu()
        {
            // T-HOST-02 (part; the package scan runs in build.ps1 -Pack): every target framework's build of the seven
            // packable libraries is IL only and not 32-bit-required, so it loads in x86 and x64 hosts (H9).
            var checkedFiles = new List<string>();
            foreach (string name in new[] { "SimpleReports.Core", "SimpleReports.Pdf", "SimpleReports.Data.Sql", "SimpleReports.Data.SqlServer", "SimpleReports.Data.InMemory", "SimpleReports.WinForms", "SimpleReports.ZugFerd", "SimpleReports" })
            {
                string bin = Path.Combine(RepositoryRoot, "src", name, "bin");
                foreach (string file in Directory.EnumerateFiles(bin, name + ".dll", SearchOption.AllDirectories))
                {
                    using (var stream = File.OpenRead(file))
                    using (var pe = new System.Reflection.PortableExecutable.PEReader(stream))
                    {
                        var cor = pe.PEHeaders.CorHeader;
                        Assert.True(cor != null, file + " is not a managed assembly");
                        Assert.True((cor!.Flags & System.Reflection.PortableExecutable.CorFlags.ILOnly) != 0, file + " is not IL only");
                        Assert.True((cor.Flags & (System.Reflection.PortableExecutable.CorFlags.Requires32Bit | System.Reflection.PortableExecutable.CorFlags.Prefers32Bit)) == 0, file + " requires 32 bit");
                        Assert.Equal(System.Reflection.PortableExecutable.Machine.I386, pe.PEHeaders.CoffHeader.Machine);
                    }
                    checkedFiles.Add(file);
                }
            }
            Assert.True(checkedFiles.Count >= 16, "built product assemblies found: " + checkedFiles.Count);
        }

        [Fact]
        public void ZugFerdHasNoPackageDependencies()
        {
            // Architecture §2, AD48: SimpleReports.ZugFerd has zero third-party NuGet dependencies.
            string project = File.ReadAllText(Path.Combine(RepositoryRoot, "src", "SimpleReports.ZugFerd", "SimpleReports.ZugFerd.csproj"));
            Assert.DoesNotContain("<PackageReference", project);
        }

        [Fact]
        public void DiagnosticCatalogueIsCompleteAndFreeOfInternalDocReferences()
        {
            // WP22.1: every DiagnosticCodes constant has a clean, standalone description ending with '.',
            // and neither descriptions nor generated doc/reference.md leak internal project doc IDs.
            var constants = typeof(SimpleReports.Diagnostics.DiagnosticCodes)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.IsLiteral && f.FieldType == typeof(string))
                .Select(f => (string)f.GetRawConstantValue()!)
                .ToArray();

            var descriptions = SimpleReports.Diagnostics.DiagnosticCodes.Descriptions;
            var internalRef = new Regex(@"\b(AD\d+|RK\d+|WP\d+|EI-[QP]\d+|spec §|architecture §|test plan §)\b");

            Assert.Equal(constants.Length, descriptions.Count);
            foreach (string code in constants)
            {
                Assert.True(descriptions.TryGetValue(code, out string? desc), "Missing description for " + code);
                Assert.False(string.IsNullOrWhiteSpace(desc), "Empty description for " + code);
                Assert.True(desc!.EndsWith(".", StringComparison.Ordinal), code + " description should end with '.': " + desc);
                Assert.False(internalRef.IsMatch(desc), code + " description references internal project doc: " + desc);
            }

            string referenceDoc = File.ReadAllText(Path.Combine(RepositoryRoot, "doc", "reference.md"));
            Match m = internalRef.Match(referenceDoc);
            Assert.False(m.Success, "doc/reference.md contains internal project doc reference: " + m.Value);
        }

        [Fact]
        public void CoreHasNoPackageDependencies()
        {
            // Architecture §1 and §2: Core depends on the BCL only.
            string project = File.ReadAllText(Path.Combine(RepositoryRoot, "src", "SimpleReports.Core", "SimpleReports.Core.csproj"));
            Assert.DoesNotContain("<PackageReference", project);
            Assert.DoesNotContain("<ProjectReference", project);
        }

        private static string RepositoryRoot
        {
            get
            {
                string? dir = AppContext.BaseDirectory;
                while (dir != null && !File.Exists(Path.Combine(dir, "SimpleReports.sln"))) dir = Path.GetDirectoryName(dir);
                return dir ?? throw new InvalidOperationException("Repository root not found from " + AppContext.BaseDirectory);
            }
        }
    }
}
