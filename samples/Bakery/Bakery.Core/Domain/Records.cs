namespace Bakery;

/// <summary>Columns of a CSV file the application does not know; they survive a save (§6.1).</summary>
public sealed class ExtraColumns : Dictionary<string, string?>
{
    public static readonly ExtraColumns None = [];
}

public sealed record Customer(int CustomerNo, string Name, string Street, string PostalCode, string City, string Country,
    string Email, string Phone, string PaymentTerm, bool Active, string Note)
{
    public ExtraColumns Extra { get; init; } = ExtraColumns.None;
}

public sealed record Product(int ProductNo, string Name, string Category, string Unit, decimal UnitPrice, int VatRate,
    bool Active, string Description)
{
    public ExtraColumns Extra { get; init; } = ExtraColumns.None;
}

public sealed record PaymentTerm(string Code, string Description, int NetDays, decimal DiscountPercent, int DiscountDays, bool Active)
{
    public ExtraColumns Extra { get; init; } = ExtraColumns.None;
}

public enum OrderState
{
    Draft,
    Confirmed,
    Ready,
    Invoiced,
    Paid,
    Cancelled,
}

/// <summary>An order line: a copy of the product when the line was added (BK-R06).</summary>
public sealed record OrderLine(string OrderNo, int LineNo, int ProductNo, string Name, string Unit, int Quantity,
    decimal UnitPrice, int VatRate, bool PriceOverridden)
{
    public decimal Amount => Calculation.LineAmount(Quantity, UnitPrice);

    public ExtraColumns Extra { get; init; } = ExtraColumns.None;
}

/// <summary>An order with its lines. <see cref="OrderNo"/> is empty until the order is first saved.</summary>
public sealed record Order(string OrderNo, int CustomerNo, DateOnly OrderDate, DateOnly DeliveryDate, string PaymentTerm, OrderState State,
    string Note, string InvoiceNo, DateTime CreatedAt, DateTime? ConfirmedAt, DateTime? ReadyAt, DateTime? InvoicedAt, DateTime? PaidAt,
    DateTime? CancelledAt, DateOnly? PaymentDate)
{
    public IReadOnlyList<OrderLine> Lines { get; init; } = [];

    public ExtraColumns Extra { get; init; } = ExtraColumns.None;

    /// <summary>The time of the last change of state.</summary>
    public DateTime ChangedAt => new[] { CreatedAt, ConfirmedAt, ReadyAt, InvoicedAt, PaidAt, CancelledAt }.Max()!.Value;

    public Totals Totals => Calculation.Totals(Lines);
}

/// <summary>An issued invoice with its copies of address and terms; it never changes (BK-R06, BK-R15).</summary>
public sealed record Invoice(string InvoiceNo, string OrderNo, DateOnly InvoiceDate, DateOnly DeliveryDate, DateOnly DueDate,
    DateOnly? DiscountDate, int CustomerNo, string Name, string Street, string PostalCode, string City, string Country,
    string PaymentTermText, decimal DiscountPercent, decimal NetTotal, decimal VatTotal, decimal GrossTotal, string PdfFile)
{
    public ExtraColumns Extra { get; init; } = ExtraColumns.None;
}
