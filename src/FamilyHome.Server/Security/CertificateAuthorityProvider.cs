using FamilyHome.Server.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FamilyHome.Server.Security;

/// <summary>
/// Loads the family CA from the database at startup, or creates it on first start.
/// The private key is encrypted with Data Protection; the public certificate is exported for Caddy.
/// </summary>
public sealed class CertificateAuthorityProvider(
    IServiceScopeFactory scopes,
    IDataProtectionProvider dataProtection,
    IOptions<SecurityOptions> options,
    TimeProvider time,
    ILogger<CertificateAuthorityProvider> logger) : IDisposable
{
    private const string ProtectorPurpose = "FamilyHome.CertificateAuthority.v1";
    private FamilyCertificateAuthority? _current;

    public FamilyCertificateAuthority Current =>
        _current ?? throw new InvalidOperationException("The family CA is not initialized yet.");

    /// <summary>Tests only: use an existing CA, without a database.</summary>
    public void Use(FamilyCertificateAuthority authority) => _current = authority;

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        if (_current is not null) return;

        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyHomeDbContext>();
        var protector = dataProtection.CreateProtector(ProtectorPurpose);

        var record = await db.CertificateAuthority.SingleOrDefaultAsync(ct);
        if (record is null)
        {
            _current = FamilyCertificateAuthority.CreateNew(time);
            db.CertificateAuthority.Add(new CertificateAuthorityRecord
            {
                CertificatePem = _current.CertificatePem,
                PrivateKeyProtected = protector.Protect(_current.ExportPrivateKeyPem()),
            });
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Neue Familien-CA angelegt.");
        }
        else
        {
            _current = FamilyCertificateAuthority.Load(record.CertificatePem, protector.Unprotect(record.PrivateKeyProtected), time);
        }

        var exportPath = options.Value.CaExportPath;
        if (!string.IsNullOrEmpty(exportPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(exportPath)!);
            await File.WriteAllTextAsync(exportPath, _current.CertificatePem, ct);
        }
    }

    public void Dispose() => _current?.Dispose();
}

public sealed class SecurityOptions
{
    public const string Section = "Security";

    /// <summary>
    /// Networks (CIDR) from which the reverse proxy's certificate header is accepted.
    /// Empty: the header is always dropped (except loopback in development).
    /// </summary>
    public string[] TrustedProxyNetworks { get; set; } = [];

    /// <summary>Path the public CA certificate is written to for Caddy (shared volume).</summary>
    public string? CaExportPath { get; set; }

    /// <summary>SHA-256 fingerprints of the official app signing certificates (for assetlinks.json and passkeys).</summary>
    public string[] AppSigningCertFingerprints { get; set; } = [];

    public string AppPackageName { get; set; } = "app.familyhome";

    /// <summary>Older apps get 426 and must update.</summary>
    public string MinAppVersion { get; set; } = "0.1.0";
}
