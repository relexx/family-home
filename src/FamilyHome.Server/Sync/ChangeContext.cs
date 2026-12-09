using FamilyHome.Server.Data;
using FamilyHome.Shared.Security;

namespace FamilyHome.Server.Sync;

/// <summary>What a change handler needs: the database of the push transaction, the actor and the server time.</summary>
public sealed record ChangeContext(FamilyHomeDbContext Db, Actor Actor, DateTimeOffset Now);
