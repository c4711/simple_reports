using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bakery;

/// <summary><c>company.json</c>: the letterhead and the number counters per year (§6.3).</summary>
public sealed record CompanyInfo
{
    public const string File = "company.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string Name { get; init; } = "";

    public string Street { get; init; } = "";

    public string PostalCode { get; init; } = "";

    public string City { get; init; } = "";

    public string TaxNumber { get; init; } = "";

    public string VatId { get; init; } = "";

    public string BankName { get; init; } = "";

    public string Iban { get; init; } = "";

    public string Bic { get; init; } = "";

    /// <summary>The logo's file name in the data folder; empty for no logo.</summary>
    public string Logo { get; init; } = "";

    public SortedDictionary<string, int> NextOrderNumbers { get; init; } = [];

    public SortedDictionary<string, int> NextInvoiceNumbers { get; init; } = [];

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Unknown { get; init; }

    [JsonIgnore]
    public string AddressLine => Street + ", " + PostalCode + " " + City;

    [JsonIgnore]
    public string BankLine => "Bankverbindung: " + BankName + " · IBAN " + Iban + " · BIC " + Bic;

    [JsonIgnore]
    public string TaxLine => "Steuernummer " + TaxNumber + " · USt-IdNr. " + VatId;

    public int NextOrderNumber(int year) => NextOrderNumbers.GetValueOrDefault(year.ToString(), 1);

    public int NextInvoiceNumber(int year) => NextInvoiceNumbers.GetValueOrDefault(year.ToString(), 1);

    public static string OrderNumber(int year, int number) => "A-" + year.ToString("0000") + "-" + number.ToString("00000");

    public static string InvoiceNumber(int year, int number) => "RE-" + year.ToString("0000") + "-" + number.ToString("00000");

    /// <summary>Takes the next order number of the year.</summary>
    public CompanyInfo TakeOrderNumber(int year, out string orderNo)
    {
        int number = NextOrderNumber(year);
        orderNo = OrderNumber(year, number);
        return this with { NextOrderNumbers = new SortedDictionary<string, int>(NextOrderNumbers) { [year.ToString()] = number + 1 } };
    }

    /// <summary>Takes the next invoice number of the year.</summary>
    public CompanyInfo TakeInvoiceNumber(int year, out string invoiceNo)
    {
        int number = NextInvoiceNumber(year);
        invoiceNo = InvoiceNumber(year, number);
        return this with { NextInvoiceNumbers = new SortedDictionary<string, int>(NextInvoiceNumbers) { [year.ToString()] = number + 1 } };
    }

    public static CompanyInfo Read(byte[] content)
    {
        try
        {
            ReadOnlySpan<byte> json = content;
            if (json.StartsWith("﻿"u8)) json = json[3..];
            return JsonSerializer.Deserialize<CompanyInfo>(json, Options) ?? throw new DataFileException(File, 1, "Die Datei ist leer.");
        }
        catch (JsonException ex)
        {
            throw new DataFileException(File, (int)(ex.LineNumber ?? 0) + 1, "Die Datei ist kein gültiges JSON.");
        }
    }

    public byte[] Write() => [.. JsonSerializer.SerializeToUtf8Bytes(this, Options), (byte)'\n'];
}
