using FamilyHome.Shared.Model;
using Microsoft.EntityFrameworkCore;

namespace FamilyHome.Server.Data;

/// <summary>Database of a family server. A server belongs to exactly one family, so there is no tenant separation.</summary>
public class FamilyHomeDbContext(DbContextOptions<FamilyHomeDbContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<ChangeLogEntry> ChangeLog => Set<ChangeLogEntry>();
    public DbSet<SequenceCounter> SequenceCounter => Set<SequenceCounter>();
    public DbSet<AuditLogEntry> AuditLog => Set<AuditLogEntry>();
    public DbSet<CertificateAuthorityRecord> CertificateAuthority => Set<CertificateAuthorityRecord>();

    public DbSet<Person> People => Set<Person>();
    public DbSet<TodoList> TodoLists => Set<TodoList>();
    public DbSet<TodoItem> TodoItems => Set<TodoItem>();

    private static readonly string RoleAdminPersonSql =
        $"""("Role" = {(int)Role.Parent} AND "PersonId" IS NOT NULL)"""
        + $""" OR ("Role" = {(int)Role.Child} AND "PersonId" IS NOT NULL AND NOT "IsAdmin")"""
        + $""" OR ("Role" = {(int)Role.None} AND "PersonId" IS NULL AND "IsAdmin")""";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ChangeLogEntry>().HasKey(c => c.Seq);
        modelBuilder.Entity<ChangeLogEntry>().Property(c => c.Seq).ValueGeneratedNever();
        // Idempotent push: a ChangeId is logged at most once (follow-up entries have none)
        modelBuilder.Entity<ChangeLogEntry>().HasIndex(c => c.ChangeId).IsUnique();
        // The push transaction locks this row first, so it must exist from the start
        modelBuilder.Entity<SequenceCounter>().HasData(new SequenceCounter { Id = Data.SequenceCounter.SingletonId, LastSeq = 0 });
        modelBuilder.Entity<Device>().HasIndex(d => d.CertThumbprint).IsUnique();
        modelBuilder.Entity<AuditLogEntry>().HasIndex(a => a.At);

        // Same rules as AccountInvariants.IsValid; "IsAdmin" is only used as a truth value, so that the expression works
        // on PostgreSQL (boolean) and SQLite (integer) alike.
        modelBuilder.Entity<Account>().ToTable(t => t.HasCheckConstraint("CK_Accounts_RoleAdminPerson", RoleAdminPersonSql));

        // Shared configuration of all synchronized entities
        foreach (var type in modelBuilder.Model.GetEntityTypes().Where(t => typeof(EntityBase).IsAssignableFrom(t.ClrType)))
        {
            modelBuilder.Entity(type.ClrType).HasIndex(nameof(EntityBase.Seq));
            modelBuilder.Entity(type.ClrType).Ignore(nameof(EntityBase.IsDeleted));
        }

        modelBuilder.Entity<TodoItem>().HasIndex(i => new { i.ListId, i.SortOrder });
    }
}

/// <summary>A device with its current device certificate (docs/SECURITY-CONCEPT.md ch. 2.1).</summary>
public class Device
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid AccountId { get; set; }
    public string Name { get; set; } = "";
    /// <summary>SHA-256 fingerprint (hex, upper case) of the currently valid certificate.</summary>
    public string CertThumbprint { get; set; } = "";
    public DateTimeOffset CertNotAfter { get; set; }
    /// <summary>Result of the key attestation, e.g. "StrongBox", "TEE", "Software", "Unknown".</summary>
    public string AttestationLevel { get; set; } = "Unknown";
    public bool IsActive { get; set; } = true;
    public DateTimeOffset LastSeenAt { get; set; }
}

/// <summary>An accepted change; the basis of pull (specification 4.2).</summary>
public class ChangeLogEntry
{
    public long Seq { get; set; }
    public string EntityType { get; set; } = "";
    public Guid EntityId { get; set; }
    public bool IsDelete { get; set; }
    public Guid? ChangeId { get; set; }
    public Guid? AccountId { get; set; }
    public DateTimeOffset At { get; set; }
}

/// <summary>Counter of the monotonic sequence (exactly one row, seeded; the push transaction locks it by writing it first).</summary>
public class SequenceCounter
{
    public const int SingletonId = 1;
    public int Id { get; set; } = SingletonId;
    public long LastSeq { get; set; }
}

/// <summary>Security-relevant events, append only (docs/SECURITY-CONCEPT.md ch. 2.3).</summary>
public class AuditLogEntry
{
    public long Id { get; set; }
    public DateTimeOffset At { get; set; }
    public Guid? AccountId { get; set; }
    public Guid? DeviceId { get; set; }
    public string Action { get; set; } = "";
    public string? Details { get; set; }
}

/// <summary>Family CA. The private key is encrypted with Data Protection (exactly one row).</summary>
public class CertificateAuthorityRecord
{
    public const int SingletonId = 1;
    public int Id { get; set; } = SingletonId;
    public string CertificatePem { get; set; } = "";
    public string PrivateKeyProtected { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
