using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using FamilyHome.Client.Data;
using FamilyHome.Shared.Api;
using FamilyHome.Shared.Sync;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace FamilyHome.Client.Sync;

/// <summary>
/// Offline-first sync (openspec/specs/client-sync/spec.md): push the outbox, then pull from the cursor; one run at a
/// time; the SignalR signal triggers a run. A failure never deletes local data.
/// </summary>
public sealed class SyncEngine : IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan HubRetryDelay = TimeSpan.FromSeconds(30);

    private readonly LocalStore _store;
    private readonly ISyncConnection? _connection;
    private readonly HttpClient? _http;
    private readonly TimeProvider _time;
    private readonly CancellationTokenSource _disposing = new();
    private readonly Lock _lock = new();
    private Task<bool>? _running;
    private bool _pending;
    private HubConnection? _hub;

    /// <param name="time">Clock of the hub retry wait; tests pass a fake one.</param>
    public SyncEngine(LocalStore store, ISyncConnection? connection = null, TimeProvider? time = null)
    {
        _store = store;
        _time = time ?? TimeProvider.System;
        // Only https: the device certificate must never travel over a plain connection
        if (connection is not null && string.Equals(connection.ServerAddress.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
        {
            _connection = connection;
            _http = new HttpClient(connection.CreateHandler()) { BaseAddress = connection.ServerAddress, Timeout = TimeSpan.FromSeconds(30) };
            // A local change goes out at once; push results and pulled pages do not raise this event (no loop)
            _store.LocalChangeWritten += OnLocalChangeWritten;
        }
    }

    // Not awaited: like the other triggers, failures end up in the status
    private void OnLocalChangeWritten(object? sender, EventArgs e) => _ = SyncNowAsync();

    public SyncStatus Status { get; private set; } = SyncStatus.NotConnected;

    public event EventHandler? StatusChanged;

    /// <summary>Requests a sync. During a run, all requests together cause exactly one more run; the returned task
    /// completes after it. True when the last run ended as <see cref="SyncStatus.Synced"/>.</summary>
    public Task<bool> SyncNowAsync()
    {
        lock (_lock)
        {
            // Once disposal began nothing new starts; DisposeAsync cancels first and then waits for the run it sees here
            if (_disposing.IsCancellationRequested) return _running ?? Task.FromResult(false);
            if (_running is not null)
            {
                _pending = true;
                return _running;
            }
            _running = RunLoopAsync();
            return _running;
        }
    }

    /// <summary>Starts the first sync and the live signal; retries the hub every 30 seconds until it is connected.</summary>
    public async Task StartAsync()
    {
        if (_connection is null)
        {
            SetStatus(SyncStatus.NotConnected);
            return;
        }

        _ = SyncNowAsync();
        var connection = _connection;
        var hub = new HubConnectionBuilder()
            // Server-sent events only: the transport that runs through the certificate handler (docs/SECURITY-CONCEPT.md 2.1)
            .WithUrl(new Uri(connection.ServerAddress, SyncHubMethods.HubPath), HttpTransportType.ServerSentEvents,
                options => options.HttpMessageHandlerFactory = _ => connection.CreateHandler())
            .WithAutomaticReconnect()
            .Build();
        _hub = hub;
        hub.On<long>(SyncHubMethods.ChangesAvailable, HandleChangesAvailableAsync);
        hub.Reconnected += _ => SyncNowAsync();
        // The automatic reconnect gives up after about 42 seconds, and a server that shuts down may close without one;
        // without this the live signal stayed off until the app was restarted
        hub.Closed += error =>
        {
            if (!_disposing.IsCancellationRequested) _ = ConnectHubAsync(hub, requestSync: true);
            return Task.CompletedTask;
        };

        await ConnectHubAsync(hub, requestSync: false);
    }

    /// <summary>Tries every 30 seconds until the hub is connected. A connection after a failed attempt, or after the hub
    /// closed, requests a sync: changes may have been missed meanwhile, and the outbox may wait.</summary>
    private async Task ConnectHubAsync(HubConnection hub, bool requestSync)
    {
        CancellationToken ct;
        try
        {
            ct = _disposing.Token;
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await hub.StartAsync(ct);
                if (requestSync) _ = SyncNowAsync();
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (InvalidOperationException) when (hub.State != HubConnectionState.Disconnected)
            {
                // Started meanwhile by the automatic reconnect or another attempt: that one owns the connection
                return;
            }
            catch (Exception e) when (IsTransientStartFailure(e))
            {
                // Try again later; the status comes from the sync runs
                LogFailure("Live signal", e);
            }

            requestSync = true;
            try
            {
                await Task.Delay(HubRetryDelay, _time, ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>Failures of <see cref="HubConnection.StartAsync"/> worth another attempt: offline or refused, cut off,
    /// a handshake timeout or a failed transport start. Anything else is a bug and must not be retried silently.</summary>
    internal static bool IsTransientStartFailure(Exception e) =>
        e is HttpRequestException or TimeoutException or IOException or OperationCanceledException or AggregateException
            or InvalidOperationException;

    /// <summary>The live signal: sync only when the server has changes the device has not pulled yet.</summary>
    public async Task HandleChangesAvailableAsync(long seq)
    {
        if (seq > await _store.GetCursorAsync()) await SyncNowAsync();
    }

    private async Task<bool> RunLoopAsync()
    {
        // Leave the caller's lock before the first run, so that _running is set before the loop can clear it
        await Task.Yield();
        while (true)
        {
            var result = await RunOnceAsync();
            lock (_lock)
            {
                if (!_pending)
                {
                    _running = null;
                    return result;
                }
                _pending = false;
            }
        }
    }

    private async Task<bool> RunOnceAsync()
    {
        if (_connection is null || _http is null)
        {
            SetStatus(SyncStatus.NotConnected);
            return false;
        }

        SetStatus(SyncStatus.Syncing);
        try
        {
            await PushAsync(_http, _connection.DeviceId);
            var pulled = await PullAsync(_http);
            SetStatus(pulled ? SyncStatus.Synced : SyncStatus.Error);
            return pulled;
        }
        catch (HttpRequestException e) when (e.StatusCode is null)
        {
            LogFailure("Sync", e);
            SetStatus(SyncStatus.Offline); // no answer: network, TLS handshake, proxy closed the connection
        }
        catch (HttpRequestException e)
        {
            LogFailure("Sync", e);
            SetStatus(SyncStatus.Error); // an answer with an error status, including 401 and 403
        }
        catch (TaskCanceledException e) when (!_disposing.IsCancellationRequested)
        {
            LogFailure("Sync", e);
            SetStatus(SyncStatus.Offline); // timeout
        }
        catch (JsonException e)
        {
            LogFailure("Sync", e);
            SetStatus(SyncStatus.Error);
        }
        return false;
    }

    /// <summary>Push rounds of at most <see cref="SyncLimits.MaxPushChanges"/> entries, while each round removes at
    /// least one of the entries it sent.</summary>
    private async Task PushAsync(HttpClient http, Guid deviceId)
    {
        while (true)
        {
            var pending = await _store.GetPendingAsync(SyncLimits.MaxPushChanges);
            if (pending.Count == 0) return;

            using var response = await http.PostAsJsonAsync(ApiVersions.Prefix + "/sync/push", new PushRequest(deviceId, pending), Json, _disposing.Token);
            response.EnsureSuccessStatusCode();
            var answer = await response.Content.ReadFromJsonAsync<PushResponse>(Json, _disposing.Token)
                ?? throw new JsonException("Empty push response.");
            await _store.ApplyPushResultsAsync(answer.Results);

            var sent = pending.Select(c => c.ChangeId).ToHashSet();
            var left = await _store.GetPendingAsync(SyncLimits.MaxPushChanges);
            if (left.Count(c => sent.Contains(c.ChangeId)) == pending.Count) return; // no progress: stop for this run
        }
    }

    /// <summary>Pull pages from the cursor until <c>HasMore</c> is false; false on <c>ResyncRequired</c>.</summary>
    private async Task<bool> PullAsync(HttpClient http)
    {
        var since = await _store.GetCursorAsync();
        while (true)
        {
            var uri = string.Create(CultureInfo.InvariantCulture, $"{ApiVersions.Prefix}/sync/pull?since={since}&limit={SyncLimits.MaxPullLimit}");
            var page = await http.GetFromJsonAsync<PullResponse>(uri, Json, _disposing.Token)
                ?? throw new JsonException("Empty pull response.");
            if (page.ResyncRequired)
            {
                LogFailure("Sync", "the server requires a resync"); // resync is a later change; nothing is applied
                return false;
            }

            await _store.ApplyPullAsync(page);
            if (!page.HasMore) return true;
            if (page.Cursor <= since)
            {
                LogFailure("Sync", "the pull cursor did not advance"); // it would loop forever
                return false;
            }
            since = page.Cursor;
        }
    }

    /// <summary>
    /// Writes why a sync or the live signal failed to the debug output (on Android in logcat, "FamilyHome:"). The status
    /// alone cannot tell a name that does not resolve from a refused handshake. Debug builds only: the calls are
    /// compiled out of release builds, the formatting included. Type and message only; they name the address, never a
    /// certificate or a key.
    /// </summary>
    [Conditional("DEBUG")]
    private static void LogFailure(string what, Exception e) =>
        LogFailure(what, string.Create(CultureInfo.InvariantCulture,
            $"{e.GetType().Name}: {e.Message}{(e.InnerException is { } inner ? $" ({inner.GetType().Name}: {inner.Message})" : "")}"));

    /// <summary>Like the overload above, for a failure without an exception.</summary>
    [Conditional("DEBUG")]
    private static void LogFailure(string what, string reason) => Debug.WriteLine("FamilyHome: " + what + " failed: " + reason);

    private void SetStatus(SyncStatus status)
    {
        if (Status == status) return;
        Status = status;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    public async ValueTask DisposeAsync()
    {
        _store.LocalChangeWritten -= OnLocalChangeWritten;
        await _disposing.CancelAsync();
        if (_hub is not null) await _hub.DisposeAsync();
        // A run still going would use the HTTP client and the store after they are gone; its outcome no longer matters
        Task? running;
        lock (_lock) running = _running;
        if (running is not null) await running.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        _http?.Dispose();
        _disposing.Dispose();
    }
}
