using FamilyHome.Shared.Sync;

namespace FamilyHome.Server.Sync;

/// <summary>Validates, authorizes and applies the pushed changes of one entity type. <see cref="SyncService"/>
/// assigns <c>Seq</c>, writes the change log and owns the transaction.</summary>
public interface IEntityChangeHandler
{
    string EntityType { get; }

    /// <summary>Applies an <see cref="ChangeOperation.Upsert"/> or <see cref="ChangeOperation.Delete"/>. A rejected change
    /// must not modify any tracked entity.</summary>
    Task<ChangeOutcome> ApplyAsync(ChangeContext context, ClientChange change, CancellationToken ct);
}
