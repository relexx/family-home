using FamilyHome.Shared.Model;
using FamilyHome.Shared.Security;

namespace FamilyHome.Shared.Tests;

public class AccountInvariantsTests
{
    /// <summary>All 12 combinations of role × admin × person; exactly four are valid (docs/SPEZIFIKATION.md Kap. 5.1).</summary>
    public static TheoryData<Role, bool, bool, bool> AllCombinations()
    {
        var data = new TheoryData<Role, bool, bool, bool>();
        foreach (var role in new[] { Role.Parent, Role.Child, Role.None })
        {
            foreach (var isAdmin in new[] { true, false })
            {
                foreach (var hasPerson in new[] { true, false })
                {
                    var valid = (role, isAdmin, hasPerson) switch
                    {
                        (Role.Parent, true, true) => true,
                        (Role.Parent, false, true) => true,
                        (Role.Child, false, true) => true,
                        (Role.None, true, false) => true,
                        _ => false,
                    };
                    data.Add(role, isAdmin, hasPerson, valid);
                }
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void IsValid_OnlyForParentWithPerson_ChildWithPersonWithoutAdmin_AndAdminOnlyWithoutPerson(
        Role role, bool isAdmin, bool hasPerson, bool expected) =>
        Assert.Equal(expected, AccountInvariants.IsValid(role, isAdmin, hasPerson ? Guid.CreateVersion7() : null));
}
