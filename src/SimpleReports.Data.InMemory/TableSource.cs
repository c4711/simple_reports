namespace SimpleReports.Data.InMemory
{
    /// <summary>One table of a provider: its rows, and how messages name it.</summary>
    internal sealed class TableSource
    {
        public TableSource(string tableName, RowSource rows, string origin, string missingColumnCode)
        {
            TableName = tableName;
            Rows = rows;
            Origin = origin;
            MissingColumnCode = missingColumnCode;
        }

        public string TableName { get; }

        public RowSource Rows { get; }

        /// <summary>E.g. <c>table 'invoice' (file C:\data\invoice.csv)</c>.</summary>
        public string Origin { get; }

        /// <summary>SR3020 for registered tables, SR3025 for CSV files.</summary>
        public string MissingColumnCode { get; }
    }
}
