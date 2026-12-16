using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using FamilyHome.Client.Sync;

namespace FamilyHome.Client.Tests;

/// <summary>Server trust through one root and the device id from the certificate (client-dev-connection).</summary>
public sealed class DevConnectionTests : IDisposable
{
    private readonly X509Certificate2 _root = CreateRoot("CN=Dev Root");
    private readonly X509Certificate2 _otherRoot = CreateRoot("CN=Other Root");

    public void Dispose()
    {
        _root.Dispose();
        _otherRoot.Dispose();
    }

    [Fact]
    public void ServerCertificateFromTheRootForLocalhost_IsTrusted()
    {
        using var server = Issue(_root, "localhost");

        Assert.True(ServerTrust.IsTrusted(_root, "localhost", server, null));
    }

    [Fact]
    public void ServerCertificateFromAnotherRoot_IsNotTrusted()
    {
        using var server = Issue(_otherRoot, "localhost");

        Assert.False(ServerTrust.IsTrusted(_root, "localhost", server, null));
    }

    [Fact]
    public void ServerCertificateForAnotherHost_IsNotTrusted()
    {
        using var server = Issue(_root, "example.org");

        Assert.False(ServerTrust.IsTrusted(_root, "localhost", server, null));
    }

    [Fact]
    public void NoServerCertificate_IsNotTrusted() => Assert.False(ServerTrust.IsTrusted(_root, "localhost", null, null));

    [Fact]
    public void TheRootItselfAsServerCertificate_IsNotTrusted() => Assert.False(ServerTrust.IsTrusted(_root, "localhost", _root, null));

    [Fact]
    public void DeviceCertificateWithKeyAndDeviceIdAsCn_GivesTheId()
    {
        var id = Guid.CreateVersion7();
        using var certificate = SelfSigned($"CN={id:D}");

        Assert.True(DeviceCertificate.TryGetDeviceId(certificate, out var read));
        Assert.Equal(id, read);
    }

    [Fact]
    public void DeviceCertificateWithoutKey_GivesNoId()
    {
        using var withKey = SelfSigned($"CN={Guid.CreateVersion7():D}");
        using var withoutKey = X509CertificateLoader.LoadCertificate(withKey.RawData);

        Assert.False(DeviceCertificate.TryGetDeviceId(withoutKey, out _));
    }

    [Fact]
    public void CertificateWithANameAsCn_GivesNoId()
    {
        using var certificate = SelfSigned("CN=pixel");

        Assert.False(DeviceCertificate.TryGetDeviceId(certificate, out _));
    }

    private static X509Certificate2 CreateRoot(string subject)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest(subject, key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1));
    }

    private static X509Certificate2 Issue(X509Certificate2 issuer, string host)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=" + host, key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(host);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        return request.Create(issuer, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1), [1, 2, 3, 4]);
    }

    private static X509Certificate2 SelfSigned(string subject)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return new CertificateRequest(subject, key, HashAlgorithmName.SHA256)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1));
    }
}
