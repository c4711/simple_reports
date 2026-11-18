// Throw-away prototype for check K9: does UseNls make net8+ formatting, parsing, casing and string
// order identical to net48? Writes one TSV line per (section, culture, key) result; "compare" diffs two dumps.
//   K9.Culture dump <out.tsv>
//   K9.Culture compare <a.tsv> <b.tsv> [examplesPerGroup]
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

static class Program
{
    static readonly string[] Cultures = { "de-DE", "en-US", "" };   // "" = invariant (control)

    static int Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "dump") { Dump(args[1]); return 0; }
        if (args.Length >= 3 && args[0] == "compare") return Compare(args[1], args[2], args.Length > 3 ? int.Parse(args[3]) : 4);
        Console.Error.WriteLine("usage: dump <out.tsv> | compare <a.tsv> <b.tsv> [n]");
        return 2;
    }

    // ---------------------------------------------------------------- data generation (own PRNG: identical on all runtimes)

    sealed class Rng
    {
        ulong s;
        public Rng(ulong seed) { s = seed; }
        public ulong Next() { ulong z = (s += 0x9E3779B97F4A7C15UL); z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL; z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL; return z ^ (z >> 31); }
        public int Int(int n) => (int)(Next() % (ulong)n);
        public double Unit() => (Next() >> 11) * (1.0 / (1UL << 53));
    }

    static double[] Doubles()
    {
        var list = new List<double>
        {
            0, -0.0, 0.5, 1.5, 2.5, -2.5, 0.125, 0.375, 1.005, 2.675, 1.115, 0.285, 1.0049999, 1234.565, 8.345, -8.345,
            0.1, 0.2, 0.3, 0.1 + 0.2, 1.0 / 3, 2.0 / 3, 100, 1e15, 1e16, 1e17, 123456789012345.67, 9007199254740993,
            1e-5, 1e-10, 0.000049, 0.00005, double.Epsilon, double.MaxValue, double.MinValue, double.NaN,
            double.PositiveInfinity, double.NegativeInfinity, 1234567.891, -1234567.891, 999.995, 999999.995, 0.995,
        };
        var r = new Rng(9);
        while (list.Count < 1000)
        {
            int kind = r.Int(5);
            double v;
            if (kind == 0) v = Math.Round(r.Unit() * 1e6) / 100;                    // money-like, 2 decimals
            else if (kind == 1) v = Math.Round(r.Unit() * 1e6) / 1000;              // 3 decimals: x.xx5 halfway cases
            else if (kind == 2) v = (r.Unit() - 0.5) * Math.Pow(10, r.Int(20) - 6); // wide magnitudes
            else if (kind == 3) v = r.Int(2000000) - 1000000;                       // integers
            else v = r.Unit();
            if (r.Int(4) == 0) v = -v;
            list.Add(v);
        }
        return list.ToArray();
    }

    static decimal[] Decimals()
    {
        var list = new List<decimal> { 0m, -0.00m, 0.005m, 1.005m, 2.675m, -2.675m, 0.5m, 1.5m, 2.5m, 1234567.8950m, 79228162514264337593543950335m, -1m, 0.0000001m, 1.10m, 1.100m };
        var r = new Rng(17);
        while (list.Count < 1000)
        {
            decimal v = (decimal)(long)(r.Next() % 10000000000UL) / (decimal)Math.Pow(10, r.Int(7));
            if (r.Int(3) == 0) v = -v;
            list.Add(v);
        }
        return list.ToArray();
    }

    static DateTime[] Dates()
    {
        var list = new List<DateTime> { new DateTime(2026, 1, 31), new DateTime(2026, 3, 1, 13, 5, 9), new DateTime(1900, 1, 1), new DateTime(2099, 12, 31, 23, 59, 59), new DateTime(2024, 2, 29, 0, 0, 1), new DateTime(2026, 5, 1, 12, 0, 0), new DateTime(2026, 5, 1, 0, 30, 0) };
        var r = new Rng(23);
        long lo = new DateTime(1900, 1, 1).Ticks, span = new DateTime(2100, 1, 1).Ticks - lo;
        while (list.Count < 1000)
        {
            var d = new DateTime(lo + (long)(r.Unit() * span));
            d = new DateTime(d.Year, d.Month, d.Day, d.Hour, d.Minute, d.Second);   // whole seconds
            if (r.Int(3) == 0) d = d.Date;
            list.Add(d);
        }
        return list.ToArray();
    }

    // Names and words with the characters German/English business data contains, plus collation traps.
    static string[] Strings()
    {
        var list = new List<string>
        {
            "", " ", "a", "A", "ä", "Ä", "ae", "Ae", "AE", "æ", "Æ", "b", "ß", "ss", "SS", "ẞ", "o", "ö", "oe", "Ö", "u", "ü", "ue",
            "Müller", "Mueller", "Muller", "MÜLLER", "müller", "Maier", "Meier", "Meyer", "Mayer", "Straße", "Strasse", "STRASSE",
            "co-op", "coop", "co op", "Co-op", "O'Brien", "OBrien", "O Brien", "O’Brien", "élan", "elan", "Élan", "resume", "résumé",
            "naïve", "naive", "Zoë", "Zoe", "ﬁle", "file", "Æsop", "Aesop", "1", "10", "2", "-1", "+1", "1.5", "1,5", "a1", "a10", "a2",
            "é", "é", "­", "a­b", "ab", "a​b", "a-b", "a b", "\t", "x\r\ny", "x\ny", "A\0B", "AB",
            "Ångström", "Angstrom", "ç", "c", "ñ", "n", "ø", "œ", "oe", "ı", "i", "I", "İ", "ǆ", "Ǆ", "ǅ", "ﬀ", "ff", "€", "$", "£",
            "Gruß", "Gruss", "GRUSS", "Fuß", "Fuss", "Äpfel", "Apfel", "Zürich", "Zurich", "Ärger", "Arger", "Ost", "Öst", "Oster", "Ölsardine",
        };
        var r = new Rng(31);
        string[] syll = { "a", "ä", "e", "i", "o", "ö", "u", "ü", "ss", "ß", "ch", "sch", "st", "ae", "oe", "ue", "-", " ", "'", ".", "é", "è", "ç", "ñ", "1", "2", "0" };
        string cons = "bcdfghjklmnpqrstvwxzBCDFGHKLMNPRSTWZ";
        while (list.Count < 1000)
        {
            var sb = new StringBuilder();
            int parts = 1 + r.Int(4);
            for (int i = 0; i < parts; i++)
            {
                sb.Append(cons[r.Int(cons.Length)]);
                sb.Append(syll[r.Int(syll.Length)]);
            }
            string s = sb.ToString();
            int c = r.Int(6);
            if (c == 0) s = s.ToUpperInvariant();
            else if (c == 1) s = char.ToUpperInvariant(s[0]) + s.Substring(1);
            list.Add(s);
        }
        return list.ToArray();
    }

    // ---------------------------------------------------------------- dump

    static StreamWriter w;

    static void Out(string section, string culture, string key, string value)
        => w.Write(section + "\t" + (culture == "" ? "inv" : culture) + "\t" + key + "\t" + Esc(value) + "\n");

    static string Esc(string s)
    {
        if (s == null) return "<null>";
        var sb = new StringBuilder();
        foreach (char ch in s)
        {
            // fixed list, not char.GetUnicodeCategory: its tables differ between net48 and net8 (U+00AD)
            if (ch == '\\') sb.Append("\\\\");
            else if (ch < 0x20 || (ch >= 0x7F && ch <= 0xA0) || ch == 0xAD || (ch >= 0x300 && ch <= 0x36F) || (ch >= 0x2000 && ch <= 0x200F)
                     || (ch >= 0x2028 && ch <= 0x202F) || ch == 0x2060 || ch == 0xFEFF)
                sb.Append("\\u").Append(((int)ch).ToString("X4", CultureInfo.InvariantCulture));
            else sb.Append(ch);
        }
        return sb.ToString();
    }

    static string Try(Func<string> f) { try { return f(); } catch (Exception e) { return "<" + e.GetType().Name + ">"; } }

    static void Dump(string path)
    {
        using (w = new StreamWriter(path, false, new UTF8Encoding(false)))
        {
            var inv = CultureInfo.InvariantCulture;
            Out("meta", "", "framework", RuntimeInformation.FrameworkDescription);
            Out("meta", "", "process", RuntimeInformation.ProcessArchitecture.ToString());
            Out("meta", "", "os", RuntimeInformation.OSDescription);
            foreach (var name in Cultures)
            {
                var c = new CultureInfo(name, false);   // no user overrides from the PC's regional settings
                Out("meta", name, "sortVersion", Try(() => c.CompareInfo.Version.FullVersion + " " + c.CompareInfo.Version.SortId));
            }

            // Unicode character data of the runtime (not culture data): category, white space, invariant casing per BMP char
            for (int ch = 0; ch < 0x10000; ch++)
            {
                char x = (char)ch;
                Out("unicode", "", ch.ToString("X4", inv), char.GetUnicodeCategory(x) + " " + (char.IsWhiteSpace(x) ? "ws" : "-") + " "
                    + ((int)char.ToUpperInvariant(x)).ToString("X4", inv) + " " + ((int)char.ToLowerInvariant(x)).ToString("X4", inv));
            }

            var doubles = Doubles(); var decimals = Decimals(); var dates = Dates(); var strings = Strings();
            string[] dblFormats = { "N0", "N2", "N4", "F2", "F0", "C", "P1", "E3", "G", "G15", "G17", "R", "#,##0.00", "0.###", "#,##0.00;-#,##0.00;0", "0.00%", "(default)" };
            string[] decFormats = { "N0", "N2", "F2", "C", "G", "0.###", "#,##0.00", "(default)" };
            string[] dateFormats = { "d", "D", "f", "F", "g", "G", "M", "Y", "t", "T", "s", "u", "dd.MM.yyyy", "dddd, d. MMMM yyyy", "ddd dd.MMM yy", "MMMM", "MMM", "hh:mm tt", "HH:mm:ss", "yyyy-MM-dd HH:mm", "(default)" };

            foreach (var name in Cultures)
            {
                var c = new CultureInfo(name, false);
                var nf = c.NumberFormat; var df = c.DateTimeFormat;

                // culture data
                Out("cdata", name, "decSep", nf.NumberDecimalSeparator); Out("cdata", name, "grpSep", nf.NumberGroupSeparator);
                Out("cdata", name, "grpSizes", string.Join(",", nf.NumberGroupSizes)); Out("cdata", name, "curSym", nf.CurrencySymbol);
                Out("cdata", name, "curPos", nf.CurrencyPositivePattern.ToString(inv)); Out("cdata", name, "curNeg", nf.CurrencyNegativePattern.ToString(inv));
                Out("cdata", name, "numNeg", nf.NumberNegativePattern.ToString(inv)); Out("cdata", name, "pctPos", nf.PercentPositivePattern.ToString(inv));
                Out("cdata", name, "pctNeg", nf.PercentNegativePattern.ToString(inv)); Out("cdata", name, "nan", nf.NaNSymbol);
                Out("cdata", name, "posInf", nf.PositiveInfinitySymbol); Out("cdata", name, "negInf", nf.NegativeInfinitySymbol);
                Out("cdata", name, "negSign", nf.NegativeSign); Out("cdata", name, "pctSym", nf.PercentSymbol);
                Out("cdata", name, "months", string.Join("|", df.MonthNames)); Out("cdata", name, "abbrMonths", string.Join("|", df.AbbreviatedMonthNames));
                Out("cdata", name, "genMonths", string.Join("|", df.MonthGenitiveNames)); Out("cdata", name, "abbrGenMonths", string.Join("|", df.AbbreviatedMonthGenitiveNames));
                Out("cdata", name, "days", string.Join("|", df.DayNames)); Out("cdata", name, "abbrDays", string.Join("|", df.AbbreviatedDayNames));
                Out("cdata", name, "shortestDays", string.Join("|", df.ShortestDayNames));
                Out("cdata", name, "am", df.AMDesignator); Out("cdata", name, "pm", df.PMDesignator);
                Out("cdata", name, "shortDate", df.ShortDatePattern); Out("cdata", name, "longDate", df.LongDatePattern);
                Out("cdata", name, "shortTime", df.ShortTimePattern); Out("cdata", name, "longTime", df.LongTimePattern);
                Out("cdata", name, "fullDateTime", df.FullDateTimePattern); Out("cdata", name, "monthDay", df.MonthDayPattern);
                Out("cdata", name, "yearMonth", df.YearMonthPattern); Out("cdata", name, "dateSep", df.DateSeparator);
                Out("cdata", name, "timeSep", df.TimeSeparator); Out("cdata", name, "firstDay", df.FirstDayOfWeek.ToString());
                Out("cdata", name, "calWeekRule", df.CalendarWeekRule.ToString());
                Out("cdata", name, "listSep", c.TextInfo.ListSeparator);

                // numbers
                for (int i = 0; i < doubles.Length; i++)
                    foreach (var f in dblFormats)
                        Out("double", name, i + " " + f, Try(() => f == "(default)" ? doubles[i].ToString(c) : doubles[i].ToString(f, c)));
                // candidate fix: convert to decimal first (15 significant digits), format the decimal
                for (int i = 0; i < doubles.Length; i++)
                    foreach (var f in dblFormats)
                        Out("dbl2dec", name, i + " " + f, Try(() => f == "(default)" ? ((decimal)doubles[i]).ToString(c) : ((decimal)doubles[i]).ToString(f, c)));
                // Math.Round on double (Crystal's Round is half away from zero)
                if (name == "")
                    for (int i = 0; i < doubles.Length; i++)
                        foreach (int k in new[] { 0, 2, 3 })
                        {
                            Out("mathRound", name, i + " away" + k, Try(() => BitConverter.DoubleToInt64Bits(Math.Round(doubles[i], k, MidpointRounding.AwayFromZero)).ToString("X16", inv)));
                            Out("mathRound", name, i + " even" + k, Try(() => BitConverter.DoubleToInt64Bits(Math.Round(doubles[i], k)).ToString("X16", inv)));
                            Out("mathRound", name, i + " dec" + k, Try(() => decimal.Round((decimal)doubles[i], k, MidpointRounding.AwayFromZero).ToString(inv)));
                        }
                for (int i = 0; i < decimals.Length; i++)
                    foreach (var f in decFormats)
                        Out("decimal", name, i + " " + f, Try(() => f == "(default)" ? decimals[i].ToString(c) : decimals[i].ToString(f, c)));
                for (int i = 0; i < doubles.Length; i++)
                {
                    long l = (long)Math.Truncate(Math.Max(-9e18, Math.Min(9e18, double.IsNaN(doubles[i]) ? 0 : doubles[i])));
                    foreach (var f in new[] { "N0", "D", "#,##0", "(default)" })
                        Out("long", name, i + " " + f, Try(() => f == "(default)" ? l.ToString(c) : l.ToString(f, c)));
                }
                // dates
                for (int i = 0; i < dates.Length; i++)
                    foreach (var f in dateFormats)
                        Out("date", name, i + " " + f, Try(() => f == "(default)" ? dates[i].ToString(c) : dates[i].ToString(f, c)));

                // parsing: what we format must parse back the same; plus a few typed-in forms
                for (int i = 0; i < doubles.Length; i++)
                {
                    string n2 = doubles[i].ToString("N2", c);
                    Out("parse", name, i + " double(N2)", Try(() => double.Parse(n2, NumberStyles.Number, c).ToString("R", inv)));
                    string dd = dates[i].ToString("G", c);
                    Out("parse", name, i + " date(G)", Try(() => DateTime.Parse(dd, c, DateTimeStyles.None).ToString("o", inv)));
                    string dl = dates[i].ToString("D", c);
                    Out("parse", name, i + " date(D)", Try(() => DateTime.Parse(dl, c, DateTimeStyles.None).ToString("o", inv)));
                }
                foreach (var s in new[] { "1.234,5", "1,234.5", "1 234,5", "-1,5", "(1,5)", "1,5-", "1e3", "  12  ", "12,", ",5", "€ 12,50", "12,50 €", "$12.50", "1.2.3" })
                    Out("parseText", name, "double " + s, Try(() => double.Parse(s, NumberStyles.Any, c).ToString("R", inv)));
                foreach (var s in new[] { "31.01.2026", "1/31/2026", "2026-01-31", "31. Januar 2026", "31. Jan 2026", "31. Jan. 2026", "31 Mrz 2026", "31. März 2026", "Jan 31, 2026", "31.1.26", "13:05", "1:05 PM", "31.01.2026 13:05" })
                    Out("parseText", name, "date " + s, Try(() => DateTime.Parse(s, c, DateTimeStyles.None).ToString("o", inv)));

                // casing
                for (int i = 0; i < strings.Length; i++)
                {
                    Out("case", name, i + " upper", strings[i].ToUpper(c));
                    Out("case", name, i + " lower", strings[i].ToLower(c));
                    Out("case", name, i + " title", c.TextInfo.ToTitleCase(strings[i]));
                }

                // collation: stable sort (ties by index) so equal keys do not depend on the sort algorithm
                foreach (var opt in new[] { CompareOptions.None, CompareOptions.IgnoreCase, CompareOptions.StringSort, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace })
                {
                    var ci = c.CompareInfo;
                    var order = Enumerable.Range(0, strings.Length).OrderBy(i => strings[i], new Cmp(ci, opt)).ThenBy(i => i).ToArray();
                    for (int k = 0; k < order.Length; k++) Out("sort", name, k + " " + On(opt), order[k] + " " + strings[order[k]]);
                    var r = new Rng(41);
                    for (int k = 0; k < 5000; k++)
                    {
                        int a = k < 200 ? k : r.Int(strings.Length), b = k < 200 ? k + 1 : r.Int(strings.Length);
                        Out("compare", name, a + "/" + b + " " + On(opt), Math.Sign(ci.Compare(strings[a], strings[b], opt)).ToString(inv));
                    }
                    // equality groups (what a group-by on a string field would merge)
                    int groups = 1;
                    for (int k = 1; k < order.Length; k++) if (ci.Compare(strings[order[k - 1]], strings[order[k]], opt) != 0) groups++;
                    Out("sortGroups", name, On(opt), groups.ToString(inv));
                }

                // search (StartsWith/Contains filters, AD13)
                string[] needles = { "M", "m", "Mü", "Mue", "ss", "ß", "ae", "ä", "é", "é", "-", "­", "\n", "", "o", "Ö", "STR" };
                for (int i = 0; i < strings.Length; i += 3)
                    foreach (var n in needles)
                        foreach (var opt in new[] { CompareOptions.None, CompareOptions.IgnoreCase })
                        {
                            var ci = c.CompareInfo;
                            Out("search", name, i + " " + Esc(n) + " " + On(opt),
                                ci.IndexOf(strings[i], n, opt) + " " + ci.IsPrefix(strings[i], n, opt) + " " + ci.IsSuffix(strings[i], n, opt));
                        }
            }
        }
    }

    static string On(CompareOptions o) => o.ToString().Replace(", ", "+");

    sealed class Cmp : IComparer<string>
    {
        readonly CompareInfo ci; readonly CompareOptions o;
        public Cmp(CompareInfo ci, CompareOptions o) { this.ci = ci; this.o = o; }
        public int Compare(string a, string b) => ci.Compare(a, b, o);
    }

    // ---------------------------------------------------------------- compare

    static int Compare(string pa, string pb, int examples)
    {
        Dictionary<string, string> Load(string p)
        {
            var d = new Dictionary<string, string>();
            foreach (var line in File.ReadAllLines(p, Encoding.UTF8))
            {
                var parts = line.Split('\t');
                d[parts[0] + "\t" + parts[1] + "\t" + parts[2]] = parts[3];
            }
            return d;
        }
        var a = Load(pa); var b = Load(pb);
        foreach (var k in a.Keys.Where(k => k.StartsWith("meta\t")).OrderBy(k => k, StringComparer.Ordinal))
            Console.WriteLine("  " + k.Replace("\t", " ") + ": " + a[k] + "  |  " + (b.ContainsKey(k) ? b[k] : "-"));
        var total = new SortedDictionary<string, int[]>(StringComparer.Ordinal);   // group -> [compared, differing]
        var shown = new Dictionary<string, int>();
        var lines = new List<string>();
        foreach (var k in a.Keys.Concat(b.Keys).Distinct())
        {
            var p = k.Split('\t');
            if (p[0] == "meta") continue;
            // group by section/culture and, for formatting, by format or option (the part after the index)
            string sub = p[2].Contains(" ") ? p[2].Substring(p[2].IndexOf(' ') + 1) : "";
            if (p[0] == "search" || p[0] == "compare" || p[0] == "sort") sub = sub.Substring(sub.LastIndexOf(' ') + 1);
            if (p[0] == "cdata" || p[0] == "sortGroups" || p[0] == "parseText") sub = "";
            if (p[0] == "parseText") sub = p[2].Split(' ')[0];
            string g = p[0] + " " + p[1] + (sub == "" ? "" : " " + sub);
            if (!total.TryGetValue(g, out var t)) total[g] = t = new int[2];
            t[0]++;
            a.TryGetValue(k, out var va); b.TryGetValue(k, out var vb);
            if (va == vb) continue;
            t[1]++;
            shown.TryGetValue(g, out int n);
            if (n < examples) { lines.Add("    " + g + " | " + p[2] + " | " + (va ?? "-") + "  ≠  " + (vb ?? "-")); shown[g] = n + 1; }
        }
        int diff = total.Values.Sum(t => t[1]), all = total.Values.Sum(t => t[0]);
        Console.WriteLine($"  compared {all} results, {diff} differ");
        foreach (var kv in total.Where(kv => kv.Value[1] > 0))
            Console.WriteLine($"    {kv.Key}: {kv.Value[1]} of {kv.Value[0]}");
        if (lines.Count > 0) { Console.WriteLine("  examples:"); foreach (var l in lines) Console.WriteLine(l); }
        return diff == 0 ? 0 : 1;
    }
}
