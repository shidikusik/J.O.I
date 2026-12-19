using System.Collections.ObjectModel;
using JOI.Core.Contracts;
using JOI.Core.Models;

namespace JOI.App.ViewModels;

/// <summary>Left rail: conversation list with search, rename, delete, new.</summary>
public sealed class ConversationListViewModel : ObservableObject
{
    private readonly IConversationStore _store;
    private readonly List<Conversation> _all = [];

    private string _searchText = "";
    private Conversation? _selected;
    private bool _isRenaming;
    private string _renameText = "";

    public ConversationListViewModel(IConversationStore store)
    {
        _store = store;
        NewCommand = new AsyncRelayCommand(CreateAsync);
        DeleteCommand = new AsyncRelayCommand(DeleteAsync, () => Selected is not null);
        StartRenameCommand = new RelayCommand(() =>
        {
            if (Selected is null) return;
            RenameText = Selected.Title;
            IsRenaming = true;
        });
        CommitRenameCommand = new AsyncRelayCommand(CommitRenameAsync, () => IsRenaming);
        CancelRenameCommand = new RelayCommand(() => IsRenaming = false);
        RefreshCommand = new AsyncRelayCommand(ReloadAsync);
    }

    public ObservableCollection<Conversation> Items { get; } = [];

    /// <summary>Raised when the user picks a conversation (null = new chat).</summary>
    public event Action<Conversation?>? SelectedChanged;

    public string SearchText
    {
        get => _searchText;
        set { if (SetProperty(ref _searchText, value)) _ = ApplyFilterAsync(); }
    }

    public Conversation? Selected
    {
        get => _selected;
        set
        {
            // Same conversation re-selected (list rebuild) — refresh the reference only.
            if (_selected is not null && value is not null && _selected.Id == value.Id)
            {
                _selected = value;
                return;
            }
            if (SetProperty(ref _selected, value))
            {
                (DeleteCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
                SelectedChanged?.Invoke(value);
            }
        }
    }

    public bool IsRenaming
    {
        get => _isRenaming;
        set => SetProperty(ref _isRenaming, value);
    }

    public string RenameText
    {
        get => _renameText;
        set => SetProperty(ref _renameText, value);
    }

    public AsyncRelayCommand NewCommand { get; }
    public AsyncRelayCommand DeleteCommand { get; }
    public RelayCommand StartRenameCommand { get; }
    public AsyncRelayCommand CommitRenameCommand { get; }
    public RelayCommand CancelRenameCommand { get; }
    public AsyncRelayCommand RefreshCommand { get; }

    public async Task ReloadAsync()
    {
        var list = await _store.ListAsync();
        _all.Clear();
        _all.AddRange(list);
        await ApplyFilterAsync();
    }

    private async Task ApplyFilterAsync()
    {
        var query = SearchText.Trim();
        IEnumerable<Conversation> filtered = query.Length == 0
            ? _all
            : await _store.SearchAsync(query);

        var wanted = filtered.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);

        // Keep selection stable; rebuild the visible items.
        var keep = Selected;
        Items.Clear();
        foreach (var c in filtered) Items.Add(c);
        Selected = keep is not null && wanted.Contains(keep.Id)
            ? Items.FirstOrDefault(c => c.Id == keep.Id)
            : Items.FirstOrDefault();
    }

    private async Task CreateAsync()
    {
        var conv = await _store.CreateAsync("New conversation");
        _all.Insert(0, conv);
        await ApplyFilterAsync();
        Selected = Items.FirstOrDefault(c => c.Id == conv.Id);
    }

    private async Task DeleteAsync()
    {
        if (Selected is null) return;
        var confirmed = System.Windows.MessageBox.Show(
            $"Delete \"{Selected.Title}\" and all of its messages?\n\nA database backup can be found in the backups folder.",
            "Delete conversation", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question);
        if (confirmed != System.Windows.MessageBoxResult.Yes) return;

        var id = Selected.Id;
        await _store.DeleteAsync(id);
        _all.RemoveAll(c => c.Id == id);
        Selected = null;
        await ApplyFilterAsync();
        SelectedChanged?.Invoke(null);
    }

    private async Task CommitRenameAsync()
    {
        if (Selected is null || string.IsNullOrWhiteSpace(RenameText)) { IsRenaming = false; return; }
        var id = Selected.Id;
        var title = RenameText.Trim();
        await _store.RenameAsync(id, title);
        IsRenaming = false;
        await ReloadAsync();
        Selected = Items.FirstOrDefault(c => c.Id == id);
    }
}
