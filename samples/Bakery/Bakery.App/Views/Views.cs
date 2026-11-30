using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Wpf.Ui.Controls;

// The code behind the pages: what the search boxes tell their view models.
namespace Bakery.App.Views
{
    public partial class OverviewView : UserControl
    {
        public OverviewView() => InitializeComponent();
    }

    public partial class OrdersView : UserControl
    {
        public OrdersView() => InitializeComponent();
    }

    public partial class OrderView : UserControl
    {
        public OrderView() => InitializeComponent();

        private OrderViewModel? Model => DataContext as OrderViewModel;

        private void OnCustomerChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
        {
            if (args.SelectedItem is Choice<Customer> choice) Later(() => Model?.Choose(choice.Value));
        }

        private void OnCustomerSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args) => Later(() => Model?.CommitCustomerText());

        private void OnCustomerLeft(object sender, KeyboardFocusChangedEventArgs e)
        {
            // Into the list of suggestions is not away.
            if (!CustomerBox.IsKeyboardFocusWithin && !CustomerBox.IsSuggestionListOpen) Model?.CommitCustomerText();
        }

        private void OnProductChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
        {
            if (args.SelectedItem is not Choice<Product> choice) return;
            Later(() =>
            {
                Model?.Add(choice.Value);
                ClearProduct();
            });
        }

        private void OnProductSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args) => Later(() =>
        {
            if (Model?.CommitProductText() == true) ClearProduct();
        });

        private void ClearProduct()
        {
            if (Model != null) Model.ProductText = "";
            ProductBox.IsSuggestionListOpen = false;
        }

        /// <summary>After the box has finished what it does itself with the chosen entry.</summary>
        private void Later(Action action) => Dispatcher.BeginInvoke(action, DispatcherPriority.Input);
    }

    public partial class MasterView : UserControl
    {
        public MasterView() => InitializeComponent();
    }

    public partial class CustomerEditorView : UserControl
    {
        public CustomerEditorView() => InitializeComponent();
    }

    public partial class ProductEditorView : UserControl
    {
        public ProductEditorView() => InitializeComponent();
    }

    public partial class PaymentTermEditorView : UserControl
    {
        public PaymentTermEditorView() => InitializeComponent();
    }

    public partial class ReportsView : UserControl
    {
        public ReportsView() => InitializeComponent();

        private ReportsViewModel? Model => DataContext as ReportsViewModel;

        private void OnInvoiceChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
        {
            if (args.SelectedItem is Choice<Invoice> choice) Later(() => Model?.Choose(choice.Value));
        }

        private void OnInvoiceSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args) => Later(() => Model?.CommitInvoiceText());

        private void OnInvoiceLeft(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (!InvoiceBox.IsKeyboardFocusWithin && !InvoiceBox.IsSuggestionListOpen) Model?.CommitInvoiceText();
        }

        private void OnCardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (Model != null) Model.LastWasInvoice = ReferenceEquals(sender, InvoiceCard);
        }

        private void Later(Action action) => Dispatcher.BeginInvoke(action, DispatcherPriority.Input);
    }

    public partial class SettingsView : UserControl
    {
        public SettingsView() => InitializeComponent();
    }
}

namespace Bakery.App
{
    /// <summary>The states as objects, for triggers in XAML.</summary>
    public static class OrderStates
    {
        public static object Confirmed { get; } = OrderState.Confirmed;

        public static object Ready { get; } = OrderState.Ready;

        public static object Invoiced { get; } = OrderState.Invoiced;

        public static object Paid { get; } = OrderState.Paid;

        public static object Cancelled { get; } = OrderState.Cancelled;
    }
}
