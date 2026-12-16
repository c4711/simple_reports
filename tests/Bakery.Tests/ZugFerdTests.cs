using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Bakery.App;
using SimpleReports.ZugFerd;

namespace Bakery.Tests;

/// <summary>
/// EI-P4: ZUGFeRD / Factur-X EN 16931 export in the Bakery sample application.
/// Pure-C# tests run everywhere; <c>Category=EInvoice</c> validates the hybrid Bakery PDF against veraPDF 3b + Mustang.
/// </summary>
public sealed class ZugFerdTests(ReportFixture f) : IClassFixture<ReportFixture>
{
    [Fact]
    public void EveryBakeryInvoiceProducesValidZugFerdXmlMatchingGrossTotal()
    {
        Assert.Equal(45, f.Data.Invoices.Count);
        foreach (Invoice invoice in f.Data.Invoices)
        {
            ZugFerdInvoice zf = ZugFerdExport.ToZugFerdInvoice(f.Data, invoice);
            Assert.Empty(ZugFerdValidator.Validate(zf, invoice.GrossTotal));
            ZugFerdTotals totals = ZugFerdTotals.Calculate(zf);
            Assert.Equal(invoice.NetTotal, totals.TaxBasisTotalAmount);
            Assert.Equal(invoice.VatTotal, totals.TaxTotalAmount);
            Assert.Equal(invoice.GrossTotal, totals.GrandTotalAmount);
        }
    }

    [Fact]
    public void RenderInvoiceZugFerdEmbedsFacturXXmlAndMatchesPrintedTotal()
    {
        // Pick an invoice that has both 7 % and 19 % VAT rates.
        Invoice multiRate = f.Data.Invoices.First(i => f.Data.Order(i.OrderNo)!.Totals.Rates.Count >= 2);
        byte[] pdf = f.Reports.RenderInvoiceZugFerd(f.Data, multiRate);

        string latin1 = Encoding.Latin1.GetString(pdf);
        Assert.Contains("<pdfaid:part>3</pdfaid:part>", latin1);
        Assert.Contains("<pdfaid:conformance>B</pdfaid:conformance>", latin1);
        Assert.Contains("factur-x.xml", latin1);
        Assert.Contains("<fx:ConformanceLevel>EN 16931</fx:ConformanceLevel>", latin1);

        string visual = string.Join("\n", Kit.Lines(pdf));
        Assert.Contains("Rechnungsbetrag " + Texts.Money(multiRate.GrossTotal), visual);
    }

    [Fact]
    public void OrderViewModelExportsZugFerdPdfViaCommand()
    {
        using var app = new TestApp();
        Order invoiced = app.Host.Store.Data.Orders.First(o => o.InvoiceNo.Length > 0);
        string target = app.Home.File("exported_zugferd.pdf");
        app.Dialogs.File = target;

        OrderViewModel vm = app.Order(invoiced.OrderNo);
        Assert.True(vm.ShowInvoice);
        vm.ExportZugFerdCommand.Execute(null);

        Assert.True(File.Exists(target));
        string latin1 = Encoding.Latin1.GetString(File.ReadAllBytes(target));
        Assert.Contains("<pdfaid:part>3</pdfaid:part>", latin1);
        Assert.Contains("factur-x.xml", latin1);
    }

    [Fact]
    [Trait("Category", "EInvoice")]
    public void BakeryZugFerdPdfPassesVeraPdf3bAndMustang()
    {
        Invoice multiRate = f.Data.Invoices.First(i => f.Data.Order(i.OrderNo)!.Totals.Rates.Count >= 2);
        byte[] pdf = f.Reports.RenderInvoiceZugFerd(f.Data, multiRate);

        using var tmp = new TempFolder();
        string path = tmp.File(multiRate.InvoiceNo + "_zugferd.pdf");
        File.WriteAllBytes(path, pdf);

        (string veraPdf, string mustangJar, string? javaHome) = ResolveValidators();
        RunVeraPdf3b(veraPdf, javaHome, path);
        RunMustang(mustangJar, javaHome, path);
    }

    private static void RunVeraPdf3b(string veraPdf, string? javaHome, string pdfPath)
    {
        var psi = new ProcessStartInfo
        {
            FileName = veraPdf,
            Arguments = "-f 3b --format text -v \"" + pdfPath + "\"",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        if (!string.IsNullOrEmpty(javaHome))
        {
            psi.Environment["JAVA_HOME"] = javaHome;
            string currentPath = psi.Environment.TryGetValue("PATH", out string? p) && p != null ? p : (Environment.GetEnvironmentVariable("PATH") ?? "");
            psi.Environment["PATH"] = Path.Combine(javaHome, "bin") + ";" + currentPath;
        }

        using Process proc = Process.Start(psi)!;
        Task<string> stdoutTask = proc.StandardOutput.ReadToEndAsync();
        Task<string> stderrTask = proc.StandardError.ReadToEndAsync();
        bool exited = proc.WaitForExit(60000);
        if (!exited) { try { proc.Kill(); } catch { } }
        string stdout = stdoutTask.GetAwaiter().GetResult();
        string stderr = stderrTask.GetAwaiter().GetResult();
        Assert.True(exited, "veraPDF timed out on Bakery ZUGFeRD PDF.");
        Assert.True(proc.ExitCode == 0 && stdout.Contains("PASS"), "veraPDF 3b failed:\n" + stdout + "\n" + stderr);
    }

    private static void RunMustang(string mustangJar, string? javaHome, string pdfPath)
    {
        string javaExe = string.IsNullOrEmpty(javaHome) ? "java" : Path.Combine(javaHome, "bin", "java.exe");
        var psi = new ProcessStartInfo
        {
            FileName = javaExe,
            Arguments = "-jar \"" + mustangJar + "\" --action validate --source \"" + pdfPath + "\" --no-notices --disable-file-logging",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        using Process proc = Process.Start(psi)!;
        Task<string> stdoutTask = proc.StandardOutput.ReadToEndAsync();
        Task<string> stderrTask = proc.StandardError.ReadToEndAsync();
        bool exited = proc.WaitForExit(120000);
        if (!exited) { try { proc.Kill(); } catch { } }
        string stdout = stdoutTask.GetAwaiter().GetResult();
        string stderr = stderrTask.GetAwaiter().GetResult();
        Assert.True(exited, "Mustang timed out on Bakery ZUGFeRD PDF.");
        Assert.True(proc.ExitCode == 0 && stdout.Contains("status=\"valid\""), "Mustang failed:\n" + stdout + "\n" + stderr);
    }

    private static (string VeraPdf, string MustangJar, string? JavaHome) ResolveValidators()
    {
        string? veraPdf = Environment.GetEnvironmentVariable("SR_VERAPDF");
        string? mustangJar = Environment.GetEnvironmentVariable("SR_MUSTANG_JAR");
        string? javaHome = Environment.GetEnvironmentVariable("SR_JAVA_HOME");

        string configPath = Path.Combine(FindRepositoryRoot(), "local", "einvoice.json");
        if (File.Exists(configPath))
        {
            string json = File.ReadAllText(configPath, Encoding.UTF8);
            if (string.IsNullOrEmpty(veraPdf)) veraPdf = ReadJsonString(json, "veraPdf");
            if (string.IsNullOrEmpty(mustangJar)) mustangJar = ReadJsonString(json, "mustangJar");
            if (string.IsNullOrEmpty(javaHome)) javaHome = ReadJsonString(json, "javaHome");
        }

        Assert.True(!string.IsNullOrEmpty(veraPdf) && File.Exists(veraPdf), "veraPDF not configured.");
        Assert.True(!string.IsNullOrEmpty(mustangJar) && File.Exists(mustangJar), "Mustang JAR not configured.");
        return (veraPdf!, mustangJar!, javaHome);
    }

    private static string FindRepositoryRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "SimpleReports.sln"))) dir = Path.GetDirectoryName(dir);
        return dir ?? throw new InvalidOperationException("Repository root not found.");
    }

    private static string? ReadJsonString(string json, string key)
    {
        Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
        return m.Success ? Regex.Unescape(m.Groups[1].Value) : null;
    }
}
