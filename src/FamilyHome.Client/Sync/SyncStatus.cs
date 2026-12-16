namespace FamilyHome.Client.Sync;

/// <summary>The result of the last sync, or the one running now.</summary>
public enum SyncStatus
{
    /// <summary>No connection: no certificate yet, or a release build before enrollment.</summary>
    NotConnected = 0,
    Syncing = 1,
    Synced = 2,
    /// <summary>The server could not be reached (network, TLS handshake, timeout); nothing was lost.</summary>
    Offline = 3,
    /// <summary>The server answered with an error, or asked for a resync; nothing was deleted.</summary>
    Error = 4,
}
