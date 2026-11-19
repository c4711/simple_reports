// Throw-away prototype for check K13: is a closure-compiled formula evaluator (AD4) fast enough?
// Crystal-subset lexer + parser -> AST -> closure tree (Func<Ctx, Value>), with K8 semantics where they cost time
// (null propagation, short-circuit, culture string comparison with trailing blanks ignored, AD29 number formatting).
// Benchmark: N rows x the formulas in formulas.txt, evaluated row by row as the band processor would.
// Usage: K13.Bench <formulas.txt> [rows=100000] [repeat=5]
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

enum K : byte { Null, Num, Str, Bool, Date }

readonly struct Value
{
    public readonly K Kind; public readonly double N; public readonly string S; public readonly long T;
    Value(K k, double n, string s, long t) { Kind = k; N = n; S = s; T = t; }
    public static readonly Value Null = default;
    public static Value Num(double d) => new Value(K.Num, d, null, 0);
    public static Value Str(string s) => new Value(K.Str, 0, s, 0);
    public static Value Bool(bool b) => new Value(K.Bool, b ? 1 : 0, null, 0);
    public static Value Date(DateTime d) => new Value(K.Date, 0, null, d.Ticks);
    public bool IsNull => Kind == K.Null;
    public bool B => N != 0;
}

sealed class Ctx
{
    public int Row;
    public Value[][] Cols;
}

delegate Value Ev(Ctx c);

static class Sem
{
    public static readonly CultureInfo De = new CultureInfo("de-DE", false);
    static readonly CompareInfo Ci = De.CompareInfo;
    public static int Cmp(string a, string b) => Ci.Compare(a.TrimEnd(' '), b.TrimEnd(' '), CompareOptions.IgnoreCase);
    public static double Round(double v, int n)
    {
        if (double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) > 7.9e27) return v;
        return (double)decimal.Round((decimal)v, Math.Max(0, Math.Min(n, 15)), MidpointRounding.AwayFromZero);
    }
    public static string NumText(double v, int dec) => ((decimal)Round(v, dec)).ToString("N" + dec, De);   // AD29
    public static string DateText(long ticks) => new DateTime(ticks).ToString("dd.MM.yyyy  HH:mm:ss", De);
    public static string ToText(Value v) =>
        v.Kind == K.Num ? NumText(v.N, 2) : v.Kind == K.Date ? DateText(v.T) : v.Kind == K.Bool ? (v.B ? "Wahr" : "Falsch") : v.S;
}

// ------------------------------------------------------------------ lexer and parser (Crystal subset)
sealed class Parser
{
    readonly List<string> t = new List<string>(); int p;
    readonly Dictionary<string, int> cols;

    public Parser(string src, Dictionary<string, int> columns)
    {
        cols = columns;
        int i = 0;
        while (i < src.Length)
        {
            char ch = src[i];
            if (char.IsWhiteSpace(ch)) { i++; continue; }
            if (ch == '"') { int j = src.IndexOf('"', i + 1); t.Add(src.Substring(i, j - i + 1)); i = j + 1; continue; }
            if (ch == '{') { int j = src.IndexOf('}', i); t.Add(src.Substring(i, j - i + 1)); i = j + 1; continue; }
            if (char.IsDigit(ch)) { int j = i; while (j < src.Length && (char.IsDigit(src[j]) || src[j] == '.')) j++; t.Add(src.Substring(i, j - i)); i = j; continue; }
            if (char.IsLetter(ch) || ch == '_') { int j = i; while (j < src.Length && (char.IsLetterOrDigit(src[j]) || src[j] == '_')) j++; t.Add(src.Substring(i, j - i).ToLowerInvariant()); i = j; continue; }
            if (i + 1 < src.Length && (src.Substring(i, 2) == "<>" || src.Substring(i, 2) == "<=" || src.Substring(i, 2) == ">=")) { t.Add(src.Substring(i, 2)); i += 2; continue; }
            t.Add(ch.ToString()); i++;
        }
    }

    string Peek => p < t.Count ? t[p] : "";
    bool Eat(string s) { if (Peek == s) { p++; return true; } return false; }
    void Need(string s) { if (!Eat(s)) throw new Exception($"expected '{s}' at '{Peek}'"); }

    public Ev Parse() { var e = Expr(); if (p != t.Count) throw new Exception("trailing " + Peek); return e; }

    Ev Expr()
    {
        if (Eat("if"))
        {
            var c = Expr(); Need("then"); var a = Expr();
            Ev b = Eat("else") ? Expr() : null;
            return x => { var v = c(x); if (v.IsNull) return Value.Null; return v.B ? a(x) : b != null ? b(x) : Value.Null; };
        }
        if (Eat("select"))
        {
            var subj = Expr();
            var arms = new List<(Ev lo, Ev hi, Ev res)>(); Ev def = null;
            while (true)
            {
                if (Eat("case")) { var lo = Add(); Ev hi = Eat("to") ? Add() : null; Need(":"); arms.Add((lo, hi, Expr())); }
                else if (Eat("default")) { Need(":"); def = Expr(); }
                else break;
            }
            var arr = arms.ToArray();
            return x =>
            {
                var v = subj(x); if (v.IsNull) return Value.Null;
                foreach (var a in arr)
                {
                    var lo = a.lo(x);
                    if (a.hi == null ? v.N == lo.N : v.N >= lo.N && v.N <= a.hi(x).N) return a.res(x);
                }
                return def != null ? def(x) : Value.Null;
            };
        }
        return Or();
    }

    Ev Or()
    {
        var l = And();
        while (Eat("or")) { var a = l; var b = And(); l = x => { var v = a(x); if (v.IsNull) return v; if (v.B) return Value.Bool(true); return b(x); }; }
        return l;
    }

    Ev And()
    {
        var l = Not();
        while (Eat("and")) { var a = l; var b = Not(); l = x => { var v = a(x); if (v.IsNull) return v; if (!v.B) return Value.Bool(false); return b(x); }; }
        return l;
    }

    Ev Not()
    {
        if (Eat("not")) { var a = Not(); return x => { var v = a(x); return v.IsNull ? v : Value.Bool(!v.B); }; }
        return Cmp();
    }

    Ev Cmp()
    {
        var l = Add();
        string op = Peek;
        if (op == "=" || op == "<>" || op == "<" || op == "<=" || op == ">" || op == ">=")
        {
            p++; var r = Add(); var a = l;
            return x =>
            {
                var u = a(x); if (u.IsNull) return u; var v = r(x); if (v.IsNull) return v;
                int c = u.Kind == K.Str ? Sem.Cmp(u.S, v.S) : u.Kind == K.Date ? u.T.CompareTo(v.T) : u.N.CompareTo(v.N);
                switch (op) { case "=": return Value.Bool(c == 0); case "<>": return Value.Bool(c != 0); case "<": return Value.Bool(c < 0); case "<=": return Value.Bool(c <= 0); case ">": return Value.Bool(c > 0); default: return Value.Bool(c >= 0); }
            };
        }
        if (Eat("startswith"))
        {
            var r = Add(); var a = l;
            return x => { var u = a(x); if (u.IsNull) return u; var v = r(x); if (v.IsNull) return v; return Value.Bool(Sem.De.CompareInfo.IsPrefix(u.S, v.S, CompareOptions.IgnoreCase)); };
        }
        if (Eat("in"))
        {
            var a = l;
            if (Eat("["))
            {
                var items = new List<Ev> { Add() }; while (Eat(",")) items.Add(Add()); Need("]");
                var arr = items.ToArray();
                return x =>
                {
                    var u = a(x); if (u.IsNull) return u;
                    foreach (var it in arr) { var v = it(x); if (u.Kind == K.Str ? Sem.Cmp(u.S, v.S) == 0 : u.N == v.N) return Value.Bool(true); }
                    return Value.Bool(false);
                };
            }
            var lo = Add(); Need("to"); var hi = Add();
            return x => { var u = a(x); if (u.IsNull) return u; var l1 = lo(x); var h1 = hi(x);
                return Value.Bool(u.Kind == K.Date ? u.T >= l1.T && u.T <= h1.T : u.N >= l1.N && u.N <= h1.N); };
        }
        return l;
    }

    Ev Add()
    {
        var l = Mul();
        while (Peek == "+" || Peek == "-" || Peek == "&")
        {
            string op = t[p++]; var a = l; var b = Mul();
            if (op == "&") l = x => { var u = a(x); if (u.IsNull) return u; var v = b(x); if (v.IsNull) return v; return Value.Str(Sem.ToText(u) + Sem.ToText(v)); };
            else if (op == "+") l = x => { var u = a(x); if (u.IsNull) return u; var v = b(x); if (v.IsNull) return v; return u.Kind == K.Str ? Value.Str(u.S + v.S) : Value.Num(u.N + v.N); };
            else l = x => { var u = a(x); if (u.IsNull) return u; var v = b(x); if (v.IsNull) return v; return Value.Num(u.N - v.N); };
        }
        return l;
    }

    Ev Mul()
    {
        var l = Unary();
        while (Peek == "*" || Peek == "/" || Peek == "\\" || Peek == "mod")
        {
            string op = t[p++]; var a = l; var b = Unary();
            l = x =>
            {
                var u = a(x); if (u.IsNull) return u; var v = b(x); if (v.IsNull) return v;
                switch (op)
                {
                    case "*": return Value.Num(u.N * v.N);
                    case "/": if (v.N == 0) throw new DivideByZeroException(); return Value.Num(u.N / v.N);
                    case "\\": return Value.Num(Math.Truncate(Sem.Round(u.N, 0) / Sem.Round(v.N, 0)));
                    default: return Value.Num(u.N % v.N);
                }
            };
        }
        return l;
    }

    Ev Unary()
    {
        if (Eat("-")) { var a = Unary(); return x => { var v = a(x); return v.IsNull ? v : Value.Num(-v.N); }; }
        return Primary();
    }

    Ev Primary()
    {
        string s = Peek;
        if (Eat("(")) { var e = Expr(); Need(")"); return e; }
        p++;
        if (s.StartsWith("\"")) { var v = Value.Str(s.Substring(1, s.Length - 2)); return x => v; }
        if (char.IsDigit(s[0])) { var v = Value.Num(double.Parse(s, CultureInfo.InvariantCulture)); return x => v; }
        if (s == "true" || s == "false") { var v = Value.Bool(s == "true"); return x => v; }
        if (s.StartsWith("{"))
        {
            int col = cols[s.Substring(1, s.Length - 2).ToLowerInvariant()];
            return x => x.Cols[col][x.Row];
        }
        // function call
        Need("(");
        var args = new List<Ev>();
        if (!Eat(")")) { args.Add(Expr()); while (Eat(",")) args.Add(Expr()); Need(")"); }
        var g = args.ToArray();
        switch (s)
        {
            case "isnull": return x => Value.Bool(g[0](x).IsNull);
            case "round": return x => { var v = g[0](x); if (v.IsNull) return v; int n = g.Length > 1 ? (int)g[1](x).N : 0; return Value.Num(Sem.Round(v.N, n)); };
            case "abs": return x => { var v = g[0](x); return v.IsNull ? v : Value.Num(Math.Abs(v.N)); };
            case "trim": return x => { var v = g[0](x); return v.IsNull ? v : Value.Str(v.S.Trim()); };
            case "len": return x => { var v = g[0](x); return v.IsNull ? v : Value.Num(v.S.Length); };
            case "left": return x => { var v = g[0](x); if (v.IsNull) return v; int n = (int)g[1](x).N; return Value.Str(n >= v.S.Length ? v.S : v.S.Substring(0, n)); };
            case "right": return x => { var v = g[0](x); if (v.IsNull) return v; int n = (int)g[1](x).N; return Value.Str(n >= v.S.Length ? v.S : v.S.Substring(v.S.Length - n)); };
            case "mid": return x =>
            {
                var v = g[0](x); if (v.IsNull) return v; int st = (int)g[1](x).N - 1; if (st >= v.S.Length) return Value.Str("");
                int n = g.Length > 2 ? Math.Min((int)g[2](x).N, v.S.Length - st) : v.S.Length - st; return Value.Str(v.S.Substring(st, n));
            };
            case "totext":
            case "cstr": return x =>
            {
                var v = g[0](x); if (v.IsNull) return v;
                return Value.Str(v.Kind == K.Num && g.Length > 1 ? Sem.NumText(v.N, (int)g[1](x).N) : Sem.ToText(v));
            };
            case "year": return x => { var v = g[0](x); return v.IsNull ? v : Value.Num(new DateTime(v.T).Year); };
            case "month": return x => { var v = g[0](x); return v.IsNull ? v : Value.Num(new DateTime(v.T).Month); };
            case "date": return x => Value.Date(new DateTime((int)g[0](x).N, (int)g[1](x).N, (int)g[2](x).N));
            case "remainder": return x => { var u = g[0](x); if (u.IsNull) return u; var v = g[1](x); if (v.IsNull) return v; return Value.Num(Math.IEEERemainder(0, 1) + u.N % v.N); };
            default: throw new Exception("unknown function " + s);
        }
    }
}

static class Program
{
    static int Main(string[] a)
    {
        var formulas = File.ReadAllLines(a[0], Encoding.UTF8).Where(l => l.Trim().Length > 0 && !l.StartsWith("#")).ToList();
        int rows = a.Length > 1 ? int.Parse(a[1]) : 100000, repeat = a.Length > 2 ? int.Parse(a[2]) : 5;
        string[] names = { "t.n1", "t.n2", "t.n3", "t.n4", "t.i1", "t.s1", "t.s2", "t.s3", "t.d1" };
        var cols = names.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i);

        // synthetic data, about 5 % nulls; strings like names and codes
        var r = new Random(13);
        string[] words = { "Müller", "Meier", "Straße", "A", "B", "C", "Mineralöl", "Tankstelle", "  Nord ", "Süd", "X", "ABC" };
        var data = names.Select(_ => new Value[rows]).ToArray();
        for (int i = 0; i < rows; i++)
        {
            for (int c = 0; c < 4; c++) data[c][i] = r.Next(20) == 0 ? Value.Null : Value.Num(Math.Round((r.NextDouble() - 0.2) * 2000, 2));
            data[4][i] = Value.Num(r.Next(25));
            for (int c = 5; c < 8; c++) data[c][i] = r.Next(20) == 0 ? Value.Null : Value.Str(words[r.Next(words.Length)] + (c == 6 ? " " + r.Next(1000) : ""));
            data[8][i] = r.Next(20) == 0 ? Value.Null : Value.Date(new DateTime(2025, 1, 1).AddMinutes(r.Next(1000000)));
        }

        var sw = Stopwatch.StartNew();
        var compiled = formulas.Select(f => new Parser(f, cols).Parse()).ToArray();
        double compileMs = sw.Elapsed.TotalMilliseconds;

        var ctx = new Ctx { Cols = data };
        int nulls = 0, errors = 0;
        var times = new List<double>();
        for (int k = 0; k < repeat; k++)
        {
            sw.Restart();
            nulls = 0; errors = 0;
            for (int i = 0; i < rows; i++)
            {
                ctx.Row = i;
                for (int f = 0; f < compiled.Length; f++)
                {
                    try { if (compiled[f](ctx).IsNull) nulls++; }
                    catch (DivideByZeroException) { errors++; }
                }
            }
            times.Add(sw.Elapsed.TotalMilliseconds);
        }
        times.Sort();
        Console.WriteLine($"{System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription} {(Environment.Is64BitProcess ? "x64" : "x86")}: " +
                          $"{formulas.Count} formulas x {rows:N0} rows: best {times[0]:N0} ms, median {times[times.Count / 2]:N0} ms " +
                          $"({times[0] * 1e6 / ((double)rows * formulas.Count):N0} ns per formula evaluation); compile {compileMs:N1} ms; " +
                          $"null results {nulls:N0}, runtime errors {errors:N0}");
        return 0;
    }
}
