using System.Text.Json;

namespace FamilyHome.Shared.Sync;

// Sync protocol, see the specification chapter 4.

public enum ChangeOperation
{
    /// <summary>Create, or update field by field (the patch holds only the changed fields).</summary>
    Upsert = 0,
    Delete = 1,
    /// <summary>Additive change of a number field (for example the quantity when merging duplicates).</summary>
    Increment = 2,
}

/// <summary>A local change as it goes from the outbox to the server.</summary>
public sealed record ClientChange(
    Guid ChangeId,
    string EntityType,
    Guid EntityId,
    ChangeOperation Operation,
    JsonElement? Patch,
    long BaseSeq,
    DateTimeOffset ClientTimestamp);

public sealed record PushRequest(Guid DeviceId, IReadOnlyList<ClientChange> Changes);

public enum ChangeResultStatus
{
    Accepted = 0,
    /// <summary>Accepted, but merged with other changes: the client should pull.</summary>
    Merged = 1,
    Rejected = 2,
}

public sealed record ChangeResult(Guid ChangeId, ChangeResultStatus Status, long? Seq, string? Reason);

public sealed record PushResponse(IReadOnlyList<ChangeResult> Results, long LatestSeq);

/// <summary>A change from the server: the full current state of the entity, or a tombstone.</summary>
public sealed record ServerChange(
    long Seq,
    string EntityType,
    Guid EntityId,
    bool IsDeleted,
    JsonElement? Entity);

public sealed record PullResponse(IReadOnlyList<ServerChange> Changes, long LatestSeq, long Cursor, bool HasMore, bool ResyncRequired);

/// <summary>Limits of the sync protocol, shared by server and client.</summary>
public static class SyncLimits
{
    /// <summary>The most changes one push request may carry.</summary>
    public const int MaxPushChanges = 100;

    /// <summary>The most change-log entries one pull page examines.</summary>
    public const int MaxPullLimit = 500;
}

public static class SyncHubMethods
{
    public const string HubPath = "/hubs/sync";
    /// <summary>Server to client: new changes are available up to and including <c>long seq</c>.</summary>
    public const string ChangesAvailable = nameof(ChangesAvailable);
    public const string SourceSyncStatus = nameof(SourceSyncStatus);
}

public static class EntityTypes
{
    public const string Person = "person";
    public const string Calendar = "calendar";
    public const string EventCategory = "eventCategory";
    public const string Event = "event";
    public const string EventOverride = "eventOverride";
    public const string EventAttendee = "eventAttendee";
    public const string Reminder = "reminder";
    public const string TodoList = "todoList";
    public const string TodoCategory = "todoCategory";
    public const string TodoItem = "todoItem";
    public const string PurchaseHistory = "purchaseHistory";
}
