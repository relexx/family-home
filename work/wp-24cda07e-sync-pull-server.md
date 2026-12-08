---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/24cda07e-sync-pull-server, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [04c66a07]
requires: []
touches:
  - src/FamilyHome.Server/Sync/SyncService.cs
  - src/FamilyHome.Server/Sync/SyncEndpoints.cs
  - src/FamilyHome.Shared/Sync/SyncContracts.cs
  - src/FamilyHome.Server/Data/FamilyHomeDbContext.cs
  - src/FamilyHome.Server/Program.cs
  - tests/FamilyHome.Server.Tests/TestServerFactory.cs
  - docs/SPEZIFIKATION.md
  - docs/SICHERHEIT.md
base: e3c69a4
size: L
security_relevant: true  # what a device may learn (authorization of reads)
---

# Sync pull on the server: filtered changes, revocations, resync, retention

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
`GET /api/v1/sync/pull` returns exactly what the device's account may see: the current state of every visible changed
entity, tombstones only for entities the account could see, and **revocations** for entities the account just lost
access to. A device that is too far behind or whose account's rights changed is told to resync. Old tombstones and logs
are cleaned up after 90 days (`docs/SPEZIFIKATION.md` Kap. 4.2–4.3, `docs/SICHERHEIT.md` Kap. 2.3 "Sync").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 4.2 (pull), 4.3 (tombstones 90 days, "Entzug der Sichtbarkeit", resync).
- `docs/SICHERHEIT.md` Kap. 2.3 ("Pull filtert schon die ChangeLog-Einträge …").
- `src/FamilyHome.Server/Sync/SyncService.cs` after 04c66a07 (push pipeline, authorization helper, change log).
- `src/FamilyHome.Shared/Sync/SyncContracts.cs` (`PullResponse`, `ServerChange`), `SyncPatch.Serialize`.
- `src/FamilyHome.Shared/Security/PermissionRules.cs` (see rules for every type).

## Background and decisions
- **Contract:** `PullResponse` gets `long Cursor`: the highest `Seq` the server **examined** for this page (including
  entries filtered out). The client stores `Cursor`, not the last returned seq; otherwise a page that ends in filtered
  entries would be fetched forever. `ServerChange` gets `bool IsRevoked` (true = "you lost access; delete it locally
  with its children"; `Entity` is null). `LatestSeq`, `HasMore`, `ResyncRequired` keep their meaning.
- **Page:** change-log entries with `Seq > since`, ordered, at most `limit` (1–500) entries examined. Several entries of
  the same entity in one page collapse to one `ServerChange` with the highest seq.
- **Visibility per entry** (always on the entity's **current** stored state, loaded with what the rules need: list of an
  item, event and attendees of a child, owner of a reminder):
  - visible and not deleted → `ServerChange` with `Entity = SyncPatch.Serialize(entity)`;
  - deleted (tombstone) → returned **only** if the account can see the tombstoned state (the rules applied to the last
    state); otherwise nothing. Reason: a device must not learn type, id or deletion of other people's private objects;
  - not visible → nothing (unless a revocation exists, below);
  - type without rules (`IsKnownSyncType` false, e.g. `purchaseHistory` for now) → nothing.
- **Revocations** — new table `SyncRevocation` (`Seq`, `AccountId`, `EntityType`, `EntityId`), written **by push** in
  the same transaction as the change that caused it, with that change's `Seq`:
  - For every accepted change, push determines the affected **root**: the entity itself for `event`, `todoList`,
    `todoItem`, `reminder`; the event for `eventAttendee` and `eventOverride` changes.
  - Before applying, push evaluates for every **active account with a family role** whether it can see the root; after
    applying, again. Accounts with before = true and after = false get a revocation row for the root. (A family has a
    handful of accounts; this is cheap and avoids special cases.)
  - **Gains:** if any account goes from before = false to after = true for a root (e.g. a list from `ParentsOnly` to
    `Family`, an item moved into a list the account sees), push re-logs the root's existing, non-deleted children
    (items of a list, reminders of an item, overrides, attendees and reminders of an event) with a new `Seq` each
    (`AppendServerChangeAsync`, empty `ChangedFields`), so that the account's next pull delivers them. Without this the
    account would see a list without its items.
  - Deletes are not revocations (they are tombstones).
  - Pull returns the revocation rows of the requesting account with `Seq` in the page range as `IsRevoked` entries.
- **Account-level resync:** new field `Device.ResyncRequired` (bool). `SyncService.RequireResyncForAccountAsync(Guid accountId, CancellationToken)`
  sets it for every device of the account (used later by role changes and deactivation; here only tested). A pull with
  `since > 0` from a flagged device returns `ResyncRequired = true` and nothing else; a pull with `since = 0` clears the
  flag and proceeds normally. The client then drops all local content (keeping its outbox) and pulls from 0.
- **Retention** (hosted service `SyncRetentionService`, once per day; time from `TimeProvider`):
  - hard-delete tombstoned entities whose `DeletedAt` is older than 90 days, their change-log entries and revocations;
  - delete `ProcessedChange` rows older than 30 days;
  - store the highest deleted change-log `Seq` as `MinRetainedSeq` in a singleton row (`SyncRetentionState`, `Id = 1`);
  - pull with `0 < since < MinRetainedSeq` → `ResyncRequired = true`.
- **Waiting and admin-only:** unchanged (approved-device policy from 674503b1; admin-only accounts get 403).
- **Performance:** load entities per page in batches per type (no query per entry); fine for one family.
- **Database:** `EnsureCreated`, no migrations; development databases must be recreated.

## Out of scope
- The client side (b5e9a2ed). Snapshot endpoint (not needed: pull from 0 is the first sync).
- Role changes and deactivation themselves (later packages call `RequireResyncForAccountAsync`).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`Program.cs`: only registering the hosted service; `SyncContracts.cs`: only
  `PullResponse` and `ServerChange`; `FamilyHomeDbContext.cs`: only the new tables, `Device.ResyncRequired` and
  indexes; docs: only the passages in step 5)
- `src/FamilyHome.Server/Sync/*.cs` (new files)
- `tests/FamilyHome.Server.Tests/SyncPullTests.cs`, `SyncRevocationTests.cs`, `SyncRetentionTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (04c66a07 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'TODO Phase 0: pro Eintrag den aktuellen Zustand der Entität laden' src/FamilyHome.Server/Sync/SyncService.cs` → `1`;
      `grep -c 'public sealed record PullResponse(' src/FamilyHome.Shared/Sync/SyncContracts.cs` → `1`;
      `grep -c 'class ProcessedChange' src/FamilyHome.Server/Data/FamilyHomeDbContext.cs` → `1`.

## Steps

### Step 1: Contract and filtered pull
- Do: `Cursor`, `IsRevoked`; the filtered page with tombstone rule and batching.
- Check: `SyncPullTests` pass.

### Step 2: Revocations in push and pull
- Do: `SyncRevocation`, the before/after evaluation in push, revocations in pull.
- Check: `SyncRevocationTests` pass.

### Step 3: Account-level resync
- Do: `Device.ResyncRequired`, `RequireResyncForAccountAsync`, pull behaviour.
- Check: tests pass.

### Step 4: Retention
- Do: `SyncRetentionService`, `SyncRetentionState`, `MinRetainedSeq` check in pull.
- Check: `SyncRetentionTests` (with `FakeTimeProvider`) pass; `scripts/security-gate.sh --quick` → green.

### Step 5: Documentation
- Do: `docs/SPEZIFIKATION.md` Kap. 4.2 (pull: `Cursor`, revocations as `IsRevoked`) and Kap. 4.3 ("Entzug der
  Sichtbarkeit": how revocations are computed per account; resync flag per device; retention job and
  `MinRetainedSeq`); `docs/SICHERHEIT.md` Kap. 2.3 bullet "Sync": tombstones only for objects the account could see.
  English text.
- Check: `grep -c 'IsRevoked' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`SyncPullTests`:
- positive: parent pushes list + 2 items → child pulls from 0 → 3 entities with full state; cursor equals the last seq.
- negative: parent A's `Private` list → parent B's pull contains neither the list nor its items, and B's cursor still
  advances past them; after A deletes it, B gets **no** tombstone; A gets the tombstone.
- negative: `ParentsOnly` list → child sees nothing, not even after it is deleted.
- page of `limit = 2` where both entries are invisible → empty `Changes`, `Cursor` advanced, `HasMore` true.
- same entity changed 3 times → one entry with the highest seq.
- admin-only account → 403 (existing behaviour stays).

`SyncRevocationTests`:
- `Family` list seen by child C → parent makes it `ParentsOnly` → C's next pull contains `IsRevoked` for the list;
  parent's pull does not.
- item moved from a family list to parent A's `Private` list → revocation of the item for everyone except A.
- private event of A with attendee person of child C → attendee removed → C gets a revocation of the event.
- a revocation of account X is never returned to account Y.
- gain: a `ParentsOnly` list with 2 items becomes `Family` → the child's next pull contains the list **and** both items.

`SyncRetentionTests`:
- tombstone older than 90 days → hard-deleted with its change-log entries; `MinRetainedSeq` set; a pull with an older
  cursor → `ResyncRequired`; pull from 0 → works.
- `ProcessedChange` older than 30 days → deleted; younger → kept.
- `RequireResyncForAccountAsync` → next pull `since > 0` → `ResyncRequired`; pull from 0 clears the flag.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 4.2, 4.3 and `docs/SICHERHEIT.md` Kap. 2.3: step 5.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `grep -c 'TODO Phase 0' src/FamilyHome.Server/Sync/SyncService.cs` → `0`.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant (read authorization) and says that development databases must be recreated.

### Owner verification
None before merging. After merging: recreate the development database.

## Stop conditions (in addition to `work/README.md`)
- A see-rule needs data the pull cannot load in a batch per type (ask instead of querying per entry).
- The before/after evaluation in push would need rules that `PermissionRules` does not offer.

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
