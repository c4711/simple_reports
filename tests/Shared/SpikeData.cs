using System;
using System.Collections.Generic;
using System.IO;
using SimpleReports.Data;

namespace SimpleReports.Tests
{
    /// <summary>
    /// The rows of tests/sql/spike.sql, already joined, generated in memory (keep in sync with the script).
    /// Strings are trimmed at the end, as the SQL provider reads them.
    /// </summary>
    internal static class SpikeData
    {
        private static readonly (int No, string Name, string? Country)[] Customers =
        {
            (1, "Alpha Trading", "DE"),
            (2, "Bravo Supplies", "AT"),
            (3, "Charlie & Sons", "DE"),
            (4, "Delta Logistics", "CH"),
            (5, "Echo Market", "DE"),
            (6, "Foxtrot Foods", null),
            (7, "Golf Garage", "DE"),
            (8, "Hotel Halle", "AT"),
        };

        public static RowSet Orders()
        {
            var fields = new[]
            {
                new RowField(new FieldRef("ord", "OrderNo"), FieldType.Number),
                new RowField(new FieldRef("ord", "CustomerNo"), FieldType.Number),
                new RowField(new FieldRef("ord", "OrderDate"), FieldType.Date),
                new RowField(new FieldRef("ord", "Amount"), FieldType.Currency),
                new RowField(new FieldRef("ord", "Status"), FieldType.String),
                new RowField(new FieldRef("cust", "CustomerNo"), FieldType.Number),
                new RowField(new FieldRef("cust", "Name"), FieldType.String),
                new RowField(new FieldRef("cust", "Country"), FieldType.String),
            };
            var rows = new List<Value[]>();
            for (int n = 1; n <= 150; n++)
            {
                int customer = (n * 7) % 8 + 1;
                var c = Customers[customer - 1];
                DateTime date = new DateTime(2026, 1, 1).AddDays((n * 37) % 365).AddHours((n * 5) % 24);
                decimal amount = (n * 137) % 2000 + (n % 4) * 0.25m;
                rows.Add(new[]
                {
                    Value.FromNumber(1000 + n),
                    Value.FromNumber(customer),
                    Value.FromDate(date),
                    Value.FromCurrency(amount),
                    Value.FromString(n % 5 == 0 ? "open" : "paid"),
                    Value.FromNumber(c.No),
                    Value.FromString(c.Name),
                    c.Country == null ? Value.Null : Value.FromString(c.Country),
                });
            }
            return new RowSet(fields, rows);
        }
    }

    internal static class TestPaths
    {
        /// <summary>The repository root (the folder with SimpleReports.sln).</summary>
        public static string Root
        {
            get
            {
                string? dir = AppContext.BaseDirectory;
                while (dir != null && !File.Exists(Path.Combine(dir, "SimpleReports.sln"))) dir = Path.GetDirectoryName(dir);
                return dir ?? throw new InvalidOperationException("Repository root not found from " + AppContext.BaseDirectory);
            }
        }

        public static string Fonts => Path.Combine(Root, "fonts");

        public static string SpikeReport => Path.Combine(Root, "samples", "spike", "orders.report.xml");
    }
}
