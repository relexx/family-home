---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/04c66a07-sync-push-server, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [56ec4108, 89f4d69d, 674503b1, c3d5d6cb]
requires: []
touches:
  - src/FamilyHome.Server/Sync/SyncService.cs
  - src/FamilyHome.Server/Sync/SyncEndpoints.cs
  - src/FamilyHome.Shared/Sync/SyncContracts.cs
  - src/FamilyHome.Server/Data/FamilyHomeDbContext.cs
  - tests/FamilyHome.Server.Tests/TestServerFactory.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: L
security_relevant: true  # authorization and validation of every client write
---

# Sync push on the server

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
`POST /api/v1/sync/push` applies a device's outbox: every change is validated by the registry (56ec4108), authorized by
`PermissionRules` (89f4d69d) on the old **and** the new state, applied in one transaction with a fresh `Seq` per
accepted change, and answered per `ChangeId`. Pushes are idempotent. Connected devices get `ChangesAvailable` after the
commit (`docs/SPEZIFIKATION.md` Kap. 4.1–4.3).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 4.1–4.3; `docs/SICHERHEIT.md` Kap. 2.3 ("Sync", "Patches").
- `src/FamilyHome.Server/Sync/SyncService.cs` (stub `PushAsync`, `AppendServerChangeAsync` and the private seq
  allocation from 674503b1), `SyncEndpoints.cs`, `SyncHub.cs`.
- `src/FamilyHome.Shared/Sync/` (`SyncEntityRegistry`, `SyncPatch`, `SyncLimits`, `SyncJson` from 56ec4108).
- `src/FamilyHome.Shared/Security/PermissionRules.cs` (0267980f, 89f4d69d).
- The `AuditTrail` service from c3d5d6cb (how to append an entry).
- `tests/FamilyHome.Server.Tests/TestServerFactory.cs` and `DatabaseRoleTests.cs` (SQLite by default, PostgreSQL when
  `FAMILYHOME_TEST_POSTGRES` is set).

## Background and decisions
- **Contract change:** `PushRequest` loses `DeviceId`. The server takes the device only from the certificate, never from
  the body (`docs/SICHERHEIT.md` Kap. 2.3). Nothing uses the field yet.
- **Request limits:** body ≤ `SyncLimits.MaxPushBytes` (1 MiB) on this endpoint (larger → 413 before parsing);
  more than `SyncLimits.MaxChangesPerPush` changes → 400 for the whole request; a patch larger than
  `SyncLimits.MaxPatchBytes` → that change is rejected (`"patch-too-large"`).
- **Processing:** one database transaction for the whole push; changes in request order. A rejected change does not
  touch any entity and does not stop the others. All validation and authorization of a change happens **before** it
  modifies a tracked entity.
- **Idempotency:** new table `ProcessedChange` (`ChangeId` PK, `DeviceId`, `Status`, `Seq?`, `Reason?`, `ProcessedAt`);
  a `ChangeId` seen before returns the stored result unchanged (also for rejections). The same `ChangeId` from another
  device → rejected `"duplicate-change-id"` (not stored). `ProcessedChange` rows older than 30 days are deleted by the
  pull package's cleanup job; until then they stay.
- **Upsert of a missing entity = create:** `EntityId` must not be `Guid.Empty`; the registry's create rules apply
  (`isCreate: true`); the server sets `CreatedAt/By`, `UpdatedAt/By`. Upsert of an existing entity = update with the
  registry's update rules. Upsert of a **deleted** entity → `"deleted"` (delete wins, Kap. 4.3; restoring from the trash
  is a later package).
- **Delete:** sets `DeletedAt` (tombstone) with its own `Seq`. Cascades, each child with its own `Seq` and change-log
  entry in the same transaction: `todoList` → its items and their reminders; `event` → overrides, attendees,
  reminders; `todoItem` → reminders. Deleting an already deleted entity → `Accepted` without a new `Seq` (idempotent).
- **Increment:** only where the registry allows it (`todoItem.quantity`).
- **Server-set fields:** `UpdatedAt/By` on every accepted change; `todoItem.doneAt/doneBy` set to now/actor when
  `isDone` becomes true and cleared when it becomes false; `Normalize` after every change. Time only from
  `TimeProvider`.
- **Authorization** (all through `PermissionRules`; unknown type → `"unknown-type"`; `IsKnownSyncType` false → same):
  - create: the type's create rule; for events and lists the create-with-visibility rule (0267980f); for events also
    `CanWriteToCalendar` and `CanPlaceEventInCalendar`; personal reminder only for the actor.
  - update: the actor must see the **old** state and pass the type's edit rule on it. For `todoItem`, a patch that only
    changes `isDone` uses `CanCheckItem`, any other field `CanEditItem`. Then, for every `Membership` field in the
    patch, the rule must also hold for the **new** state: a changed `visibility` uses `CanChange…Visibility`; a changed
    `listId` needs `CanDeleteItem` in the old list and `CanAddItem` in the new one; a changed `calendarId` needs
    `CanWriteToCalendar` on both and `CanPlaceEventInCalendar` on the new one.
  - delete: the type's delete rule on the current state.
  - **References:** every `Guid` field set by the patch (registry `References`) must point to an existing, non-deleted
    entity of that type that the actor can see; `reminder.accountId` must be `null` or the actor. Otherwise
    `"invalid-reference:<field>"`. Reason: a reference must not reveal or attach to something the actor cannot see.
  - A denied change → `"forbidden"` and one audit entry `sync.denied` with entity type and id (no content, no patch).
- **Results:** `Accepted` with the new `Seq`; `Merged` with the new `Seq` when the entity's stored `Seq` was greater
  than the change's `BaseSeq` (someone else changed it meanwhile: the client should pull); `Rejected` with a machine
  reason (`"forbidden"`, `"deleted"`, `"invalid:<field>"`, `"unknown-field:<field>"`, `"immutable-field:<field>"`,
  `"invalid-entity"`, `"invalid-reference:<field>"`, `"read-only-type"`, `"unknown-type"`, `"patch-too-large"`,
  `"duplicate-change-id"`). `PushResponse.LatestSeq` is the counter after the commit.
- **Change log:** `ChangeLogEntry` gets `string ChangedFields` (comma-separated wire names, empty for deletes) and
  keeps `ChangeId` and `AccountId`; a unique index on `ChangeId` (null allowed for server changes).
- **Broadcast:** `ChangesAvailable(latestSeq)` to all connected clients **after** the commit and only if at least one
  change got a new `Seq`. A failed broadcast is logged and does not fail the push.
- **Database:** `EnsureCreated`, no migrations; development databases must be recreated.

## Out of scope
- Pull, revocations, cleanup jobs (24cda07e); hub changes beyond the existing broadcast (ede82fc9).
- Purchase history derivation (shopping package); restore from trash; family settings (3e2cd614).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`SyncContracts.cs`: only `PushRequest`; `FamilyHomeDbContext.cs`: only
  `ProcessedChange`, the new `ChangeLogEntry` field and indexes; `TestServerFactory.cs`: only helpers to seed accounts,
  devices and entities for sync tests; `docs/SPEZIFIKATION.md`: only Kap. 4.2 and 4.3)
- `src/FamilyHome.Server/Sync/*.cs` (new files for helpers, e.g. the authorizer)
- `tests/FamilyHome.Server.Tests/SyncPushTests.cs`, `tests/FamilyHome.Server.Tests/SyncPushConcurrencyTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (all `depends_on` archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'AppendServerChangeAsync' src/FamilyHome.Server/Sync/SyncService.cs` → at least `1`;
      `grep -c 'public sealed record PushRequest(Guid DeviceId' src/FamilyHome.Shared/Sync/SyncContracts.cs` → `1`;
      `grep -c 'class SyncEntityRegistry' src/FamilyHome.Shared/Sync/SyncEntityRegistry.cs` → `1`;
      `grep -c 'IsKnownSyncType' src/FamilyHome.Shared/Security/PermissionRules.cs` → at least `1`.

## Steps

### Step 1: Contract, model, limits
- Do: `PushRequest` without `DeviceId`; `ProcessedChange`; `ChangeLogEntry.ChangedFields`; unique index; request size
  limit on the endpoint.
- Check: `dotnet build FamilyHome.slnx -warnaserror` → 0 warnings; existing tests pass.

### Step 2: Create, update, delete, increment with validation
- Do: the processing pipeline without authorization yet (all changes by a parent on `Family` objects), idempotency,
  cascades, server-set fields, results, broadcast after commit.
- Check: the functional tests below pass.

### Step 3: Authorization and references
- Do: the authorization rules and reference checks, audit entries for denials.
- Check: the security tests below pass; `scripts/security-gate.sh --quick` → green.

### Step 4: Specification
- Do: `docs/SPEZIFIKATION.md` Kap. 4.2: the device comes only from the certificate (no `DeviceId` in the body);
  idempotency also for rejections; reference rule. Kap. 4.3: cascades of deletes; `Merged` means "changed by someone
  else since `BaseSeq`, pull". English text.
- Check: `grep -c 'invalid-reference' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`SyncPushTests` (through the HTTP endpoint with a test client certificate, as other endpoint tests do):
- functional (positive): create list + item → `Accepted`, seqs increase, change log has both with `ChangedFields`;
  same push again → identical results, no new seq; update by another device with an old `BaseSeq` → `Merged`;
  delete list → list and items tombstoned with their own seqs; increment quantity; `isDone` true → `doneBy`/`doneAt`
  set by the server, values from the patch ignored.
- negative: `DeviceId` in the body is ignored or rejected as unknown JSON (no effect on anything); 201 changes → 400;
  1 MiB + 1 byte → 413; patch > 16 KiB → `"patch-too-large"`; same `ChangeId` from a second device →
  `"duplicate-change-id"`; upsert on a deleted list → `"deleted"`.
- security (negative, each with an audit entry `sync.denied`): child creates a `ParentsOnly` list; child edits an item
  in a `ParentsOnly` list (invisible); parent edits another parent's `Private` list; parent moves an item from a list
  it sees into a `Private` list of another account (`listId`); item with `categoryId` of a deleted category →
  `"invalid-reference:categoryId"`; item with `assigneePersonId` of a non-existing person; reminder with
  `accountId` of another account; event into a `ReadOnly` calendar; `Private` event into a calendar with `SourceId`;
  admin-only account → 403; change of type `purchaseHistory` → `"read-only-type"`.
- broadcast: a push with only rejections sends no `ChangesAvailable` (hub context test double).

`SyncPushConcurrencyTests` (PostgreSQL only, skipped without `FAMILYHOME_TEST_POSTGRES` locally, required in CI like the
role tests): 20 parallel pushes of one change each → 20 distinct, gap-free seqs.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 4.2, 4.3: step 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `grep -n 'DeviceId' src/FamilyHome.Shared/Sync/SyncContracts.cs` → no `PushRequest` with `DeviceId`.
- [ ] The CI job runs `SyncPushConcurrencyTests` against PostgreSQL (visible in the job log), not skipped.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant (authorization) and says that development databases must be recreated.

### Owner verification
None before merging. After merging: recreate the development database (`docker compose` volume `pg-data` or
`dotnet run --project src/FamilyHome.Server -- migrate` on an empty database).

## Stop conditions (in addition to `work/README.md`)
- A permission rule needed by the decisions above does not exist in `PermissionRules` (do not add rules here: ask).
- The seq allocation from 674503b1 cannot be shared by push without changing its locking.

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
