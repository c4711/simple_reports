using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace Bakery.App.Views;

public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _main;
    private bool _mayClose;

    public MainWindow(MainViewModel main)
    {
        _main = main;
        DataContext = main;
        InitializeComponent();
        // Light and dark follow Windows (BK-R34).
        SystemThemeWatcher.Watch(this, WindowBackdropType.None);
        main.PropertyChanged += OnMainChanged;
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private void OnNavigate(object sender, RoutedEventArgs e)
    {
        // The menu shows where the user is; the view model decides whether the page may be left.
        _main.ShowCommand.Execute((PageKind)((FrameworkElement)sender).Tag);
        Dispatcher.BeginInvoke(SelectItem, DispatcherPriority.Background);
    }

    private void OnMainChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.CurrentPage)) return;
        SelectItem();
    }

    private void SelectItem()
    {
        foreach (NavigationViewItem item in Navigation.MenuItems.OfType<NavigationViewItem>().Concat(Navigation.FooterMenuItems.OfType<NavigationViewItem>()))
            item.IsActive = _main.CurrentPage != null && Equals(item.Tag, _main.CurrentPage.Kind);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Ctrl+F: the search box of the page, the element with Tag="Search".
        if (e.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control) return;
        if (FindSearch(this) is { } box)
        {
            box.Focus();
            e.Handled = true;
        }
    }

    private static FrameworkElement? FindSearch(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if (child is FrameworkElement { Tag: "Search", IsVisible: true, IsEnabled: true } found) return found;
            if (FindSearch(child) is { } inside) return inside;
        }
        return null;
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_mayClose || e.Cancel) return;
        if (_main.IsBusy)
        {
            e.Cancel = true;
            return;
        }
        if (_main.CurrentPage is not { HasUnsavedChanges: true }) return;
        // The question is asynchronous: the window stays until it is answered (BK-R07).
        e.Cancel = true;
        if (!await _main.MayLeaveAsync()) return;
        _mayClose = true;
        Close();
    }
}
