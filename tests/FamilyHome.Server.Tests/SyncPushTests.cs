using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using FamilyHome.Server.Data;
using FamilyHome.Shared.Model;
using FamilyHome.Shared.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyHome.Server.Tests;

/// <summary>Push of <c>todoList</c> and <c>todoItem</c>: validation, permissions, Seq, change log, idempotency.</summary>
public sealed class SyncPushTests : IDisposable
{
    private readonly TestServerFactory _factory = new();
    private readonly X509Certificate2 _parent;
    private readonly X509Certificate2 _child;
    private readonly Guid _parentAccount;
    private readonly Guid _childAccount;

    public SyncPushTests()
    {
        (_parent, _parentAccount) = _factory.CreateRegisteredDevice(Role.Parent);
        (_child, _childAccount) = _factory.CreateRegisteredDevice(Role.Child);
    }

    [Fact]
    public async Task Parent_CreatesListAndItem_WithIncreasingSeq_AndTwoLogEntries()
    {
        var (listId, itemId) = (Guid.CreateVersion7(), Guid.CreateVersion7());

        var response = await PushOkAsync(_parent, CreateList(listId, "Groceries", TodoListKind.Shopping), CreateItem(itemId, listId, "Milk"));

        Assert.All(response.Results, r => Assert.Equal(ChangeResultStatus.Accepted, r.Status));
        Assert.True(response.Results[0].Seq < response.Results[1].Seq);
        Assert.Equal(response.Results[1].Seq, response.LatestSeq);
        await using var db = Db();
        Assert.Equal(2, await db.ChangeLog.CountAsync(Ct));
        var item = await db.TodoItems.SingleAsync(Ct);
        Assert.Equal((response.Results[1].Seq!.Value, _parentAccount, (Guid?)_parentAccount), (item.Seq, item.CreatedBy!.Value, item.UpdatedBy));
    }

    [Fact]
    public async Task SamePushAgain_ReturnsTheSameSeq_AndWritesNothing()
    {
        var changes = new[] { CreateList(Guid.CreateVersion7(), "Groceries"), };

        var first = await PushOkAsync(_parent, changes);
        var second = await PushOkAsync(_parent, changes);

        Assert.Equal(first.Results[0].Seq, second.Results[0].Seq);
        Assert.Equal(ChangeResultStatus.Accepted, second.Results[0].Status);
        await using var db = Db();
        Assert.Equal(1, await db.ChangeLog.CountAsync(Ct));
    }

    [Fact]
    public async Task Ticking_SetsDoneByToTheActor_AndUnticking_ClearsIt()
    {
        var (listId, itemId) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await PushOkAsync(_parent, CreateList(listId, "Chores"), CreateItem(itemId, listId, "Dishes"));

        var tick = await PushOkAsync(_child, Upsert(EntityTypes.TodoItem, itemId, """{"isDone":true}"""));

        Assert.Equal(ChangeResultStatus.Accepted, tick.Results[0].Status);
        await using (var db = Db())
        {
            var item = await db.TodoItems.SingleAsync(Ct);
            Assert.Equal((true, (Guid?)_childAccount), (item.IsDone, item.DoneBy));
            Assert.NotNull(item.DoneAt);
        }

        await PushOkAsync(_parent, Upsert(EntityTypes.TodoItem, itemId, """{"isDone":false}"""));
        await using (var db = Db())
        {
            var item = await db.TodoItems.SingleAsync(Ct);
            Assert.Equal((false, (Guid?)null, (DateTimeOffset?)null), (item.IsDone, item.DoneBy, item.DoneAt));
        }
    }

    [Fact]
    public async Task DeletingAList_TombstonesItsItems_EachWithItsOwnSeq()
    {
        var listId = Guid.CreateVersion7();
        await PushOkAsync(_parent, CreateList(listId, "Groceries"), CreateItem(Guid.CreateVersion7(), listId, "Milk"),
            CreateItem(Guid.CreateVersion7(), listId, "Bread"));

        var delete = await PushOkAsync(_parent, Change(EntityTypes.TodoList, listId, ChangeOperation.Delete, null));

        Assert.Equal(ChangeResultStatus.Accepted, delete.Results[0].Status);
        await using var db = Db();
        Assert.All(await db.TodoItems.ToListAsync(Ct), i => Assert.NotNull(i.DeletedAt));
        var tombstones = await db.ChangeLog.Where(c => c.IsDelete).OrderBy(c => c.Seq).ToListAsync(Ct);
        Assert.Equal(3, tombstones.Count);
        Assert.Equal(delete.Results[0].Seq, tombstones[0].Seq);
        Assert.Equal(6, delete.LatestSeq);
    }

    [Fact]
    public async Task Child_CannotCreateAList()
    {
        var response = await PushOkAsync(_child, CreateList(Guid.CreateVersion7(), "Mine"));

        await AssertRejectedAndNothingWrittenAsync(response, "forbidden");
    }

    [Fact]
    public async Task Child_CannotAddAnItem_ToAParentsOnlyList()
    {
        var listId = Guid.CreateVersion7();
        await PushOkAsync(_parent, CreateList(listId, "Presents", TodoListKind.Shopping));
        await SetParentsOnlyAsync(listId);

        var response = await PushOkAsync(_child, CreateItem(Guid.CreateVersion7(), listId, "Bike"));

        await AssertRejectedAndNothingWrittenAsync(response, "forbidden", expectedLogEntries: 1);
    }

    [Fact]
    public async Task Child_ChangingAListName_IsForbidden()
    {
        var listId = Guid.CreateVersion7();
        await PushOkAsync(_parent, CreateList(listId, "Chores"));

        var response = await PushOkAsync(_child, Upsert(EntityTypes.TodoList, listId, """{"name":"Mine now"}"""));

        await AssertRejectedAndNothingWrittenAsync(response, "forbidden", expectedLogEntries: 1);
        await using var db = Db();
        Assert.Equal("Chores", (await db.TodoLists.SingleAsync(Ct)).Name);
    }

    [Fact]
    public async Task Child_EditingAnItemTitle_OnAGeneralListOfAParent_IsForbidden()
    {
        var (listId, itemId) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await PushOkAsync(_parent, CreateList(listId, "Chores"), CreateItem(itemId, listId, "Dishes"));

        var response = await PushOkAsync(_child, Upsert(EntityTypes.TodoItem, itemId, """{"isDone":true,"title":"Nothing"}"""));

        await AssertRejectedAndNothingWrittenAsync(response, "forbidden", expectedLogEntries: 2);
    }

    [Fact]
    public async Task HiddenItem_IsForbidden_EvenWithAnInvalidPatch()
    {
        var (listId, itemId) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await PushOkAsync(_parent, CreateList(listId, "Presents"), CreateItem(itemId, listId, "Bike"));
        await SetParentsOnlyAsync(listId);

        var response = await PushOkAsync(_child,
            Upsert(EntityTypes.TodoItem, itemId, """{"listId":"01938f4e-0000-7000-8000-000000000001"}"""),
            Change(EntityTypes.TodoItem, itemId, ChangeOperation.Delete, null),
            Change(EntityTypes.TodoItem, Guid.CreateVersion7(), ChangeOperation.Delete, null));

        Assert.All(response.Results, r => Assert.Equal((ChangeResultStatus.Rejected, "forbidden"), (r.Status, r.Reason)));
    }

    [Fact]
    public async Task InvalidPatch_IsRejectedWithItsReason()
    {
        var listId = Guid.CreateVersion7();

        var response = await PushOkAsync(_parent, Upsert(EntityTypes.TodoList, listId, """{"name":"x","seq":99}"""));

        await AssertRejectedAndNothingWrittenAsync(response, "field-not-allowed:seq");
    }

    [Fact]
    public async Task LoneSurrogateInATitle_IsRejected_NotA500()
    {
        var listId = Guid.CreateVersion7();
        await PushOkAsync(_parent, CreateList(listId, "Groceries"));
        // Valid JSON, but "\ud83d" without its low half is no valid string; System.Text.Json never writes it, so
        // only a hand-made push carries it
        var body = JsonSerializer.Serialize(
                new PushRequest(DeviceIdOf(_parent), [CreateItem(Guid.CreateVersion7(), listId, "LONE")]), JsonSerializerOptions.Web)
            .Replace("LONE", "Milk \\ud83d", StringComparison.Ordinal);

        var context = await _factory.SendViaProxyAsync("/api/v1/sync/push", _parent, TestServerFactory.ProxyAddress, method: "POST",
            jsonBody: body);

        Assert.Equal(200, context.Response.StatusCode);
        var response = (await JsonSerializer.DeserializeAsync<PushResponse>(context.Response.Body, JsonSerializerOptions.Web, Ct))!;
        await AssertRejectedAndNothingWrittenAsync(response, "invalid-field:title", expectedLogEntries: 1);
    }

    [Fact]
    public async Task UnsupportedTypeAndIncrement_AreRejected()
    {
        var response = await PushOkAsync(_parent,
            Upsert(EntityTypes.Event, Guid.CreateVersion7(), """{"title":"x"}"""),
            Change(EntityTypes.TodoItem, Guid.CreateVersion7(), ChangeOperation.Increment, """{"quantity":1}"""));

        Assert.Equal(("unsupported-type", "not-supported"), (response.Results[0].Reason, response.Results[1].Reason));
        await using var db = Db();
        Assert.Equal(0, await db.ChangeLog.CountAsync(Ct));
    }

    [Fact]
    public async Task MoreThan100Changes_Is400_AndNothingIsApplied()
    {
        var changes = Enumerable.Range(0, 101).Select(i => CreateList(Guid.CreateVersion7(), "List " + i)).ToArray();

        var context = await PushAsync(_parent, DeviceIdOf(_parent), changes);

        Assert.Equal(400, context.Response.StatusCode);
        await using var db = Db();
        Assert.Equal(0, await db.TodoLists.CountAsync(Ct));
    }

    [Fact]
    public async Task ForeignDeviceId_Is400_AndNothingIsApplied()
    {
        var context = await PushAsync(_parent, DeviceIdOf(_child), [CreateList(Guid.CreateVersion7(), "Groceries")]);

        Assert.Equal(400, context.Response.StatusCode);
        await using var db = Db();
        Assert.Equal(0, await db.TodoLists.CountAsync(Ct));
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

    private FamilyHomeDbContext Db() => _factory.Services.CreateScope().ServiceProvider.GetRequiredService<FamilyHomeDbContext>();

    private async Task SetParentsOnlyAsync(Guid listId)
    {
        // Not settable through the sync yet (visibility comes with 0267980f); set directly for the permission test
        await using var db = Db();
        await db.TodoLists.Where(l => l.Id == listId).ExecuteUpdateAsync(s => s.SetProperty(l => l.ParentsOnly, true), Ct);
    }

    private async Task AssertRejectedAndNothingWrittenAsync(PushResponse response, string reason, int expectedLogEntries = 0)
    {
        Assert.Equal((ChangeResultStatus.Rejected, reason, (long?)null), (response.Results[0].Status, response.Results[0].Reason, response.Results[0].Seq));
        await using var db = Db();
        Assert.Equal(expectedLogEntries, await db.ChangeLog.CountAsync(Ct));
        Assert.Equal(expectedLogEntries, (await db.SequenceCounter.SingleAsync(Ct)).LastSeq);
    }
}
