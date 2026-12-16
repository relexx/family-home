# Tasks

## 1. Contracts and connection interface

- [ ] 1.1 `SyncContracts.cs`: add `public static class SyncLimits` with `MaxPushChanges = 100` and `MaxPullLimit = 500`;
  `SyncService.MaxPushChanges` and `MaxPullLimit` refer to them. Add `ISyncConnection` and `SyncStatus` in
  `src/FamilyHome.Client/Sync/` (design.md, decisions 1, 8). Check: `dotnet build FamilyHome.slnx` has 0 warnings.

## 2. Push and pull

- [ ] 2.1 `SyncEngine`: constructor takes `LocalStore` and `ISyncConnection?` (optional in DI); one `HttpClient` from the
  connection's handler; `SyncNowAsync` with the coalescing loop (decision 2), push rounds (decision 3), pull loop
  (decision 4), failure mapping (decision 5) and status (decision 8). Remove the `TODO(backlog): S6` comments and the
  `NotSupportedException`. Register the engine with the optional connection in `App.axaml.cs`; update `MoreViewModel`.
- [ ] 2.2 `tests/FamilyHome.Client.Tests/SyncEngineTests.cs` with a stub `HttpMessageHandler` playing the server and a
  real `LocalStore` on in-memory SQLite, one test per scenario of the spec: 250 entries → pushes of 100, 100, 50 with
  the connection's device id; push without results → stops pushing, still pulls; three pages → `since` from each
  `Cursor`; `ResyncRequired` → `Error`, cursor and data unchanged; unreachable server → `Offline`, outbox unchanged;
  401 → `Error`, nothing deleted; `http://` address or no connection → no request, `NotConnected`; successful sync →
  `Syncing` then `Synced`; three requests during a run (handler blocked on a `TaskCompletionSource`) → exactly one more
  run. Check: `dotnet test --project tests/FamilyHome.Client.Tests` passes.

## 3. Live signal

- [ ] 3.1 `StartAsync`: request a sync, then start the hub (SSE only, `HttpMessageHandlerFactory` from the connection,
  automatic reconnect), retry the first start every 30 seconds until success or dispose; `ChangesAvailable(seq)` →
  sync only when `seq` > cursor; `Reconnected` → sync (decision 7). Keep the handling of `ChangesAvailable` in a method
  the tests can call.
- [ ] 3.2 Tests: `seq` equal to the cursor → no request; `seq` above it → one sync. Check: client tests pass;
  `grep -rn "WebSockets\|LongPolling" src/FamilyHome.Client` → no output.

## 4. Documentation

- [ ] 4.1 `docs/SPEZIFIKATION.md` 4.4, first bullet: replace with one English sentence linking
  `openspec/specs/client-sync/spec.md` for the foreground behaviour (live signal, sync after local changes is a later
  change); keep the background and "after each sync" bullets. Translate the German comments in `SyncEngine.cs`. Check:
  `grep -n "client-sync/spec.md" docs/SPEZIFIKATION.md` finds the link.

## 5. Finish

- [ ] 5.1 `scripts/security-gate.sh` is green (full run) and runs the client tests; `openspec validate --all --strict`
  passes.
- [ ] 5.2 Documentation per docs/GUIDELINES.md section 5: group 4; no ADR; threat model unchanged (design.md).
  Mark the first half of S6 in `docs/BACKLOG.md` when archiving ("sync loop done (client-sync-loop)").
- [ ] 5.3 PR section "Testing by the owner": before merging optional (read `SyncEngineTests`); after merging nothing
  visible yet (no connection until `client-dev-connection`). Title with `[security]`.

## Workflow follow-up

- Branch `feat/client-sync-loop`; PR title e.g. `feat(client): sync loop with push, pull and live signal [security]`.
- Archive as the last commit: `docs(openspec): archive client-sync-loop`, which creates `openspec/specs/client-sync/spec.md`.
