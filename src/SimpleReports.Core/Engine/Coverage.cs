using System;
using System.Collections.Generic;
using System.Linq;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Expressions;

namespace SimpleReports.Engine
{
    internal enum CoverageOutcome
    {
        True,
        False,
        Null,
    }

    /// <summary>One conjunct of a record selection with its counts (architecture §13.1).</summary>
    internal sealed class CoveredConjunct
    {
        private readonly Evaluator _evaluate;

        public CoveredConjunct(string text, SourceLocation location, Evaluator evaluate)
        {
            Text = text;
            Location = location;
            _evaluate = evaluate;
        }

        public string Text { get; }
        public SourceLocation Location { get; }
        public int True { get; private set; }
        public int False { get; private set; }
        public int Null { get; private set; }
        public int Failed { get; private set; }

        public void Count(EvalContext context)
        {
            try
            {
                Value value = _evaluate(context);
                if (value.IsNull) Null++;
                else if (value.Kind == ValueKind.Boolean && value.AsBoolean) True++;
                else False++;
            }
            catch (FormulaRuntimeException)
            {
                Failed++;
            }
        }
    }

    /// <summary>
    /// What the conditional formulas of one render decided. The layout evaluates a condition several times for one record
    /// (measuring, keep together, several passes), so an outcome counts once per row set and record, and for a condition
    /// that uses page numbers once per page as well. Instances of a subreport with the same link values are one run and
    /// count once.
    /// </summary>
    internal sealed class Coverage
    {
        private readonly Dictionary<CompiledCondition, Dictionary<(Records, int, int), CoverageOutcome>> _outcomes =
            new Dictionary<CompiledCondition, Dictionary<(Records, int, int), CoverageOutcome>>();

        private readonly List<string> _notes = new List<string>();

        public void Note(string text)
        {
            if (!_notes.Contains(text)) _notes.Add(text);
        }

        /// <summary>A new layout pass: what the pass before decided for its pages does not count.</summary>
        public void BeginPass()
        {
            foreach (var pair in _outcomes)
                if (pair.Key.DependsOnPage) pair.Value.Clear();
        }

        public void Count(CompiledCondition condition, Records records, EvalContext context, CoverageOutcome outcome)
        {
            if (!_outcomes.TryGetValue(condition, out Dictionary<(Records, int, int), CoverageOutcome>? outcomes))
                _outcomes.Add(condition, outcomes = new Dictionary<(Records, int, int), CoverageOutcome>());
            outcomes[(records, context.RowIndex, condition.DependsOnPage ? context.PageNumber : 0)] = outcome;
        }

        public CoverageResult Result(CompiledReport report)
        {
            var entries = new List<CoverageEntry>();
            Add(report, null, entries);
            return new CoverageResult(entries, _notes);
        }

        private void Add(CompiledReport report, string? subreport, List<CoverageEntry> entries)
        {
            foreach (CoveredConjunct c in report.Plan.Conjuncts)
                entries.Add(new CoverageEntry(subreport, "selection", "selection", c.Text, c.Location, c.True, c.False, c.Null, c.Failed));
            foreach (SectionDefinition section in report.Definition.Sections)
            {
                Add(report, subreport, "section " + section.Name, section.Options.Conditionals, entries);
                foreach (ReportElement element in section.Elements)
                {
                    string kind = element.GetType().Name.Replace("Element", "");
                    Add(report, subreport, kind + (string.IsNullOrEmpty(element.Name) ? "" : " " + element.Name) + " in section " + section.Name, element.Options.Conditionals, entries);
                }
            }
            foreach (SubreportElement element in report.Definition.Sections.SelectMany(s => s.Elements.OfType<SubreportElement>()))
                if (report.Subreports.TryGetValue(element, out CompiledSubreport? compiled)) Add(compiled!.Report, element.Name ?? element.Report.Name, entries);
        }

        private void Add(CompiledReport report, string? subreport, string where, Conditionals conditionals, List<CoverageEntry> entries)
        {
            // In file order, whatever order the dictionary keeps.
            foreach (var pair in conditionals.Formulas.OrderBy(p => p.Value.Location.Line).ThenBy(p => p.Value.Location.Column).ThenBy(p => p.Key, StringComparer.Ordinal))
            {
                if (!report.Conditions.TryGetValue(pair.Value, out CompiledCondition? condition)) continue;
                int isTrue = 0, isFalse = 0, isNull = 0;
                if (_outcomes.TryGetValue(condition!, out Dictionary<(Records, int, int), CoverageOutcome>? outcomes))
                    foreach (CoverageOutcome outcome in outcomes!.Values)
                    {
                        if (outcome == CoverageOutcome.True) isTrue++;
                        else if (outcome == CoverageOutcome.False) isFalse++;
                        else isNull++;
                    }
                entries.Add(new CoverageEntry(subreport, where, pair.Key, pair.Value.Text.Trim(), pair.Value.Location, isTrue, isFalse, isNull, 0));
            }
        }
    }
}
