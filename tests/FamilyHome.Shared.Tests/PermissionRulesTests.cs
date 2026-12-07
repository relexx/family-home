using FamilyHome.Shared.Model;
using FamilyHome.Shared.Security;

namespace FamilyHome.Shared.Tests;

public class PermissionRulesTests
{
    private static readonly Guid[] NoAttendees = [];

    private static Actor Parent(bool isAdmin = false) => new(Guid.CreateVersion7(), Guid.CreateVersion7(), Role.Parent, isAdmin);
    private static Actor Child() => new(Guid.CreateVersion7(), Guid.CreateVersion7(), Role.Child, false);
    private static Actor AdminOnly() => new(Guid.CreateVersion7(), null, Role.None, true);

    private static readonly Func<Actor, bool>[] AdminRules =
    [
        PermissionRules.CanManageAccounts, PermissionRules.CanUnblockDevice,
        PermissionRules.CanSeeAuditLog, PermissionRules.CanChangeSecurityPolicy,
    ];

    private static readonly Func<Actor, bool>[] ParentRules =
    [
        PermissionRules.CanManageListsAndCategories, PermissionRules.CanManageSources,
        PermissionRules.CanChangeChildrenMayCreatePrivateLists,
    ];

    // --- Content -----------------------------------------------------------------------------------------------------

    [Fact]
    public void AdminOnly_GetsNoContent_EvenForOwnEventsAndLists()
    {
        var admin = AdminOnly();
        var ownEvent = new CalendarEvent { CreatedBy = admin.AccountId, IsPrivate = false };
        var ownList = new TodoList { CreatedBy = admin.AccountId, Kind = TodoListKind.Shopping, ParentsOnly = false };

        Assert.False(PermissionRules.CanSeeEvent(admin, ownEvent, NoAttendees));
        Assert.False(PermissionRules.CanEditEvent(admin, ownEvent, NoAttendees));
        Assert.False(PermissionRules.CanDeleteEvent(admin, ownEvent));
        Assert.False(PermissionRules.CanSeeList(admin, ownList));
        Assert.False(PermissionRules.CanAddItem(admin, ownList));
        Assert.False(PermissionRules.CanCheckItem(admin, ownList));
    }

    [Fact]
    public void ParentAdmin_KeepsTheContentResultsOfAParent()
    {
        var other = Guid.CreateVersion7();
        var privateEvent = new CalendarEvent { CreatedBy = other, IsPrivate = true };
        var parentsOnlyList = new TodoList { CreatedBy = other, Kind = TodoListKind.General, ParentsOnly = true };

        foreach (var parent in new[] { Parent(isAdmin: false), Parent(isAdmin: true) })
        {
            Assert.True(PermissionRules.CanSeeEvent(parent, privateEvent, NoAttendees));
            Assert.True(PermissionRules.CanEditEvent(parent, privateEvent, NoAttendees));
            Assert.True(PermissionRules.CanDeleteEvent(parent, privateEvent));
            Assert.True(PermissionRules.CanSeeList(parent, parentsOnlyList));
            Assert.True(PermissionRules.CanAddItem(parent, parentsOnlyList));
            Assert.True(PermissionRules.CanCheckItem(parent, parentsOnlyList));
        }
    }

    [Fact]
    public void Child_StillSeesOwnAndAttendedEvents()
    {
        var child = Child();
        var attended = new CalendarEvent { CreatedBy = Guid.CreateVersion7(), IsPrivate = true };

        Assert.True(PermissionRules.CanSeeEvent(child, attended, [child.PersonId!.Value]));
        Assert.False(PermissionRules.CanSeeEvent(child, attended, NoAttendees));
    }

    // --- Administration and family settings --------------------------------------------------------------------------

    [Fact]
    public void AdminRules_AreFalse_ForParentWithoutAdminAndForChild()
    {
        foreach (var rule in AdminRules)
        {
            Assert.False(rule(Parent(isAdmin: false)));
            Assert.False(rule(Child()));
        }
    }

    [Fact]
    public void AdminRules_AreTrue_ForParentAdminAndAdminOnly()
    {
        foreach (var rule in AdminRules)
        {
            Assert.True(rule(Parent(isAdmin: true)));
            Assert.True(rule(AdminOnly()));
        }
    }

    [Fact]
    public void ParentRules_AreFalse_ForChildAndAdminOnly()
    {
        foreach (var rule in ParentRules)
        {
            Assert.False(rule(Child()));
            Assert.False(rule(AdminOnly()));
            Assert.True(rule(Parent(isAdmin: false)));
        }
    }

    [Fact]
    public void CanInviteChildDevice_ForAdminsAndParents_NotForChildren()
    {
        Assert.False(PermissionRules.CanInviteChildDevice(Child()));
        Assert.True(PermissionRules.CanInviteChildDevice(Parent()));
        Assert.True(PermissionRules.CanInviteChildDevice(AdminOnly()));
    }

    // --- Devices -----------------------------------------------------------------------------------------------------

    private static void AssertDevice(bool expected, Actor actor, Guid ownerAccountId, Role ownerRole)
    {
        Assert.Equal(expected, PermissionRules.CanSeeDevice(actor, ownerAccountId, ownerRole));
        Assert.Equal(expected, PermissionRules.CanBlockDevice(actor, ownerAccountId, ownerRole));
    }

    [Fact]
    public void Device_OfAnotherParentOrChild_IsNotVisible_ToParentOrChild()
    {
        AssertDevice(false, Parent(), Guid.CreateVersion7(), Role.Parent);
        AssertDevice(false, Child(), Guid.CreateVersion7(), Role.Child);
        AssertDevice(false, Child(), Guid.CreateVersion7(), Role.Parent);
        AssertDevice(false, Parent(), Guid.CreateVersion7(), Role.None);
    }

    [Fact]
    public void Device_OwnForEveryone_ChildrensForParents_AllForAdmins()
    {
        foreach (var actor in new[] { Parent(), Parent(isAdmin: true), Child(), AdminOnly() })
            AssertDevice(true, actor, actor.AccountId, actor.Role);

        AssertDevice(true, Parent(), Guid.CreateVersion7(), Role.Child);
        AssertDevice(true, AdminOnly(), Guid.CreateVersion7(), Role.Parent);
        AssertDevice(true, Parent(isAdmin: true), Guid.CreateVersion7(), Role.Parent);
        AssertDevice(true, AdminOnly(), Guid.CreateVersion7(), Role.None);
    }

    // --- Last admin --------------------------------------------------------------------------------------------------

    private static Account ActiveAdmin() => new() { Role = Role.Parent, PersonId = Guid.CreateVersion7(), IsAdmin = true, IsActive = true };

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void LeavesAtLeastOneAdmin_IsFalse_ForTheOnlyActiveAdmin(bool newIsAdmin, bool newIsActive) =>
        Assert.False(PermissionRules.LeavesAtLeastOneAdmin(ActiveAdmin(), newIsAdmin, newIsActive, activeAdminCount: 1));

    [Fact]
    public void LeavesAtLeastOneAdmin_IsTrue_WithAnotherAdmin_ForNonAdmins_AndForInactiveTargets()
    {
        Assert.True(PermissionRules.LeavesAtLeastOneAdmin(ActiveAdmin(), newIsAdmin: false, newIsActive: false, activeAdminCount: 2));
        Assert.True(PermissionRules.LeavesAtLeastOneAdmin(ActiveAdmin(), newIsAdmin: true, newIsActive: true, activeAdminCount: 1));

        var parent = new Account { Role = Role.Parent, PersonId = Guid.CreateVersion7(), IsAdmin = false, IsActive = true };
        Assert.True(PermissionRules.LeavesAtLeastOneAdmin(parent, newIsAdmin: false, newIsActive: false, activeAdminCount: 1));

        var inactiveAdmin = new Account { Role = Role.Parent, PersonId = Guid.CreateVersion7(), IsAdmin = true, IsActive = false };
        Assert.True(PermissionRules.LeavesAtLeastOneAdmin(inactiveAdmin, newIsAdmin: false, newIsActive: false, activeAdminCount: 1));
    }
}
