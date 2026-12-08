using FamilyHome.Server.Auth;
using FamilyHome.Server.Data;
using FamilyHome.Shared.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyHome.Server.Tests;

/// <summary>Admin privilege and family role on the server (docs/SPEZIFIKATION.md Kap. 5.1).</summary>
public sealed class AccountRoleTests(TestServerFactory factory) : IClassFixture<TestServerFactory>
{
    private const string PushBody = """{"deviceId":"00000000-0000-0000-0000-000000000000","changes":[]}""";

    private Task<Microsoft.AspNetCore.Http.HttpContext> SendAsync(
        string path, System.Security.Cryptography.X509Certificates.X509Certificate2 cert, string method = "GET", string? jsonBody = null) =>
        factory.SendViaProxyAsync(path, cert, TestServerFactory.ProxyAddress, method: method, jsonBody: jsonBody);

    [Fact]
    public async Task AdminDevice_GetsAdminClaimTrue_ParentWithoutAdmin_GetsFalse()
    {
        using var admin = factory.CreateRegisteredDevice(Role.Parent, isAdmin: true).Certificate;
        using var parent = factory.CreateRegisteredDevice(Role.Parent).Certificate;

        var adminContext = await SendAsync("/api/v1/info", admin);
        var parentContext = await SendAsync("/api/v1/info", parent);

        Assert.Equal("true", adminContext.User.FindFirst(FamilyHomeClaims.IsAdmin)?.Value);
        Assert.Equal("false", parentContext.User.FindFirst(FamilyHomeClaims.IsAdmin)?.Value);
        Assert.NotNull(parentContext.User.FindFirst(FamilyHomeClaims.PersonId));
    }

    [Fact]
    public async Task AdminOnly_IsAuthenticated_ButGetsNoContent()
    {
        using var cert = factory.CreateRegisteredDevice(Role.None, isAdmin: true).Certificate;

        var info = await SendAsync("/api/v1/info", cert);
        var pull = await SendAsync("/api/v1/sync/pull?since=0", cert);
        var push = await SendAsync("/api/v1/sync/push", cert, "POST", PushBody);

        Assert.Equal(200, info.Response.StatusCode);
        Assert.Null(info.User.FindFirst(FamilyHomeClaims.PersonId));
        Assert.Equal(403, pull.Response.StatusCode);
        Assert.Equal(403, push.Response.StatusCode);
    }

    [Fact]
    public async Task Parent_IsNotForbidden_OnPull()
    {
        using var cert = factory.CreateRegisteredDevice(Role.Parent).Certificate;

        var pull = await SendAsync("/api/v1/sync/pull?since=0", cert);

        Assert.NotEqual(403, pull.Response.StatusCode);
        Assert.Equal(200, pull.Response.StatusCode);
    }

    public static TheoryData<Role, bool, bool> InvalidCombinations() => new()
    {
        { Role.Child, true, true },
        { Role.None, true, true },
        { Role.None, false, false },
    };

    [Theory]
    [MemberData(nameof(InvalidCombinations))]
    public void SavingAnInvalidAccount_IsRejectedByTheCheckConstraint(Role role, bool isAdmin, bool hasPerson)
    {
        factory.EnsureDatabase();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyHomeDbContext>();
        db.Accounts.Add(new Account
        {
            DisplayName = "Invalid",
            Role = role,
            IsAdmin = isAdmin,
            PersonId = hasPerson ? Guid.CreateVersion7() : null,
        });

        Assert.Throws<DbUpdateException>(() => db.SaveChanges());
    }

    [Fact]
    public async Task RevokingTheAdminFlag_TakesEffectOnTheNextRequest()
    {
        var (cert, accountId) = factory.CreateRegisteredDevice(Role.Parent, isAdmin: true);
        using (cert)
        {
            Assert.Equal("true", (await SendAsync("/api/v1/info", cert)).User.FindFirst(FamilyHomeClaims.IsAdmin)?.Value);

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<FamilyHomeDbContext>();
                var account = await db.Accounts.SingleAsync(a => a.Id == accountId, TestContext.Current.CancellationToken);
                account.IsAdmin = false;
                await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            Assert.Equal("false", (await SendAsync("/api/v1/info", cert)).User.FindFirst(FamilyHomeClaims.IsAdmin)?.Value);
        }
    }
}
