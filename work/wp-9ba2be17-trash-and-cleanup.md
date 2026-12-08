---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/9ba2be17-trash-and-cleanup, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [acbb0333, 24cda07e]
requires: []
touches:
  - src/FamilyHome.Shared/Model/Todos.cs
  - src/FamilyHome.Shared/Sync/SyncEntityRegistry.cs
  - src/FamilyHome.Shared/Security/PermissionRules.cs
  - src/FamilyHome.Server/Sync/SyncService.cs
  - src/FamilyHome.Server/Program.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: M
security_relevant: false
---

# Lists: trash (30 days) and automatic cleanup of done items on the server

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Deleting a list moves it to the trash for 30 days; whoever was allowed to delete it can restore it; after 30 days the
server deletes it for good. A server job deletes done items after the list's `PurgeDoneAfterDays`
(`docs/SPEZIFIKATION.md` Kap. 2.2 "Papierkorb", "Automatisches Aufräumen").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 2.2, 4.3 (tombstones).
- `src/FamilyHome.Server/Sync/SyncService.cs` (push delete cascade 04c66a07, server change path, retention 24cda07e).
- `src/FamilyHome.Client/Lists/` (acbb0333).

## Background and decisions
- **Trash = a field, not a tombstone:** `TodoList.TrashedAt` (`DateTimeOffset?`, registry `ServerManaged`) plus a
  client-settable request field: the client "deletes" by patching `trashed: true` (new `Patchable` bool `IsTrashed`;
  the server sets `TrashedAt = now` when it becomes true and clears it when false). Reason: a tombstone cannot be undone
  through the sync; a field change can, and it syncs like any other change. Items stay untouched while the list is in
  the trash.
- **Rules:** trashing and restoring need `CanManageList` (the delete right). A real `Delete` of a list from a client is
  still allowed (used by "Empty trash now").
- **Client:** lists with `IsTrashed` are hidden everywhere except the "Trash" screen (from the overview menu): name,
  trashed date, "Restore", "Delete now" (confirmation). Search (61bacd9b) and reminders (0547cf32) ignore trashed lists
  and their items (the planner check is added here).
- **Server jobs** (hosted service `ListMaintenanceService`, hourly, `TimeProvider`):
  - lists with `TrashedAt` older than 30 days → delete with cascade through the server change path (tombstones);
  - per list with `PurgeDoneAfterDays > 0` (not templates, not trashed): items with `IsDone` and `DoneAt` older than
    that → delete (tombstones). The purchase history is not touched (Kap. 2.2).
  - both write through `SyncService` so devices get the changes; audit not needed (content housekeeping).

## Out of scope
- Trash for single items or events (not in the spec).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`Program.cs`: only the hosted service; `SyncService.cs`: only `TrashedAt` handling;
  docs: only Kap. 2.2 and Kap. 6 `TodoList`)
- `src/FamilyHome.Server/Sync/ListMaintenanceService.cs` (new)
- `src/FamilyHome.Client/Lists/Trash*.cs`, `src/FamilyHome.Client/Views/Lists/Trash*` (new), the overview view model
  (only filtering and the menu entry), `src/FamilyHome.Client/Reminders/ReminderPlanner.cs` (only the trashed filter)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Trash…`)
- `tests/FamilyHome.Server.Tests/ListMaintenanceTests.cs`, `tests/FamilyHome.Client.Tests/TrashViewModelTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (acbb0333, 24cda07e archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'PurgeDoneAfterDays' src/FamilyHome.Shared/Model/Todos.cs` → `1`.

## Steps

### Step 1: Model and server
- Do: fields, registry, push handling of `isTrashed`, `ListMaintenanceService`.
- Check: `ListMaintenanceTests` pass.

### Step 2: Client
- Do: trash screen, filters.
- Check: `TrashViewModelTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Specification
- Do: Kap. 2.2 "Papierkorb": implemented as a field; Kap. 6 `TodoList`: `IsTrashed`, `TrashedAt`. English text.
- Check: `grep -c 'TrashedAt' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
- `ListMaintenanceTests` (fake time): trashed 31 days ago → deleted with items, tombstones in the change log; 29 days →
  kept; done item older than 7 days in a list with 7 → deleted, younger → kept; list with 0 → kept; template → kept;
  a child trashing a parents' list → rejected; restore by the creator → `TrashedAt` null.
- `TrashViewModelTests`: trashed list hidden in the overview, shown in the trash; restore; delete now with confirmation.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 2.2, 6: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR says that development databases must be recreated.

### Owner verification
Phone: delete a list → it is in "Trash" on both devices → restore it. **UI design needed** for the trash screen.

## Stop conditions (in addition to `work/README.md`)
- None beyond `work/README.md`.

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
