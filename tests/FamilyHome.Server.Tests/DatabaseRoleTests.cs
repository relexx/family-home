using System.Security.Cryptography;
using FamilyHome.Server.Data;
using Npgsql;

namespace FamilyHome.Server.Tests;

/// <summary>
/// Database roles against a real PostgreSQL (docs/SECURITY-CONCEPT.md ch. 2.3): deploy/db-init/10-roles.sql and the migrate
/// command, then what <c>familyhome_app</c> may and may not do. Needs <c>FAMILYHOME_TEST_POSTGRES</c> (a superuser
/// connection string); skipped without it, unless <c>FAMILYHOME_TEST_POSTGRES_REQUIRED=1</c> (CI).
/// </summary>
public sealed class DatabaseRoleTests(DatabaseRoleTests.RoleDatabase database) : IClassFixture<DatabaseRoleTests.RoleDatabase>
{
    private const string InsufficientPrivilege = "42501";
    private const string UndefinedTable = "42P01";

    [Fact]
    public async Task App_CanInsertAndSelectAuditEntries_AndUpdateAccounts()
    {
        database.Require();
        await using var app = await database.OpenAppAsync();

        await ExecuteAsync(app, """INSERT INTO "AuditLog" ("At", "Action") VALUES (now(), 'test')""");
        await ExecuteAsync(app, """SELECT count(*) FROM "AuditLog" """);
        await ExecuteAsync(app, """UPDATE "Accounts" SET "DisplayName" = "DisplayName" """);
    }

    [Fact]
    public async Task MigrateAndRolesScript_CanRunAgain()
    {
        database.Require();

        Assert.Equal(0, await DatabaseMigrator.RunAsync(database.MigratorConnectionString, TestContext.Current.CancellationToken));
        await database.RunRolesScriptAsync();
    }

    [Theory]
    [InlineData("""UPDATE "AuditLog" SET "Action" = 'changed'""")]
    [InlineData("""DELETE FROM "AuditLog" """)]
    [InlineData("""TRUNCATE "AuditLog" """)]
    [InlineData("CREATE TABLE x(id int)")]
    public async Task App_CannotChangeAuditEntries_OrTheSchema(string sql)
    {
        database.Require();
        await using var app = await database.OpenAppAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(app, sql));
        Assert.Equal(InsufficientPrivilege, error.SqlState);
    }

    [Fact]
    public async Task App_CannotDropTables()
    {
        database.Require();
        await using var app = await database.OpenAppAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(app, """DROP TABLE "Accounts" """));
        Assert.Contains(error.SqlState, new[] { InsufficientPrivilege, UndefinedTable }, StringComparer.Ordinal);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>A fresh database <c>fh_roles_&lt;hex&gt;</c> with the roles script and the schema; dropped afterwards.</summary>
    public sealed class RoleDatabase : IAsyncLifetime
    {
        private readonly string? _adminConnectionString = Environment.GetEnvironmentVariable("FAMILYHOME_TEST_POSTGRES");
        private readonly string _name = "fh_roles_" + RandomNumberGenerator.GetHexString(16, lowercase: true);
        private readonly string _migratorPassword = RandomNumberGenerator.GetHexString(32);
        private readonly string _appPassword = RandomNumberGenerator.GetHexString(32);
        private bool _created;

        public string MigratorConnectionString => WithUser("familyhome_migrator", _migratorPassword);

        /// <summary>Skips the test without a database, or fails it if a database is required.</summary>
        public void Require()
        {
            if (_adminConnectionString is not null) return;
            if (string.Equals(Environment.GetEnvironmentVariable("FAMILYHOME_TEST_POSTGRES_REQUIRED"), "1", StringComparison.Ordinal))
                Assert.Fail("FAMILYHOME_TEST_POSTGRES is not set, but FAMILYHOME_TEST_POSTGRES_REQUIRED=1.");
            Assert.Skip("FAMILYHOME_TEST_POSTGRES is not set; the database role tests need a PostgreSQL superuser connection.");
        }

        public async ValueTask InitializeAsync()
        {
            if (_adminConnectionString is null) return;
            var ct = TestContext.Current.CancellationToken;

            await using (var admin = new NpgsqlConnection(_adminConnectionString))
            {
                await admin.OpenAsync(ct);
                // _name is "fh_roles_" plus hex digits, so it is a safe identifier
                await using var create = new NpgsqlCommand($"CREATE DATABASE {_name}", admin);
                await create.ExecuteNonQueryAsync(ct);
                _created = true;
            }

            await RunRolesScriptAsync();
            await using (var db = await OpenAdminAsync())
            {
                // ALTER ROLE takes no bind parameters: pass the password as a session setting, never in the SQL text
                foreach (var (role, password) in new[] { ("familyhome_migrator", _migratorPassword), ("familyhome_app", _appPassword) })
                {
                    await using var set = new NpgsqlCommand("SELECT set_config('familyhome.test_password', $1, false)", db);
                    set.Parameters.AddWithValue(password);
                    await set.ExecuteNonQueryAsync(ct);
                    await using var alter = new NpgsqlCommand(
                        $"DO $$ BEGIN EXECUTE format('ALTER ROLE {role} PASSWORD %L', current_setting('familyhome.test_password')); END $$", db);
                    await alter.ExecuteNonQueryAsync(ct);
                }
            }

            var exitCode = await DatabaseMigrator.RunAsync(MigratorConnectionString, ct);
            if (exitCode != 0) throw new InvalidOperationException($"migrate exited with {exitCode}");
        }

        public async Task RunRolesScriptAsync()
        {
            var sql = await File.ReadAllTextAsync(FindRepositoryFile("deploy/db-init/10-roles.sql"), TestContext.Current.CancellationToken);
            await using var db = await OpenAdminAsync();
            await using var command = new NpgsqlCommand(sql, db);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        public async Task<NpgsqlConnection> OpenAppAsync()
        {
            var connection = new NpgsqlConnection(WithUser("familyhome_app", _appPassword));
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            return connection;
        }

        public async ValueTask DisposeAsync()
        {
            if (!_created) return;
            NpgsqlConnection.ClearAllPools();
            await using var admin = new NpgsqlConnection(_adminConnectionString);
            await admin.OpenAsync();
            await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS {_name} WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync();
        }

        private async Task<NpgsqlConnection> OpenAdminAsync()
        {
            var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(_adminConnectionString) { Database = _name }.ConnectionString);
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            return connection;
        }

        private string WithUser(string user, string password) =>
            new NpgsqlConnectionStringBuilder(_adminConnectionString) { Database = _name, Username = user, Password = password, Pooling = false }.ConnectionString;

        private static string FindRepositoryFile(string relativePath)
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, relativePath);
                if (File.Exists(candidate)) return candidate;
            }

            throw new FileNotFoundException($"{relativePath} not found above {AppContext.BaseDirectory}");
        }
    }
}
