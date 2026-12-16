# Design

## Context

- `SyncEngine` (client, singleton) has a `SemaphoreSlim`, a `HubConnection` over SSE built in `ConnectAsync(Uri)`
  without any authentication, and `SyncNowAsync` throws `NotSupportedException` (TODO S6). Nothing calls
  `ConnectAsync`. `MoreViewModel` calls `SyncNowAsync` and shows "Synced" or "Sync failed".
- `LocalStore` (S5): `GetPendingAsync(max)` → `ClientChange` in outbox order, `ApplyPushResultsAsync(results)`,
  `ApplyPullAsync(page)` (stores `max(cursor, page.Cursor)`), `GetCursorAsync()`.
- Server: `POST /api/v1/sync/push` (at most `SyncService.MaxPushChanges` = 100 changes, `DeviceId` must match the
  certificate, else 400), `GET /api/v1/sync/pull?since&limit` (limit clamped to 500), hub `/hubs/sync` with
  `[Authorize]` sending `ChangesAvailable(long seq)` to all devices after a push. Web JSON defaults.
- Authentication is only the device certificate through Caddy (mTLS). Every request and the hub must use an HTTP
  handler that presents the certificate (`docs/SICHERHEIT.md` 2.1: SSE, because only the HTTP stack can use the key).

## Goals / Non-Goals

**Goals:**
- Changes reach the server and come back to every device without the user doing anything while the app runs.
- A failure never loses or deletes data; the next sync picks up where the last one stopped.
- The engine is testable without a network: everything goes through one `HttpMessageHandler`.

**Non-Goals:** connection setup, lifecycle, renewal, revocation, resync (proposal, out of scope).

## Decisions

### 1. `ISyncConnection` supplies address, device id and handler

```csharp
public interface ISyncConnection
{
    Uri ServerAddress { get; }
    Guid DeviceId { get; }
    HttpMessageHandler CreateHandler();
}
```

The engine takes an `ISyncConnection?` from DI (none is registered in this change). It builds one `HttpClient` from
`CreateHandler()` per engine and passes `CreateHandler()` to the hub through `HttpMessageHandlerFactory`, so requests
and live signal authenticate the same way. A connection whose address is not `https` is treated as missing. Rejected:
reading address and certificate inside the engine, which would mix platform code into the sync logic and make the
tests need certificates.

### 2. Coalescing instead of queueing

A requested sync sets a "pending" flag. If no run is active, the caller starts the run loop, which clears the flag and
runs once, and repeats while the flag was set again meanwhile; a caller that finds a run active returns the result of
that loop. This collapses bursts of `ChangesAvailable` without a timer. Rejected: a debounce timer (b5e9a2ed, 500 ms),
which adds time-dependent code and tests for no gain at family scale.

### 3. Push rounds with a progress check

`GetPendingAsync(SyncLimits.MaxPushChanges)`, `POST`, `ApplyPushResultsAsync`; repeat while the outbox is not empty and
the round removed at least one entry (counted by comparing the first pending `ChangeId` and the count before and after).
A server that answers without results cannot make the device loop. Rejected: one push per sync, which would leave
entries above 100 for the next trigger.

### 4. Pull until `HasMore` is false

`since` = `GetCursorAsync()`, `limit` = `SyncLimits.MaxPullLimit`; each page goes to `ApplyPullAsync`, which stores the
cursor in the same transaction, so an interrupted pull resumes from the last applied page. `ResyncRequired` stops the
sync with `Error` before anything is applied; the resync itself is a later change.

### 5. Failure mapping, never a wipe

`HttpRequestException` (no status, which includes the TLS handshake and Caddy closing the connection without a valid
certificate) and timeouts → `Offline`; a response with an error status → `Error`; `ResyncRequired` → `Error`. Nothing is
deleted in any case. The status of the last run is kept until the next run. Rejected: treating 401/403 as "device
revoked" (b5e9a2ed decided the same: only an explicit server signal may lead to a wipe, which is out of scope).

### 6. Shared limits

`SyncLimits.MaxPushChanges = 100` and `SyncLimits.MaxPullLimit = 500` in `SyncContracts.cs`; the server's two constants
refer to them. Rejected: a second copy of the numbers in the client.

### 7. Live connection

`StartAsync(ct)` (called by `client-dev-connection` at app start) requests a sync and starts the hub with transport
`ServerSentEvents` only and automatic reconnect. If the first start fails (offline), it retries every 30 seconds until
it succeeds or the engine is disposed. `ChangesAvailable(seq)` compares `seq` with `GetCursorAsync()` and requests a sync
only when it is higher; `Reconnected` always requests one. Rejected: WebSockets or long polling (the transport must be
the one the certificate handler works with, `docs/SICHERHEIT.md` 2.1).

### 8. Status

`SyncStatus` enum (`NotConnected`, `Syncing`, `Synced`, `Offline`, `Error`), `SyncEngine.Status` and
`event EventHandler? StatusChanged`. `SyncNowAsync` keeps its signature (`Task<bool>`, true when `Synced`).
`MoreViewModel` maps `NotConnected` to its existing "Not connected" text, `Synced` to "Synced", everything else to
"Sync failed". No new strings.

## Risks / Trade-offs

- [A rejected change is gone without a word] → unchanged from S5; the notice is planned with the shopping list UI.
- [The device keeps syncing while the server rejects its certificate] → each run is one failed request; retries are
  triggered only by the user, the hub's reconnect or `ChangesAvailable`, so there is no tight loop.
- [The 30-second hub retry runs while the app is in the background] → the lifecycle change (c8a015c5) stops it; the
  skeleton runs only in the foreground during development.

## Migration Plan

None. No device syncs yet.

## Threat model

No new trust boundary: the engine uses only the connection it is given. Rows 1 and 12 are unchanged. The relevant
security property, "authentication only by device certificate, for requests and hub alike", is decision 1; the
certificate path is the threat-model work of `client-dev-connection`.
