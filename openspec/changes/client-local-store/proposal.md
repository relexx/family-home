# Proposal

## Why

The client has a local database (`LocalDbContext` with `Outbox` and `SyncState`) but nothing writes to it: no code
puts a change into the outbox, applies a pulled page or handles a push result. The walking skeleton needs this core
before the sync loop (S6) can move data and before the shopping list screen (S7) can show it. S5 in `docs/BACKLOG.md`:
"Client local store with outbox; unencrypted SQLite for the skeleton (core of 32f39afd)".

## What Changes

- A new `LocalStore` in the client is the only code that writes lists, items, the outbox and the sync state.
- Every local change writes the visible row and an outbox entry in one transaction. The change is validated with the
  same patch rules the server uses (`TodoListPatch`, `TodoItemPatch`), so invalid input never reaches the outbox.
- The device keeps a **server copy** of each entity: its state as last received from or confirmed by the server. The
  row the UI reads is always the server copy with the unconfirmed outbox entries of that entity applied in outbox
  order. One rebuild function produces this row after every local change, push result and pulled change.
- Push results: an accepted change moves into the server copy and leaves the outbox; a rejected change leaves the
  outbox and the row is rebuilt without it.
- Pulled pages: each change replaces the server copy (older `Seq` values are ignored), a tombstone removes the entity
  and drops its outbox entries, and the page's `Cursor` is stored in the same transaction.
- Outbox entries keep the order in which they were written (an auto-increment position).
- A new test project `tests/FamilyHome.Client.Tests` runs in `scripts/security-gate.sh` and in CI.
- `docs/SPEZIFIKATION.md` 4.2 step 1 moves into the new spec and is replaced by a link.

## Capabilities

### New Capabilities
- `client-store`: how a device stores family data and its own unsent changes: outbox, server copy, rebuild, push
  results, pulled pages and cursor. Only `todoList` and `todoItem` for now.

### Modified Capabilities
None.

## Out of scope

- Network: push and pull calls, SignalR, mTLS handler, `ResyncRequired` (S6).
- View models and views (S7). `Changed` is raised, nobody listens yet.
- Showing a rejected change to the user (the hint "deleted by …" from `docs/SPEZIFIKATION.md` 4.3).
- Revocations, resync, device wipe, schema versioning and migration of the local database, encryption (backlog
  8b943d5b, 15c7bae5). The skeleton holds no real family data (tier T2 comes first).
- Editing other fields (rename, quantity, note, sort order), `Increment`, and types other than lists and items.
- Coalescing several outbox entries of one entity into one.

## Impact

- Allowed files:
  - `src/FamilyHome.Client/Data/LocalDbContext.cs`, `src/FamilyHome.Client/Data/LocalStore.cs` (new),
    `src/FamilyHome.Client/Data/ServerCopy.cs` (new)
  - `src/FamilyHome.Client/App.axaml.cs` (only the registration of `LocalStore`)
  - `tests/FamilyHome.Client.Tests/` (new: project file, lock file, `LocalStoreTests.cs`)
  - `FamilyHome.slnx`, `scripts/security-gate.sh`, `.github/workflows/ci.yml` (only the lists of projects and tests)
  - `docs/SPEZIFIKATION.md` (4.2 step 1), `docs/THREAT-MODEL.md` (row 8, note on the skeleton),
    `docs/BACKLOG.md` (S5 done when archiving)
  - `openspec/changes/client-local-store/`, `openspec/specs/client-store/` (by archiving)
- Shared zone: yes (client `Data/`, `App.axaml.cs`, `*.slnx`, `scripts/`, `.github/`, `docs/`). The change runs alone.
- API: none. Uses `PullResponse.Cursor` from `sync-pull-lists`, so it is applied after that change is merged.
- Database: local SQLite only. New table for the server copy, the outbox gets a position column. Created with
  `EnsureCreated`; no device has a local database yet (`SyncEngine` never ran), so nothing migrates.
- Packages: none new. The test project uses packages already in `Directory.Packages.props`.
- Security-relevant: yes. It changes the CI pipeline and the security gate (new test project), and it decides how
  family data is stored on the device.
