---
status: done
assignee: agent
depends_on: [23141fbf]
scope:
  - src/FamilyHome.Shared/Features/Lists/
  - src/FamilyHome.Server/Features/Lists/
  - src/FamilyHome.Server/Sync/
  - src/FamilyHome.Server/Data/FamilyHomeDbContext.cs
  - tests/FamilyHome.Server.Tests/
  - tests/FamilyHome.Shared.Tests/
size: M
security_relevant: true  # authorization of writes
---

# Sync push on the server for lists and items

**Worker:** read `CLAUDE.md`, `docs/GUIDELINES.md` and `work/README.md` first.

## Goal
`POST /api/v1/sync/push` applies changes to `todoList` and `todoItem` (today every change is rejected as
`not-implemented`): validated, authorized by `PermissionRules`, each with its own `Seq` and change log entry, in one
transaction, followed by a `ChangesAvailable` signal. Pull follows in S4.

## Context and decisions
- Contracts stay as they are (`src/FamilyHome.Shared/Sync/SyncContracts.cs`). A patch is a JSON object with the
  camelCase names of the fields the client may set:
  `todoList`: `name`, `kind`, `sortOrder`; `todoItem`: `listId` (only when created), `title`, `quantity`, `unit`,
  `note`, `isDone`, `sortOrder`. Everything else (`seq`, timestamps, `createdBy`, `doneAt`, `doneBy`, `parentsOnly`, …)
  is set only by the server; a patch that contains another field is rejected with reason `field-not-allowed:<name>`.
- Validation: `name`/`title` required on create, trimmed, 1–200 characters; `unit` ≤ 20; `note` ≤ 2000; `quantity`
  > 0 and ≤ 10000; unknown `kind` rejected. Field names, validation and applying a patch live in
  `src/FamilyHome.Shared/Features/Lists/` (the client uses them in S5).
- Operations: `Upsert` and `Delete` (tombstone `DeletedAt`; deleting a list also tombstones its items, each with its
  own `Seq`). `Increment` → rejected `not-supported`. Other entity types → rejected `unsupported-type`.
- Permissions (server, on the stored state and on the result): create, change or delete a list →
  `CanManageListsAndCategories`; create or change an item → `CanAddItem` on its list; a patch that only changes
  `isDone` → `CanCheckItem`; delete an item → `CanAddItem`. An item of a list the actor cannot see is rejected
  `forbidden`, never revealed as missing or present. Setting `isDone` sets `doneAt`/`doneBy` on the server.
- Conflicts: field by field, last write wins in server order; `BaseSeq` is ignored for now.
- **Sequence:** one transaction per push. Its first statement increments the `SequenceCounter` row, so the row stays
  locked until commit and pushes are serialized; `Seq` values therefore become visible in order (pull relies on that).
  Seed the row (`Id = 1`, `LastSeq = 0`) in the model. Every accepted change gets `Seq`, the entity's `Seq`, `UpdatedAt`
  /`UpdatedBy` (from `TimeProvider` and the actor) and a `ChangeLogEntry` with `ChangeId` and `AccountId`.
- **Idempotency:** unique index on `ChangeLogEntry.ChangeId`; a change whose `ChangeId` is already logged returns
  `Accepted` with the logged `Seq` and changes nothing.
- Request limits: at most 100 changes and `PushRequest.DeviceId` equal to the authenticated device, otherwise 400
  without applying anything.
- Code: one handler per type in `src/FamilyHome.Server/Features/Lists/` behind a small interface that `SyncService`
  dispatches to (two implementations, docs/GUIDELINES.md §3). `ChangesAvailable` only if something was accepted.

## Steps
### 1. Patches in Shared
Field lists, validation, applying a patch. Check: Shared tests green.

### 2. Server push
Handlers, sequence, change log, idempotency, limits, signal. Check: Server tests green.

### 3. Gate
Check: `scripts/security-gate.sh` → green.

## Tests
- Shared: valid patches apply; each rule above rejects (missing title, too long, unknown field, quantity 0).
- Server, via `TestServerFactory`: a parent creates a list and an item → both `Accepted`, increasing `Seq`, two change
  log entries; the same push again → same `Seq`, no new entries; ticking sets `doneBy` to the actor.
- Negative: a child creates a list → `forbidden`; a child adds an item to a `ParentsOnly` list → `forbidden`;
  `isDone` changed by a child on a visible list → accepted, but a child's patch with `name` on a list → `forbidden`;
  101 changes → 400; foreign `DeviceId` → 400; unsupported type → `unsupported-type`; nothing is written for rejected
  changes.

## Done when
- [ ] All tests and checks green; the PR is marked security-relevant.
- [ ] Owner testing: not needed before merging; after merging, recreate the dev database (new index and seed row).

## Stop if
The counter lock cannot be expressed so that it works on PostgreSQL and in the SQLite tests alike.

## Log
- Status history: 2026-12-09 claimed (agent) → done.
- Checks not run, with reason: none. In addition to the package's checks: the database role tests ran against the
  development PostgreSQL (52 passed, none skipped), and 20 concurrent pushes of 5 lists each against a scratch
  PostgreSQL database gave Seq 1–100 without gaps or duplicates, each push one contiguous block.
- Questions and deviations:
  - Counter lock: the first statement is `UPDATE "SequenceCounter" SET "LastSeq" = "LastSeq"` (row lock on
    PostgreSQL, write lock on SQLite); the new value is written with the first accepted change. No increment when
    nothing is accepted.
  - The two handlers are stateless and created by `SyncService` itself, so `Program.cs` (outside the scope) needs no
    registration. Interface and result types live in `src/FamilyHome.Server/Sync/`.
  - Only the change log entry of the change itself carries the `ChangeId`; the tombstones of the items of a deleted
    list have none (the unique index allows several NULLs on PostgreSQL and SQLite).
  - Rejection reasons beyond the package: `invalid-patch` (patch is not a JSON object), `invalid-field:<name>`
    (validation), `deleted` (upsert on a tombstone), `not-found` (deleting a missing list; only parents get that far).
    A missing item is `forbidden`, like a hidden one. Deleting a tombstone is accepted with its current `Seq` and
    writes nothing. On an existing item the list's visibility is checked before the patch is parsed, so a validation
    error never reveals a hidden item.
  - `kind` is accepted as number or as name (case-insensitive); `unit`/`note` are trimmed, empty or `null` clears
    them; `quantity: null` clears the quantity.
  - Known gap until S4: pull is not filtered yet and returns Seq, type and ID (no content) of entries a child cannot
    see.
  - German comments in `SyncService`, `SyncEndpoints` and `FamilyHomeDbContext` were translated; `TODO Phase 0` in
    `SyncService` became `TODO(backlog)`.
