---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/ede82fc9-sync-hub-signals, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [04c66a07]
requires: []
touches:
  - src/FamilyHome.Server/Sync/SyncHub.cs
  - src/FamilyHome.Server/Sync/SyncService.cs
  - src/FamilyHome.Server/Program.cs
  - src/FamilyHome.Shared/Sync/SyncContracts.cs
  - docs/SPEZIFIKATION.md
  - docs/SICHERHEIT.md
base: e3c69a4
size: M
security_relevant: true  # live connection authorization, revocation
---

# SyncHub: groups, Server-Sent Events only, disconnect on revocation, connection lifetime

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The live channel `/hubs/sync` only carries signals, only to devices that may receive them, and a blocked device loses
its live connection immediately (`docs/SPEZIFIKATION.md` Kap. 4.4, 9 "SignalR"; `docs/SICHERHEIT.md` Kap. 2.1
"Sperren wirkt sofort").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 4.2 step 3, 4.4, 9 (SignalR block); `docs/SICHERHEIT.md` Kap. 2.1.
- `src/FamilyHome.Server/Sync/SyncHub.cs`, `SyncService.cs` (broadcast after commit, 04c66a07), `Program.cs` (`MapHub`).
- `src/FamilyHome.Server/Auth/DeviceAuthentication.cs` (claims: account, device, role) and the approved-device default
  policy from 674503b1.

## Background and decisions
- **Transport:** the hub accepts only Server-Sent Events (`HttpConnectionDispatcherOptions.Transports`); WebSockets and
  long polling are disabled. Reason: the client can only do SSE with the Keystore key (`docs/SICHERHEIT.md` Kap. 2.1),
  and fewer transports mean less attack surface.
- **Authorization:** the hub uses the default policy (approved devices only). No client-to-server methods: the hub class
  has no public methods; a test asserts this by reflection.
- **Groups:** on connect, the connection joins `device:<deviceId>` and, for accounts with a family role,
  `content`. `ChangesAvailable` goes to `content` only (admin-only accounts receive no content signals; they would
  otherwise learn when the family is active).
- **Connection registry** (`HubConnectionRegistry`, singleton): keeps the `HubCallerContext` of each connection per
  device id (added in `OnConnectedAsync`, removed in `OnDisconnectedAsync`).
  `Task DisconnectDeviceAsync(Guid deviceId)` sends `DeviceRevoked` to `device:<deviceId>` and then aborts every
  connection of that device. Used by the device management package (block) and by the account deactivation later;
  here it is only tested.
- **Lifetime:** every connection is aborted after 60 minutes (a timer per connection, time from `TimeProvider`); the
  client reconnects automatically and is authenticated again. Reason: the certificate and the device status are checked
  per request, but an SSE stream is one long request.
- **Contract:** `SyncHubMethods.DeviceRevoked` constant (`"DeviceRevoked"`, no arguments).
- `SourceSyncStatus` stays unused until the CalDAV packages.

## Out of scope
- Blocking devices (5e6c1507), deleting local data on the client (15c7bae5), admin signals.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`SyncService.cs`: only the broadcast target; `Program.cs`: only the `MapHub`
  options and the registry registration; `SyncContracts.cs`: only `SyncHubMethods`; docs: only the passages in step 3)
- `src/FamilyHome.Server/Sync/HubConnectionRegistry.cs` (new)
- `tests/FamilyHome.Server.Tests/SyncHubTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (04c66a07 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'public class SyncHub : Hub;' src/FamilyHome.Server/Sync/SyncHub.cs` → `1`;
      `grep -c 'app.MapHub<SyncHub>(SyncHubMethods.HubPath);' src/FamilyHome.Server/Program.cs` → `1`.

## Steps

### Step 1: Transport, groups, broadcast target
- Do: SSE only; groups; `ChangesAvailable` to `content`.
- Check: `SyncHubTests` for these pass (use `Microsoft.AspNetCore.SignalR.Client` against the test server with the SSE
  transport and the test client certificate, as the other endpoint tests authenticate).

### Step 2: Registry, revocation, lifetime
- Do: `HubConnectionRegistry`, `DisconnectDeviceAsync`, the 60-minute lifetime.
- Check: tests pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Documentation
- Do: `docs/SPEZIFIKATION.md` Kap. 9 SignalR block: SSE only, groups, `DeviceRevoked` then disconnect, 60-minute
  connection lifetime; `docs/SICHERHEIT.md` Kap. 2.1 bullet "Sperren wirkt sofort": the live connection is aborted by
  the registry. English text.
- Check: `grep -c '60 min' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`SyncHubTests`:
- positive: an approved family device connects over SSE and receives `ChangesAvailable` after a push.
- negative: WebSockets and long polling are refused; a waiting (not approved) device cannot connect; a request without
  a certificate cannot connect.
- negative: an admin-only account connects but receives no `ChangesAvailable`.
- `DisconnectDeviceAsync` → the device receives `DeviceRevoked`, then its connection closes; another device's
  connection stays open.
- lifetime: with `FakeTimeProvider` advanced by 60 minutes the connection is aborted.
- reflection: `SyncHub` declares no public instance methods besides the inherited ones.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 9 and `docs/SICHERHEIT.md` Kap. 2.1: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant.

### Owner verification
None (the device test with the app follows with the client sync package).

## Stop conditions (in addition to `work/README.md`)
- The test server cannot run an SSE SignalR client with a client certificate (ask how to test instead of skipping).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
