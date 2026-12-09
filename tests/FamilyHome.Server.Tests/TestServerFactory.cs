using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using FamilyHome.Server.Auth;
using FamilyHome.Server.Data;
using FamilyHome.Server.Security;
using FamilyHome.Shared.Model;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FamilyHome.Server.Tests;

/// <summary>
/// Startet den Server mit vorbereiteter Familien-CA und SQLite-In-Memory statt PostgreSQL (Umgebung "Testing").
/// Simuliert Caddy: Anfragen aus <see cref="ProxyAddress"/> gelten als vom vertrauenswürdigen Proxy.
/// </summary>
public sealed class TestServerFactory : WebApplicationFactory<Program>
{
    public const string ProxyAddress = "10.99.0.2";

    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public FamilyCertificateAuthority Ca { get; } = FamilyCertificateAuthority.CreateNew(TimeProvider.System);

    /// <summary>Host environment of the test server; "Development" only for development-only features.</summary>
    public string EnvironmentName { get; init; } = "Testing";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _connection.Open();
        builder.UseEnvironment(EnvironmentName);
        builder.UseSetting("ConnectionStrings:FamilyHome", "Host=unused;Password=test-only");
        builder.UseSetting("Security:TrustedProxyNetworks:0", ProxyAddress + "/32");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<FamilyHomeDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<FamilyHomeDbContext>>();
            services.AddDbContext<FamilyHomeDbContext>(o => o.UseSqlite(_connection));

            services.AddSingleton(sp =>
            {
                var provider = ActivatorUtilities.CreateInstance<CertificateAuthorityProvider>(sp);
                provider.Use(Ca);
                return provider;
            });
        });
    }

    public void EnsureDatabase()
    {
        using var scope = Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<FamilyHomeDbContext>().Database.EnsureCreated();
    }

    /// <summary>
    /// Creates a valid account (a person for Parent and Child, none for <see cref="Role.None"/>) and a device, and returns
    /// the device certificate issued by the family CA together with the account ID.
    /// </summary>
    public (X509Certificate2 Certificate, Guid AccountId) CreateRegisteredDevice(Role role = Role.Parent, bool active = true, bool isAdmin = false)
    {
        EnsureDatabase();
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var csr = new CertificateRequest("CN=x", key, HashAlgorithmName.SHA256).CreateSigningRequestPem();
        var deviceId = Guid.CreateVersion7();
        var cert = Ca.IssueDeviceCertificate(csr, deviceId);

        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyHomeDbContext>();
        var account = new Account
        {
            DisplayName = "Test",
            Role = role,
            PersonId = role == Role.None ? null : Guid.CreateVersion7(),
            IsAdmin = isAdmin,
            CreatedAt = DateTimeOffset.UnixEpoch,
        };
        db.Accounts.Add(account);
        db.Devices.Add(new Device
        {
            Id = deviceId,
            AccountId = account.Id,
            Name = "Testgerät",
            CertThumbprint = cert.GetCertHashString(HashAlgorithmName.SHA256),
            CertNotAfter = new DateTimeOffset(cert.NotAfter.ToUniversalTime(), TimeSpan.Zero),
            IsActive = active,
        });
        db.SaveChanges();
        return (cert, account.Id);
    }

    /// <summary>Sends a request as Caddy would: from <paramref name="remoteAddress"/>, with the client certificate header.
    /// <paramref name="path"/> may contain a query string.</summary>
    /// <param name="jsonBody">Optional JSON request body, e.g. for POST endpoints.</param>
    public Task<HttpContext> SendViaProxyAsync(
        string path, X509Certificate2 cert, string remoteAddress, string? forwardedFor = null, string method = "GET", string? jsonBody = null)
    {
        _ = CreateClient();
        return Server.SendAsync(ctx =>
        {
            ctx.Request.Method = method;
            var query = path.IndexOf('?', StringComparison.Ordinal);
            ctx.Request.Path = query < 0 ? path : path[..query];
            if (query >= 0) ctx.Request.QueryString = new QueryString(path[query..]);
            ctx.Connection.RemoteIpAddress = IPAddress.Parse(remoteAddress);
            ctx.Request.Headers[DeviceAuthentication.ClientCertificateHeader] = Convert.ToBase64String(cert.RawData);
            // Wie Caddy: Der Proxy terminiert TLS und meldet das per X-Forwarded-Proto. Der Zertifikat-Handler
            // authentifiziert nur HTTPS-Anfragen – ohne vertrauenswürdige Forwarded Headers gäbe es keine Anmeldung.
            ctx.Request.Headers["X-Forwarded-Proto"] = "https";
            ctx.Request.Headers["X-Forwarded-For"] = forwardedFor ?? "198.51.100.7";
            if (jsonBody is not null)
            {
                var bytes = System.Text.Encoding.UTF8.GetBytes(jsonBody);
                ctx.Request.ContentType = "application/json";
                ctx.Request.ContentLength = bytes.Length;
                ctx.Request.Body = new MemoryStream(bytes);
                // TestServer.SendAsync marks the request as bodiless; minimal APIs would then ignore the body
                ctx.Features.Set<IHttpRequestBodyDetectionFeature>(new HasBody());
            }
        }, Xunit.TestContext.Current.CancellationToken);
    }

    private sealed class HasBody : IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => true;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _connection.Dispose();
            Ca.Dispose();
        }
    }
}
