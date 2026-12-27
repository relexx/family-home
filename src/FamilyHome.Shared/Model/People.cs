namespace FamilyHome.Shared.Model;

/// <summary>A person: a family member, later also a contact in the people graph.</summary>
public class Person : EntityBase
{
    public string DisplayName { get; set; } = "";
    /// <summary>Colour as #RRGGBB, e.g. for events and filters.</summary>
    public string Color { get; set; } = "#6750A4";
    public DateOnly? Birthday { get; set; }
    public bool IsFamilyMember { get; set; }
    public Guid? AccountId { get; set; }
}

/// <summary>The account of a family member. There is no password: a person signs in with a passkey, a device proves
/// itself with its certificate (docs/SECURITY-CONCEPT.md ch. 2).</summary>
public class Account
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string DisplayName { get; set; } = "";
    public Role Role { get; set; }
    /// <summary>The person of a family member; <c>null</c> only for admin-only accounts (<see cref="Role.None"/>).</summary>
    public Guid? PersonId { get; set; }
    /// <summary>Admin privilege, separate from the family role (docs/SPECIFICATION.md ch. 5.1).
    /// Valid combinations: <see cref="Security.AccountInvariants"/>.</summary>
    public bool IsAdmin { get; set; }
    /// <summary>Always true for parents; parents can switch it off for children.</summary>
    public bool PasskeyRequired { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
