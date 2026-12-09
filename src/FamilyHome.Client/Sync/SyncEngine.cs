using FamilyHome.Client.Data;
using FamilyHome.Shared.Sync;
using Microsoft.AspNetCore.SignalR.Client;

namespace FamilyHome.Client.Sync;

/// <summary>
/// Offline-first sync: push the outbox, pull changes, react to SignalR signals.
/// </summary>
public sealed class SyncEngine(Func<LocalDbContext> dbFactory) : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private HubConnection? _hub;

    public Uri? ServerUrl { get; private set; }

    public async Task ConnectAsync(Uri serverUrl, CancellationToken ct = default)
    {
        ServerUrl = serverUrl;
        _hub = new HubConnectionBuilder()
            // Authentication by device certificate (mTLS), no tokens. Server-sent events instead of WebSockets,
            // because only the HttpClient stack can use the keystore key (docs/SICHERHEIT.md ch. 2.1).
            // TODO(backlog): S6 – HttpMessageHandlerFactory → mTLS-capable handler from IPlatformServices
            .WithUrl(new Uri(serverUrl, SyncHubMethods.HubPath), Microsoft.AspNetCore.Http.Connections.HttpTransportType.ServerSentEvents)
            .WithAutomaticReconnect()
            .Build();

        _hub.On<long>(SyncHubMethods.ChangesAvailable, seq => { _ = SyncNowAsync(); });
        _hub.Reconnected += async _ => await SyncNowAsync();

        await _hub.StartAsync(ct);
    }

    /// <summary>Push, then pull. Never runs in parallel; a second call waits.</summary>
    public async Task<bool> SyncNowAsync(CancellationToken ct = default)
    {
        if (ServerUrl is null) return false;

        await _gate.WaitAsync(ct);
        try
        {
            await using var db = dbFactory();
            await db.Database.EnsureCreatedAsync(ct);

            // TODO(backlog): S6 – push the outbox, pull until HasMore = false, handle ResyncRequired (keep the
            // outbox), then reschedule reminders and update the widgets.
            throw new NotImplementedException("Sync is built in the walking skeleton (work/BACKLOG.md, S6)");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_hub is not null) await _hub.DisposeAsync();
        _gate.Dispose();
    }
}
