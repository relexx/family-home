# Design

## Context

- `LocalDbContext` (client, SQLite, path from `LocalDbContext.DatabasePath`) maps every shared entity, plus `Outbox`
  (`PendingChange`, key `ChangeId`) and `SyncState` (`LastPulledSeq`, `LastSyncAt`). `IsDeleted` is ignored; nothing
  writes to the database yet. `App.axaml.cs` registers the context as transient plus a `Func<LocalDbContext>`.
- `SyncEngine` has a `SemaphoreSlim` gate and a TODO for S6; `ConnectAsync` is never called, so no device has created
  the database file yet.
- Shared: `TodoListPatch` and `TodoItemPatch` validate a patch (`TryParse(json, isCreate, …)`) and apply it
  (`ApplyTo`). Item creation needs `listId` and `title`; afterwards `listId` is not allowed.
- Server (S3, S4): push answers per `ChangeId` with `Accepted` (with `Seq`, or the unchanged `Seq`), `Merged` or
  `Rejected` (reason); an upsert of a deleted entity is rejected (`deleted`). Pull returns the full current state with
  web JSON defaults (camelCase, enums as numbers), tombstones without state, and `Cursor` (from `sync-pull-lists`).
- No client test project exists; `tests/FamilyHome.Shared.Tests` only reads the client's `.resx` files as XML.

## Goals / Non-Goals

**Goals:**
- What the user sees never loses a change that the server has not answered, and never keeps a change the server
  refused.
- One code path decides the visible row, so local writes, push results and pulled pages cannot disagree.
- S6 gets a small surface for the sync loop and S7 a small surface for the shopping list.

**Non-Goals:**
- Network, UI, revocations, resync, encryption, schema migration (proposal, out of scope).
- Performance beyond one family: a rebuild per touched entity is fine.

## Decisions

### 1. Server copy plus outbox, one rebuild

The device stores, per entity, the state the server last gave or confirmed (`ServerCopy`: `EntityType`, `EntityId` as
key, `Seq`, `Json`). The visible row is computed by one function `Rebuild(type, id)`: read the server copy into an
entity (or start a new one with that id when there is none), apply the entity's outbox entries in order with
`TryParse` and `ApplyTo` (the first entry as a creation when there is no copy), and write or delete the row. Every
operation of the store first changes the copy or the outbox and then calls `Rebuild`. This is the model of work
package 32f39afd ("shadow"), cut down to two types. Rejected: writing rows directly and undoing a rejected change by
hand; it cannot restore the previous value without knowing it, and a pull between a local edit and its push would
overwrite the edit on screen.

### 2. Validation by the shared patch rules

The store builds each patch as JSON with the field names of `TodoListPatch` and `TodoItemPatch` and runs `TryParse`
before writing anything; the row is then produced by `ApplyTo` of the parsed patch. The device therefore shows exactly
what the server will store (for example trimmed text), and input the server would refuse fails at once with the
server's reason. It is a usability check, not a security control: the server validates again. Rejected: a second set
of client-side rules, which would drift from the server's.

### 3. Intent methods instead of a generic save

The store offers what S7 needs: `AddListAsync(name, kind)`, `AddItemAsync(listId, title)`,
`SetItemDoneAsync(itemId, isDone)`, `DeleteItemAsync(itemId)`, `DeleteListAsync(listId)`, and `event EventHandler?
Changed`, raised after each committed write, push result or page. For S6: `GetPendingAsync(max)` returns
`ClientChange` records in outbox order, `ApplyPushResultsAsync(results)` and `ApplyPullAsync(page)`, and
`GetCursorAsync()`. Invalid input throws `ArgumentException` with the patch reason; an unknown id throws
`KeyNotFoundException`. Rejected: `SaveAsync<T>(entity)` with a before/after diff (32f39afd), which needs a patch
registry for all types and doubles the size for fields no screen edits yet.

### 4. Outbox order by position

`PendingChange` gets a `Position` (`long`, auto-increment primary key); `ChangeId` stays unique and is what the server
sees. `Guid.CreateVersion7()` is not strictly increasing within one millisecond, and `CreatedAt` has the same gap, so
neither can order "create, then tick" reliably. Rejected: ordering by `CreatedAt` then `ChangeId`.

### 5. Accepted changes go into the copy at once

On `Accepted` or `Merged` the store applies the entry to the server copy (`Seq` from the result) and removes it from
the outbox; an accepted delete removes the copy. Server-set fields (`doneAt`, `updatedBy`) stay as they were until the
next pull brings the full state. A pulled change replaces the copy when its `Seq` is equal or higher, so the pull of
the same `Seq` adds the server fields. Rejected: keeping accepted entries until the pull confirms them; it needs a
second state per entry and only shortens a gap the pull closes right after the push (S6 pushes, then pulls).

### 6. Deletes and tombstones

A local delete is an outbox entry like any other; `Rebuild` removes the row. A list delete sends one entry for the list
only, as the server deletes its items and returns their tombstones; the items' rows stay until those arrive, and S7
shows items only for lists that exist locally. A pulled tombstone removes copy, row and all outbox entries of that
entity: the server would reject them (`deleted`), and `docs/SPEZIFIKATION.md` 4.3 says the delete wins. Rejected:
deleting the items' rows locally with the list, which leaves rows the rebuild cannot restore when the delete is
rejected.

### 7. Pulled data is checked before it is stored

The server is authenticated (TLS), but a page is still input. A change is skipped when its type is not supported, it
is not a tombstone but has no state, the state does not deserialize into the entity, or the state's id differs from
`EntityId`. Skipping keeps the rest of the page and the cursor, so one bad entry cannot block the device. Rejected:
failing the whole page, which would stop sync until the server changes.

### 8. One gate, one transaction per operation

The store is a singleton with its own `SemaphoreSlim`; each public method opens a context from the factory, works in
one transaction and raises `Changed` after the commit. The first call runs `EnsureCreatedAsync`. `LocalDbContext` gets
a constructor with options so that tests use an in-memory SQLite connection; without options it keeps the file path.
Rejected: sharing the `SyncEngine` gate, which would couple S5 to S6.

### 9. Client test project in the gate and in CI

`tests/FamilyHome.Client.Tests` (xUnit v3 on Microsoft.Testing.Platform, like the other test projects) references the
client project and joins `FamilyHome.slnx`, the `PROJECTS` and `TESTS` lists of `scripts/security-gate.sh`, and the
`PROJECTS` list and test step of `.github/workflows/ci.yml`. S6 and S7 add their tests there. Rejected: testing the
store from `FamilyHome.Shared.Tests`, which must not depend on the client.

## Risks / Trade-offs

- [A rejected change disappears without a word] → acceptable for the skeleton; the notice to the user is out of scope
  and noted for S7.
- [The schema changes later and an existing local database does not match] → no device has one now; schema
  versioning comes with the encrypted database (8b943d5b), before real data.
- [Family data lies unencrypted on the device] → the skeleton holds no real data; tier T2 (8b943d5b) must be done
  first. Android already sets `allowBackup=false`.

## Migration Plan

None: the local database does not exist on any device yet. `EnsureCreated` creates it with the new schema.

## Threat model

`docs/THREAT-MODEL.md` row 8 (stolen phone) gets a note: in the walking skeleton the local database is unencrypted
SQLite; the encrypted database (8b943d5b) is required before real family data. No new trust boundary; the server
stays the only authority for permissions.
