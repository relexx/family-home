using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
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
    public void ServerCertificateThroughAnIntermediate_WithTheBuiltChain_IsTrusted()
    {
        using var intermediate = CreateIntermediate(_root);
        using var server = Issue(intermediate, "localhost");
        using var chain = BuildChain(_root, intermediate, server);

        Assert.True(ServerTrust.IsTrusted(_root, "localhost", server, chain));
    }

    // What the callback got on Android before the handler passed the chain policy: no chain, so no intermediate
    [Fact]
    public void ServerCertificateThroughAnIntermediate_WithoutAChain_IsNotTrusted()
    {
        using var intermediate = CreateIntermediate(_root);
        using var server = Issue(intermediate, "localhost");

        Assert.False(ServerTrust.IsTrusted(_root, "localhost", server, null));
    }

    [Fact]
    public void ServerCertificateThroughAnIntermediateOfAnotherRoot_IsNotTrusted()
    {
        using var intermediate = CreateIntermediate(_otherRoot);
        using var server = Issue(intermediate, "localhost");
        using var chain = BuildChain(_otherRoot, intermediate, server);

        Assert.False(ServerTrust.IsTrusted(_root, "localhost", server, chain));
    }

    [Fact]
    public void Handler_GivesTheRuntimeTheRootOnlyChainPolicy()
    {
        using var device = SelfSigned($"CN={Guid.CreateVersion7():D}");
        using var handler = Assert.IsType<SocketsHttpHandler>(ServerTrust.CreateHandler(_root, "localhost", device));

        var policy = Assert.IsType<X509ChainPolicy>(handler.SslOptions.CertificateChainPolicy);
        Assert.Equal(X509ChainTrustMode.CustomRootTrust, policy.TrustMode);
        Assert.Equal(_root.Thumbprint, Assert.Single(policy.CustomTrustStore).Thumbprint);
        Assert.Equal(X509RevocationMode.NoCheck, policy.RevocationMode);
    }

    [Fact]
    public async Task Handshake_WithAServerCertificateThroughAnIntermediate_Succeeds()
    {
        using var intermediate = CreateIntermediate(_root);
        using var server = Issue(intermediate, "localhost");

        await HandshakeAsync(server, intermediate);
    }

    [Fact]
    public async Task Handshake_WithAnIntermediateOfAnotherRoot_Fails()
    {
        using var intermediate = CreateIntermediate(_otherRoot);
        using var server = Issue(intermediate, "localhost");

        await Assert.ThrowsAsync<AuthenticationException>(() => HandshakeAsync(server, intermediate));
    }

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

    private static X509Certificate2 CreateIntermediate(X509Certificate2 root)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=Dev Intermediate", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        using var issued = request.Create(root, DateTimeOffset.UtcNow.AddMinutes(-2), DateTimeOffset.UtcNow.AddHours(2), [5, 6, 7, 8]);
        return issued.CopyWithPrivateKey(key);
    }

    /// <summary>A server certificate with its private key, so that it can also serve a real handshake.</summary>
    private static X509Certificate2 Issue(X509Certificate2 issuer, string host)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=" + host, key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(host);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        using var issued = request.Create(issuer, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1), [1, 2, 3, 4]);
        return issued.CopyWithPrivateKey(key);
    }

    /// <summary>The chain the runtime builds with the handler's policy and the intermediate the server sends.</summary>
    private static X509Chain BuildChain(X509Certificate2 root, X509Certificate2 intermediate, X509Certificate2 server)
    {
        var chain = new X509Chain { ChainPolicy = ServerTrust.CreateChainPolicy(root) };
        chain.ChainPolicy.ExtraStore.Add(intermediate);
        Assert.True(chain.Build(server));
        return chain;
    }

    /// <summary>A TLS handshake over loopback: the server sends its certificate and the intermediate, the client
    /// uses the options of <see cref="ServerTrust.CreateHandler"/> for <see cref="_root"/>.</summary>
    private async Task HandshakeAsync(X509Certificate2 server, X509Certificate2 intermediate)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var device = SelfSigned($"CN={Guid.CreateVersion7():D}");
        using var handler = (SocketsHttpHandler)ServerTrust.CreateHandler(_root, "localhost", device);
        var serverSide = ServeOneHandshakeAsync(listener, SslStreamCertificateContext.Create(server, [intermediate], offline: true));

        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, TestContext.Current.CancellationToken);
        await using var ssl = new SslStream(tcp.GetStream());
        var options = handler.SslOptions;
        options.TargetHost = "localhost";
        try
        {
            await ssl.AuthenticateAsClientAsync(options, TestContext.Current.CancellationToken);
        }
        finally
        {
            tcp.Close();
            await serverSide;
        }
    }

    private static async Task ServeOneHandshakeAsync(TcpListener listener, SslStreamCertificateContext context)
    {
        using var socket = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
        await using var ssl = new SslStream(socket.GetStream());
        try
        {
            await ssl.AuthenticateAsServerAsync(
                new SslServerAuthenticationOptions { ServerCertificateContext = context, EnabledSslProtocols = SslProtocols.Tls13 },
                TestContext.Current.CancellationToken);
        }
        catch (AuthenticationException)
        {
            // The client rejected the certificate; the client side asserts that
        }
        catch (IOException)
        {
            // The client closed the connection after rejecting the certificate
        }
    }

    private static X509Certificate2 SelfSigned(string subject)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return new CertificateRequest(subject, key, HashAlgorithmName.SHA256)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1));
    }
}
