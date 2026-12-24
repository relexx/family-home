using System.Text.Json;
using FamilyHome.Client.Data;
using FamilyHome.Client.Features.Lists;
using FamilyHome.Client.Resources;
using FamilyHome.Shared.Features.Lists;
using FamilyHome.Shared.Model;
using FamilyHome.Shared.Sync;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FamilyHome.Client.Tests;

/// <summary>The shopping list in the "Lists" tab, one test per scenario of openspec/specs/shopping-list/spec.md.</summary>
public sealed class ListsViewModelTests : IDisposable
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly LocalStore _store;
    private long _seq;

    public ListsViewModelTests()
    {
        _connection.Open();
        _store = NewStore(_connection);
    }

    public void Dispose() => _connection.Dispose();

    private static LocalStore NewStore(SqliteConnection connection) =>
        new(() => new LocalDbContext(new DbContextOptionsBuilder<LocalDbContext>().UseSqlite(connection).Options));

    /// <summary>A view model that applies its reloads inline, whatever context the test runner has.</summary>
    private static async Task<ListsViewModel> NewViewModelAsync(LocalStore store, SynchronizationContext? ui = null)
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(ui);
        ListsViewModel vm;
        try
        {
            vm = new ListsViewModel(store);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
        if (ui is null) await vm.ReloadAsync();
        return vm;
    }

    private Task<ListsViewModel> NewViewModelAsync() => NewViewModelAsync(_store);

    // --- The Lists tab shows one shopping list

    [Fact]
    public async Task TwoShoppingLists_TheOlderIsShown()
    {
        var older = Guid.CreateVersion7(T0);
        var newer = Guid.CreateVersion7(T0.AddMinutes(1));
        await PullAsync(List(newer, "Newer"), List(older, "Older"), Item(Guid.CreateVersion7(T0.AddMinutes(2)), older, "Milk"));

        var vm = await NewViewModelAsync();

        Assert.Equal("Older", vm.ListName);
        Assert.Equal("Milk", Assert.Single(vm.Items).Title);
    }

    [Fact]
    public async Task OnlyGeneralArchivedAndTemplateLists_EmptyState()
    {
        await PullAsync(
            List(Guid.CreateVersion7(T0), "Chores", TodoListKind.General),
            List(Guid.CreateVersion7(T0.AddMinutes(1)), "Old", isArchived: true),
            List(Guid.CreateVersion7(T0.AddMinutes(2)), "Party", isTemplate: true));

        var vm = await NewViewModelAsync();

        Assert.False(vm.HasList);
        Assert.True(vm.CreateListCommand.CanExecute(null));
    }

    // --- Creating the shopping list

    [Fact]
    public async Task CreateFromTheEmptyState_ListWithDefaultNameIsShownEmpty()
    {
        var vm = await NewViewModelAsync();

        await vm.CreateListCommand.ExecuteAsync(null);
        await vm.ReloadAsync();

        Assert.True(vm.HasList);
        Assert.Equal(Strings.ShoppingListDefaultName, vm.ListName);
        Assert.True(vm.IsListEmpty);
        Assert.Equal(TodoListKind.Shopping, Assert.Single(await _store.GetShoppingListsAsync()).Kind);
    }

    [Fact]
    public async Task StartWithoutList_NoListIsCreated()
    {
        var vm = await NewViewModelAsync();

        Assert.False(vm.HasList);
        Assert.Empty(await _store.GetShoppingListsAsync());
        Assert.Empty(await _store.GetPendingAsync(10));
    }

    // --- Adding an item

    [Fact]
    public async Task AddWithSpaces_TrimmedItemAndEmptyInput()
    {
        var vm = await ViewModelWithListAsync();

        vm.NewItemTitle = "  Milk ";
        await vm.AddItemCommand.ExecuteAsync(null);
        await vm.ReloadAsync();

        var item = Assert.Single(vm.Items);
        Assert.Equal(("Milk", false), (item.Title, item.IsDone));
        Assert.Equal("", vm.NewItemTitle);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task EmptyInput_AddsNothing(string input)
    {
        var vm = await ViewModelWithListAsync();
        var pendingBefore = (await _store.GetPendingAsync(10)).Count;

        vm.NewItemTitle = input;

        Assert.False(vm.AddItemCommand.CanExecute(null));
        await vm.AddItemCommand.ExecuteAsync(null);
        Assert.Equal(pendingBefore, (await _store.GetPendingAsync(10)).Count);
    }

    [Fact]
    public async Task TitleOfMaximumLength_AddedUnchanged_LongerTitleCutToMaximum()
    {
        Assert.Equal(TodoItemPatch.MaxTitleLength, ListsViewModel.MaxTitleLength);
        var vm = await ViewModelWithListAsync();
        var exact = new string('a', ListsViewModel.MaxTitleLength);

        vm.NewItemTitle = exact;
        await vm.AddItemCommand.ExecuteAsync(null);
        vm.NewItemTitle = new string('b', ListsViewModel.MaxTitleLength + 1); // set on the property, past the view's limit
        await vm.AddItemCommand.ExecuteAsync(null);
        await vm.ReloadAsync();

        // Both ids may share a millisecond, so compare without order (the order has its own tests)
        Assert.Equal(
            [exact, new string('b', ListsViewModel.MaxTitleLength)],
            vm.Items.Select(i => i.Title).Order(StringComparer.Ordinal),
            StringComparer.Ordinal);
    }

    [Theory]
    [InlineData(1)] // the emoji would be split by the cut to the maximum
    [InlineData(0)] // the view's limit already split it, only the high half is left at the end
    public async Task CutTitle_NeverEndsInHalfAnEmoji(int lowHalves)
    {
        var vm = await ViewModelWithListAsync();
        var kept = new string('a', ListsViewModel.MaxTitleLength - 1);
        var milk = "\U0001F95B";

        vm.NewItemTitle = kept + milk[..(1 + lowHalves)];
        await vm.AddItemCommand.ExecuteAsync(null);
        await vm.ReloadAsync();

        Assert.Equal(kept, Assert.Single(vm.Items).Title);
        var patch = Assert.Single(await _store.GetPendingAsync(10), c => string.Equals(c.EntityType, EntityTypes.TodoItem, StringComparison.Ordinal)).Patch;
        Assert.Equal(kept, patch!.Value.GetProperty("title").GetString());
    }

    [Fact]
    public async Task TextTypedWhileTheWriteRuns_IsKept()
    {
        var vm = await ViewModelWithListAsync();
        // Changed fires after the commit, before the add command continues: the user types the next item there
        void TypeNext(object? sender, EventArgs e) => vm.NewItemTitle = "Bread";
        _store.Changed += TypeNext;

        vm.NewItemTitle = "Milk";
        await vm.AddItemCommand.ExecuteAsync(null);
        _store.Changed -= TypeNext;

        Assert.Equal("Bread", vm.NewItemTitle);
    }

    // --- Ticking off and deleting

    [Fact]
    public async Task TickOffAndBack_DoneThenOpen()
    {
        var vm = await ViewModelWithItemsAsync("Milk");

        await vm.ToggleItemCommand.ExecuteAsync(vm.Items[0]);
        await vm.ReloadAsync();
        Assert.True(vm.Items[0].IsDone);

        await vm.ToggleItemCommand.ExecuteAsync(vm.Items[0]);
        await vm.ReloadAsync();
        Assert.False(vm.Items[0].IsDone);
    }

    [Fact]
    public async Task Delete_ItemIsGone()
    {
        var vm = await ViewModelWithItemsAsync("Milk");

        await vm.DeleteItemCommand.ExecuteAsync(vm.Items[0]);
        await vm.ReloadAsync();

        Assert.Empty(vm.Items);
        Assert.True(vm.IsListEmpty);
    }

    // --- Order of the items

    [Fact]
    public async Task TickOffFirst_ItMovesBelowTheOpenItems()
    {
        var vm = await ViewModelWithItemsAsync("Milk", "Bread", "Eggs");

        await vm.ToggleItemCommand.ExecuteAsync(vm.Items.Single(i => string.Equals(i.Title, "Milk", StringComparison.Ordinal)));
        await vm.ReloadAsync();

        Assert.Equal(["Bread", "Eggs", "Milk"], vm.Items.Select(i => i.Title), StringComparer.Ordinal);
    }

    [Fact]
    public async Task SameItemsOnTwoDevices_SameOrder()
    {
        var listId = Guid.CreateVersion7(T0);
        // Two items in the same millisecond: their random bits decide, the same way on every device
        var a = Guid.CreateVersion7(T0.AddSeconds(1));
        var b = Guid.CreateVersion7(T0.AddSeconds(1));
        var c = Guid.CreateVersion7(T0.AddSeconds(2));
        ServerChange[] changes = [List(listId, "Groceries"), Item(a, listId, "A"), Item(b, listId, "B"), Item(c, listId, "C")];
        using var otherConnection = new SqliteConnection("DataSource=:memory:");
        otherConnection.Open();
        var otherStore = NewStore(otherConnection);

        await _store.ApplyPullAsync(Page(changes));
        await otherStore.ApplyPullAsync(Page([.. changes.Reverse()]));
        var first = await NewViewModelAsync(_store);
        var second = await NewViewModelAsync(otherStore);

        Assert.Equal(3, first.Items.Count);
        Assert.Equal(first.Items.Select(i => i.Id), second.Items.Select(i => i.Id));
    }

    // --- The list follows the local data

    [Fact]
    public async Task ItemFromAnotherDevice_AppearsWithoutReload()
    {
        var listId = Guid.CreateVersion7(T0);
        await PullAsync(List(listId, "Groceries"));
        var vm = await NewViewModelAsync();

        await PullAsync(Item(Guid.CreateVersion7(T0.AddMinutes(1)), listId, "Bread"));

        await WaitUntilAsync(() => vm.Items.Count == 1);
        Assert.Equal("Bread", vm.Items[0].Title);
    }

    [Fact]
    public async Task RejectedCreationOfTheList_EmptyStateAgain()
    {
        var vm = await NewViewModelAsync();
        await vm.CreateListCommand.ExecuteAsync(null);
        await vm.ReloadAsync();
        Assert.True(vm.HasList);

        var creation = Assert.Single(await _store.GetPendingAsync(10));
        await _store.ApplyPushResultsAsync([new ChangeResult(creation.ChangeId, ChangeResultStatus.Rejected, null, "forbidden")]);
        await vm.ReloadAsync();

        Assert.False(vm.HasList);
    }

    [Fact]
    public async Task TickOffAnItemThatASyncRemoved_NothingWrittenNoErrorNotShown()
    {
        var listId = Guid.CreateVersion7(T0);
        var itemId = Guid.CreateVersion7(T0.AddMinutes(1));
        await PullAsync(List(listId, "Groceries"), Item(itemId, listId, "Milk"));
        var vm = await NewViewModelAsync();
        var shown = Assert.Single(vm.Items);

        await PullAsync(new ServerChange(++_seq, EntityTypes.TodoItem, itemId, true, null));
        await vm.ToggleItemCommand.ExecuteAsync(shown);
        await vm.ReloadAsync();

        Assert.Empty(await _store.GetPendingAsync(10));
        Assert.Empty(vm.Items);
    }

    [Fact]
    public async Task TwoReloadResultsAppliedInReverseOrder_TheNewerStateWins()
    {
        var listId = Guid.CreateVersion7(T0);
        await PullAsync(List(listId, "Groceries"));
        var ui = new QueueingContext();
        var vm = await NewViewModelAsync(_store, ui); // its first reload result waits in the queue

        await _store.AddItemAsync(listId, "Milk"); // Changed starts another reload
        await vm.ReloadAsync(); // the newest reload
        await WaitUntilAsync(() => ui.Count >= 2);
        ui.RunInReverseOrder(); // newest first, then the stale ones
        ui.RunInReverseOrder(); // anything that was posted late

        Assert.Equal("Milk", Assert.Single(vm.Items).Title);
    }

    private async Task<ListsViewModel> ViewModelWithListAsync()
    {
        await PullAsync(List(Guid.CreateVersion7(T0), "Groceries"));
        return await NewViewModelAsync();
    }

    private async Task<ListsViewModel> ViewModelWithItemsAsync(params string[] titles)
    {
        var listId = Guid.CreateVersion7(T0);
        await PullAsync([List(listId, "Groceries"), .. titles.Select((t, i) => Item(Guid.CreateVersion7(T0.AddSeconds(i + 1)), listId, t))]);
        return await NewViewModelAsync();
    }

    private Task PullAsync(params ServerChange[] changes) => _store.ApplyPullAsync(Page(changes));

    private PullResponse Page(ServerChange[] changes)
    {
        var cursor = changes.Length == 0 ? _seq : changes.Max(c => c.Seq);
        return new PullResponse(changes, cursor, cursor, HasMore: false, ResyncRequired: false);
    }

    private ServerChange List(Guid id, string name, TodoListKind kind = TodoListKind.Shopping, bool isArchived = false, bool isTemplate = false) =>
        new(++_seq, EntityTypes.TodoList, id, false, JsonSerializer.SerializeToElement(new { id, name, kind, isArchived, isTemplate }, WebJson));

    private ServerChange Item(Guid id, Guid listId, string title) =>
        new(++_seq, EntityTypes.TodoItem, id, false, JsonSerializer.SerializeToElement(new { id, listId, title, isDone = false }, WebJson));

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (!condition()) await Task.Delay(20, timeout.Token);
    }

    /// <summary>Plays the UI thread: keeps every post until the test runs it.</summary>
    private sealed class QueueingContext : SynchronizationContext
    {
        private readonly Lock _lock = new();
        private readonly List<(SendOrPostCallback Callback, object? State)> _posts = [];

        public int Count
        {
            get { lock (_lock) return _posts.Count; }
        }

        public override void Post(SendOrPostCallback d, object? state)
        {
            lock (_lock) _posts.Add((d, state));
        }

        public void RunInReverseOrder()
        {
            List<(SendOrPostCallback Callback, object? State)> posts;
            lock (_lock)
            {
                posts = [.. _posts];
                _posts.Clear();
            }
            for (var i = posts.Count - 1; i >= 0; i--) posts[i].Callback(posts[i].State);
        }
    }
}
