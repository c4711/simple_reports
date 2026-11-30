using System.Text;
using SimpleReports;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace Bakery.Tests;

/// <summary>Folders of the repository and helpers of the tests.</summary>
internal static class Kit
{
    /// <summary>The day the generated data ends before: a Tuesday, as in the specification's examples.</summary>
    public static readonly DateTime Now = new(2026, 11, 24, 9, 0, 0);

    public static readonly DateOnly Today = DateOnly.FromDateTime(Now);

    public static string Root { get; } = FindRoot();

    public static string SampleFolder => Path.Combine(Root, "samples", "Bakery", "data");

    public static string ReportsFolder => Path.Combine(Root, "samples", "Bakery", "Reports");

    /// <summary>Only the repository's Liberation fonts, so the output does not depend on the machine.</summary>
    public static ReportEngineOptions Options => new([Path.Combine(Root, "fonts")], false, 500000);

    public static byte[] NoPdf(BakeryData data, Invoice invoice) => [1];

    /// <summary>The text of each page; words on one line are separated by blanks.</summary>
    public static List<string> Pages(byte[] pdf)
    {
        using PdfDocument document = PdfDocument.Open(pdf);
        return document.GetPages().Select(p => ContentOrderTextExtractor.GetText(p, true)).ToList();
    }

    /// <summary>The text of a page by lines, top to bottom, left to right: what is printed on one line stands on one line.</summary>
    public static List<string> Lines(byte[] pdf)
    {
        using PdfDocument document = PdfDocument.Open(pdf);
        var lines = new List<string>();
        foreach (UglyToad.PdfPig.Content.Page page in document.GetPages())
            foreach (var line in page.GetWords().GroupBy(w => Math.Round(w.Letters[0].StartBaseLine.Y)).OrderByDescending(g => g.Key))
                lines.Add(string.Join(" ", line.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text)));
        return lines;
    }

    private static string FindRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "SimpleReports.sln"))) dir = Path.GetDirectoryName(dir);
        return dir ?? throw new InvalidOperationException("Repository root not found from " + AppContext.BaseDirectory);
    }
}

/// <summary>A temporary folder, deleted afterwards.</summary>
public sealed class TempFolder : IDisposable
{
    public TempFolder()
    {
        FullPath = Path.Combine(Path.GetTempPath(), "sr-bakery-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(FullPath);
    }

    public string FullPath { get; }

    public string File(string name) => Path.Combine(FullPath, name);

    public string Text(string name) => System.IO.File.ReadAllText(File(name), Encoding.UTF8);

    public void Dispose()
    {
        try
        {
            Directory.Delete(FullPath, true);
        }
        catch (IOException)
        {
        }
    }
}

/// <summary>A data folder with the generated sample data (without rendered PDFs) and a store on it.</summary>
public sealed class SampleStore : IDisposable
{
    public SampleStore()
    {
        SampleData.Reset(Folder.FullPath, Kit.SampleFolder, Kit.Today, Kit.NoPdf);
        Store = BakeryStore.Open(Folder.FullPath, Clock);
        Assert.Null(Store.ReadOnlyReason);
    }

    public TempFolder Folder { get; } = new();

    public FixedClock Clock { get; } = new(Kit.Now);

    public BakeryStore Store { get; }

    public BakeryData Data => Store.Data;

    /// <summary>The first order in this state.</summary>
    public Order Any(OrderState state) => Data.Orders.First(o => o.State == state);

    /// <summary>A new draft with one line, saved.</summary>
    public Order NewDraft(int customerNo = 10001, int productNo = 1101, string quantity = "10")
    {
        var draft = OrderDraft.New(Clock.Today()) with
        {
            CustomerNo = customerNo,
            PaymentTerm = Data.Customer(customerNo)!.PaymentTerm,
            Lines = [OrderLineDraft.New(Data.Product(productNo)!) with { Quantity = quantity }],
        };
        Assert.Empty(Store.SaveOrder(draft, null, out Order? order));
        return order!;
    }

    public void Dispose()
    {
        Store.Dispose();
        Folder.Dispose();
    }
}
