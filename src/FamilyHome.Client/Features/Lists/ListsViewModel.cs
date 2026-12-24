using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FamilyHome.Client.Data;
using FamilyHome.Client.Resources;
using FamilyHome.Client.ViewModels;
using FamilyHome.Shared.Features.Lists;
using FamilyHome.Shared.Model;

namespace FamilyHome.Client.Features.Lists;

/// <summary>
/// The shopping list of the "Lists" tab (openspec/specs/shopping-list/spec.md): the active shopping list with the
/// lowest id, its items, and the commands to create it and to add, tick off and delete items. It follows
/// <see cref="LocalStore.Changed"/>; the sync engine pushes local changes on its own.
/// </summary>
public partial class ListsViewModel : ViewModelBase
{
    private readonly LocalStore _store;
    private readonly SynchronizationContext? _ui;
    private long _reload;
    private Guid? _listId;

    public ListsViewModel(LocalStore store)
    {
        _store = store;
        _ui = SynchronizationContext.Current; // the UI thread in the app; none in plain unit tests
        _store.Changed += (_, _) => _ = ReloadAsync();
        _ = ReloadAsync();
    }

    /// <summary>The server's limit for a title, also the input's <c>MaxLength</c>.</summary>
    public static int MaxTitleLength => TodoItemPatch.MaxTitleLength;

    [ObservableProperty]
    public partial string ListName { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsListEmpty))]
    [NotifyCanExecuteChangedFor(nameof(CreateListCommand), nameof(AddItemCommand))]
    public partial bool HasList { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsListEmpty))]
    public partial IReadOnlyList<ShoppingItemViewModel> Items { get; set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddItemCommand))]
    public partial string NewItemTitle { get; set; } = "";

    public bool IsListEmpty => HasList && Items.Count == 0;

    /// <summary>
    /// Reads the list and its items and shows them. Only the newest reload is applied: its number is taken before the
    /// read, and the result is dropped on the UI thread when a newer reload has started (decision 5).
    /// </summary>
    public async Task ReloadAsync()
    {
        var number = Interlocked.Increment(ref _reload);
        var lists = await _store.GetShoppingListsAsync().ConfigureAwait(false);
        var list = lists.Count > 0 ? lists[0] : null;
        var items = list is null ? [] : await _store.GetItemsAsync(list.Id).ConfigureAwait(false);

        OnUiThread(() =>
        {
            if (number != Volatile.Read(ref _reload)) return;
            _listId = list?.Id;
            ListName = list?.Name ?? "";
            Items = [.. items.Select(i => new ShoppingItemViewModel(i.Id, i.Title, i.IsDone))];
            HasList = list is not null;
        });
    }

    private void OnUiThread(Action apply)
    {
        if (_ui is null) apply();
        else _ui.Post(_ => apply(), null);
    }

    private bool CanCreateList() => !HasList;

    [RelayCommand(CanExecute = nameof(CanCreateList))]
    private Task CreateListAsync() => _store.AddListAsync(Strings.ShoppingListDefaultName, TodoListKind.Shopping);

    private bool CanAddItem() => HasList && !string.IsNullOrWhiteSpace(NewItemTitle);

    /// <summary>Trimmed and at most <see cref="MaxTitleLength"/> characters. The view limits typing and pasting; this
    /// covers any other way the property is set. Neither cut may split an emoji: a lone half of a surrogate pair at the
    /// end is dropped, it would reach the server as U+FFFD.</summary>
    private static string ShortenTitle(string text)
    {
        var title = text.Trim();
        if (title.Length > MaxTitleLength) title = title[..MaxTitleLength];
        if (title.Length > 0 && char.IsHighSurrogate(title[^1])) title = title[..^1];
        return title.TrimEnd();
    }

    [RelayCommand(CanExecute = nameof(CanAddItem))]
    private async Task AddItemAsync()
    {
        var submitted = NewItemTitle;
        var title = ShortenTitle(submitted);
        if (title.Length == 0 || _listId is not { } listId) return;

        // The input stays editable while the write waits; text typed meanwhile is the next item and stays
        if (await IgnoreVanishedAsync(() => _store.AddItemAsync(listId, title)) &&
            string.Equals(NewItemTitle, submitted, StringComparison.Ordinal))
        {
            NewItemTitle = "";
        }
    }

    [RelayCommand]
    private Task ToggleItemAsync(ShoppingItemViewModel item) =>
        IgnoreVanishedAsync(() => _store.SetItemDoneAsync(item.Id, !item.IsDone));

    [RelayCommand]
    private Task DeleteItemAsync(ShoppingItemViewModel item) =>
        IgnoreVanishedAsync(() => _store.DeleteItemAsync(item.Id));

    /// <summary>
    /// Runs a write; an entity that a sync removed a moment before is not an error, the next reload shows the current
    /// state (decision 6). True when the write went through.
    /// </summary>
    private static async Task<bool> IgnoreVanishedAsync(Func<Task> write)
    {
        try
        {
            await write();
            return true;
        }
        catch (KeyNotFoundException)
        {
            return false;
        }
    }
}
