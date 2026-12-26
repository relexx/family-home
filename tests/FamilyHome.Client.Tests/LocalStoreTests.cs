using System.Text.Json;
using FamilyHome.Client.Data;
using FamilyHome.Shared.Model;
using FamilyHome.Shared.Sync;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FamilyHome.Client.Tests;

/// <summary>Local store: outbox, server copies, rebuild, push results and pulled pages (client-local-store).</summary>
public sealed class LocalStoreTests : IDisposable
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly LocalStore _store;

    public LocalStoreTests()
    {
        _connection.Open();
        _store = new LocalStore(NewContext);
    }

    private LocalDbContext NewContext() => new(new DbContextOptionsBuilder<LocalDbContext>().UseSqlite(_connection).Options);

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task EnsureCreated_CreatesTheOutboxAndServerCopyTables()
    {
        await using var db = NewContext();
        await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, await db.Outbox.CountAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(0, await db.ServerCopies.CountAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AddItem_WritesTheRowAndOneOutboxEntry()
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);

        var itemId = await _store.AddItemAsync(listId, "Milk");

        var item = await GetItemAsync(itemId);
        Assert.NotNull(item);
        Assert.Equal((listId, "Milk", false), (item.ListId, item.Title, item.IsDone));
        var entry = Assert.Single(await GetOutboxAsync(itemId));
        Assert.Equal((EntityTypes.TodoItem, ChangeOperation.Upsert, 0L), (entry.EntityType, entry.Operation, entry.BaseSeq));
        using var patch = JsonDocument.Parse(entry.PatchJson!);
        Assert.Equal(("Milk", listId), (patch.RootElement.GetProperty("title").GetString(), patch.RootElement.GetProperty("listId").GetGuid()));
    }

    [Fact]
    public async Task SetItemDone_UsesTheCopySeqAsBaseSeq()
    {
        var itemId = Guid.CreateVersion7();
        await SeedItemAsync(Guid.CreateVersion7(), itemId, "Milk", seq: 7);

        await _store.SetItemDoneAsync(itemId, isDone: true);

        var item = await GetItemAsync(itemId);
        Assert.True(item!.IsDone);
        var entry = Assert.Single(await GetOutboxAsync());
        Assert.Equal((EntityTypes.TodoItem, ChangeOperation.Upsert, 7L), (entry.EntityType, entry.Operation, entry.BaseSeq));
        Assert.Equal("""{"isDone":true}""", entry.PatchJson);
    }

    [Fact]
    public async Task AddItem_TitleTooLong_FailsWithoutWriting()
    {
        var error = await Assert.ThrowsAsync<ArgumentException>(() => _store.AddItemAsync(Guid.CreateVersion7(), new string('x', 201)));

        Assert.Contains("invalid-field:title", error.Message);
        Assert.Empty(await GetOutboxAsync());
    }

    [Fact]
    public async Task AddItem_UnknownList_FailsWithoutWriting()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _store.AddItemAsync(Guid.CreateVersion7(), "Milk"));

        Assert.Empty(await GetOutboxAsync());
    }

    [Fact]
    public async Task AddItem_TitleIsTrimmedInTheRow()
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);

        var itemId = await _store.AddItemAsync(listId, "  Milk  ");

        Assert.Equal("Milk", (await GetItemAsync(itemId))!.Title);
    }

    [Fact]
    public async Task DeleteList_RemovesTheListRowAndWritesOneEntry()
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        var itemId = await _store.AddItemAsync(listId, "Milk");

        await _store.DeleteListAsync(listId);

        Assert.Null(await GetListAsync(listId));
        Assert.NotNull(await GetItemAsync(itemId));
        var entries = await GetOutboxAsync(listId);
        var delete = Assert.Single(entries, e => e.Operation == ChangeOperation.Delete);
        Assert.Null(delete.PatchJson);
        Assert.Equal(0L, delete.BaseSeq);
    }

    [Fact]
    public async Task Changed_FiresAfterCommittedWritesButNotAfterRejectedInput()
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        var fired = 0;
        _store.Changed += (_, _) => fired++;

        await _store.AddItemAsync(listId, "Milk");
        Assert.Equal(1, fired);

        await Assert.ThrowsAsync<ArgumentException>(() => _store.AddItemAsync(listId, new string('x', 201)));
        Assert.Equal(1, fired);
    }

    [Fact]
    public async Task GetPending_ReturnsCreationBeforeTheTickWrittenInSameMillisecond()
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        var itemId = await _store.AddItemAsync(listId, "Milk");
        await _store.SetItemDoneAsync(itemId, isDone: true);

        var pending = (await _store.GetPendingAsync(10)).Where(c => c.EntityId == itemId).ToList();

        Assert.Equal(2, pending.Count);
        Assert.True(pending[0].Patch!.Value.TryGetProperty("title", out _));
        Assert.True(pending[1].Patch!.Value.TryGetProperty("isDone", out _));
    }

    [Fact]
    public async Task CreationAccepted_OutboxEmptyCopyAtSeqRowUnchanged()
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        var itemId = await _store.AddItemAsync(listId, "Milk");
        var creation = Assert.Single(await _store.GetPendingAsync(10), c => c.EntityId == itemId);

        await _store.ApplyPushResultsAsync([new ChangeResult(creation.ChangeId, ChangeResultStatus.Accepted, 5, null)]);

        Assert.Empty(await GetOutboxAsync(itemId));
        Assert.Equal(5, (await GetCopyAsync(EntityTypes.TodoItem, itemId))!.Seq);
        var item = await GetItemAsync(itemId);
        Assert.Equal(("Milk", false), (item!.Title, item.IsDone));
    }

    [Fact]
    public async Task TickRejected_RowAsInServerCopy()
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        var itemId = await _store.AddItemAsync(listId, "Milk");
        var creation = Assert.Single(await _store.GetPendingAsync(10), c => c.EntityId == itemId);
        await _store.ApplyPushResultsAsync([new ChangeResult(creation.ChangeId, ChangeResultStatus.Accepted, 5, null)]);

        await _store.SetItemDoneAsync(itemId, isDone: true);
        var tick = Assert.Single(await _store.GetPendingAsync(10), c => c.EntityId == itemId);

        await _store.ApplyPushResultsAsync([new ChangeResult(tick.ChangeId, ChangeResultStatus.Rejected, null, "forbidden")]);

        Assert.Empty(await GetOutboxAsync(itemId));
        Assert.False((await GetItemAsync(itemId))!.IsDone);
    }

    [Fact]
    public async Task CreationRejectedWithTickPending_RowRemovedAndOutboxNotBlocked()
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        var itemId = await _store.AddItemAsync(listId, "Milk");
        await _store.SetItemDoneAsync(itemId, isDone: true);
        var pending = (await _store.GetPendingAsync(10)).Where(c => c.EntityId == itemId).ToList();
        Assert.Equal(2, pending.Count);

        await _store.ApplyPushResultsAsync([
            new ChangeResult(pending[0].ChangeId, ChangeResultStatus.Rejected, null, "forbidden"),
            new ChangeResult(pending[1].ChangeId, ChangeResultStatus.Rejected, null, "not-found")]);

        Assert.Null(await GetItemAsync(itemId));
        Assert.Empty(await GetOutboxAsync(itemId));
    }

    [Fact]
    public async Task CreationRejected_TickStillPending_RowStaysRemoved()
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        var itemId = await _store.AddItemAsync(listId, "Milk");
        await _store.SetItemDoneAsync(itemId, isDone: true);
        var creation = (await _store.GetPendingAsync(10)).First(c => c.EntityId == itemId);

        await _store.ApplyPushResultsAsync([new ChangeResult(creation.ChangeId, ChangeResultStatus.Rejected, null, "deleted")]);

        Assert.Null(await GetItemAsync(itemId));
        Assert.Single(await GetOutboxAsync(itemId));
    }

    [Fact]
    public async Task CreationRejected_RowRemoved()
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        var itemId = await _store.AddItemAsync(listId, "Milk");
        var creation = Assert.Single(await _store.GetPendingAsync(10), c => c.EntityId == itemId);

        await _store.ApplyPushResultsAsync([new ChangeResult(creation.ChangeId, ChangeResultStatus.Rejected, null, "forbidden")]);

        Assert.Null(await GetItemAsync(itemId));
        Assert.Empty(await GetOutboxAsync(itemId));
    }

    [Fact]
    public async Task AcceptedDelete_RemovesServerCopyAndRow()
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        var itemId = await _store.AddItemAsync(listId, "Milk");
        var creation = Assert.Single(await _store.GetPendingAsync(10), c => c.EntityId == itemId);
        await _store.ApplyPushResultsAsync([new ChangeResult(creation.ChangeId, ChangeResultStatus.Accepted, 5, null)]);

        await _store.DeleteItemAsync(itemId);
        var delete = Assert.Single(await _store.GetPendingAsync(10), c => c.EntityId == itemId);

        await _store.ApplyPushResultsAsync([new ChangeResult(delete.ChangeId, ChangeResultStatus.Accepted, 6, null)]);

        Assert.Null(await GetCopyAsync(EntityTypes.TodoItem, itemId));
        Assert.Null(await GetItemAsync(itemId));
        Assert.Empty(await GetOutboxAsync(itemId));
    }

    [Fact]
    public async Task TickAccepted_CopyTakesTheTickAtTheNewSeq()
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        var itemId = await _store.AddItemAsync(listId, "Milk");
        var creation = Assert.Single(await _store.GetPendingAsync(10), c => c.EntityId == itemId);
        await _store.ApplyPushResultsAsync([new ChangeResult(creation.ChangeId, ChangeResultStatus.Accepted, 5, null)]);
        await _store.SetItemDoneAsync(itemId, isDone: true);
        var tick = Assert.Single(await _store.GetPendingAsync(10), c => c.EntityId == itemId);

        await _store.ApplyPushResultsAsync([new ChangeResult(tick.ChangeId, ChangeResultStatus.Accepted, 7, null)]);

        Assert.Empty(await GetOutboxAsync(itemId));
        var copy = await GetCopyAsync(EntityTypes.TodoItem, itemId);
        Assert.Equal(7, copy!.Seq);
        var copied = JsonSerializer.Deserialize<TodoItem>(copy.Json, WebJson)!;
        Assert.Equal(("Milk", true, 7L), (copied.Title, copied.IsDone, copied.Seq));
        Assert.True((await GetItemAsync(itemId))!.IsDone);
    }

    [Theory]
    [InlineData(ChangeResultStatus.Accepted)]
    [InlineData(ChangeResultStatus.Merged)]
    public async Task TickConfirmedWithoutSeq_EntryLeaves_CopyStays(ChangeResultStatus status)
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        var itemId = await _store.AddItemAsync(listId, "Milk");
        var creation = Assert.Single(await _store.GetPendingAsync(10), c => c.EntityId == itemId);
        await _store.ApplyPushResultsAsync([new ChangeResult(creation.ChangeId, ChangeResultStatus.Accepted, 5, null)]);
        await _store.SetItemDoneAsync(itemId, isDone: true);
        var tick = Assert.Single(await _store.GetPendingAsync(10), c => c.EntityId == itemId);

        await _store.ApplyPushResultsAsync([new ChangeResult(tick.ChangeId, status, null, null)]);

        Assert.Empty(await GetOutboxAsync(itemId));
        var copy = await GetCopyAsync(EntityTypes.TodoItem, itemId);
        Assert.Equal(5, copy!.Seq);
        Assert.False(JsonSerializer.Deserialize<TodoItem>(copy.Json, WebJson)!.IsDone);
    }

    [Fact]
    public async Task TickAcceptedBeforeItsCreation_WritesNoCopy_CreationStaysPending()
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        var itemId = await _store.AddItemAsync(listId, "Milk");
        await _store.SetItemDoneAsync(itemId, isDone: true);
        var entries = await _store.GetPendingAsync(10);
        var tick = entries.Last(c => c.EntityId == itemId);

        await _store.ApplyPushResultsAsync([new ChangeResult(tick.ChangeId, ChangeResultStatus.Accepted, 7, null)]);

        Assert.Null(await GetCopyAsync(EntityTypes.TodoItem, itemId));
        Assert.Single(await GetOutboxAsync(itemId));
        Assert.Equal("Milk", (await GetItemAsync(itemId))!.Title);
    }

    [Fact]
    public async Task PushResultForUnknownChangeId_ChangesNothing()
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        var itemId = await _store.AddItemAsync(listId, "Milk");
        var before = (await GetOutboxAsync()).Select(e => e.ChangeId).ToList();

        await _store.ApplyPushResultsAsync([new ChangeResult(Guid.CreateVersion7(), ChangeResultStatus.Accepted, 3, null)]);

        Assert.Equal(before, (await GetOutboxAsync()).Select(e => e.ChangeId).ToList());
        Assert.NotNull(await GetItemAsync(itemId));
        Assert.Null(await GetCopyAsync(EntityTypes.TodoItem, itemId));
    }

    [Fact]
    public async Task PageApplied_ListAndTwoItems_ServerStateAndCursorTwelve()
    {
        var listId = Guid.CreateVersion7();
        var doneItemId = Guid.CreateVersion7();
        var openItemId = Guid.CreateVersion7();
        var doneAt = new DateTimeOffset(2026, 1, 15, 10, 30, 0, TimeSpan.Zero);
        var doneBy = Guid.CreateVersion7();

        await _store.ApplyPullAsync(Page(12,
            Change(10, EntityTypes.TodoList, listId, new { id = listId, name = "Groceries", kind = TodoListKind.Shopping }),
            Change(11, EntityTypes.TodoItem, doneItemId, new { id = doneItemId, listId, title = "Milk", isDone = true, doneAt, doneBy }),
            Change(12, EntityTypes.TodoItem, openItemId, new { id = openItemId, listId, title = "Bread", isDone = false })));

        var list = await GetListAsync(listId);
        Assert.NotNull(list);
        Assert.Equal("Groceries", list!.Name);
        var done = await GetItemAsync(doneItemId);
        Assert.NotNull(done);
        Assert.Equal("Milk", done!.Title);
        Assert.True(done.IsDone);
        Assert.NotNull(done.DoneAt);
        Assert.Equal(doneAt, done.DoneAt!.Value);
        Assert.NotNull(done.DoneBy);
        Assert.Equal(doneBy, done.DoneBy!.Value);
        var open = await GetItemAsync(openItemId);
        Assert.NotNull(open);
        Assert.Equal(("Bread", false), (open!.Title, open.IsDone));
        Assert.Equal(12, await _store.GetCursorAsync());
        Assert.Empty(await GetOutboxAsync());
    }

    [Fact]
    public async Task PulledRename_DoesNotUndoUnsentTick()
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        var itemId = await _store.AddItemAsync(listId, "Milk");
        var creation = Assert.Single(await _store.GetPendingAsync(10), c => c.EntityId == itemId);
        await _store.ApplyPushResultsAsync([new ChangeResult(creation.ChangeId, ChangeResultStatus.Accepted, 5, null)]);
        await _store.SetItemDoneAsync(itemId, isDone: true);

        await _store.ApplyPullAsync(Page(6,
            Change(6, EntityTypes.TodoItem, itemId, new { id = itemId, listId, title = "Skimmed Milk", isDone = false })));

        var item = await GetItemAsync(itemId);
        Assert.Equal("Skimmed Milk", item!.Title);
        Assert.True(item.IsDone);
        var entry = Assert.Single(await GetOutboxAsync(itemId));
        Assert.Equal((ChangeOperation.Upsert, 5L), (entry.Operation, entry.BaseSeq));
        using var patch = JsonDocument.Parse(entry.PatchJson!);
        Assert.True(patch.RootElement.GetProperty("isDone").GetBoolean());
        Assert.Equal(6, (await GetCopyAsync(EntityTypes.TodoItem, itemId))!.Seq);
    }

    [Fact]
    public async Task OlderStateArrivesLate_CopyAndRowStayUnchanged()
    {
        var listId = Guid.CreateVersion7();
        var itemId = Guid.CreateVersion7();
        await SeedItemAsync(listId, itemId, "Milk", seq: 6);

        await _store.ApplyPullAsync(Page(4,
            Change(4, EntityTypes.TodoItem, itemId, new { id = itemId, listId, title = "Butter", isDone = false })));

        Assert.Equal("Milk", (await GetItemAsync(itemId))!.Title);
        Assert.Equal(6, (await GetCopyAsync(EntityTypes.TodoItem, itemId))!.Seq);
    }

    [Fact]
    public async Task TombstoneWhileTickUnsent_RemovesRowCopyAndEntry()
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        var itemId = await _store.AddItemAsync(listId, "Milk");
        var creation = Assert.Single(await _store.GetPendingAsync(10), c => c.EntityId == itemId);
        await _store.ApplyPushResultsAsync([new ChangeResult(creation.ChangeId, ChangeResultStatus.Accepted, 5, null)]);
        await _store.SetItemDoneAsync(itemId, isDone: true);

        await _store.ApplyPullAsync(Page(6, Tombstone(6, EntityTypes.TodoItem, itemId)));

        Assert.Null(await GetItemAsync(itemId));
        Assert.Null(await GetCopyAsync(EntityTypes.TodoItem, itemId));
        Assert.Empty(await GetOutboxAsync(itemId));
    }

    [Fact]
    public async Task MalformedPullChanges_AreSkippedAndCursorAdvances()
    {
        var listId = Guid.CreateVersion7();
        var goodItemId = Guid.CreateVersion7();
        var missingStateId = Guid.CreateVersion7();
        var unreadableId = Guid.CreateVersion7();

        await _store.ApplyPullAsync(Page(30,
            Change(27, EntityTypes.Person, Guid.CreateVersion7(), new { id = Guid.CreateVersion7() }),
            new ServerChange(28, EntityTypes.TodoItem, missingStateId, IsDeleted: false, Entity: null),
            Change(29, EntityTypes.TodoItem, unreadableId, 42),
            Change(30, EntityTypes.TodoItem, goodItemId, new { id = goodItemId, listId, title = "Milk", isDone = false })));

        Assert.NotNull(await GetItemAsync(goodItemId));
        Assert.Null(await GetItemAsync(missingStateId));
        Assert.Null(await GetItemAsync(unreadableId));
        Assert.Equal(30, await _store.GetCursorAsync());
    }

    [Fact]
    public async Task PullStateWithAnotherId_IsSkippedAndCursorAdvances()
    {
        var listId = Guid.CreateVersion7();
        var idA = Guid.CreateVersion7();
        var idB = Guid.CreateVersion7();
        await SeedItemAsync(listId, idA, "Milk", seq: 6);
        await SeedItemAsync(listId, idB, "Bread", seq: 6);

        await _store.ApplyPullAsync(Page(10,
            Change(10, EntityTypes.TodoItem, idA, new { id = idB, listId, title = "Butter", isDone = false })));

        Assert.Equal("Milk", (await GetItemAsync(idA))!.Title);
        Assert.Equal("Bread", (await GetItemAsync(idB))!.Title);
        Assert.Equal(6, (await GetCopyAsync(EntityTypes.TodoItem, idA))!.Seq);
        Assert.Equal(6, (await GetCopyAsync(EntityTypes.TodoItem, idB))!.Seq);
        Assert.Equal(10, await _store.GetCursorAsync());
    }

    [Fact]
    public async Task LowerCursor_DoesNotMoveCursorBack()
    {
        await _store.ApplyPullAsync(Page(12));
        await _store.ApplyPullAsync(Page(5));

        Assert.Equal(12, await _store.GetCursorAsync());
    }

    [Fact]
    public async Task GetShoppingLists_OnlyActiveShoppingListsLowestIdFirst()
    {
        var t = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        var older = Guid.CreateVersion7(t);
        var newer = Guid.CreateVersion7(t.AddMinutes(1));
        var general = Guid.CreateVersion7(t.AddMinutes(-3));
        var archived = Guid.CreateVersion7(t.AddMinutes(-2));
        var template = Guid.CreateVersion7(t.AddMinutes(-1));

        await _store.ApplyPullAsync(Page(5,
            Change(1, EntityTypes.TodoList, newer, new { id = newer, name = "B", kind = TodoListKind.Shopping }),
            Change(2, EntityTypes.TodoList, general, new { id = general, name = "Chores", kind = TodoListKind.General }),
            Change(3, EntityTypes.TodoList, archived, new { id = archived, name = "Old", kind = TodoListKind.Shopping, isArchived = true }),
            Change(4, EntityTypes.TodoList, template, new { id = template, name = "Party", kind = TodoListKind.Shopping, isTemplate = true }),
            Change(5, EntityTypes.TodoList, older, new { id = older, name = "A", kind = TodoListKind.Shopping })));

        var lists = await _store.GetShoppingListsAsync();

        Assert.Equal([older, newer], lists.Select(l => l.Id));
    }

    [Fact]
    public async Task GetItems_OpenBeforeDoneEachByIdOnlyOfTheList()
    {
        var t = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        var listId = Guid.CreateVersion7(t);
        var otherListId = Guid.CreateVersion7(t.AddSeconds(1));
        var milk = Guid.CreateVersion7(t.AddSeconds(2));
        var bread = Guid.CreateVersion7(t.AddSeconds(3));
        var eggs = Guid.CreateVersion7(t.AddSeconds(4));
        var other = Guid.CreateVersion7(t.AddSeconds(5));

        await _store.ApplyPullAsync(Page(4,
            Change(1, EntityTypes.TodoItem, eggs, new { id = eggs, listId, title = "Eggs", isDone = false }),
            Change(2, EntityTypes.TodoItem, milk, new { id = milk, listId, title = "Milk", isDone = true }),
            Change(3, EntityTypes.TodoItem, bread, new { id = bread, listId, title = "Bread", isDone = false }),
            Change(4, EntityTypes.TodoItem, other, new { id = other, listId = otherListId, title = "Nails", isDone = false })));

        var items = await _store.GetItemsAsync(listId);

        Assert.Equal(["Bread", "Eggs", "Milk"], items.Select(i => i.Title), StringComparer.Ordinal);
    }

    [Fact]
    public async Task LocalChangeWritten_OncePerLocalWrite_NotForRejectedInputPushResultsOrPulls()
    {
        var fired = 0;
        _store.LocalChangeWritten += (_, _) => fired++;

        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        Assert.Equal(1, fired);
        var itemId = await _store.AddItemAsync(listId, "Milk");
        Assert.Equal(2, fired);
        await _store.SetItemDoneAsync(itemId, isDone: true);
        Assert.Equal(3, fired);
        await _store.DeleteItemAsync(itemId);
        Assert.Equal(4, fired);
        await _store.DeleteListAsync(listId);
        Assert.Equal(5, fired);

        await Assert.ThrowsAsync<ArgumentException>(() => _store.AddListAsync("", TodoListKind.Shopping));
        Assert.Equal(5, fired);

        var pending = await _store.GetPendingAsync(10);
        await _store.ApplyPushResultsAsync([.. pending.Select(c => new ChangeResult(c.ChangeId, ChangeResultStatus.Accepted, null, null))]);
        var pulledId = Guid.CreateVersion7();
        await _store.ApplyPullAsync(Page(1, Change(1, EntityTypes.TodoList, pulledId, new { id = pulledId, name = "Pulled", kind = TodoListKind.Shopping })));
        Assert.Equal(5, fired);
    }

    private static ServerChange Change<T>(long seq, string entityType, Guid entityId, T state) =>
        new(seq, entityType, entityId, false, JsonSerializer.SerializeToElement(state, WebJson));

    private static ServerChange Tombstone(long seq, string entityType, Guid entityId) =>
        new(seq, entityType, entityId, true, null);

    private static PullResponse Page(long cursor, params ServerChange[] changes) =>
        new(changes, cursor, cursor, HasMore: false, ResyncRequired: false);

    /// <summary>Simulates the state the server already confirmed: a visible row and a server copy at <paramref name="seq"/>.</summary>
    private async Task SeedItemAsync(Guid listId, Guid itemId, string title, long seq)
    {
        await using var db = NewContext();
        await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        var item = new TodoItem { Id = itemId, ListId = listId, Title = title, Seq = seq };
        db.TodoItems.Add(item);
        db.ServerCopies.Add(new ServerCopy { EntityType = EntityTypes.TodoItem, EntityId = itemId, Seq = seq, Json = JsonSerializer.Serialize(item, WebJson) });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<TodoList?> GetListAsync(Guid id)
    {
        await using var db = NewContext();
        return await db.TodoLists.FirstOrDefaultAsync(l => l.Id == id, TestContext.Current.CancellationToken);
    }

    private async Task<TodoItem?> GetItemAsync(Guid id)
    {
        await using var db = NewContext();
        return await db.TodoItems.FirstOrDefaultAsync(i => i.Id == id, TestContext.Current.CancellationToken);
    }

    private async Task<ServerCopy?> GetCopyAsync(string entityType, Guid entityId)
    {
        await using var db = NewContext();
        return await db.ServerCopies.FirstOrDefaultAsync(
            c => c.EntityType == entityType && c.EntityId == entityId, TestContext.Current.CancellationToken);
    }

    private async Task<List<PendingChange>> GetOutboxAsync(Guid? entityId = null)
    {
        await using var db = NewContext();
        await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        IQueryable<PendingChange> query = db.Outbox;
        if (entityId is { } id) query = query.Where(o => o.EntityId == id);
        return await query.OrderBy(o => o.Position).ToListAsync(TestContext.Current.CancellationToken);
    }
}
