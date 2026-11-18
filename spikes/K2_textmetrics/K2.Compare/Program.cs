// K2: dump every text line (letters grouped by baseline) with positions as TSV.
using System.Globalization;
using UglyToad.PdfPig;
var inv = CultureInfo.InvariantCulture;
Console.WriteLine("file\tpage\ty\tx0\tx1\tsize\tfont\ttext\tletterX");
foreach (var f in args)
{
    using var doc = PdfDocument.Open(f);
    foreach (var page in doc.GetPages())
    {
        var lines = page.Letters.GroupBy(l => Math.Round(page.Height - l.StartBaseLine.Y, 1)).OrderBy(g => g.Key);
        foreach (var g in lines)
        {
            var ls = g.OrderBy(l => l.StartBaseLine.X).ToList();
            string text = string.Concat(ls.Select(l => l.Value));
            string xs = string.Join(",", ls.Select(l => l.StartBaseLine.X.ToString("F3", inv)));
            Console.WriteLine(string.Join("\t", Path.GetFileName(f), page.Number, g.Key.ToString(inv),
                ls[0].StartBaseLine.X.ToString("F3", inv), ls[^1].EndBaseLine.X.ToString("F3", inv),
                ls[0].PointSize.ToString("F3", inv), ls[0].FontName, text, xs));
        }
    }
}
