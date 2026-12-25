namespace FamilyHome.Shared.Model;

/// <summary>
/// Base of every synchronized entity (docs/SPEZIFIKATION.md ch. 4 and 6). The client creates the ids as UUIDv7, so that
/// objects can be created and linked offline.
/// </summary>
public abstract class EntityBase
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Strictly increasing sequence number of the last change, set by the server; 0 = never synchronized.</summary>
    public long Seq { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? CreatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? UpdatedBy { get; set; }

    /// <summary>Tombstone: set = deleted. The server is to purge tombstones after 90 days.</summary>
    public DateTimeOffset? DeletedAt { get; set; }

    public bool IsDeleted => DeletedAt is not null;
}
