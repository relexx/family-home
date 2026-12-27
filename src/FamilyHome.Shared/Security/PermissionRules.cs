using FamilyHome.Shared.Model;

namespace FamilyHome.Shared.Security;

/// <summary>Who is signed in: enough context to evaluate the permissions of docs/SPEZIFIKATION.md chapter 5.2.</summary>
/// <param name="PersonId">The actor's person; <c>null</c> for admin-only accounts.</param>
public sealed record Actor(Guid AccountId, Guid? PersonId, Role Role, bool IsAdmin)
{
    public bool IsParent => Role == Role.Parent;
    public bool IsChild => Role == Role.Child;
    /// <summary>Parent or child. Without a family role an account never receives content (admin-only).</summary>
    public bool HasFamilyRole => IsParent || IsChild;

    /// <summary>Attendee checks only work for an actor with a person.</summary>
    internal bool IsAttendee(IReadOnlyCollection<Guid> attendeePersonIds) =>
        PersonId is { } personId && attendeePersonIds.Contains(personId);
}

/// <summary>
/// Permission rules, shared by the server (enforcement) and the app (showing or hiding UI).
/// </summary>
public static class PermissionRules
{
    // Content: only for accounts with a family role (admin-only accounts never receive content)

    public static bool CanSeeEvent(Actor actor, CalendarEvent ev, IReadOnlyCollection<Guid> attendeePersonIds) =>
        actor.HasFamilyRole
        && (actor.IsParent || !ev.IsPrivate || ev.CreatedBy == actor.AccountId || actor.IsAttendee(attendeePersonIds));

    public static bool CanEditEvent(Actor actor, CalendarEvent ev, IReadOnlyCollection<Guid> attendeePersonIds) =>
        actor.HasFamilyRole
        && (actor.IsParent || ev.CreatedBy == actor.AccountId || actor.IsAttendee(attendeePersonIds));

    public static bool CanDeleteEvent(Actor actor, CalendarEvent ev) =>
        actor.HasFamilyRole && (actor.IsParent || ev.CreatedBy == actor.AccountId);

    public static bool CanSeeList(Actor actor, TodoList list) =>
        actor.HasFamilyRole && (actor.IsParent || !list.ParentsOnly);

    public static bool CanAddItem(Actor actor, TodoList list) =>
        actor.HasFamilyRole
        && (actor.IsParent || list.Kind == TodoListKind.Shopping || list.CreatedBy == actor.AccountId);

    public static bool CanCheckItem(Actor actor, TodoList list) => CanSeeList(actor, list);

    // Family settings: parents, with or without the admin privilege

    public static bool CanManageListsAndCategories(Actor actor) => actor.IsParent;

    public static bool CanManageSources(Actor actor) => actor.IsParent;

    public static bool CanChangeChildrenMayCreatePrivateLists(Actor actor) => actor.IsParent;

    // Administration: admins, i.e. parent admins and admin-only accounts (step-up comes with the passkey packages)

    public static bool CanManageAccounts(Actor actor) => actor.IsAdmin;

    public static bool CanUnblockDevice(Actor actor) => actor.IsAdmin;

    public static bool CanSeeAuditLog(Actor actor) => actor.IsAdmin;

    public static bool CanChangeSecurityPolicy(Actor actor) => actor.IsAdmin;

    public static bool CanInviteChildDevice(Actor actor) => actor.IsAdmin || actor.IsParent;

    // Devices: one's own; parents also those of children; admins all

    public static bool CanSeeDevice(Actor actor, Guid ownerAccountId, Role ownerRole) =>
        ownerAccountId == actor.AccountId || actor.IsAdmin || (actor.IsParent && ownerRole == Role.Child);

    /// <summary>Same as <see cref="CanSeeDevice"/>: blocking only tightens access.</summary>
    public static bool CanBlockDevice(Actor actor, Guid ownerAccountId, Role ownerRole) =>
        CanSeeDevice(actor, ownerAccountId, ownerRole);

    /// <summary>
    /// False if changing <paramref name="target"/> to the new admin flag and active state would leave no active admin:
    /// the last active admin can never lose the privilege, be demoted to <see cref="Role.Child"/> or be deactivated.
    /// </summary>
    /// <param name="activeAdminCount">Number of active admins before the change, including the target.</param>
    public static bool LeavesAtLeastOneAdmin(Account target, bool newIsAdmin, bool newIsActive, int activeAdminCount)
    {
        ArgumentNullException.ThrowIfNull(target);
        var isActiveAdmin = target.IsAdmin && target.IsActive;
        var staysActiveAdmin = newIsAdmin && newIsActive;
        return !isActiveAdmin || staysActiveAdmin || activeAdminCount > 1;
    }
}
