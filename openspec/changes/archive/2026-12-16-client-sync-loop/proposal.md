# Proposal

## Why

The server can take changes (push, S3) and hand out filtered changes (pull, S4), and the device can store both
(`LocalStore`, S5). Nothing moves data between them: `SyncEngine.SyncNowAsync` throws `NotSupportedException` and the
SignalR signal `ChangesAvailable` has no effect. This change is the first half of S6 in `docs/BACKLOG.md` ("Client sync
loop: push, pull, live signal over SignalR (SSE) …", core of b5e9a2ed). The second half, the connection with the
development certificate, is the change `client-dev-connection`.

## What Changes

- `SyncEngine` runs one sync at a time: push the outbox, then pull until the device is up to date. A request that
  arrives during a run causes exactly one more run.
- Push sends at most 100 outbox entries per request with the device id of the connection and hands the results to
  `LocalStore`; it repeats while entries are left and the last round removed at least one.
- Pull asks from the stored cursor with `limit=500`, hands each page to `LocalStore` and repeats while `HasMore`.
- Failures never touch local data: network, TLS and timeout errors mean "offline", any HTTP error status means
  "error"; the outbox stays.
- A live connection to the SignalR hub over Server-Sent Events only, with the same HTTP handler as the requests:
  `ChangesAvailable` with a `Seq` above the cursor and every reconnect trigger a sync.
- The engine gets its server address, device id and HTTP handler from a new interface `ISyncConnection`; without one
  (no development certificate, every release build) it sends nothing and reports "not connected". Only `https`
  addresses are used.
- A small sync status (`NotConnected`, `Syncing`, `Synced`, `Offline`, `Error`) with an event; the "More" tab shows it
  with its existing texts.
- The push and pull limits move into `FamilyHome.Shared` (`SyncLimits`) so that server and client use the same values.

## Capabilities

### New Capabilities
- `client-sync`: how a device exchanges changes with the server: order of push and pull, batching, cursor, live
  signal, failure handling and status.

### Modified Capabilities
None.

## Out of scope

- The connection itself: development certificate, trust of the development proxy, server address
  (`client-dev-connection`); enrollment and the Keystore key (tier T2).
- Starting the engine at app start (`client-dev-connection`, because there is nothing to connect to before it).
- Background sync, foreground/background lifecycle (c8a015c5), certificate renewal, `DeviceRevoked` and wiping
  (15c7bae5), resync on `ResyncRequired` (the server never sets it yet; the engine stops the pull and reports an error).
- Rescheduling reminders and updating widgets after a sync.
- A debounce for `ChangesAvailable`: the "one more run" rule already collapses bursts.

## Impact

- Allowed files:
  - `src/FamilyHome.Client/Sync/SyncEngine.cs`, `src/FamilyHome.Client/Sync/ISyncConnection.cs` (new),
    `src/FamilyHome.Client/Sync/SyncStatus.cs` (new)
  - `src/FamilyHome.Client/Features/More/MoreViewModel.cs` (only the status text)
  - `src/FamilyHome.Client/App.axaml.cs` (only registrations)
  - `src/FamilyHome.Shared/Sync/SyncContracts.cs` (only the new `SyncLimits`), `src/FamilyHome.Server/Sync/SyncService.cs`
    (only the two limit constants refer to `SyncLimits`)
  - `tests/FamilyHome.Client.Tests/SyncEngineTests.cs` (new)
  - `docs/SPEZIFIKATION.md` (4.4, first bullet), `docs/THREAT-MODEL.md` (only if a row changes, see design.md)
  - `openspec/changes/client-sync-loop/`, `openspec/specs/client-sync/` (by archiving)
- Shared zone: yes (`Shared/Sync/`, client `Sync/`, `App.axaml.cs`, `docs/`). The change runs alone.
- API: none changed; the client starts using push, pull and the hub.
- Packages: none new (`Microsoft.AspNetCore.SignalR.Client` is already referenced).
- Security-relevant: yes. It is the device's network client for authenticated endpoints.
