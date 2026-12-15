# Proposal

## Why

`GET /api/v1/sync/pull` returns every change-log entry after the cursor, unfiltered and without content: entity type,
id and delete flag of every object, including lists a child may not see. That breaks the rule in
`docs/SICHERHEIT.md` 2.3 ("a device does not learn type, id or delete status of objects it cannot see") and gives the
client nothing to store. The walking skeleton (S4 in `docs/BACKLOG.md`) needs a pull that delivers the current state
of shopping lists and their items, filtered by `PermissionRules`, before the client store (S5) and the sync loop (S6)
can be built.

## What Changes

- Pull returns, for each visible changed `todoList` and `todoItem`, its **current state** as JSON in
  `ServerChange.Entity`; several entries of the same entity in one page become one change with the highest `Seq`.
- Visibility is decided by `PermissionRules` on the entity's current state. An item is visible when its list is.
  Nothing about an invisible entity is returned: no state, no id, no tombstone.
- A tombstone is returned only to accounts that could see the deleted state.
- Entity types without pull support are skipped.
- `PullResponse` gets `Cursor`: the highest `Seq` the server examined for this page, filtered entries included. The
  client continues from `Cursor`, so a page that ends with filtered entries is not fetched again.
- `limit` counts examined change-log entries (1–500, clamped as today); `since` below 0 is rejected with 400.
- `docs/SPEZIFIKATION.md` 4.2 step 4 and the first sentence of the "Sync" bullet in `docs/SICHERHEIT.md` 2.3 move into
  the new spec and are replaced by links.

## Capabilities

### New Capabilities
- `sync`: how devices exchange changes with the server. This change specifies the pull: page and cursor, current
  state, filtering by permissions, tombstones. Push, conflicts, revocations, resync and retention move in later
  changes.

### Modified Capabilities
None.

## Out of scope

- **Revocations** ("you lost access to X"). No push today can take visibility away: a list patch cannot set
  `ParentsOnly`, and an item cannot move to another list. The change that first allows that (backlog 0267980f,
  visibility) must add revocations before or with it (design.md, decision 5).
- Resync of a device or account, retention of tombstones (90 days), `MinRetainedSeq`, a snapshot endpoint.
- Types other than `todoList` and `todoItem`; the client side (S5, S6).
- The SignalR hub; it sends only the latest `Seq`, no content.

## Impact

- Allowed files:
  - `src/FamilyHome.Shared/Sync/SyncContracts.cs` (only `PullResponse`)
  - `src/FamilyHome.Server/Sync/SyncService.cs`, `src/FamilyHome.Server/Sync/SyncEndpoints.cs`
  - `src/FamilyHome.Server/Sync/` and `src/FamilyHome.Server/Features/Lists/` (new files for the per-type pull)
  - `tests/FamilyHome.Server.Tests/SyncPullTests.cs` (new)
  - `docs/SPEZIFIKATION.md` (4.2 step 4), `docs/SICHERHEIT.md` (2.3, "Sync" bullet), `docs/THREAT-MODEL.md` (row 12,
    status of the pull filter)
  - `openspec/changes/sync-pull-lists/`, `openspec/specs/sync/` (by archiving)
- API: `PullResponse` gains a field. No client uses pull yet, so nothing breaks.
- Database: no schema change.
- Security-relevant: yes. It decides what a device may read (authorization of reads, threat model row 12).
