namespace FamilyHome.Server.Sync;

/// <summary>Result of a change handler: rejected with a reason, applied to entities, or nothing to do.</summary>
public sealed record ChangeOutcome
{
    public const string Forbidden = "forbidden";
    public const string NotFound = "not-found";
    public const string Deleted = "deleted";

    private ChangeOutcome(string? rejectReason, IReadOnlyList<ChangedEntity> changed, long? unchangedSeq)
    {
        RejectReason = rejectReason;
        Changed = changed;
        UnchangedSeq = unchangedSeq;
    }

    public string? RejectReason { get; }

    /// <summary>The entities to stamp and log, the entity of the change first.</summary>
    public IReadOnlyList<ChangedEntity> Changed { get; }

    /// <summary>For a change that needs no write (deleting a tombstone): the entity's current <c>Seq</c>.</summary>
    public long? UnchangedSeq { get; }

    public static ChangeOutcome Reject(string reason) => new(reason, [], null);

    public static ChangeOutcome Applied(IReadOnlyList<ChangedEntity> changed) => new(null, changed, null);

    public static ChangeOutcome Unchanged(long seq) => new(null, [], seq);
}
