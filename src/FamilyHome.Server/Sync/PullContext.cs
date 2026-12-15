using System.Text.Json;
using FamilyHome.Server.Data;
using FamilyHome.Shared.Security;

namespace FamilyHome.Server.Sync;

/// <summary>What a pull reader needs: the database, the actor and the API's JSON settings for the entity state.</summary>
public sealed record PullContext(FamilyHomeDbContext Db, Actor Actor, JsonSerializerOptions JsonOptions);
