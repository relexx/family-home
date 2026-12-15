# Design

## Context

- Push (S3) writes one `ChangeLogEntry` per changed entity (`Seq`, `EntityType`, `EntityId`, `IsDelete`, `ChangeId`,
  `AccountId`, `At`) in the same transaction as the entity, and serialises pushes by locking the sequence counter, so
  `Seq` values become visible in order.
- `SyncService.PullAsync` today reads `limit + 1` entries after `since` and maps each to a `ServerChange` with
  `Entity = null`, without any permission check (TODO S4 in the code).
- Push handlers exist per type (`TodoListChangeHandler`, `TodoItemChangeHandler`, interface `IEntityChangeHandler`).
- `PermissionRules.CanSeeList(actor, list)`: parents see every list, children every list that is not `ParentsOnly`.
  Accounts without a family role see nothing; the pull endpoint already answers 403 for them.
- No push can reduce visibility today: `TodoListPatch` allows only `name`, `kind`, `sortOrder`, and `TodoItemPatch`
  forbids `listId` after creation. `ParentsOnly` can only be set directly in the database (tests).
- Tests run the real server with SQLite through `TestServerFactory` and registered devices per role.

## Goals / Non-Goals

**Goals:**
- A device receives everything it may see and nothing else, page by page, without ever getting stuck on a page of
  filtered entries.
- The per-type rules live next to the push handler of the same type, so adding a type means adding one pull reader.

**Non-Goals:**
- Revocations, resync, retention (proposal, out of scope).
- Query performance beyond one family: a page costs a fixed number of queries, not one per entry.

## Decisions

### 1. Visibility on the current state

The pull loads the current state of each entity in the page and applies `PermissionRules` to it, instead of storing
who could see a change when it was logged. The stored state is the only state the server has (no history), and the
current state is what the device must end up with. Rejected: a visibility column per change-log entry. It would be
wrong as soon as visibility changes, and would need the revocation logic that is out of scope.

### 2. `Cursor` separate from the returned changes

`Cursor` is the highest examined `Seq`. Without it, a client would continue from the last *returned* `Seq` and fetch a
page of filtered entries again and again. Rejected: returning filtered entries as empty placeholders, which would leak
their `Seq` and existence. `LatestSeq` keeps its meaning (the server's head), used by the client to show "up to date".

### 3. One pull reader per type, loaded in batches

A small interface next to `IEntityChangeHandler`, implemented for `todoList` and `todoItem` in
`src/FamilyHome.Server/Features/Lists/`. For the ids of its type in the page it loads the entities in one query, and,
for items, their lists in a second one; then it answers per entity "visible?", "tombstone visible?" and "state as
JSON". The service groups the page by type, asks the readers, merges duplicates (highest `Seq` wins) and keeps the
order by `Seq`. Rejected: one query per entry (fine for one family, but avoidable at no cost), and a generic reader
over all `EntityBase` types (it would pull types that have no rules yet).

### 4. Entity JSON: all fields, web defaults

The state is the entity serialised with the same JSON settings as the API (camelCase, enums as numbers), as a
`JsonElement` in `ServerChange.Entity`. The client stores exactly what the server has, including the server-set fields.
Both types hold nothing a family member who can see them may not read. A later type with fields that must not leave
the server (none planned) gets its own representation in its reader. Rejected: a separate DTO per type now, which
would duplicate the two models without a field to hide.

### 5. No revocations yet, with a guard for later

Because no push can reduce visibility today (Context), a device never holds an entity it may no longer see. The spec
states this assumption only in this design; the backlog line for 0267980f (visibility `Family | ParentsOnly |
Private`) gets the note "needs revocations in pull first". Rejected: building revocations now (old work package
24cda07e): a new table, a before/after evaluation per account in every push and re-logging of children, all for a case
that cannot happen yet.

### 6. Input

`since` below 0 is rejected with 400 (invalid input; a cursor is never negative). `limit` keeps today's behaviour:
missing means 500, values outside 1–500 are clamped. Rejected: 400 for a large `limit`, which would break a client that
asks for more than the server gives, for no security gain.

## Risks / Trade-offs

- [A later change adds a visibility-reducing patch without revocations, and devices keep data they may no longer see]
  → backlog note on 0267980f (decision 5); the threat model row 12 keeps "revocation on visibility change" as open.
- [A large page of invisible entries makes the client loop] → `Cursor` advances by up to 500 entries per request, so a
  device catches up in a few requests.
- [Current-state loading returns a newer state than the page's entries] → harmless: the client stores the newest state
  and later entries of the same entity simply repeat it.

## Migration Plan

No schema change. The response gains `cursor`; no client consumes pull yet.

## Threat model

`docs/THREAT-MODEL.md` row 12 (information disclosure through pull): "Pull filters by visibility" becomes implemented
for lists and items; "revocation on visibility change" stays open (decision 5).
