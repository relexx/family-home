---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/32f39afd-client-local-store, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [8b943d5b, 56ec4108, 24cda07e]
requires: []
touches:
  - src/FamilyHome.Client/Data/LocalDbContext.cs
  - src/FamilyHome.Client/Data/LocalDatabase.cs
  - src/FamilyHome.Client/App.axaml.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: L
security_relevant: false
---

# Client local store: offline writes through the outbox, server shadow, rebase

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The app changes data only through one `LocalStore`: every change is written locally (the UI updates at once) and put
into the outbox as a registry patch. The store keeps the last server-confirmed state of every entity (the **shadow**),
so that server results and pulled changes can be merged with unsent local changes without losing them, and a change the
server rejects can be rolled back exactly (`docs/SPEZIFIKATION.md` Kap. 4.1–4.3). The network part follows in b5e9a2ed.

## Read first
- `docs/SPEZIFIKATION.md` Kap. 4.1–4.3.
- `src/FamilyHome.Client/Data/LocalDbContext.cs` (`PendingChange`, `SyncState`) and `LocalDatabase.cs` (8b943d5b).
- `src/FamilyHome.Shared/Sync/` from 56ec4108: `SyncEntityRegistry`, `SyncPatch` (`Create`, `TryApply`, `Serialize`,
  `Deserialize`), `Normalize`, `SyncJson`.
- `src/FamilyHome.Shared/Sync/SyncContracts.cs` (`ServerChange.IsRevoked`, `PullResponse.Cursor` from 24cda07e).
- `tests/FamilyHome.Client.Tests/` (8b943d5b): test project and in-memory `ISecureStorage`.

## Background and decisions
- **Model of truth on the device:** `local state = shadow ⊕ pending outbox patches` (applied in outbox order).
  - `ServerShadow` table (`EntityType`, `EntityId` PK pair, `Seq`, `Json`, `IsDeleted`): the entity as last received
    from or confirmed by the server (`SyncPatch.Serialize` format).
  - The entity tables (`People`, `TodoItems` …) hold the local state that the UI reads.
  - `Rebuild(type, id)`: local row = `Deserialize(shadow)` (or nothing if there is no shadow) with every pending patch
    of that entity applied by `SyncPatch.TryApply` (create patches with `isCreate: true`), then `Normalize`. A delete in
    the outbox removes the local row.
- **`LocalStore`** (`src/FamilyHome.Client/Data/LocalStore.cs`, singleton) — the only writer of entity tables. Public API
  (names binding):
  - `Task<T> SaveAsync<T>(T entity, CancellationToken ct) where T : EntityBase` — create (no local row yet) or update;
    computes `SyncPatch.Create(before, after)`; an empty patch writes nothing; sets `CreatedBy` locally on create from
    `ICurrentAccount` (the server overwrites it); enqueues `PendingChange(Upsert, patch, BaseSeq = entity.Seq)`.
  - `Task DeleteAsync<T>(Guid id, CancellationToken ct)` — removes the local row and its local children (same cascade
    as the server: list → items → reminders; event → overrides, attendees, reminders; item → reminders), enqueues one
    `Delete` for the root only (the server cascades).
  - `Task IncrementQuantityAsync(Guid todoItemId, decimal delta, CancellationToken ct)` — `Increment` change.
  - All three: one local transaction for entity tables and outbox; afterwards raise `Changed`.
  - `event EventHandler<LocalStoreChangedEventArgs> Changed` with the affected entity types (view models refresh).
  - Used by the sync loop (b5e9a2ed), not by view models:
    - `Task<IReadOnlyList<PendingChange>> GetPendingAsync(int max, CancellationToken ct)` (outbox order);
    - `Task ApplyPushResultsAsync(IReadOnlyList<(PendingChange Change, ChangeResult Result)>, CancellationToken ct)`:
      `Accepted`/`Merged` → apply the change to the shadow (`Seq` from the result), remove it from the outbox;
      `Rejected` → remove it from the outbox, store it in `RejectedChange` (entity type, id, reason, time) for the UI,
      `Rebuild` the entity;
    - `Task ApplyServerChangesAsync(IReadOnlyList<ServerChange>, long cursor, CancellationToken ct)`: per change set the
      shadow (or mark deleted), `Rebuild`; a tombstone or `IsRevoked` removes the entity, its local children **and**
      their shadows and drops outbox entries of the removed entities (the server would reject them); store `cursor` in
      `SyncState.LastPulledSeq`; one transaction for the whole page;
    - `Task ResetForResyncAsync(CancellationToken ct)`: delete all entity tables and shadows, set the cursor to 0, keep
      the outbox.
- **`ICurrentAccount`** (`src/FamilyHome.Client/Data/ICurrentAccount.cs`): `Actor? Current { get; }`. Default
  implementation returns `null`; the enrollment package replaces it. `LocalStore` must work with `null` (then
  `CreatedBy` stays `null` locally).
- **Outbox order** is `PendingChange.CreatedAt` then `ChangeId` (UUIDv7, monotonic within the device); the store never
  reorders or merges entries.
- **Schema of the local database:** a constant `LocalSchemaVersion` in `LocalDatabase` stored in `SyncState`. On
  mismatch at startup the database is recreated (like the key-mismatch path of 8b943d5b) and a warning is logged with
  the number of outbox entries lost. This is acceptable before the first release; the release-readiness package
  revisits it.
- **No permission enforcement here:** the server decides. View models use `PermissionRules` to hide actions.

## Out of scope
- Network (push/pull calls, SignalR): b5e9a2ed. Feature view models and views. Search index (61bacd9b). Reminders.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`App.axaml.cs`: only registering `LocalStore` and `ICurrentAccount`;
  `docs/SPEZIFIKATION.md`: only Kap. 4.2 step 1 and Kap. 4.3)
- `src/FamilyHome.Client/Data/LocalStore.cs`, `ICurrentAccount.cs`, `ServerShadow.cs`, `RejectedChange.cs` (new)
- `tests/FamilyHome.Client.Tests/LocalStoreTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (8b943d5b, 56ec4108, 24cda07e archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'public class PendingChange' src/FamilyHome.Client/Data/LocalDbContext.cs` → `1`;
      `grep -c 'public static .* Create(' src/FamilyHome.Shared/Sync/SyncPatch.cs` → at least `1`;
      `test -d tests/FamilyHome.Client.Tests && echo yes` → `yes`.

## Steps

### Step 1: Shadow, rejected changes, schema version
- Do: `ServerShadow`, `RejectedChange`, `LocalSchemaVersion` handling.
- Check: `dotnet test --project tests/FamilyHome.Client.Tests` → all pass.

### Step 2: Local writes
- Do: `SaveAsync`, `DeleteAsync`, `IncrementQuantityAsync`, `Changed`, `ICurrentAccount`, registration.
- Check: tests pass.

### Step 3: Server results, server changes, resync
- Do: `GetPendingAsync`, `ApplyPushResultsAsync`, `ApplyServerChangesAsync`, `ResetForResyncAsync`, `Rebuild`.
- Check: tests pass; `scripts/security-gate.sh --quick` → green.

### Step 4: Specification
- Do: `docs/SPEZIFIKATION.md` Kap. 4.2 step 1 and Kap. 4.3: the device keeps a server shadow; local state = shadow plus
  pending patches; a rejected change is rolled back from the shadow and shown to the user; pulled changes never
  overwrite unsent local edits (they are re-applied on top). English text.
- Check: `grep -c 'shadow' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`LocalStoreTests` (temporary encrypted database per test, in-memory secure storage):
- save a new list → local row exists, one `Upsert` with all client-settable fields, `BaseSeq` 0; save it again
  unchanged → no new outbox entry; change the name → a patch with only `name`.
- delete a list with 2 items and a reminder → all local rows gone, exactly one outbox `Delete` (the list).
- push result `Accepted` (seq 5) → outbox empty, shadow seq 5, local row unchanged.
- push result `Rejected` for an update → local row back to the shadow state; `RejectedChange` stored; a later pending
  patch of the same entity is still applied on top.
- `Rejected` for a create → local row removed.
- pull while a local edit of `title` is pending: server changes `note` → local row has the server `note` **and** the
  local `title`.
- pull with a tombstone for a list that has a pending item edit → list, items and their outbox entries removed.
- `IsRevoked` for a list → list, items, reminders and shadows removed; cursor stored.
- `ResetForResyncAsync` → entity tables and shadows empty, cursor 0, outbox kept.
- schema version mismatch → database recreated, warning logged.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 4.2, 4.3: step 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `git grep -n 'Outbox.Add\|Outbox.Remove' src/FamilyHome.Client | grep -v LocalStore.cs` → no output (only the
      store touches the outbox).

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.

### Owner verification
None (no UI uses the store yet).

## Stop conditions (in addition to `work/README.md`)
- `SyncPatch.TryApply` cannot re-apply a create patch onto a deserialized shadow (needs a registry change: ask).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
