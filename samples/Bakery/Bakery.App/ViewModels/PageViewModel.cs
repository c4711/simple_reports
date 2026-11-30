using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimpleReports.Diagnostics;
using Wpf.Ui.Controls;

namespace Bakery.App;

/// <summary>The message of a page, shown as an info bar (§8.1).</summary>
public sealed record PageMessage(InfoBarSeverity Severity, string Title, string Text, string? ActionText = null, IRelayCommand? Action = null);

/// <summary>Validation messages by field, for binding: <c>Errors[Name]</c> is empty when the field is right.</summary>
public sealed class ErrorTexts(FieldErrors? errors = null)
{
    public string this[string field] => errors != null && errors.TryGetValue(field, out string? text) ? text : "";

    public bool Any => errors is { Count: > 0 };
}

/// <summary>A page of the main window.</summary>
public abstract partial class PageViewModel(AppHost host) : ObservableObject
{
    protected AppHost Host { get; } = host;

    protected BakeryStore Store => Host.Store;

    protected BakeryData Data => Host.Store.Data;

    public abstract string Title { get; }

    /// <summary>The page whose navigation item is selected while this page is shown.</summary>
    public abstract PageKind Kind { get; }

    public bool CanEdit => !Store.IsReadOnly;

    [ObservableProperty]
    public partial PageMessage? Message { get; set; }

    /// <summary>Changes that leaving the page would lose (BK-R07).</summary>
    public virtual bool HasUnsavedChanges => false;

    /// <summary>Saves everything; false when something could not be saved (the page says why).</summary>
    public virtual bool SaveAll() => true;

    /// <summary>Ctrl+N, Ctrl+S, Ctrl+P and Ctrl+Shift+P (§8.2); null where the page has no such command.</summary>
    public virtual IRelayCommand? New => null;

    public virtual IRelayCommand? SaveShortcut => null;

    public virtual IRelayCommand? PrintShortcut => null;

    public virtual IRelayCommand? PrintDialogShortcut => null;

    [RelayCommand]
    private void CloseMessage() => Message = null;

    protected void ShowError(string title, string text, string? actionText = null, IRelayCommand? action = null) =>
        Message = new PageMessage(InfoBarSeverity.Error, title, text, actionText, action);

    protected void ShowSuccess(string title, string text = "") => Message = new PageMessage(InfoBarSeverity.Success, title, text);

    /// <summary>
    /// Runs something that can fail for reasons the user can do something about; the reason becomes the page's message
    /// (BK-R23): report errors with their codes, broken rules, files that cannot be written.
    /// </summary>
    protected bool Try(string title, Action action)
    {
        try
        {
            Message = null;
            action();
            return true;
        }
        catch (ReportException ex)
        {
            ShowError("Bericht konnte nicht erstellt werden", ReportErrors(ex));
        }
        catch (RuleException ex)
        {
            ShowError(title, ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowError(title, "Es wurde nichts gespeichert. " + ex.Message);
        }
        return false;
    }

    protected async Task<bool> TryAsync(string title, Func<Task> action)
    {
        try
        {
            Message = null;
            await action();
            return true;
        }
        catch (ReportException ex)
        {
            ShowError("Bericht konnte nicht erstellt werden", ReportErrors(ex));
        }
        catch (Exception ex) when (ex is RuleException or IOException or UnauthorizedAccessException)
        {
            ShowError(title, ex.Message);
        }
        return false;
    }

    private static string ReportErrors(ReportException ex) =>
        string.Join("\n", ex.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Code + ": " + d.Message));
}
