using FamilyHome.Server.Data;
using FamilyHome.Server.Features.Lists;
using FamilyHome.Shared.Security;
using FamilyHome.Shared.Sync;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace FamilyHome.Server.Sync;

public class SyncService(FamilyHomeDbContext db, IHubContext<SyncHub> hub, TimeProvider time)
{
    public const int MaxPullLimit = 500;
    public const int MaxPushChanges = 100;

    private static readonly IEntityChangeHandler[] Handlers = [new TodoListChangeHandler(), new TodoItemChangeHandler()];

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

    /// <summary>Returns all changes after <paramref name="since"/>, filtered by permissions.</summary>
    public async Task<PullResponse> PullAsync(Actor actor, long since, int limit, CancellationToken ct)
    {
        limit = Math.Clamp(limit, 1, MaxPullLimit);

        var entries = await db.ChangeLog
            .Where(c => c.Seq > since)
            .OrderBy(c => c.Seq)
            .Take(limit + 1)
            .ToListAsync(ct);

        // TODO(backlog): S4 – load the current state of each entity, filter it with PermissionRules, put it into
        // ServerChange.Entity and merge several changes of the same entity; set ResyncRequired when 'since' is older
        // than the tombstone retention.
        var page = entries.Take(limit).ToList();
        var changes = page
            .Select(e => new ServerChange(e.Seq, e.EntityType, e.EntityId, e.IsDelete, null))
            .ToList();
        var cursor = page.Count > 0 ? page[^1].Seq : since;

        return new PullResponse(changes, await LatestSeqAsync(ct), cursor, entries.Count > limit, ResyncRequired: false);
    }

    private async Task<long> LatestSeqAsync(CancellationToken ct) =>
        await db.SequenceCounter.Select(s => (long?)s.LastSeq).FirstOrDefaultAsync(ct) ?? 0;
}
