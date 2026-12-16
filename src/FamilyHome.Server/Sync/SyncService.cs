using FamilyHome.Server.Data;
using FamilyHome.Server.Features.Lists;
using FamilyHome.Shared.Security;
using FamilyHome.Shared.Sync;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FamilyHome.Server.Sync;

public class SyncService(FamilyHomeDbContext db, IHubContext<SyncHub> hub, TimeProvider time, IOptions<JsonOptions> jsonOptions)
{
    public const int MaxPullLimit = SyncLimits.MaxPullLimit;
    public const int MaxPushChanges = SyncLimits.MaxPushChanges;

    private static readonly IEntityChangeHandler[] Handlers = [new TodoListChangeHandler(), new TodoItemChangeHandler()];
    private static readonly IEntityPullReader[] PullReaders = [new TodoListPullReader(), new TodoItemPullReader()];

    /// <summary>
    /// Applies the changes of one device in one transaction. Each accepted change gets its own <c>Seq</c> and change
    /// log entry; a change whose <c>ChangeId</c> is already logged returns its logged <c>Seq</c> and changes nothing.
    /// </summary>
    public async Task<PushResponse> PushAsync(Actor actor, PushRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var context = new ChangeContext(db, actor, time.GetUtcNow());
        var results = new List<ChangeResult>(request.Changes.Count);
        var anyWritten = false;

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // The first statement writes the counter row: it stays locked until commit, so pushes are serialized and Seq
        // values become visible in order (pull relies on that). On SQLite the write takes the database write lock.
        var locked = await db.SequenceCounter.Where(c => c.Id == SequenceCounter.SingletonId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.LastSeq, c => c.LastSeq), ct);
        if (locked != 1) throw new InvalidOperationException("The sequence counter row is missing.");
        var counter = await db.SequenceCounter.SingleAsync(ct);

        foreach (var change in request.Changes)
        {
            var (result, written) = await ApplyAsync(context, counter, change, ct);
            results.Add(result);
            anyWritten |= written;
        }

        await transaction.CommitAsync(ct);
        if (anyWritten) await hub.Clients.All.SendAsync(SyncHubMethods.ChangesAvailable, counter.LastSeq, ct);
        return new PushResponse(results, counter.LastSeq);
    }

    private async Task<(ChangeResult Result, bool Written)> ApplyAsync(
        ChangeContext context, SequenceCounter counter, ClientChange change, CancellationToken ct)
    {
        var loggedSeq = await db.ChangeLog.Where(c => c.ChangeId == change.ChangeId).Select(c => (long?)c.Seq).SingleOrDefaultAsync(ct);
        if (loggedSeq is not null) return (Accepted(change, loggedSeq), false);

        var handler = Array.Find(Handlers, h => string.Equals(h.EntityType, change.EntityType, StringComparison.Ordinal));
        if (handler is null) return (Rejected(change, "unsupported-type"), false);
        if (change.Operation is not (ChangeOperation.Upsert or ChangeOperation.Delete)) return (Rejected(change, "not-supported"), false);

        var outcome = await handler.ApplyAsync(context, change, ct);
        if (outcome.RejectReason is { } reason) return (Rejected(change, reason), false);
        if (outcome.Changed.Count == 0) return (Accepted(change, outcome.UnchangedSeq), false);

        long? firstSeq = null;
        foreach (var (entityType, entity) in outcome.Changed)
        {
            var seq = ++counter.LastSeq;
            entity.Seq = seq;
            entity.UpdatedAt = context.Now;
            entity.UpdatedBy = context.Actor.AccountId;
            db.ChangeLog.Add(new ChangeLogEntry
            {
                Seq = seq,
                EntityType = entityType,
                EntityId = entity.Id,
                IsDelete = entity.IsDeleted,
                // Only the entry of the change itself carries the ChangeId (unique); follow-ups such as the items of a
                // deleted list do not
                ChangeId = firstSeq is null ? change.ChangeId : null,
                AccountId = context.Actor.AccountId,
                At = context.Now,
            });
            firstSeq ??= seq;
        }

        await db.SaveChangesAsync(ct);
        return (Accepted(change, firstSeq), true);
    }

    private static ChangeResult Accepted(ClientChange change, long? seq) => new(change.ChangeId, ChangeResultStatus.Accepted, seq, null);

    private static ChangeResult Rejected(ClientChange change, string reason) => new(change.ChangeId, ChangeResultStatus.Rejected, null, reason);

    /// <summary>
    /// Returns the current state of the changes after <paramref name="since"/> that the actor may see, filtered by
    /// <c>PermissionRules</c>. At most <paramref name="limit"/> change-log entries are examined; <see
    /// cref="PullResponse.Cursor"/> is the highest examined <c>Seq</c>, so a page that ends with filtered entries is
    /// not fetched again.
    /// </summary>
    public async Task<PullResponse> PullAsync(Actor actor, long since, int limit, CancellationToken ct)
    {
        limit = Math.Clamp(limit, 1, MaxPullLimit);

        // limit + 1 entries: the extra one answers HasMore, only the first limit are examined
        var entries = await db.ChangeLog
            .Where(c => c.Seq > since)
            .OrderBy(c => c.Seq)
            .Take(limit + 1)
            .ToListAsync(ct);
        var page = entries.Take(limit).ToList();

        var context = new PullContext(db, actor, jsonOptions.Value.SerializerOptions);
        var changes = await ReadVisibleAsync(context, page, ct);
        var cursor = page.Count > 0 ? page[^1].Seq : since;

        return new PullResponse(changes, await LatestSeqAsync(ct), cursor, entries.Count > limit, ResyncRequired: false);
    }

    private async Task<List<ServerChange>> ReadVisibleAsync(PullContext context, IReadOnlyList<ChangeLogEntry> page, CancellationToken ct)
    {
        List<ServerChange> changes = [];
        foreach (var group in page.GroupBy(e => e.EntityType, StringComparer.Ordinal))
        {
            var reader = Array.Find(PullReaders, r => string.Equals(r.EntityType, group.Key, StringComparison.Ordinal));
            // Types without a reader are skipped; the cursor still advances past their entries
            if (reader is null) continue;
            changes.AddRange(await reader.ReadAsync(context, group.ToList(), ct));
        }
        return MergeByEntity(changes);
    }

    /// <summary>Several entries of one entity in one page become one change at the position of the highest <c>Seq</c>.</summary>
    private static List<ServerChange> MergeByEntity(List<ServerChange> changes)
    {
        Dictionary<(string EntityType, Guid EntityId), ServerChange> merged = [];
        foreach (var change in changes)
        {
            var key = (change.EntityType, change.EntityId);
            if (!merged.TryGetValue(key, out var existing) || change.Seq > existing.Seq)
                merged[key] = change;
        }
        return [.. merged.Values.OrderBy(c => c.Seq)];
    }

    private async Task<long> LatestSeqAsync(CancellationToken ct) =>
        await db.SequenceCounter.Select(s => (long?)s.LastSeq).FirstOrDefaultAsync(ct) ?? 0;
}
