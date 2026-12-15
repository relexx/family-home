using FamilyHome.Server.Data;
using FamilyHome.Shared.Sync;

namespace FamilyHome.Server.Sync;

/// <summary>
/// Reads the current state of one entity type for pull and decides which entries of a page the actor may see.
/// <see cref="SyncService"/> groups the page by type, asks the readers and merges their changes.
/// </summary>
public interface IEntityPullReader
{
    string EntityType { get; }

    /// <summary>Returns one change per visible entry; an entry whose entity the actor may not see gets no change.
    /// Several entries of one entity may come back; <see cref="SyncService"/> merges them.</summary>
    Task<IReadOnlyList<ServerChange>> ReadAsync(PullContext context, IReadOnlyList<ChangeLogEntry> entries, CancellationToken ct);
}
