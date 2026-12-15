using FamilyHome.Client.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FamilyHome.Client.Tests;

/// <summary>Local store: outbox, server copies, rebuild, push results and pulled pages (client-local-store).</summary>
public sealed class LocalStoreTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public LocalStoreTests()
    {
        _connection.Open();
    }

    private LocalDbContext NewContext() => new(new DbContextOptionsBuilder<LocalDbContext>().UseSqlite(_connection).Options);

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task EnsureCreated_CreatesTheOutboxAndServerCopyTables()
    {
        await using var db = NewContext();
        await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, await db.Outbox.CountAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(0, await db.ServerCopies.CountAsync(cancellationToken: TestContext.Current.CancellationToken));
    }
}
