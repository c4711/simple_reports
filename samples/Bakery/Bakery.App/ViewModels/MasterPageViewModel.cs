using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bakery.App;

/// <summary>The editor of one master data record: what is typed, the messages next to the fields, and whether it changed.</summary>
public abstract partial class EditorViewModel : ObservableObject
{
    private bool _loading = true;

    /// <summary>The key is entered once (BK-R03).</summary>
    public bool IsNew { get; protected init; }

    [ObservableProperty]
    public partial ErrorTexts Errors { get; set; } = new();

    /// <summary>Something differs from the saved record.</summary>
    public abstract bool IsDirty { get; }

    public abstract bool IsActive { get; }

    public event EventHandler? Edited;

    protected void Loaded() => _loading = false;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_loading || e.PropertyName is nameof(Errors) or nameof(IsDirty)) return;
        Edited?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>A row of the list on the left.</summary>
public sealed record MasterRow(object Key, string Number, string Name, string Detail, string Right, string? Group, bool IsActive, bool IsChanged)
{
    /// <summary>What screen readers and UI tests read.</summary>
    public override string ToString() => Number + " " + Name;
}

/// <summary>
/// A master data page (BK-R02): a searchable list and the editor of the selected record. Changes that are not saved stay with
/// their record while another one is selected (BK-R07); leaving the page asks.
/// </summary>
public abstract partial class MasterPageViewModel<T, TEditor> : PageViewModel, IMasterPage
    where T : class
    where TEditor : EditorViewModel
{
    private const string NewKey = "";
    private readonly Dictionary<object, TEditor> _editors = [];
    private bool _filling;

    protected MasterPageViewModel(AppHost host)
        : base(host)
    {
        View = CollectionViewSource.GetDefaultView(Rows);
    }

    public ObservableCollection<MasterRow> Rows { get; } = [];

    /// <summary>The list, grouped when the rows have groups.</summary>
    public ICollectionView View { get; }

    public abstract string NewText { get; }

    [ObservableProperty]
    public partial string Search { get; set; } = "";

    [ObservableProperty]
    public partial bool ShowInactive { get; set; }

    [ObservableProperty]
    public partial MasterRow? Selected { get; set; }

    [ObservableProperty]
    public partial TEditor? Editor { get; set; }

    EditorViewModel? IMasterPage.Editor => Editor;

    public string DeactivateText => Editor is { IsActive: false } ? "Aktivieren" : "Deaktivieren";

    public bool CanSave => CanEdit && Editor is { IsDirty: true };

    public bool CanDelete => CanEdit && Editor is { IsNew: false };

    public override bool HasUnsavedChanges => CanEdit && _editors.Values.Any(e => e.IsDirty);

    public override IRelayCommand? New => AddCommand;

    public override IRelayCommand? SaveShortcut => SaveCommand;

    protected abstract IEnumerable<T> All { get; }

    protected abstract object Key(T item);

    protected abstract T? Find(object key);

    protected abstract MasterRow Row(T item, bool changed);

    protected abstract TEditor CreateEditor(T? item);

    protected abstract FieldErrors Save(TEditor editor, T? original);

    /// <summary>The key a saved new record got.</summary>
    protected abstract object KeyOf(TEditor editor);

    protected abstract void Delete(T item);

    protected abstract FieldErrors SetActive(T item, bool active);

    /// <summary>What the search looks at.</summary>
    protected virtual string SearchText(MasterRow row) => row.Number + " " + row.Name + " " + row.Detail + " " + row.Group;

    /// <summary>Fills the list and selects the first record. Called by the pages when they are built.</summary>
    protected void Start()
    {
        Fill();
        Selected = Rows.FirstOrDefault();
    }

    partial void OnSearchChanged(string value) => Fill();

    partial void OnShowInactiveChanged(bool value) => Fill();

    partial void OnSelectedChanged(MasterRow? value)
    {
        // The list is filled again after each change; only the user's selection changes the editor.
        if (_filling || value == null) return;
        Show(value.Key);
    }

    partial void OnEditorChanged(TEditor? value) => RefreshCommands();

    private void Show(object key)
    {
        if (!_editors.TryGetValue(key, out TEditor? editor))
        {
            editor = CreateEditor(Equals(key, NewKey) ? null : Find(key));
            editor.Edited += (_, _) =>
            {
                RefreshCommands();
                MarkChanged(key);
            };
            _editors[key] = editor;
        }
        Editor = editor;
    }

    private void Fill()
    {
        _filling = true;
        try
        {
            object? selected = Selected?.Key;
            Rows.Clear();
            string[] words = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (T item in All)
            {
                MasterRow row = Row(item, IsChanged(Key(item)));
                if (!row.IsActive && !ShowInactive && !Equals(row.Key, selected)) continue;
                if (words.All(w => SearchText(row).Contains(w, StringComparison.CurrentCultureIgnoreCase))) Rows.Add(row);
            }
            Selected = selected == null ? null : Rows.FirstOrDefault(r => Equals(r.Key, selected));
        }
        finally
        {
            _filling = false;
        }
    }

    private bool IsChanged(object key) => _editors.TryGetValue(key, out TEditor? editor) && editor.IsDirty;

    private void MarkChanged(object key)
    {
        for (int i = 0; i < Rows.Count; i++)
        {
            if (!Equals(Rows[i].Key, key) || Rows[i].IsChanged == IsChanged(key)) continue;
            _filling = true;
            bool selected = Equals(Selected?.Key, key);
            Rows[i] = Rows[i] with { IsChanged = IsChanged(key) };
            if (selected) Selected = Rows[i];
            _filling = false;
        }
    }

    private void RefreshCommands()
    {
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(CanDelete));
        OnPropertyChanged(nameof(DeactivateText));
        SaveCommand.NotifyCanExecuteChanged();
        DiscardCommand.NotifyCanExecuteChanged();
        DeactivateCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
    }

    private bool CanAdd => CanEdit;

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add()
    {
        Selected = null;
        Show(NewKey);
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        object key = _editors.First(e => e.Value == Editor).Key;
        if (SaveEditor(key)) ShowSuccess("Gespeichert");
    }

    public override bool SaveAll()
    {
        foreach (object key in _editors.Where(e => e.Value.IsDirty).Select(e => e.Key).ToList())
            if (!SaveEditor(key))
                return false;
        return true;
    }

    private bool SaveEditor(object key)
    {
        TEditor editor = _editors[key];
        FieldErrors? errors = null;
        if (!Try("Nicht gespeichert", () => errors = Save(editor, Equals(key, NewKey) ? null : Find(key)))) return false;
        editor.Errors = new ErrorTexts(errors);
        if (errors!.Count > 0)
        {
            Editor = editor;
            ShowError("Nicht gespeichert", "Bitte die markierten Felder prüfen.");
            return false;
        }
        _editors.Remove(key);
        Reload(KeyOf(editor));
        return true;
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Discard()
    {
        object key = _editors.First(e => e.Value == Editor).Key;
        _editors.Remove(key);
        Message = null;
        if (Equals(key, NewKey))
        {
            Editor = null;
            Selected = Rows.FirstOrDefault();
        }
        else
        {
            Reload(key);
        }
    }

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private void Deactivate()
    {
        object key = _editors.First(e => e.Value == Editor).Key;
        if (Editor!.IsDirty)
        {
            ShowError("Nicht möglich", "Bitte die Änderungen zuerst speichern oder verwerfen.");
            return;
        }
        T item = Find(key)!;
        if (!Try("Nicht gespeichert", () => SetActive(item, !Editor.IsActive))) return;
        _editors.Remove(key);
        Reload(key);
    }

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task Remove()
    {
        object key = _editors.First(e => e.Value == Editor).Key;
        T item = Find(key)!;
        if (!await Host.Dialogs.ConfirmAsync("Löschen?", "„" + Row(item, false) + "“ wird gelöscht. Das kann nicht rückgängig gemacht werden.", "Löschen")) return;
        if (!Try("Nicht gelöscht", () => Delete(item))) return;
        _editors.Remove(key);
        Editor = null;
        Selected = null;
        Fill();
        Selected = Rows.FirstOrDefault();
    }

    /// <summary>The list as it is now, with the record's new editor.</summary>
    private void Reload(object key)
    {
        _filling = true;
        // Keeps the record in the list, also when it has just become inactive.
        Selected = new MasterRow(key, "", "", "", "", null, true, false);
        _filling = false;
        Fill();
        Show(key);
    }
}

/// <summary>What the view of the master data pages needs, whatever the record is.</summary>
public interface IMasterPage
{
    EditorViewModel? Editor { get; }
}
