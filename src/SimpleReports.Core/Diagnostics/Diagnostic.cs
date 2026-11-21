using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SimpleReports.Diagnostics
{
    public enum DiagnosticSeverity
    {
        Error,
        Warning,
        Info,
    }

    /// <summary>Maps a character position inside a formula to its place in the report file.</summary>
    internal interface IPositionMap
    {
        SourceLocation Locate(int position);
    }

    /// <summary>Position in a report file; line and column are 1-based, 0 when unknown.</summary>
    public readonly struct SourceLocation
    {
        private readonly IPositionMap? _map;

        public SourceLocation(string? file, int line, int column)
            : this(file, line, column, null)
        {
        }

        internal SourceLocation(string? file, int line, int column, IPositionMap? map)
        {
            File = file;
            Line = line;
            Column = column;
            _map = map;
        }

        public string? File { get; }
        public int Line { get; }
        public int Column { get; }

        public static SourceLocation None => default;

        /// <summary>
        /// The location <paramref name="columns"/> characters into a formula that starts here. For formulas
        /// read from a file this follows line breaks and entities such as &amp;gt; in the file (T-DEF-05).
        /// </summary>
        public SourceLocation Offset(int columns)
        {
            if (_map != null) return _map.Locate(columns);
            return new SourceLocation(File, Line, Line == 0 ? 0 : Column + columns);
        }

        public override string ToString()
        {
            if (File == null) return "";
            return Line == 0 ? File : string.Format(CultureInfo.InvariantCulture, "{0}({1},{2})", File, Line, Column);
        }
    }

    /// <summary>A stable code, a severity, a location and an English message (architecture §11).</summary>
    public sealed class Diagnostic
    {
        public Diagnostic(string code, DiagnosticSeverity severity, string message, SourceLocation location)
            : this(code, severity, message, location, null)
        {
        }

        public Diagnostic(string code, DiagnosticSeverity severity, string message, SourceLocation location, string? suggestion)
        {
            Code = code;
            Severity = severity;
            Message = message;
            Location = location;
            Suggestion = suggestion;
        }

        /// <summary>A stable code from <see cref="DiagnosticCodes"/>, e.g. SR1101.</summary>
        public string Code { get; }

        public DiagnosticSeverity Severity { get; }

        /// <summary>English, actionable message (C2).</summary>
        public string Message { get; }

        public SourceLocation Location { get; }

        /// <summary>A replacement the author probably meant, e.g. a field name close to an unknown one (C2), or null.</summary>
        public string? Suggestion { get; }

        /// <summary>The same diagnostic with another severity (e.g. a capability gap: a warning in validation, an error in rendering).</summary>
        public Diagnostic WithSeverity(DiagnosticSeverity severity) => new Diagnostic(Code, severity, Message, Location, Suggestion);

        public override string ToString()
        {
            string where = Location.ToString();
            string severity = Severity.ToString().ToLowerInvariant();
            return where.Length == 0
                ? severity + " " + Code + ": " + Message
                : where + ": " + severity + " " + Code + ": " + Message;
        }
    }

    /// <summary>The one exception type the engine raises for report errors (spec §5.1, Q28).</summary>
    public sealed class ReportException : Exception
    {
        public ReportException(IReadOnlyList<Diagnostic> diagnostics)
            : base(FirstError(diagnostics))
        {
            Diagnostics = diagnostics.ToArray();
        }

        public IReadOnlyList<Diagnostic> Diagnostics { get; }

        private static string FirstError(IReadOnlyList<Diagnostic> diagnostics)
        {
            Diagnostic? first = diagnostics.FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error) ?? diagnostics.FirstOrDefault();
            return first == null ? "Report error." : first.ToString();
        }
    }

    /// <summary>Collects the diagnostics of one load or render call.</summary>
    public sealed class DiagnosticBag
    {
        private readonly List<Diagnostic> _items = new List<Diagnostic>();

        public IReadOnlyList<Diagnostic> Items => _items;

        public bool HasErrors => _items.Any(d => d.Severity == DiagnosticSeverity.Error);

        public void Add(Diagnostic diagnostic) => _items.Add(diagnostic);

        public void AddRange(IEnumerable<Diagnostic> diagnostics) => _items.AddRange(diagnostics);

        public void Error(string code, string message, SourceLocation location) =>
            _items.Add(new Diagnostic(code, DiagnosticSeverity.Error, message, location));

        public void Error(string code, string message, SourceLocation location, string? suggestion) =>
            _items.Add(new Diagnostic(code, DiagnosticSeverity.Error, message, location, suggestion));

        public void Warning(string code, string message, SourceLocation location) =>
            _items.Add(new Diagnostic(code, DiagnosticSeverity.Warning, message, location));

        public void ThrowIfErrors()
        {
            if (HasErrors) throw new ReportException(_items);
        }
    }
}
