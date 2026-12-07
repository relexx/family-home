using FamilyHome.Shared.Model;

namespace FamilyHome.Shared.Security;

/// <summary>
/// Valid combinations of family role, admin privilege and person (docs/SPEZIFIKATION.md Kap. 5.1), for accounts and
/// invitations. The server enforces the same rules as database check constraints (FamilyHomeDbContext).
/// </summary>
public static class AccountInvariants
{
    public static bool IsValid(Role role, bool isAdmin, Guid? personId) => role switch
    {
        Role.Parent => personId is not null,
        Role.Child => personId is not null && !isAdmin,
        Role.None => personId is null && isAdmin,
        _ => false,
    };
}
