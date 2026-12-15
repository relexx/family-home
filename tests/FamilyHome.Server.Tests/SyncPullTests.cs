using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using FamilyHome.Server.Data;
using FamilyHome.Server.Sync;
using FamilyHome.Shared.Model;
using FamilyHome.Shared.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyHome.Server.Tests;

/// <summary>Pull of <c>todoList</c> and <c>todoItem</c>: cursor, current state, filtering by permissions, tombstones.</summary>
public sealed class SyncPullTests : IDisposable
{
    private readonly TestServerFactory _factory = new();
    private readonly X509Certificate2 _parent;
    private readonly X509Certificate2 _child;
    private readonly Guid _parentAccount;
    private readonly Guid _childAccount;

    public SyncPullTests()
    {
        (_parent, _parentAccount) = _factory.CreateRegisteredDevice(Role.Parent);
        (_child, _childAccount) = _factory.CreateRegisteredDevice(Role.Child);
    }

    [Fact]
    public async Task Child_PullsAFamilyListWithItsItems_FullCurrentState()
    {
        var listId = Guid.CreateVersion7();
        var milkId = Guid.CreateVersion7();
        var breadId = Guid.CreateVersion7();
        var pushed = await PushOkAsync(_parent,
            CreateList(listId, "Groceries", TodoListKind.Shopping),
            CreateItem(milkId, listId, "Milk"),
            CreateItem(breadId, listId, "Bread"));

        var pull = await PullOkAsync(_child, 0);

        Assert.Equal(3, pull.Changes.Count);
        Assert.Equal((pushed.LatestSeq, false), (pull.Cursor, pull.HasMore));

        var list = pull.Changes[0];
        Assert.Equal((EntityTypes.TodoList, listId, false), (list.EntityType, list.EntityId, list.IsDeleted));
        var listJson = list.Entity!.Value;
        Assert.Equal(("Groceries", (int)TodoListKind.Shopping, list.Seq, _parentAccount),
            (listJson.GetProperty("name").GetString(), listJson.GetProperty("kind").GetInt32(),
             listJson.GetProperty("seq").GetInt64(), listJson.GetProperty("createdBy").GetGuid()));
        Assert.Equal(_parentAccount, listJson.GetProperty("updatedBy").GetGuid());
        Assert.NotEqual(JsonValueKind.Null, listJson.GetProperty("createdAt").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, listJson.GetProperty("updatedAt").ValueKind);

        foreach (var (change, id, title) in new[] { (pull.Changes[1], milkId, "Milk"), (pull.Changes[2], breadId, "Bread") })
        {
            Assert.Equal((EntityTypes.TodoItem, id, false), (change.EntityType, change.EntityId, change.IsDeleted));
            var json = change.Entity!.Value;
            Assert.Equal((title, listId, false, change.Seq),
                (json.GetProperty("title").GetString(), json.GetProperty("listId").GetGuid(),
                 json.GetProperty("isDone").GetBoolean(), json.GetProperty("seq").GetInt64()));
            Assert.Equal((JsonValueKind.Null, JsonValueKind.Null), (json.GetProperty("doneAt").ValueKind, json.GetProperty("doneBy").ValueKind));
            Assert.NotEqual(JsonValueKind.Null, json.GetProperty("createdAt").ValueKind);
            Assert.NotEqual(JsonValueKind.Null, json.GetProperty("updatedAt").ValueKind);
        }
    }

    [Fact]
    public async Task SameItemCreatedRenamedAndTicked_OneChangeWithTheLastStateAndSeq()
    {
        var listId = Guid.CreateVersion7();
        var itemId = Guid.CreateVersion7();
        await PushOkAsync(_parent, CreateList(listId, "Chores"), CreateItem(itemId, listId, "Dishes"));
        await PushOkAsync(_parent, Upsert(EntityTypes.TodoItem, itemId, """{"title":"Butter"}"""));
        var tick = await PushOkAsync(_child, Upsert(EntityTypes.TodoItem, itemId, """{"isDone":true}"""));

        var pull = await PullOkAsync(_child, 0);

        Assert.Equal(2, pull.Changes.Count);
        Assert.Equal(EntityTypes.TodoList, pull.Changes[0].EntityType);
        var item = pull.Changes[1];
        Assert.Equal((EntityTypes.TodoItem, itemId, tick.Results[0].Seq!.Value), (item.EntityType, item.EntityId, item.Seq));
        var json = item.Entity!.Value;
        Assert.Equal(("Butter", true), (json.GetProperty("title").GetString(), json.GetProperty("isDone").GetBoolean()));
        Assert.Equal(_childAccount, json.GetProperty("doneBy").GetGuid());
        Assert.NotEqual(JsonValueKind.Null, json.GetProperty("doneAt").ValueKind);
    }

    [Fact]
    public async Task NothingNew_EmptyChanges_CursorIsSince()
    {
        var pushed = await PushOkAsync(_parent, CreateList(Guid.CreateVersion7(), "Groceries"));

        var pull = await PullOkAsync(_parent, pushed.LatestSeq);

        Assert.Empty(pull.Changes);
        Assert.Equal((pushed.LatestSeq, false), (pull.Cursor, pull.HasMore));
    }

    [Fact]
    public async Task FamilyListDeleted_ChildGetsTombstonesForListAndItem()
    {
        var listId = Guid.CreateVersion7();
        var itemId = Guid.CreateVersion7();
        var created = await PushOkAsync(_parent, CreateList(listId, "Groceries"), CreateItem(itemId, listId, "Milk"));
        var deleted = await PushOkAsync(_parent, Change(EntityTypes.TodoList, listId, ChangeOperation.Delete, null));

        var pull = await PullOkAsync(_child, created.LatestSeq);

        Assert.Equal(2, pull.Changes.Count);
        Assert.Equal((EntityTypes.TodoList, EntityTypes.TodoItem), (pull.Changes[0].EntityType, pull.Changes[1].EntityType));
        Assert.Equal((deleted.Results[0].Seq!.Value, deleted.LatestSeq), (pull.Changes[0].Seq, pull.Changes[1].Seq));
        Assert.All(pull.Changes, c => Assert.True(c.IsDeleted));
        Assert.All(pull.Changes, c => Assert.Null(c.Entity));
        Assert.Equal(deleted.LatestSeq, pull.Cursor);
    }

    [Fact]
    public async Task ParentsOnlyList_ParentSeesListAndItem_ChildSeesNeither()
    {
        var listId = Guid.CreateVersion7();
        var itemId = Guid.CreateVersion7();
        await PushOkAsync(_parent, CreateList(listId, "Presents", TodoListKind.Shopping));
        await SetParentsOnlyAsync(listId);
        await PushOkAsync(_parent, CreateItem(itemId, listId, "Bike"));

        var parentPull = await PullOkAsync(_parent, 0);
        Assert.Equal(2, parentPull.Changes.Count);

        var childPull = await PullOkAsync(_child, 0);
        Assert.Empty(childPull.Changes);
        Assert.Equal((parentPull.Cursor, false), (childPull.Cursor, childPull.HasMore));
    }

    [Fact]
    public async Task PageOfInvisibleEntries_CursorAdvances_HasMore()
    {
        var listId = Guid.CreateVersion7();
        var itemId = Guid.CreateVersion7();
        await PushOkAsync(_parent, CreateList(listId, "Presents"));
        await SetParentsOnlyAsync(listId);
        await PushOkAsync(_parent, CreateItem(itemId, listId, "Bike"));
        await PushOkAsync(_parent, CreateList(Guid.CreateVersion7(), "Groceries"));

        var pull = await PullOkAsync(_child, 0, limit: 2);

        Assert.Empty(pull.Changes);
        Assert.Equal((2, true), (pull.Cursor, pull.HasMore));
    }

    [Fact]
    public async Task ParentsOnlyListDeleted_ChildGetsNothing()
    {
        var listId = Guid.CreateVersion7();
        var itemId = Guid.CreateVersion7();
        await PushOkAsync(_parent, CreateList(listId, "Presents"));
        await SetParentsOnlyAsync(listId);
        await PushOkAsync(_parent, CreateItem(itemId, listId, "Bike"));
        await PushOkAsync(_parent, Change(EntityTypes.TodoList, listId, ChangeOperation.Delete, null));

        var pull = await PullOkAsync(_child, 0);

        Assert.Empty(pull.Changes);
        await using var db = Db();
        Assert.True((await db.TodoLists.SingleAsync(Ct)).IsDeleted);
    }

    [Fact]
    public async Task AdminOnlyAccount_Is403()
    {
        var (admin, _) = _factory.CreateRegisteredDevice(Role.None, isAdmin: true);
        using (admin)
        {
            var context = await SendPullAsync(admin, 0);
            Assert.Equal(403, context.Response.StatusCode);
        }
    }

    [Fact]
    public async Task NegativeSince_Is400()
    {
        var context = await SendPullAsync(_child, -1);
        Assert.Equal(400, context.Response.StatusCode);
    }

    [Fact]
    public async Task EntryOfTypeWithoutPullSupport_IsSkipped_CursorAdvancesPastIt()
    {
        var listId = Guid.CreateVersion7();
        var itemId = Guid.CreateVersion7();
        await PushOkAsync(_parent, CreateList(listId, "Groceries"));
        var eventSeq = await InsertEventEntryAsync();
        await PushOkAsync(_parent, CreateItem(itemId, listId, "Milk"));

        var pull = await PullOkAsync(_child, 0);

        Assert.DoesNotContain(pull.Changes, c => string.Equals(c.EntityType, EntityTypes.Event, StringComparison.Ordinal));
        Assert.Equal(2, pull.Changes.Count);
        Assert.Equal((eventSeq + 1, eventSeq + 1), (pull.LatestSeq, pull.Cursor));
    }

    [Fact]
    public async Task LimitAboveTheMaximum_ExaminesAtMost500()
    {
        // 501 entries in six pushes of at most SyncService.MaxPushChanges changes
        for (var push = 0; push < 6; push++)
        {
            var count = push < 5 ? SyncService.MaxPushChanges : 1;
            var changes = Enumerable.Range(0, count)
                .Select(i => CreateList(Guid.CreateVersion7(), $"List {push}-{i}"))
                .ToArray();
            await PushOkAsync(_parent, changes);
        }

        var pull = await PullOkAsync(_child, 0, limit: 10000);

        Assert.Equal(500, pull.Changes.Count);
        Assert.Equal((500, true), (pull.Cursor, pull.HasMore));
    }

    public void Dispose()
    {
        _parent.Dispose();
        _child.Dispose();
        _factory.Dispose();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ClientChange Change(string type, Guid id, ChangeOperation operation, string? patch) =>
        new(Guid.CreateVersion7(), type, id, operation, patch is null ? null : JsonDocument.Parse(patch).RootElement.Clone(), 0,
            DateTimeOffset.UnixEpoch);

    private static ClientChange Upsert(string type, Guid id, string patch) => Change(type, id, ChangeOperation.Upsert, patch);

    private static ClientChange CreateList(Guid id, string name, TodoListKind kind = TodoListKind.General) =>
        Upsert(EntityTypes.TodoList, id, JsonSerializer.Serialize(new { name, kind = (int)kind }));

    private static ClientChange CreateItem(Guid id, Guid listId, string title) =>
        Upsert(EntityTypes.TodoItem, id, JsonSerializer.Serialize(new { listId, title }));

    /// <summary>The device ID is the subject CN of the device certificate.</summary>
    private static Guid DeviceIdOf(X509Certificate2 cert) => Guid.Parse(cert.GetNameInfo(X509NameType.SimpleName, forIssuer: false));

    private Task<Microsoft.AspNetCore.Http.HttpContext> PushAsync(X509Certificate2 cert, Guid deviceId, IReadOnlyList<ClientChange> changes) =>
        _factory.SendViaProxyAsync("/api/v1/sync/push", cert, TestServerFactory.ProxyAddress, method: "POST",
            jsonBody: JsonSerializer.Serialize(new PushRequest(deviceId, changes), JsonSerializerOptions.Web));

    private async Task<PushResponse> PushOkAsync(X509Certificate2 cert, params ClientChange[] changes)
    {
        var context = await PushAsync(cert, DeviceIdOf(cert), changes);
        Assert.Equal(200, context.Response.StatusCode);
        return (await JsonSerializer.DeserializeAsync<PushResponse>(context.Response.Body, JsonSerializerOptions.Web, Ct))!;
    }

    private Task<Microsoft.AspNetCore.Http.HttpContext> SendPullAsync(X509Certificate2 cert, long since, int? limit = null) =>
        _factory.SendViaProxyAsync($"/api/v1/sync/pull?since={since}" + (limit is null ? "" : $"&limit={limit}"),
            cert, TestServerFactory.ProxyAddress);

    private async Task<PullResponse> PullOkAsync(X509Certificate2 cert, long since, int? limit = null)
    {
        var context = await SendPullAsync(cert, since, limit);
        Assert.Equal(200, context.Response.StatusCode);
        return (await JsonSerializer.DeserializeAsync<PullResponse>(context.Response.Body, JsonSerializerOptions.Web, Ct))!;
    }

    private FamilyHomeDbContext Db() => _factory.Services.CreateScope().ServiceProvider.GetRequiredService<FamilyHomeDbContext>();

    private async Task SetParentsOnlyAsync(Guid listId)
    {
        // Not settable through the sync yet (visibility comes with 0267980f); set directly for the permission test
        await using var db = Db();
        await db.TodoLists.Where(l => l.Id == listId).ExecuteUpdateAsync(s => s.SetProperty(l => l.ParentsOnly, true), Ct);
    }

    private async Task<long> InsertEventEntryAsync()
    {
        // No push can create an event entry yet; insert one directly to check that pull skips unknown types
        await using var db = Db();
        var counter = await db.SequenceCounter.SingleAsync(Ct);
        var seq = ++counter.LastSeq;
        db.ChangeLog.Add(new ChangeLogEntry
        {
            Seq = seq,
            EntityType = EntityTypes.Event,
            EntityId = Guid.CreateVersion7(),
            AccountId = _parentAccount,
            At = DateTimeOffset.UnixEpoch,
        });
        await db.SaveChangesAsync(Ct);
        return seq;
    }
}
