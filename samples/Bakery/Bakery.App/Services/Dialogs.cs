using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace Bakery.App;

public enum UnsavedChoice
{
    Save,
    Discard,
    Cancel,
}

/// <summary>The questions a page can ask; tests answer them without windows.</summary>
public interface IDialogs
{
    /// <summary>Asks before something that cannot be undone or loses data (§8.1).</summary>
    Task<bool> ConfirmAsync(string title, string text, string action);

    Task<UnsavedChoice> AskUnsavedAsync(string page);

    Task<DateOnly?> AskDateAsync(string title, string text, DateOnly initial);

    string? PickPdfFile(string name);

    string? PickFolder(string initial);

    string? PickImage();

    void OpenInExplorer(string folder);
}

/// <summary>The dialogs of the main window: content dialogs inside the window, and the Windows file dialogs.</summary>
public sealed class Dialogs : IDialogs
{
    /// <summary>Set by the main window when it is built.</summary>
    public ContentDialogHost? Host { get; set; }

    public async Task<bool> ConfirmAsync(string title, string text, string action) =>
        await ShowAsync(new ContentDialog
        {
            Title = title,
            Content = Message(text),
            PrimaryButtonText = action,
            CloseButtonText = "Abbrechen",
            DefaultButton = ContentDialogButton.Close,
        }) == ContentDialogResult.Primary;

    public async Task<UnsavedChoice> AskUnsavedAsync(string page) =>
        await ShowAsync(new ContentDialog
        {
            Title = "Änderungen speichern?",
            Content = Message("Auf der Seite „" + page + "“ gibt es Änderungen, die noch nicht gespeichert sind."),
            PrimaryButtonText = "Speichern",
            SecondaryButtonText = "Verwerfen",
            CloseButtonText = "Abbrechen",
            DefaultButton = ContentDialogButton.Primary,
        }) switch
        {
            ContentDialogResult.Primary => UnsavedChoice.Save,
            ContentDialogResult.Secondary => UnsavedChoice.Discard,
            _ => UnsavedChoice.Cancel,
        };

    public async Task<DateOnly?> AskDateAsync(string title, string text, DateOnly initial)
    {
        var picker = new DatePicker { SelectedDate = initial.ToDateTime(TimeOnly.MinValue), Margin = new Thickness(0, 12, 0, 0), Width = 180, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetAutomationId(picker, "DialogDate");
        var content = new StackPanel();
        content.Children.Add(Message(text));
        content.Children.Add(picker);
        ContentDialogResult result = await ShowAsync(new ContentDialog
        {
            Title = title,
            Content = content,
            PrimaryButtonText = "Speichern",
            CloseButtonText = "Abbrechen",
            DefaultButton = ContentDialogButton.Primary,
        });
        return result == ContentDialogResult.Primary && picker.SelectedDate is { } date ? DateOnly.FromDateTime(date) : null;
    }

    public string? PickPdfFile(string name)
    {
        var dialog = new SaveFileDialog { Filter = "PDF-Dateien (*.pdf)|*.pdf", DefaultExt = "pdf", FileName = name, Title = "Als PDF speichern" };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FileName : null;
    }

    public string? PickFolder(string initial)
    {
        var dialog = new OpenFolderDialog { InitialDirectory = initial, Title = "Datenordner wählen" };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FolderName : null;
    }

    public string? PickImage()
    {
        var dialog = new OpenFileDialog { Filter = "Bilder (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp", Title = "Logo wählen" };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FileName : null;
    }

    public void OpenInExplorer(string folder) => Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();

    private Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        dialog.DialogHostEx = Host ?? throw new InvalidOperationException("The main window has not been built yet.");
        dialog.DialogMaxWidth = 520;
        AutomationProperties.SetAutomationId(dialog, "Dialog");
        return dialog.ShowAsync(CancellationToken.None);
    }

    private static System.Windows.Controls.TextBlock Message(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
}
