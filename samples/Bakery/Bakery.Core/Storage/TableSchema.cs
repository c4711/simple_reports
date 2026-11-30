using System.Globalization;

namespace Bakery;

/// <summary>The rows of one file and the names of its unknown columns.</summary>
public sealed record TableContent<T>(IReadOnlyList<T> Items, IReadOnlyList<string> ExtraHeader);

/// <summary>Maps the rows of a CSV file to records: the columns of §6.2 in their order, then the unknown columns of the file.</summary>
public sealed class TableSchema<T>(string file, string[] columns, Func<RowReader, T> read, Func<T, object?[]> write, Func<T, ExtraColumns> extra, Func<T, object> key)
{
    public string File { get; } = file;

    public IReadOnlyList<string> Columns => columns;

    public TableContent<T> Read(byte[] content)
    {
        CsvTable table = CsvTable.Read(content, File);
        string? missing = columns.FirstOrDefault(c => !table.Header.Contains(c));
        if (missing != null) throw new DataFileException(File, 1, "Die Spalte „" + missing + "“ fehlt.");
        List<string> extraHeader = table.Header.Where(h => !columns.Contains(h)).ToList();

        var items = new List<T>();
        var keys = new HashSet<object>();
        foreach ((string?[] fields, int line) in table.Rows)
        {
            T item = read(new RowReader(File, line, table.Header, fields, extraHeader));
            if (!keys.Add(key(item))) throw new DataFileException(File, line, "Der Schlüssel „" + key(item) + "“ kommt mehrfach vor.");
            items.Add(item);
        }
        return new TableContent<T>(items, extraHeader);
    }

    public byte[] Write(TableContent<T> content)
    {
        var table = new CsvTable([.. columns, .. content.ExtraHeader]);
        foreach (T item in content.Items)
            table.Rows.Add(([.. write(item).Select(Text), .. content.ExtraHeader.Select(h => extra(item).GetValueOrDefault(h))], 0));
        return table.Write();
    }

    private static string? Text(object? value) => value switch
    {
        null => null,
        string s => s.Length == 0 ? null : s,
        bool b => b ? "true" : "false",
        decimal d => d.ToString("0.00", CultureInfo.InvariantCulture),
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTime time => time.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };
}

/// <summary>Typed access to one row; every problem names file, line and column.</summary>
public sealed class RowReader(string file, int line, IReadOnlyList<string> header, string?[] fields, IReadOnlyList<string> extraHeader)
{
    private string? Raw(string column)
    {
        for (int i = 0; i < header.Count; i++)
            if (header[i] == column) return fields[i];
        return null;
    }

    private DataFileException Error(string column, string problem) => new(file, line, "Spalte „" + column + "“: " + problem);

    public string Text(string column) => Raw(column) ?? "";

    public string Required(string column) => Raw(column) is { Length: > 0 } value ? value : throw Error(column, "Der Wert fehlt.");

    public int Whole(string column) =>
        int.TryParse(Required(column), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value) ? value : throw Error(column, "„" + Raw(column) + "“ ist keine ganze Zahl.");

    public decimal Decimal(string column) =>
        decimal.TryParse(Required(column), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal value) ? value : throw Error(column, "„" + Raw(column) + "“ ist keine Zahl.");

    public bool Bool(string column) => Required(column) switch
    {
        "true" => true,
        "false" => false,
        string other => throw Error(column, "„" + other + "“ ist weder true noch false."),
    };

    public DateOnly Date(string column) => DateOrNull(column) ?? throw Error(column, "Das Datum fehlt.");

    public DateOnly? DateOrNull(string column) =>
        Raw(column) is not { Length: > 0 } text ? null
        : DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly value) ? value
        : throw Error(column, "„" + text + "“ ist kein Datum (JJJJ-MM-TT).");

    public DateTime Time(string column) => TimeOrNull(column) ?? throw Error(column, "Der Zeitpunkt fehlt.");

    public DateTime? TimeOrNull(string column) =>
        Raw(column) is not { Length: > 0 } text ? null
        : DateTime.TryParseExact(text, "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime value) ? value
        : throw Error(column, "„" + text + "“ ist kein Zeitpunkt (JJJJ-MM-TTThh:mm:ss).");

    public OrderState State(string column) =>
        Enum.TryParse(Required(column), out OrderState value) && Enum.IsDefined(value) && !char.IsDigit(Raw(column)![0]) ? value : throw Error(column, "„" + Raw(column) + "“ ist kein Auftragsstatus.");

    public int VatRate(string column) =>
        Whole(column) is var rate && Calculation.VatRates.Contains(rate) ? rate : throw Error(column, "„" + rate + "“ ist kein Steuersatz (7 oder 19).");

    public ExtraColumns Extra()
    {
        if (extraHeader.Count == 0) return ExtraColumns.None;
        var extra = new ExtraColumns();
        foreach (string column in extraHeader) extra[column] = Raw(column);
        return extra;
    }
}
