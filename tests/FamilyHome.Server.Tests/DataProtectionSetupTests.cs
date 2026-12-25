using System.Security.Cryptography;
using FamilyHome.Server.Data;
using FamilyHome.Server.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FamilyHome.Server.Tests;

/// <summary>
/// The family CA's key stays readable when the server starts from another directory, and a missing key ring stops the
/// server with a clear message.
/// </summary>
public sealed class DataProtectionSetupTests : IDisposable
{
    private const string Purpose = "FamilyHome.Tests";
    private readonly DirectoryInfo _keys = Directory.CreateTempSubdirectory("fh-dp-keys-");

    public void Dispose() => _keys.Delete(recursive: true);

    [Fact]
    public void AnotherContentRoot_StillDecrypts()
    {
        var protectedText = Protector(Pinned, "/srv/a").Protect("secret");

        Assert.Equal("secret", Protector(Pinned, "/workspaces/worktree/src/FamilyHome.Server").Unprotect(protectedText));
    }

    [Fact]
    public void WithoutThePinnedName_AnotherContentRootCannotDecrypt()
    {
        // The default the pinned name replaces: the content root path is part of every payload
        void Default(IServiceCollection s) => s.AddDataProtection().PersistKeysToFileSystem(_keys);
        var protectedText = Protector(Default, "/srv/a").Protect("secret");

        Assert.ThrowsAny<CryptographicException>(() => Protector(Default, "/srv/b").Unprotect(protectedText));
    }

    [Fact]
    public async Task CaFromAnotherContentRoot_Loads()
    {
        using var connection = OpenDatabase();
        string created;
        using (var first = CaProvider(connection, _keys, "/srv/a"))
        {
            await first.InitializeAsync(TestContext.Current.CancellationToken);
            created = first.Current.CertificatePem;
        }

        using var second = CaProvider(connection, _keys, "/srv/b");
        await second.InitializeAsync(TestContext.Current.CancellationToken);

        Assert.Equal(created, second.Current.CertificatePem);
    }

    [Fact]
    public async Task CaWithAnotherKeyRing_StopsWithAClearMessage()
    {
        using var connection = OpenDatabase();
        using (var first = CaProvider(connection, _keys, "/srv/a"))
            await first.InitializeAsync(TestContext.Current.CancellationToken);

        var otherKeys = Directory.CreateTempSubdirectory("fh-dp-other-");
        try
        {
            using var second = CaProvider(connection, otherKeys, "/srv/a");
            var e = await Assert.ThrowsAsync<InvalidOperationException>(() => second.InitializeAsync(TestContext.Current.CancellationToken));

            Assert.Contains(DataProtectionSetup.KeysPathSetting, e.Message, StringComparison.Ordinal);
            Assert.IsAssignableFrom<CryptographicException>(e.InnerException);
        }
        finally
        {
            otherKeys.Delete(recursive: true);
        }
    }

    [Fact]
    public void Production_WithoutKeysPath_DoesNotStart()
    {
        var builder = Builder(Environments.Production);

        var e = Assert.Throws<InvalidOperationException>(() => builder.AddFamilyHomeDataProtection());
        Assert.Contains(DataProtectionSetup.KeysPathSetting, e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Production_WithKeysPath_Starts()
    {
        var builder = Builder(Environments.Production);
        builder.Configuration[DataProtectionSetup.KeysPathSetting] = _keys.FullName;

        builder.AddFamilyHomeDataProtection();

        using var services = builder.Services.BuildServiceProvider();
        var protector = services.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);
        Assert.Equal("secret", protector.Unprotect(protector.Protect("secret")));
        Assert.NotEmpty(_keys.GetFiles("key-*.xml"));
    }

    [Theory]
    [InlineData("keys")]
    [InlineData("./keys")]
    [InlineData("../keys")]
    public void RelativeKeysPath_IsRefused(string path)
    {
        var e = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddFamilyHomeDataProtection(path));
        Assert.Contains(DataProtectionSetup.KeysPathSetting, e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Development_WithoutKeysPath_KeepsThePlatformDefault()
    {
        var builder = Builder(Environments.Development);

        builder.AddFamilyHomeDataProtection();

        using var services = builder.Services.BuildServiceProvider();
        var options = services.GetRequiredService<IOptions<KeyManagementOptions>>().Value;
        Assert.Null(options.XmlRepository); // no repository of ours: ASP.NET Core picks its default
        Assert.Equal(DataProtectionSetup.ApplicationName, services.GetRequiredService<IOptions<DataProtectionOptions>>().Value.ApplicationDiscriminator);
    }

    private void Pinned(IServiceCollection services) => services.AddFamilyHomeDataProtection(_keys.FullName);

    private static IDataProtector Protector(Action<IServiceCollection> configure, string contentRoot)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IHostEnvironment>(new TestHostEnvironment(contentRoot));
        configure(services);
        // Not disposed: the protector outlives this method; the providers hold no unmanaged state
        return services.BuildServiceProvider().GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);
    }

    private static SqliteConnection OpenDatabase()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = new FamilyHomeDbContext(new DbContextOptionsBuilder<FamilyHomeDbContext>().UseSqlite(connection).Options);
        db.Database.EnsureCreated();
        return connection;
    }

    private static CertificateAuthorityProvider CaProvider(SqliteConnection connection, DirectoryInfo keys, string contentRoot)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IHostEnvironment>(new TestHostEnvironment(contentRoot));
        services.AddDbContext<FamilyHomeDbContext>(o => o.UseSqlite(connection));
        services.AddFamilyHomeDataProtection(keys.FullName);
        var provider = services.BuildServiceProvider();
        return new CertificateAuthorityProvider(
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<IDataProtectionProvider>(),
            Options.Create(new SecurityOptions()),
            TimeProvider.System,
            NullLogger<CertificateAuthorityProvider>.Instance);
    }

    private static WebApplicationBuilder Builder(string environment) =>
        WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment, ContentRootPath = AppContext.BaseDirectory });

    private sealed class TestHostEnvironment(string contentRoot) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "FamilyHome.Server";
        public string ContentRootPath { get; set; } = contentRoot;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
