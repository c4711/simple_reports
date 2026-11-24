using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Data.Sql;
using SimpleReports.Processing;
using Xunit;

namespace SimpleReports.Data.SqlServer.Tests
{
    /// <summary>The spike's selection → filter model → T-SQL WHERE path (AD13, AD33, architecture §7.2/7.3), without a database.</summary>
    public sealed class SqlGenerationTests
    {
        /// <summary>Records the request, then serves the in-memory spike rows.</summary>
        private sealed class CapturingProvider : IDataProvider
        {
            public DataRequest? Request { get; private set; }

            public FetchResult Fetch(DataRequest request, CancellationToken cancellationToken)
            {
                Request = request;
                return new InMemoryDataProvider(SimpleReports.Tests.SpikeData.Orders()).Fetch(request, cancellationToken);
            }
        }

        private static (SqlQuery Query, RenderResult Result) Run(string? selection, Action<RenderRequest>? configure = null)
        {
            var processor = new ReportProcessor(new ProcessorOptions(new[] { SimpleReports.Tests.TestPaths.Fonts }));
            var definition = processor.Load(SimpleReports.Tests.TestPaths.SpikeReport);
            var request = new RenderRequest(CultureInfo.GetCultureInfo("de-DE"), new DateTime(2026, 11, 19)) { RecordSelection = selection };
            configure?.Invoke(request);
            var provider = new CapturingProvider();
            RenderResult result = processor.CountRows(definition, request, provider, CancellationToken.None);
            Assert.Empty(result.Diagnostics);
            return (SqlQueryBuilder.Build(provider.Request!, TSqlDialect.Instance), result);
        }

        private static string Params(SqlQuery q) =>
            string.Join("; ", q.Parameters.Select(p => p.ParameterName + "=" + Convert.ToString(p.Value, CultureInfo.InvariantCulture)));

        [Fact]
        public void ReportSelectionWithParameterBecomesWhere()
        {
            var (query, _) = Run(null, r => r.Parameters["MinAmount"] = 500m);

            Assert.Equal(
                "SELECT [ord].[OrderNo] AS [ord.OrderNo], [ord].[OrderDate] AS [ord.OrderDate], [ord].[Amount] AS [ord.Amount], [ord].[Status] AS [ord.Status], " +
                "[cust].[CustomerNo] AS [cust.CustomerNo], [cust].[Name] AS [cust.Name], [cust].[Country] AS [cust.Country] " +
                "FROM [orders] AS [ord] INNER JOIN [customers] AS [cust] ON [ord].[CustomerNo] = [cust].[CustomerNo] " +
                "WHERE [ord].[Amount] >= @p1 " +
                "ORDER BY [cust].[Name], [ord].[OrderDate], [ord].[OrderNo]",
                query.Text);
            Assert.Equal("@p1=500", Params(query));
        }

        [Fact]
        public void RuntimeSelectionIsPushedConjunctByConjunct()
        {
            // H4: the host's runtime formula replaces the report's own. The function call is not pushed (AD33).
            var (query, result) = Run("{ord.Amount} >= 100 and ({cust.Country} = 'DE' or {cust.Country} in ['AT', 'CH']) and not ({ord.Status} startswith 'op') and UpperCase({cust.Name}) <> 'X'");

            Assert.EndsWith(
                "WHERE [ord].[Amount] >= @p1 AND ([cust].[Country] = @p2 OR [cust].[Country] IN (@p3, @p4)) AND NOT ([ord].[Status] LIKE @p5 ESCAPE '\\') " +
                "ORDER BY [cust].[Name], [ord].[OrderDate], [ord].[OrderNo]",
                query.Text);
            Assert.Equal("@p1=100; @p2=DE; @p3=AT; @p4=CH; @p5=op%", Params(query));
            Assert.Equal(new[] { 0, 1, 2 }, query.AppliedFilters);

            // The in-memory re-check gives the formula's own rows.
            int expected = SimpleReports.Tests.SpikeData.Orders().Rows.Count(r =>
                r[3].AsCurrency >= 100 && !r[7].IsNull && new[] { "DE", "AT", "CH" }.Contains(r[7].AsString) && r[4].AsString != "open");
            Assert.Equal(expected, result.RowCount);
        }

        [Fact]
        public void TableReplacementAndIdentifierQuoting()
        {
            var (query, _) = Run("", r => r.TableReplacements["orders"] = "archive.orders_2024");
            Assert.Contains("FROM [archive].[orders_2024] AS [ord]", query.Text);
            Assert.DoesNotContain("WHERE", query.Text);
        }

        [Fact]
        public void InvalidReplacementIsRejected()
        {
            var processor = new ReportProcessor(new ProcessorOptions(new[] { SimpleReports.Tests.TestPaths.Fonts }));
            var definition = processor.Load(SimpleReports.Tests.TestPaths.SpikeReport);
            var request = new RenderRequest(CultureInfo.InvariantCulture, new DateTime(2026, 1, 1));
            request.TableReplacements["orders"] = "orders; DROP TABLE x";
            var provider = new CapturingProvider();
            processor.CountRows(definition, request, provider, CancellationToken.None);

            var ex = Assert.Throws<SimpleReports.Diagnostics.ReportException>(() => SqlQueryBuilder.Build(provider.Request!, TSqlDialect.Instance));
            Assert.Equal("SR3101", ex.Diagnostics[0].Code);
        }

        [Fact]
        public void DatesRangesAndLikeArePushedAsCrystalDoes()
        {
            // K10: a Date comparison is a day range; ranges keep their bounds; Crystal's like wildcards become SQL's.
            var (query, _) = Run("{ord.OrderDate} = Date(2026, 3, 1) and {ord.Amount} in 100 _to 500 and {cust.Name} like 'A*e?_'");
            Assert.Contains(
                "WHERE ([ord].[OrderDate] >= @p1 AND [ord].[OrderDate] < @p2) AND ([ord].[Amount] > @p3 AND [ord].[Amount] <= @p4) " +
                "AND [cust].[Name] LIKE @p5 ESCAPE '\\' ",
                query.Text);
            Assert.Equal("@p1=03/01/2026 00:00:00; @p2=03/02/2026 00:00:00; @p3=100; @p4=500; @p5=A%e_\\_", Params(query));
        }

        [Fact]
        public void LikeWildcardsAreEscaped()
        {
            var (query, _) = Run("{cust.Name} startswith '50%_[x'");
            Assert.Contains("LIKE @p1 ESCAPE '\\'", query.Text);
            Assert.Equal("@p1=50\\%\\_\\[x%", Params(query));
        }
    }
}
