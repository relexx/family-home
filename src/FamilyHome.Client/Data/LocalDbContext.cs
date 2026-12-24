using FamilyHome.Shared.Model;
using FamilyHome.Shared.Sync;
using Microsoft.EntityFrameworkCore;

namespace FamilyHome.Client.Data;

/// <summary>Local offline copy of the family data, the server copies and the outbox (docs/SPEZIFIKATION.md 4.2).</summary>
public class LocalDbContext : DbContext
{
    public static string DatabasePath { get; set; } = DefaultDatabasePath();

    /// <summary>
    /// The database file in the user's local application data. <see cref="Environment.SpecialFolderOption.Create"/>,
    /// because without it the folder lookup returns an empty string when the folder does not exist yet (a fresh Linux
    /// user without <c>~/.local/share</c>), and the database would land in the working directory.
    /// </summary>
    public static string DefaultDatabasePath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
            "FamilyHome",
            "familyhome.db");

    public LocalDbContext()
    {
    }

    public LocalDbContext(DbContextOptions<LocalDbContext> options) : base(options)
    {
    }

    public DbSet<Person> People => Set<Person>();
    public DbSet<CalendarInfo> Calendars => Set<CalendarInfo>();
    public DbSet<EventCategory> EventCategories => Set<EventCategory>();
    public DbSet<CalendarEvent> Events => Set<CalendarEvent>();
    public DbSet<EventOverride> EventOverrides => Set<EventOverride>();
    public DbSet<EventAttendee> EventAttendees => Set<EventAttendee>();
    public DbSet<Reminder> Reminders => Set<Reminder>();
    public DbSet<TodoList> TodoLists => Set<TodoList>();
    public DbSet<TodoCategory> TodoCategories => Set<TodoCategory>();
    public DbSet<TodoItem> TodoItems => Set<TodoItem>();
    public DbSet<PurchaseHistory> PurchaseHistory => Set<PurchaseHistory>();

    public DbSet<PendingChange> Outbox => Set<PendingChange>();
    public DbSet<ServerCopy> ServerCopies => Set<ServerCopy>();
    public DbSet<SyncState> SyncState => Set<SyncState>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        if (options.IsConfigured) return;
        Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
        options.UseSqlite($"Data Source={DatabasePath}");
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        foreach (var type in b.Model.GetEntityTypes().Where(t => typeof(EntityBase).IsAssignableFrom(t.ClrType)))
            b.Entity(type.ClrType).Ignore(nameof(EntityBase.IsDeleted));

        // SQLite cannot sort or compare DateTimeOffset, so the event times are stored as UTC ticks
        b.Entity<CalendarEvent>().Property(e => e.StartUtc).HasConversion(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
        b.Entity<CalendarEvent>().Property(e => e.EndUtc).HasConversion(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
        b.Entity<CalendarEvent>().HasIndex(e => e.StartUtc);

        b.Entity<PendingChange>().HasKey(c => c.Position);
        b.Entity<PendingChange>().HasIndex(c => c.ChangeId).IsUnique();
        b.Entity<ServerCopy>().HasKey(c => new { c.EntityType, c.EntityId });
        b.Entity<SyncState>().HasKey(s => s.Id);
    }
}

/// <summary>An outbox entry the server has not confirmed yet.</summary>
public class PendingChange
{
    /// <summary>The write order in the outbox; the push takes the entries in this order.</summary>
    public long Position { get; set; }
    public Guid ChangeId { get; set; } = Guid.CreateVersion7();
    public string EntityType { get; set; } = "";
    public Guid EntityId { get; set; }
    public ChangeOperation Operation { get; set; }
    public string? PatchJson { get; set; }
    public long BaseSeq { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}

public class SyncState
{
    public int Id { get; set; } = 1;

    /// <summary>The pull cursor: the highest Seq the device has applied; it never moves backwards.</summary>
    public long LastPulledSeq { get; set; }
    public DateTimeOffset? LastSyncAt { get; set; }
}
