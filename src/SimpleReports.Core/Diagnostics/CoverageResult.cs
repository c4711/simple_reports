using System.Collections.Generic;

namespace SimpleReports.Diagnostics
{
    /// <summary>How often one conditional formula or selection conjunct was true, false and null in a render (spec Q40).</summary>
    public sealed class CoverageEntry
    {
        internal CoverageEntry(string? subreport, string where, string property, string formula, SourceLocation location, int isTrue, int isFalse, int isNull, int failed)
        {
            Subreport = subreport;
            Where = where;
            Property = property;
            Formula = formula;
            Location = location;
            True = isTrue;
            False = isFalse;
            Null = isNull;
            Failed = failed;
        }

        /// <summary>The subreport the formula belongs to; null for the main report.</summary>
        public string? Subreport { get; }

        /// <summary>What the formula belongs to: "selection", "section Details" or "Field Amount in section Details".</summary>
        public string Where { get; }

        /// <summary>The conditional property (suppress, color, …); "selection" for a conjunct of the record selection.</summary>
        public string Property { get; }

        public string Formula { get; }

        public SourceLocation Location { get; }

        /// <summary>For a color: how often the formula gave one.</summary>
        public int True { get; }

        /// <summary>For a color: how often the formula gave an empty text, which keeps the design color.</summary>
        public int False { get; }

        public int Null { get; }

        /// <summary>Selection conjuncts only: rows on which the conjunct fails when it is evaluated on its own.</summary>
        public int Failed { get; }
    }

    /// <summary>The coverage counts of one render.</summary>
    public sealed class CoverageResult
    {
        internal CoverageResult(IReadOnlyList<CoverageEntry> entries, IReadOnlyList<string> notes)
        {
            Entries = entries;
            Notes = notes;
        }

        /// <summary>The main report's selection and conditions in file order, then those of the subreports.</summary>
        public IReadOnlyList<CoverageEntry> Entries { get; }

        /// <summary>What could not be counted, and why.</summary>
        public IReadOnlyList<string> Notes { get; }
    }
}
