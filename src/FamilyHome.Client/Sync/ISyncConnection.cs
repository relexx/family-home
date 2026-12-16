namespace FamilyHome.Client.Sync;

/// <summary>
/// How the device reaches its server: address, device id and the HTTP handler that presents the device certificate.
/// Requests and the live signal use the same handler (client-sync spec, "Live signal triggers a sync").
/// </summary>
public interface ISyncConnection
{
    /// <summary>The server's base address; only <c>https</c> is used.</summary>
    Uri ServerAddress { get; }

    /// <summary>The device id the server knows from the certificate; sent with every push.</summary>
    Guid DeviceId { get; }

    /// <summary>A new handler for one HTTP client or one hub connection; the caller disposes it.</summary>
    HttpMessageHandler CreateHandler();
}
