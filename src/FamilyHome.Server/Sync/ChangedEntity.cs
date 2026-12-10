using FamilyHome.Shared.Model;

namespace FamilyHome.Server.Sync;

/// <summary>An entity a change created, modified or tombstoned; it gets its own <c>Seq</c> and change log entry.</summary>
public sealed record ChangedEntity(string EntityType, EntityBase Entity);
