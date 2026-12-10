using System.Security.Cryptography.X509Certificates;
using FamilyHome.Server.Data;
using FamilyHome.Server.Dev;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace FamilyHome.Server.Tests;

/// <summary>The dev-device command issues working certificates in Development and refuses everything else.</summary>
public sealed class DevDeviceCommandTests : IDisposable
{
    private readonly string _outDir = Path.Combine(Path.GetTempPath(), "familyhome-dev-device-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task WrittenCertificate_AuthenticatesViaProxy()
    {
        using var factory = DevelopmentFactory();

        Assert.Equal(DevDeviceCommand.Success, await RunAsync(factory, "--name", "phone", "--account", "Parent A"));

        using var cert = LoadCertificate("phone");
        var context = await factory.SendViaProxyAsync("/api/v1/info", cert, TestServerFactory.ProxyAddress);
        Assert.Equal(200, context.Response.StatusCode);
    }

    [Fact]
    public async Task SecondDevice_WithSameAccount_JoinsThatAccount()
    {
        using var factory = DevelopmentFactory();

        await RunAsync(factory, "--name", "phone", "--account", "Parent A");
        await RunAsync(factory, "--name", "desktop", "--account", "Parent A");

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyHomeDbContext>();
        var accountIds = await db.Devices.Select(d => d.AccountId).Distinct().ToListAsync(TestContext.Current.CancellationToken);
        Assert.Single(accountIds);
        Assert.Equal(2, await db.Devices.CountAsync(TestContext.Current.CancellationToken));
        Assert.Single(await db.People.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RunningAgain_ReplacesTheCertificate()
    {
        using var factory = DevelopmentFactory();

        await RunAsync(factory, "--name", "phone", "--account", "Parent A");
        using var oldCert = LoadCertificate("phone");
        await RunAsync(factory, "--name", "phone", "--account", "Parent A");
        using var newCert = LoadCertificate("phone");

        Assert.NotEqual(oldCert.Thumbprint, newCert.Thumbprint, StringComparer.Ordinal);
        // Same convention as EndpointSecurityTests: the certificate handler rejects a known-format but unknown certificate with 403
        Assert.Contains((await factory.SendViaProxyAsync("/api/v1/info", oldCert, TestServerFactory.ProxyAddress)).Response.StatusCode, new[] { 401, 403 });
        Assert.Equal(200, (await factory.SendViaProxyAsync("/api/v1/info", newCert, TestServerFactory.ProxyAddress)).Response.StatusCode);
    }

    [Fact]
    public async Task OutsideDevelopment_IsRefused_AndWritesNothing()
    {
        using var factory = new TestServerFactory();
        factory.EnsureDatabase();

        Assert.Equal(DevDeviceCommand.Refused, await RunAsync(factory, "--name", "phone", "--account", "Parent A"));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyHomeDbContext>();
        Assert.Equal(0, await db.Accounts.CountAsync(TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(_outDir));
    }

    [Theory]
    [InlineData("--name", "../x", "--account", "Parent A")]
    [InlineData("--account", "Parent A")]
    [InlineData("--name", "phone", "--account", "")]
    [InlineData("--name", "phone", "--account", "Parent A", "--role", "admin")]
    public async Task InvalidArguments_AreRefused_AndWriteNothing(params string[] args)
    {
        using var factory = DevelopmentFactory();

        Assert.Equal(DevDeviceCommand.Refused, await RunAsync(factory, args));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyHomeDbContext>();
        Assert.Equal(0, await db.Accounts.CountAsync(TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(_outDir));
    }

    public void Dispose()
    {
        if (Directory.Exists(_outDir)) Directory.Delete(_outDir, recursive: true);
    }

    private static TestServerFactory DevelopmentFactory()
    {
        var factory = new TestServerFactory { EnvironmentName = Environments.Development };
        factory.EnsureDatabase();
        return factory;
    }

    private Task<int> RunAsync(TestServerFactory factory, params string[] options)
    {
        string[] args = [DevDeviceCommand.Verb, .. options, "--out", _outDir];
        return DevDeviceCommand.RunAsync(
            factory.Services, factory.Services.GetRequiredService<IHostEnvironment>(), args, TextWriter.Null,
            TestContext.Current.CancellationToken);
    }

    private X509Certificate2 LoadCertificate(string name) =>
        X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(_outDir, name + ".p12"), password: null);
}
