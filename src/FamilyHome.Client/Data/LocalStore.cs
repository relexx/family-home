using System.Text.Json;
using FamilyHome.Shared.Features.Lists;
using FamilyHome.Shared.Model;
using FamilyHome.Shared.Sync;
using Microsoft.EntityFrameworkCore;

namespace FamilyHome.Client.Data;

/// <summary>
/// The only writer of the local database: lists, items, the outbox and the sync state. The visible row of an entity
/// is its server copy with the unconfirmed outbox entries applied in outbox order (client-local-store, decision 1).
/// </summary>
public sealed class LocalStore(Func<LocalDbContext> dbFactory)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private bool _created;

    /// <summary>Raised after every committed local change, push result or pulled page.</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Raised after <see cref="Changed"/>, only for a committed change written on this device (a new outbox entry), never
    /// for push results or pulled pages. The sync engine listens to it to push at once (shopping-list-ui, decision 4).
    /// </summary>
    public event EventHandler? LocalChangeWritten;

    /// <summary>The active shopping lists (not archived, not a template), lowest id first.</summary>
    public Task<IReadOnlyList<TodoList>> GetShoppingListsAsync() => ReadAsync<IReadOnlyList<TodoList>>(async db =>
        await db.TodoLists.AsNoTracking()
            .Where(l => l.Kind == TodoListKind.Shopping && !l.IsArchived && !l.IsTemplate)
            .OrderBy(l => l.Id)
            .ToListAsync());

    /// <summary>The items of a list, open before done, each group by id (UUIDv7: creation order).</summary>
    public Task<IReadOnlyList<TodoItem>> GetItemsAsync(Guid listId) => ReadAsync<IReadOnlyList<TodoItem>>(async db =>
        await db.TodoItems.AsNoTracking()
            .Where(i => i.ListId == listId)
            .OrderBy(i => i.IsDone)
            .ThenBy(i => i.Id)
            .ToListAsync());

    public async Task<Guid> AddListAsync(string name, TodoListKind kind)
    {
        var patch = JsonSerializer.SerializeToElement(new Dictionary<string, object>(StringComparer.Ordinal)
        {
            [TodoListPatch.NameField] = name,
            [TodoListPatch.KindField] = kind,
        });
        if (!TodoListPatch.TryParse(patch, isCreate: true, out _, out var error)) throw new ArgumentException(error, nameof(name));

        var id = Guid.CreateVersion7();
        await TransactAsync(db =>
        {
            db.Outbox.Add(NewChange(EntityTypes.TodoList, id, ChangeOperation.Upsert, patch.GetRawText(), 0));
            return SaveAndRebuildAsync(db, EntityTypes.TodoList, id);
        }, local: true);
        return id;
    }

    public async Task<Guid> AddItemAsync(Guid listId, string title)
    {
        var patch = JsonSerializer.SerializeToElement(new Dictionary<string, object>(StringComparer.Ordinal)
        {
            [TodoItemPatch.ListIdField] = listId,
            [TodoItemPatch.TitleField] = title,
        });
        if (!TodoItemPatch.TryParse(patch, isCreate: true, out _, out var error)) throw new ArgumentException(error, nameof(title));

        var id = Guid.CreateVersion7();
        await TransactAsync(async db =>
        {
            if (!await db.TodoLists.AnyAsync(l => l.Id == listId)) throw new KeyNotFoundException($"List {listId} does not exist.");
            db.Outbox.Add(NewChange(EntityTypes.TodoItem, id, ChangeOperation.Upsert, patch.GetRawText(), 0));
            await SaveAndRebuildAsync(db, EntityTypes.TodoItem, id);
        }, local: true);
        return id;
    }

    public Task SetItemDoneAsync(Guid itemId, bool isDone)
    {
        var patch = JsonSerializer.SerializeToElement(new Dictionary<string, object>(StringComparer.Ordinal) { [TodoItemPatch.IsDoneField] = isDone });
        if (!TodoItemPatch.TryParse(patch, isCreate: false, out _, out var error)) throw new ArgumentException(error, nameof(isDone));

        return TransactAsync(async db =>
        {
            if (!await db.TodoItems.AnyAsync(i => i.Id == itemId)) throw new KeyNotFoundException($"Item {itemId} does not exist.");
            var baseSeq = (await FindCopyAsync(db, EntityTypes.TodoItem, itemId))?.Seq ?? 0;
            db.Outbox.Add(NewChange(EntityTypes.TodoItem, itemId, ChangeOperation.Upsert, patch.GetRawText(), baseSeq));
            await SaveAndRebuildAsync(db, EntityTypes.TodoItem, itemId);
        }, local: true);
    }

    public Task DeleteItemAsync(Guid itemId) => TransactAsync(async db =>
    {
        if (!await db.TodoItems.AnyAsync(i => i.Id == itemId)) throw new KeyNotFoundException($"Item {itemId} does not exist.");
        await WriteDeleteAsync(db, EntityTypes.TodoItem, itemId);
    }, local: true);

    public Task DeleteListAsync(Guid listId) => TransactAsync(async db =>
    {
        if (!await db.TodoLists.AnyAsync(l => l.Id == listId)) throw new KeyNotFoundException($"List {listId} does not exist.");
        await WriteDeleteAsync(db, EntityTypes.TodoList, listId);
    }, local: true);

    public async Task<IReadOnlyList<ClientChange>> GetPendingAsync(int max)
    {
        await _gate.WaitAsync();
        try
        {
            await using var db = dbFactory();
            await EnsureCreatedAsync(db);
            var entries = await db.Outbox.OrderBy(o => o.Position).Take(max).ToListAsync();
            return [.. entries.Select(ToClientChange)];
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task ApplyPushResultsAsync(IReadOnlyList<ChangeResult> results) => TransactAsync(async db =>
    {
        foreach (var result in results)
        {
            var entry = await db.Outbox.SingleOrDefaultAsync(o => o.ChangeId == result.ChangeId);
            if (entry is null) continue; // a result for an unknown ChangeId changes nothing

            if (result.Status == ChangeResultStatus.Rejected)
            {
                db.Outbox.Remove(entry);
                await SaveAndRebuildAsync(db, entry.EntityType, entry.EntityId);
                continue;
            }

            if (result.Seq is not { } seq) // accepted or merged without a Seq: the entry leaves, the copy stays
            {
                db.Outbox.Remove(entry);
                continue;
            }

            var copy = await FindCopyAsync(db, entry.EntityType, entry.EntityId);
            if (entry.Operation == ChangeOperation.Delete)
            {
                if (copy is not null) db.ServerCopies.Remove(copy);
                db.Outbox.Remove(entry);
                await SaveAndRebuildAsync(db, entry.EntityType, entry.EntityId);
                continue;
            }

            var entity = BuildEntity(entry.EntityType, entry.EntityId, copy, [entry]);
            if (entity is null) // nothing to confirm (an update without a copy): the entry leaves, the copy stays
            {
                db.Outbox.Remove(entry);
                await SaveAndRebuildAsync(db, entry.EntityType, entry.EntityId);
                continue;
            }
            entity.Seq = seq;
            var json = entity switch
            {
                TodoList list => JsonSerializer.Serialize(list, JsonOptions),
                TodoItem item => JsonSerializer.Serialize(item, JsonOptions),
                _ => throw new NotSupportedException($"Unsupported entity type: {entry.EntityType}"),
            };
            if (copy is null) db.ServerCopies.Add(new ServerCopy { EntityType = entry.EntityType, EntityId = entry.EntityId, Seq = seq, Json = json });
            else { copy.Seq = seq; copy.Json = json; }
            db.Outbox.Remove(entry);
            await SaveAndRebuildAsync(db, entry.EntityType, entry.EntityId);
        }
    });

    public Task ApplyPullAsync(PullResponse page) => TransactAsync(async db =>
    {
        foreach (var change in page.Changes)
        {
            if (change.EntityType is not (EntityTypes.TodoList or EntityTypes.TodoItem)) continue;

            if (change.IsDeleted)
            {
                var copy = await FindCopyAsync(db, change.EntityType, change.EntityId);
                if (copy is not null) db.ServerCopies.Remove(copy);
                var entries = await db.Outbox.Where(o => o.EntityType == change.EntityType && o.EntityId == change.EntityId).ToListAsync();
                db.Outbox.RemoveRange(entries);
                await SaveAndRebuildAsync(db, change.EntityType, change.EntityId);
                continue;
            }

            var json = ReadPulledState(change);
            if (json is null) continue; // missing, unreadable or another id: skipped, the rest of the page still applies

            var existing = await FindCopyAsync(db, change.EntityType, change.EntityId);
            if (existing is not null && change.Seq < existing.Seq) continue; // an older state arrives late

            if (existing is null) db.ServerCopies.Add(new ServerCopy { EntityType = change.EntityType, EntityId = change.EntityId, Seq = change.Seq, Json = json });
            else { existing.Seq = change.Seq; existing.Json = json; }
            await SaveAndRebuildAsync(db, change.EntityType, change.EntityId);
        }

        var state = await db.SyncState.FirstOrDefaultAsync();
        if (state is null) db.SyncState.Add(new SyncState { LastPulledSeq = page.Cursor });
        else state.LastPulledSeq = Math.Max(state.LastPulledSeq, page.Cursor);
    });

    public async Task<long> GetCursorAsync()
    {
        await _gate.WaitAsync();
        try
        {
            await using var db = dbFactory();
            await EnsureCreatedAsync(db);
            return await db.SyncState.Select(s => s.LastPulledSeq).FirstOrDefaultAsync();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<T> ReadAsync<T>(Func<LocalDbContext, Task<T>> read)
    {
        await _gate.WaitAsync();
        try
        {
            await using var db = dbFactory();
            await EnsureCreatedAsync(db);
            return await read(db);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task TransactAsync(Func<LocalDbContext, Task> write, bool local = false)
    {
        await _gate.WaitAsync();
        try
        {
            await using var db = dbFactory();
            await EnsureCreatedAsync(db);
            await using var transaction = await db.Database.BeginTransactionAsync();
            await write(db);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        finally
        {
            _gate.Release();
        }
        Changed?.Invoke(this, EventArgs.Empty);
        if (local) LocalChangeWritten?.Invoke(this, EventArgs.Empty);
    }

    private async Task EnsureCreatedAsync(LocalDbContext db)
    {
        if (_created) return;
        await db.Database.EnsureCreatedAsync();
        _created = true;
    }

    /// <summary>Flushes the pending writes so that the rebuild reads the current state, then rebuilds the visible row.</summary>
    private async Task SaveAndRebuildAsync(LocalDbContext db, string entityType, Guid entityId)
    {
        await db.SaveChangesAsync();
        await RebuildAsync(db, entityType, entityId);
    }

    private async Task WriteDeleteAsync(LocalDbContext db, string entityType, Guid entityId)
    {
        var baseSeq = (await FindCopyAsync(db, entityType, entityId))?.Seq ?? 0;
        db.Outbox.Add(NewChange(entityType, entityId, ChangeOperation.Delete, null, baseSeq));
        await SaveAndRebuildAsync(db, entityType, entityId);
    }

    private static PendingChange NewChange(string entityType, Guid entityId, ChangeOperation operation, string? patchJson, long baseSeq) => new()
    {
        EntityType = entityType,
        EntityId = entityId,
        Operation = operation,
        PatchJson = patchJson,
        BaseSeq = baseSeq,
    };

    private static Task<ServerCopy?> FindCopyAsync(LocalDbContext db, string entityType, Guid entityId) =>
        db.ServerCopies.SingleOrDefaultAsync(c => c.EntityType == entityType && c.EntityId == entityId);

    private static ClientChange ToClientChange(PendingChange entry) => new(
        entry.ChangeId,
        entry.EntityType,
        entry.EntityId,
        entry.Operation,
        OwnedElement(entry.PatchJson),
        entry.BaseSeq,
        entry.CreatedAt);

    private static JsonElement? OwnedElement(string? patchJson) =>
        patchJson is null ? null : JsonSerializer.Deserialize<JsonElement>(patchJson);

    /// <summary>The raw JSON of a pulled state, or <c>null</c> when the change must be skipped: unsupported type, missing
    /// state, state that cannot be read, or a state whose id differs from <see cref="ServerChange.EntityId"/>.</summary>
    private static string? ReadPulledState(ServerChange change)
    {
        if (change.Entity is not { } state) return null;
        if (state.ValueKind != JsonValueKind.Object) return null; // an entity state is a JSON object
        try
        {
            var id = change.EntityType switch
            {
                EntityTypes.TodoList => JsonSerializer.Deserialize<TodoList>(state, JsonOptions)?.Id,
                EntityTypes.TodoItem => JsonSerializer.Deserialize<TodoItem>(state, JsonOptions)?.Id,
                _ => (Guid?)null,
            };
            return id == change.EntityId ? state.GetRawText() : null;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    private async Task RebuildAsync(LocalDbContext db, string entityType, Guid entityId)
    {
        var copy = await FindCopyAsync(db, entityType, entityId);
        var entries = await db.Outbox.Where(o => o.EntityType == entityType && o.EntityId == entityId)
            .OrderBy(o => o.Position).ToListAsync();
        var entity = BuildEntity(entityType, entityId, copy, entries);
        switch (entityType)
        {
            case EntityTypes.TodoList:
                await WriteRowAsync(db, entityId, (TodoList?)entity);
                break;
            case EntityTypes.TodoItem:
                await WriteRowAsync(db, entityId, (TodoItem?)entity);
                break;
        }
    }

    private static EntityBase? BuildEntity(string entityType, Guid entityId, ServerCopy? copy, IReadOnlyList<PendingChange> entries)
    {
        EntityBase? entity = entityType switch
        {
            EntityTypes.TodoList => copy is null ? null : JsonSerializer.Deserialize<TodoList>(copy.Json, JsonOptions),
            EntityTypes.TodoItem => copy is null ? null : JsonSerializer.Deserialize<TodoItem>(copy.Json, JsonOptions),
            _ => throw new NotSupportedException($"Unsupported entity type: {entityType}"),
        };

        foreach (var entry in entries)
        {
            if (entry.Operation == ChangeOperation.Delete)
            {
                entity = null;
                continue;
            }
            if (entry.Operation != ChangeOperation.Upsert) throw new NotSupportedException($"Unsupported operation: {entry.Operation}");

            // An entry that does not fit the current state is skipped, not thrown: an update without a copy, after its
            // creation was rejected, must not block the outbox. The server rejects it and the push result removes it.
            using var doc = JsonDocument.Parse(entry.PatchJson ?? "null");
            var isCreate = entity is null;
            if (string.Equals(entityType, EntityTypes.TodoList, StringComparison.Ordinal))
            {
                if (!TodoListPatch.TryParse(doc.RootElement, isCreate, out var patch, out _)) continue;
                var list = (TodoList?)entity ?? new TodoList { Id = entityId };
                patch.ApplyTo(list);
                entity = list;
            }
            else
            {
                if (!TodoItemPatch.TryParse(doc.RootElement, isCreate, out var patch, out _)) continue;
                var item = (TodoItem?)entity ?? new TodoItem { Id = entityId };
                patch.ApplyTo(item);
                entity = item;
            }
        }
        return entity;
    }

    private static async Task WriteRowAsync<T>(LocalDbContext db, Guid id, T? row) where T : EntityBase
    {
        var set = db.Set<T>();
        var existing = await set.FindAsync(id);
        if (row is null)
        {
            if (existing is not null) set.Remove(existing);
            return;
        }
        row.Id = id;
        if (existing is null) set.Add(row);
        else db.Entry(existing).CurrentValues.SetValues(row);
    }
}
