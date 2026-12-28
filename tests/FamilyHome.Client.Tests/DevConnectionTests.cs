using System.IO.Pipelines;
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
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
        using var handler = ServerTrust.CreateHandler(_root, "localhost", device);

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

#if DEBUG // the development connection exists only in debug builds
    [Fact]
    public async Task LoopbackConnect_ReachesTheLoopbackPortWithoutResolvingTheName()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var accepted = listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken);

        // ".invalid" never resolves (RFC 6761): a name lookup would fail the connect
        await using var stream = await DevSyncConnection.ConnectToLoopbackAsync(new DnsEndPoint("host.invalid", port), TestContext.Current.CancellationToken);
        using var server = await accepted;

        Assert.Equal(IPAddress.Loopback, ((IPEndPoint)server.Client.RemoteEndPoint!).Address);
    }

    [Fact]
    public async Task DevHandler_ReachesTheLoopbackServerUnderAnUnresolvableName()
    {
        using var server = Issue(_root, "localhost");

        Assert.Equal("ok", await GetThroughDevHandlerAsync(server));
    }

    [Fact]
    public async Task DevHandler_ServerCertificateOfAnotherRoot_IsRefused()
    {
        using var server = Issue(_otherRoot, "localhost");

        await Assert.ThrowsAsync<HttpRequestException>(() => GetThroughDevHandlerAsync(server));
    }

    /// <summary>
    /// A request through <see cref="DevSyncConnection.CreateHandler"/> to "host.invalid" (RFC 6761, never resolves) on
    /// the port of a TLS server on the loopback address. It only arrives if the handler skips the name lookup, and the
    /// server certificate is still checked against <see cref="_root"/> for "localhost". The connection is a socket on
    /// the loopback address: the behaviour under test is the TCP connect itself. The server requires the device
    /// certificate, so the request also shows that the handler presents it.
    /// </summary>
    private async Task<string> GetThroughDevHandlerAsync(X509Certificate2 serverCertificate)
    {
        var directory = Directory.CreateTempSubdirectory("familyhome-dev-");
        var (certificatePath, rootPath) = (DevSyncConnection.CertificatePath, DevSyncConnection.RootPath);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var serverSide = ServeOneRequestAsync(listener, serverCertificate, _root);
        try
        {
            using (var device = IssueDevice(_root))
            {
                DevSyncConnection.CertificatePath = Path.Combine(directory.FullName, "dev-device.p12");
                DevSyncConnection.RootPath = Path.Combine(directory.FullName, "caddy-root.crt");
                await File.WriteAllBytesAsync(DevSyncConnection.CertificatePath, device.Export(X509ContentType.Pkcs12), TestContext.Current.CancellationToken);
                await File.WriteAllBytesAsync(DevSyncConnection.RootPath, _root.Export(X509ContentType.Cert), TestContext.Current.CancellationToken);
            }

            using var connection = DevSyncConnection.TryLoad();
            Assert.NotNull(connection);
            var handler = connection.CreateHandler();
            Assert.False(Assert.IsType<SocketsHttpHandler>(handler).UseProxy); // a configured proxy must not divert it
            using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) }; // a regression fails, not hangs
            return await http.GetStringAsync(new Uri($"https://host.invalid:{port}/"), TestContext.Current.CancellationToken);
        }
        finally
        {
            (DevSyncConnection.CertificatePath, DevSyncConnection.RootPath) = (certificatePath, rootPath);
            listener.Stop();
            await serverSide;
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Accepts one connection, completes TLS 1.3 with <paramref name="certificate"/>, requires a client
    /// certificate from <paramref name="clientRoot"/> (like the proxy) and answers "ok" to the first request. A client
    /// that refuses the server certificate or sends none ends it early; the client side asserts that.</summary>
    private static async Task ServeOneRequestAsync(TcpListener listener, X509Certificate2 certificate, X509Certificate2 clientRoot)
    {
        try
        {
            using var client = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
            await using var ssl = new SslStream(client.GetStream());
            await ssl.AuthenticateAsServerAsync(
                new SslServerAuthenticationOptions
                {
                    ServerCertificate = certificate,
                    EnabledSslProtocols = SslProtocols.Tls13,
                    ClientCertificateRequired = true,
                    CertificateChainPolicy = ServerTrust.CreateChainPolicy(clientRoot),
                },
                TestContext.Current.CancellationToken);
            if (ssl.RemoteCertificate is null) return;
            var buffer = new byte[4096];
            var request = "";
            while (!request.Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                var read = await ssl.ReadAsync(buffer, TestContext.Current.CancellationToken);
                if (read == 0) return;
                request += System.Text.Encoding.ASCII.GetString(buffer, 0, read);
            }
            await ssl.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok"u8.ToArray(), TestContext.Current.CancellationToken);
        }
        catch (Exception e) when (e is AuthenticationException or IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
            // Refused by the client, or the listener stopped before a connection came
        }
    }

#endif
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

    /// <summary>A TLS handshake over in-memory streams (no network, docs/GUIDELINES.md §4): the server sends its
    /// certificate and the intermediate, the client uses the options of <see cref="ServerTrust.CreateHandler"/> for
    /// <see cref="_root"/>.</summary>
    private async Task HandshakeAsync(X509Certificate2 server, X509Certificate2 intermediate)
    {
        var toClient = new Pipe();
        var toServer = new Pipe();
        using var device = SelfSigned($"CN={Guid.CreateVersion7():D}");
        using var handler = ServerTrust.CreateHandler(_root, "localhost", device);
        var serverSide = ServeOneHandshakeAsync(
            new DuplexStream(toServer.Reader.AsStream(), toClient.Writer.AsStream()),
            SslStreamCertificateContext.Create(server, [intermediate], offline: true));

        var ssl = new SslStream(new DuplexStream(toClient.Reader.AsStream(), toServer.Writer.AsStream()));
        var options = handler.SslOptions;
        options.TargetHost = "localhost";
        try
        {
            await ssl.AuthenticateAsClientAsync(options, TestContext.Current.CancellationToken);
        }
        finally
        {
            // Ends the server's read, also when the client rejected the certificate
            await ssl.DisposeAsync();
            await serverSide;
        }
    }

    private static async Task ServeOneHandshakeAsync(Stream transport, SslStreamCertificateContext context)
    {
        await using var ssl = new SslStream(transport);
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

    /// <summary>One end of an in-memory connection: reads from one pipe, writes to the other.</summary>
    private sealed class DuplexStream(Stream read, Stream write) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => read.Read(buffer, offset, count);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            read.ReadAsync(buffer, cancellationToken);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            read.ReadAsync(buffer, offset, count, cancellationToken);

        public override void Write(byte[] buffer, int offset, int count) => write.Write(buffer, offset, count);

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            write.WriteAsync(buffer, cancellationToken);

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            write.WriteAsync(buffer, offset, count, cancellationToken);

        public override void Flush() => write.Flush();

        public override Task FlushAsync(CancellationToken cancellationToken) => write.FlushAsync(cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                read.Dispose();
                write.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>A device certificate like the family CA's: the device id as CN, with its private key.</summary>
    private static X509Certificate2 IssueDevice(X509Certificate2 root)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={Guid.CreateVersion7():D}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.2")], false));
        using var issued = request.Create(root, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1), [9, 9, 9, 9]);
        return issued.CopyWithPrivateKey(key);
    }

    private static X509Certificate2 SelfSigned(string subject)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return new CertificateRequest(subject, key, HashAlgorithmName.SHA256)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1));
    }
}
