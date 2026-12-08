---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/b5e9a2ed-client-sync-loop, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [32f39afd, 628dba23, ede82fc9]
requires: []
touches:
  - src/FamilyHome.Client/Sync/SyncEngine.cs
  - src/FamilyHome.Client/ViewModels/TabViewModels.cs
  - src/FamilyHome.Client/App.axaml.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: L
security_relevant: true  # device revocation handling, network client
---

# Client sync loop: push, pull, live signal, status

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
`SyncEngine.SyncNowAsync` pushes the outbox and pulls until the device is up to date, through `LocalStore` (32f39afd)
and the mTLS handler (628dba23). While the app is in the foreground a SignalR connection (SSE) triggers a sync on
`ChangesAvailable`. The engine publishes a sync status for the UI and reports a revoked device to its listeners
(`docs/SPEZIFIKATION.md` Kap. 4.2, 4.4).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 4.2, 4.3 (resync), 4.4, 7 ("Sync-Status").
- `src/FamilyHome.Client/Sync/SyncEngine.cs` after 628dba23 (handler from `IDeviceIdentity`, certificate renewal call,
  remaining `TODO Phase 0`).
- `src/FamilyHome.Client/Data/LocalStore.cs` (32f39afd): `GetPendingAsync`, `ApplyPushResultsAsync`,
  `ApplyServerChangesAsync`, `ResetForResyncAsync`.
- `src/FamilyHome.Shared/Sync/SyncContracts.cs` (push/pull contracts, `SyncHubMethods.DeviceRevoked`), `SyncLimits`.
- `src/FamilyHome.Client/ViewModels/TabViewModels.cs` (`MoreViewModel.SyncNowAsync`).

## Background and decisions
- **One sync at a time** (the existing semaphore). A request that arrives while a sync runs sets a "run again" flag
  instead of queuing many runs.
- **Order in `SyncNowAsync`:** certificate renewal (628dba23) → push → pull → notify listeners.
  - Push: `GetPendingAsync(SyncLimits.MaxChangesPerPush)`, `POST api/v1/sync/push`, `ApplyPushResultsAsync`; repeat
    while entries are left and the last round made progress.
  - Pull: `GET api/v1/sync/pull?since=<cursor>&limit=500`; `ApplyServerChangesAsync(changes, response.Cursor)`; repeat
    while `HasMore`. `ResyncRequired` → `ResetForResyncAsync`, then pull from 0 (once per run; a second
    `ResyncRequired` in the same run is an error).
  - JSON with `SyncJson.Options`.
- **Errors:** network failure, TLS failure or timeout → status `Offline`, nothing lost (outbox stays). HTTP 5xx →
  `Error`. Raise `DeviceRevoked` **only** if the server says so explicitly: the hub message `DeviceRevoked`, or a `401`
  whose problem details `type` is `"device-revoked"` (constant `ProblemTypes.DeviceRevoked` in
  `src/FamilyHome.Shared/Api/ProblemTypes.cs`, introduced by 5e6c1507; if that package is not merged yet, create the
  file with exactly this constant and value, and mention it in the PR). Any other `401` or `403` → status `Error` with
  reason `Authentication`, never a wipe: an expired certificate or a server misconfiguration must not destroy local
  data. The engine never deletes data itself; the wipe package (15c7bae5) listens to `DeviceRevoked`.
- **Live connection:** `StartLiveAsync()` / `StopLiveAsync()` start or stop the hub connection (SSE only, handler from
  `IDeviceIdentity`, automatic reconnect). `ChangesAvailable(seq)` → sync if `seq` is greater than the local cursor,
  debounced 500 ms. `DeviceRevoked` → raise the event. After `Reconnected` → sync. The lifecycle wiring (foreground /
  background) is the background-sync package's job (c8a015c5); until then the app starts the live connection after
  startup and never stops it.
- **Status** (`SyncStatus` record in `src/FamilyHome.Client/Sync/SyncStatus.cs`): `Kind` (`Synced`, `Pending`,
  `Syncing`, `Offline`, `Error`, `NotConnected`), `PendingCount`, `LastSyncAt`, `RejectedCount` (unseen rejected
  changes). Exposed as `SyncEngine.Status` plus `event StatusChanged`. `MoreViewModel` shows it with the existing
  strings; new strings go into the resx files (DE neutral, EN).
- **Listeners after a successful sync:** `ISyncListener` (`Task OnSyncedAsync(CancellationToken)`), resolved from DI as
  `IEnumerable<ISyncListener>`; the widget update call moves into a listener. Reminders and search register later.
- **Server URL:** from the enrollment state (c8a3d987) when it exists; until then the existing `ConnectAsync(Uri)`
  stays the way to set it (desktop development).

## Out of scope
- Background scheduling (WorkManager) and lifecycle (c8a015c5); the top-bar indicator (4924b273); wiping (15c7bae5);
  the enrollment flow (c8a3d987).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`TabViewModels.cs`: only `MoreViewModel`; `App.axaml.cs`: only registrations and
  starting the live connection; `docs/SPEZIFIKATION.md`: only Kap. 4.4)
- `src/FamilyHome.Client/Sync/*.cs` (new files)
- `src/FamilyHome.Shared/Api/ProblemTypes.cs` (only if 5e6c1507 has not created it; see "Errors")
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Sync…`)
- `tests/FamilyHome.Client.Tests/SyncEngineTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (32f39afd, 628dba23, ede82fc9 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'TODO Phase 0' src/FamilyHome.Client/Sync/SyncEngine.cs` → at least `1`;
      `grep -c 'DeviceRevoked' src/FamilyHome.Shared/Sync/SyncContracts.cs` → at least `1`;
      `grep -c 'ApplyServerChangesAsync' src/FamilyHome.Client/Data/LocalStore.cs` → at least `1`.

## Steps

### Step 1: Push and pull
- Do: the push and pull loops, resync, error mapping; testable with an injected `HttpMessageHandler`.
- Check: `SyncEngineTests` for push/pull pass.

### Step 2: Live connection, status, listeners
- Do: `StartLiveAsync`/`StopLiveAsync`, debounce, `DeviceRevoked` event, `SyncStatus`, `ISyncListener`, `MoreViewModel`.
- Check: tests pass; `scripts/security-gate.sh --quick` → green.

### Step 3: End-to-end against the development server
- Do: nothing new; run the desktop app against the dev server with a test device (the desktop identity of 628dba23)
  if enrollment is possible at that time; otherwise note "not possible yet" in the log.
- Check: create a list via a test helper or the debug console, sync, see it in the server's change log.

### Step 4: Specification
- Do: `docs/SPEZIFIKATION.md` Kap. 4.4: one sync at a time with a "run again" flag; debounce 500 ms; status kinds.
- Check: `grep -c 'debounce\|Debounce' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`SyncEngineTests` (stub `HttpMessageHandler` that plays the server; real `LocalStore` on a temporary database):
- 450 pending changes → three pushes of ≤ 200, all results applied, outbox empty.
- pull with `HasMore` twice → three requests, cursor from `Cursor` (not from the last seq).
- `ResyncRequired` → local tables emptied, outbox kept, pull from 0.
- network exception during push → status `Offline`, outbox unchanged.
- 500 → status `Error`; 401 with type `device-revoked` → `DeviceRevoked` raised; 401 without that type or with
  `device-unknown` → `Error`, no event; no data deleted by the engine in any case.
- two `SyncNowAsync` calls at once → one runs, the second causes exactly one more run.
- `ChangesAvailable` with a seq ≤ cursor → no sync; greater → one sync after the debounce.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 4.4: step 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `grep -c 'TODO Phase 0' src/FamilyHome.Client/Sync/SyncEngine.cs` → `0`.
- [ ] `grep -rn 'HttpTransportType.WebSockets\|LongPolling' src/FamilyHome.Client` → no output.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and says what was tested only with the stub server.

### Owner verification
On a device with an enrolled app (possible once the enrollment app packages are merged): create a list on device A,
see it on device B within a few seconds while B is in the foreground. Until then: "Before merging: not possible".

## Stop conditions (in addition to `work/README.md`)
- The SignalR client cannot use the handler from `IDeviceIdentity` with SSE.

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
