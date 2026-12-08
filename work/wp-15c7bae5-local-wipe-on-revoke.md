---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/15c7bae5-local-wipe-on-revoke, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [b5e9a2ed, c8a015c5, 5e6c1507, c8a3d987]
requires: []
touches:
  - src/FamilyHome.Client/Data/LocalDatabase.cs
  - src/FamilyHome.Client/ViewModels/MainViewModel.cs
  - src/FamilyHome.Client/ClientServices.cs
  - docs/SPEZIFIKATION.md
  - docs/SICHERHEIT.md
base: e3c69a4
size: M
security_relevant: true  # deleting local data of a lost device
---

# Local wipe when the device is blocked or revoked

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
When the server says the device is blocked or revoked, the app deletes everything it stored locally (database, its key,
the device key and certificate, planned reminders, background jobs) and returns to the start screen. A lost phone that
comes online again loses the family data (`docs/SPEZIFIKATION.md` Kap. 5.1 "Mitglieder verlassen die Familie",
Phase 1 "lokale Löschung gesperrter Geräte"; `docs/SICHERHEIT.md` Kap. 2.1).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 4.3 ("Lokale Löschung ohne Sync"), 5.1, 5.5 (row "Lokale Löschung ohne Sync").
- `src/FamilyHome.Client/Sync/SyncEngine.cs` (b5e9a2ed: `DeviceRevoked` event), `src/FamilyHome.Client/Data/LocalDatabase.cs`
  (8b943d5b: key `localdb.key`, recreate path), the enrollment state (c8a3d987: `IEnrollmentState`, `ResetAsync`),
  `IDeviceIdentity` (628dba23: key alias, certificate storage), `IBackgroundSync.Cancel` (c8a015c5),
  `IReminderScheduler.ReplaceAllAsync`.

## Background and decisions
- **Trigger:** only `SyncEngine.DeviceRevoked` (raised on the hub message or a `401` with type `device-revoked`). No
  other condition wipes. The policy option "local wipe without sync after n days" is **off** in "Balanced" and therefore
  not implemented in Phase 1 (the spec says Phase 2 together with the policy UI).
- **`LocalWipe`** (`src/FamilyHome.Client/Security/LocalWipe.cs`): `Task WipeAsync(CancellationToken ct)`, idempotent,
  order:
  1. stop the sync engine and the live connection; `IBackgroundSync.Cancel()`;
  2. `IReminderScheduler.ReplaceAllAsync([])` and cancel all shown notifications of the app;
  3. close and delete the database file (plus `-wal`, `-shm`, `-journal`), then remove `localdb.key` from secure storage
     (the key last: if deleting the file fails, the key's removal makes the file unreadable anyway);
  4. delete the device key and certificate (`IDeviceIdentity.DeleteAsync`, add it if 628dba23 has no such method) and
     the enrollment state (`IEnrollmentState.ResetAsync`);
  5. log `local wipe completed` without any content.
  Every step runs even if an earlier one failed; failures are logged and the method throws an aggregate at the end.
- **UI:** `MainViewModel` switches to a raw full-screen `DeviceRemovedView` ("This device was removed from the family.
  Local data has been deleted.") with one button "Start over", which leads to the enrollment start screen. The text is
  the same for blocked and revoked (the device cannot tell which).
- **Unsent changes are lost.** That is intended (a blocked device must not push anything); the spec says so.
- **Wipe while the app is closed:** the background job (c8a015c5) runs the sync, which raises the event; the wipe
  runs there too (it needs no UI). On the next start the app shows the start screen.

## Out of scope
- Time-based wipe without sync (policy, Phase 2); remote wipe of other devices' files (impossible); server-side revoke paths.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`ClientServices.cs`: only the registration and the event wiring;
  `LocalDatabase.cs`: only a `DeleteAsync`; docs: only the passages in step 3)
- `src/FamilyHome.Client/Security/LocalWipe.cs`, `src/FamilyHome.Client/Views/DeviceRemovedView.axaml(.cs)` (new)
- the `IDeviceIdentity` interface and its implementations, only for `DeleteAsync` if missing
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `DeviceRemoved…`)
- `tests/FamilyHome.Client.Tests/LocalWipeTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (b5e9a2ed, c8a015c5, 5e6c1507, c8a3d987 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'DeviceRevoked' src/FamilyHome.Client/Sync/SyncEngine.cs` → at least `1`;
      `grep -c 'void Cancel' src/FamilyHome.Client/Platform/IPlatformServices.cs` → `1`.

## Steps

### Step 1: Wipe
- Do: `LocalWipe`, `LocalDatabase.DeleteAsync`, `IDeviceIdentity.DeleteAsync` if missing, wiring to the event.
- Check: `LocalWipeTests` pass.

### Step 2: Screen
- Do: `DeviceRemovedView`, switch in `MainViewModel`.
- Check: `scripts/security-gate.sh --quick` → green.

### Step 3: Documentation
- Do: `docs/SPEZIFIKATION.md` Kap. 4.3 and 5.1: what is deleted, that unsent changes are lost, that only the explicit
  server signal triggers it; `docs/SICHERHEIT.md` Kap. 2.1. English text.
- Check: `grep -c 'unsent changes are lost' docs/SPEZIFIKATION.md` → at least `1`.

### Step 4: Device test
- Do: with two enrolled devices (possible once the enrollment screens are merged): block device B from device A.
- Check: B shows the removed screen within seconds (foreground) or after the next background sync; the app's data
  directory contains no database file (`adb shell run-as app.familyhome ls files`).

## Tests
`LocalWipeTests` (fakes for platform services, real temporary database):
- after `WipeAsync`: database file gone, `localdb.key` gone, identity and enrollment reset called, reminders replaced
  with an empty list, background sync cancelled.
- a failing step (fake throws) does not stop the later steps; the method throws at the end.
- second call → no error.
- a `401` without `device-revoked` → no wipe (through the engine with a stub handler).

## Documentation to update
- `docs/SPEZIFIKATION.md`, `docs/SICHERHEIT.md`: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and lists the device-test result (or "left to the owner").

### Owner verification
With two phones: block phone B in the device list on phone A. Expected: B shows "This device was removed from the
family"; after "Start over" B is at the start screen and shows no family data.

## Stop conditions (in addition to `work/README.md`)
- Avalonia keeps the database file open so that it cannot be deleted on Android (ask; do not leave the file).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
