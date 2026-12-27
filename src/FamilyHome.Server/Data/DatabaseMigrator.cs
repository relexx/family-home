using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FamilyHome.Server.Data;

/// <summary>
/// One-shot command <c>dotnet FamilyHome.Server.dll migrate</c> (docs/SECURITY-CONCEPT.md ch. 2.3): creates the schema with
/// the migrator role, which owns it and is the only role with DDL rights. The server itself connects as
/// <c>familyhome_app</c> (DML only) and never sees the migrator password.
/// </summary>
public static class DatabaseMigrator
{
    public const string ConnectionStringName = "FamilyHomeMigrator";

    /// <summary>The app may append audit entries but never change or delete them; applied on every run, so that it also
    /// holds after schema changes.</summary>
    public const string AuditLogRevokeSql = """REVOKE UPDATE, DELETE, TRUNCATE ON "AuditLog" FROM familyhome_app""";

    /// <returns>0 on success, 2 if the connection string is missing.</returns>
    public static async Task<int> RunAsync(string connectionString, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            await Console.Error.WriteLineAsync(
                $"migrate: connection string '{ConnectionStringName}' is missing (environment variable ConnectionStrings__{ConnectionStringName}).");
            return 2;
        }

        var options = new DbContextOptionsBuilder<FamilyHomeDbContext>().UseNpgsql(connectionString).Options;
        await using (var db = new FamilyHomeDbContext(options))
        {
            // TODO Phase 1: replace EnsureCreated by EF migrations before the first release
            await db.Database.EnsureCreatedAsync(ct);
            // A constant without arguments: nothing is interpolated into the SQL
            await db.Database.ExecuteSqlAsync(FormattableStringFactory.Create(AuditLogRevokeSql), ct);
        }

        // Do not keep pooled connections of the migrator role around
        NpgsqlConnection.ClearAllPools();
        Console.WriteLine("migrate: schema is up to date.");
        return 0;
    }
}
