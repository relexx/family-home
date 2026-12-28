#if DEBUG
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace FamilyHome.Client.Sync;

/// <summary>
/// Debug builds only: the connection to the development server through the development Caddy, with the certificate
/// that <c>dev-device</c> writes (openspec/specs/client-dev-connection/spec.md). Release builds do not contain this file.
/// </summary>
public sealed class DevSyncConnection : ISyncConnection, IDisposable
{
    private const string Host = "localhost";

    private static readonly string DevDeviceDirectory =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".familyhome", "dev-devices");

    private readonly X509Certificate2 _certificate;
    private readonly X509Certificate2 _root;

    private DevSyncConnection(X509Certificate2 certificate, X509Certificate2 root, Guid deviceId)
    {
        _certificate = certificate;
        _root = root;
        DeviceId = deviceId;
    }

    /// <summary>The device certificate with its private key (PKCS#12 without password). Android sets its own path.</summary>
    public static string CertificatePath { get; set; } = Path.Combine(DevDeviceDirectory, "desktop.p12");

    /// <summary>The development Caddy's local root certificate. Android sets its own path.</summary>
    public static string RootPath { get; set; } = Path.Combine(DevDeviceDirectory, "caddy-root.crt");

    public Uri ServerAddress { get; } = new("https://" + Host + ":8443/");

    public Guid DeviceId { get; }

    /// <summary>The connection, or <c>null</c> when a file is missing or unusable; never throws for bad files.</summary>
    public static DevSyncConnection? TryLoad()
    {
        if (!File.Exists(CertificatePath) || !File.Exists(RootPath)) return null;

        X509Certificate2? certificate = null;
        X509Certificate2? root = null;
        try
        {
            certificate = X509CertificateLoader.LoadPkcs12FromFile(CertificatePath, password: null);
            root = X509CertificateLoader.LoadCertificateFromFile(RootPath);
            if (DeviceCertificate.TryGetDeviceId(certificate, out var deviceId)) return new DevSyncConnection(certificate, root, deviceId);
        }
        catch (Exception e) when (e is CryptographicException or IOException or UnauthorizedAccessException)
        {
            // Unusable files mean "not connected"; their content is never logged
        }

        certificate?.Dispose();
        root?.Dispose();
        return null;
    }

    /// <summary>
    /// The mTLS handler for <see cref="Host"/>, connecting through <see cref="ConnectToLoopbackAsync"/>. The URL, the
    /// TLS server name and the host name check stay <c>localhost</c>.
    /// </summary>
    public HttpMessageHandler CreateHandler()
    {
        var handler = ServerTrust.CreateHandler(_root, Host, _certificate);
        // Never through a proxy: the target is the local development proxy, and with a proxy configured the callback
        // would be given the proxy's port
        handler.UseProxy = false;
        handler.ConnectCallback = (context, cancellationToken) => ConnectToLoopbackAsync(context.DnsEndPoint, cancellationToken);
        return handler;
    }

    /// <summary>
    /// Connects to the IPv4 loopback address on the requested port without resolving the host name. On Android 17 an
    /// app could not resolve "localhost" (the shell could), so the connection never reached the development proxy;
    /// the proxy behind "adb reverse" and on the desktop listens on the loopback address.
    /// </summary>
    internal static async ValueTask<Stream> ConnectToLoopbackAsync(DnsEndPoint endPoint, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(endPoint);
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, endPoint.Port), cancellationToken).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        _certificate.Dispose();
        _root.Dispose();
    }
}
#endif
