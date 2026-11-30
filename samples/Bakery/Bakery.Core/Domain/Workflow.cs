namespace Bakery;

public enum OrderAction
{
    Save,
    Confirm,
    BackToDraft,
    MarkReady,
    CreateInvoice,
    RecordPayment,
    PrintInvoice,
    Cancel,
    Delete,
}

/// <summary>The order workflow of §5: which actions a state allows, and which of them is the next step.</summary>
public static class Workflow
{
    /// <summary>The states an order passes when all goes well, in order (the stepper of the order page).</summary>
    public static readonly IReadOnlyList<OrderState> Steps =
        [OrderState.Draft, OrderState.Confirmed, OrderState.Ready, OrderState.Invoiced, OrderState.Paid];

    public static IReadOnlyList<OrderAction> Actions(Order order)
    {
        switch (order.State)
        {
            case OrderState.Draft:
                // Only a draft that has never been confirmed can be deleted; back to draft keeps confirmed_at.
                return order.ConfirmedAt == null
                    ? [OrderAction.Save, OrderAction.Confirm, OrderAction.Cancel, OrderAction.Delete]
                    : [OrderAction.Save, OrderAction.Confirm, OrderAction.Cancel];
            case OrderState.Confirmed:
                return [OrderAction.Save, OrderAction.MarkReady, OrderAction.BackToDraft, OrderAction.Cancel];
            case OrderState.Ready:
                return [OrderAction.Save, OrderAction.CreateInvoice, OrderAction.Cancel];
            case OrderState.Invoiced:
                return [OrderAction.PrintInvoice, OrderAction.RecordPayment];
            case OrderState.Paid:
                return [OrderAction.PrintInvoice];
            default:
                return [];
        }
    }

    public static bool Allows(Order order, OrderAction action) => Actions(order).Contains(action);

    /// <summary>The primary action of the order page (BK-R11); null when there is no next step.</summary>
    public static OrderAction? Primary(OrderState state) => state switch
    {
        OrderState.Draft => OrderAction.Confirm,
        OrderState.Confirmed => OrderAction.MarkReady,
        OrderState.Ready => OrderAction.CreateInvoice,
        OrderState.Invoiced => OrderAction.RecordPayment,
        _ => null,
    };

    /// <summary>Header (customer, order date, payment term) and lines.</summary>
    public static bool CanEditAll(OrderState state) => state == OrderState.Draft;

    public static bool CanEditDeliveryDate(OrderState state) => state is OrderState.Draft or OrderState.Confirmed;

    public static bool CanEditNote(OrderState state) => state is OrderState.Draft or OrderState.Confirmed or OrderState.Ready;

    public static string ActionName(OrderAction action) => action switch
    {
        OrderAction.Save => "Speichern",
        OrderAction.Confirm => "Auftrag bestätigen",
        OrderAction.BackToDraft => "Zurück zum Entwurf",
        OrderAction.MarkReady => "Als fertig melden",
        OrderAction.CreateInvoice => "Rechnung erstellen …",
        OrderAction.RecordPayment => "Zahlung erfassen",
        OrderAction.PrintInvoice => "Rechnung drucken",
        OrderAction.Cancel => "Stornieren …",
        _ => "Löschen …",
    };
}

/// <summary>A rule of the application was broken; the message is German and meant for the user.</summary>
public sealed class RuleException(string message) : Exception(message);
