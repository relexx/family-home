---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/4924b273-sync-status-indicator, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [b5e9a2ed]
requires: []
touches:
  - src/FamilyHome.Client/Views/MainView.axaml
  - src/FamilyHome.Client/ViewModels/MainViewModel.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: S
security_relevant: false
---

# Sync status in the top bar and rejected changes

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
A symbol in the top bar shows the sync state (synced, n changes pending, offline, error); tapping it starts a sync and
shows details; changes the server rejected are listed so the person knows what did not arrive (`docs/SPEZIFIKATION.md`
Kap. 7 "Überall", Kap. 4.3).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 4.3, 7.
- `SyncEngine.Status`, `StatusChanged` (b5e9a2ed), `RejectedChange` (32f39afd).

## Background and decisions
- `SyncIndicatorViewModel` maps `SyncStatus.Kind` to an icon key and a text ("All changes synced", "3 changes waiting",
  "Offline — changes are kept", "Sync error"); last sync time relative ("2 min ago").
- Tap → `SyncNowAsync` and a flyout with details: status, last sync, rejected changes (entity type and a readable reason
  from a local resx table keyed by the server's machine reason, e.g. `forbidden` → "You may not change this anymore";
  unknown reasons → generic text), "Dismiss" marks them seen.
- The machine reasons come from the push package (04c66a07); collect them from its code and add one resx text each.

## Out of scope
- Background notifications about sync problems.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (docs: only Kap. 7 "Überall")
- `src/FamilyHome.Client/Sync/SyncIndicator*.cs`, `src/FamilyHome.Client/Views/SyncIndicator*` (new)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `SyncStatus…`, `RejectReason_…`)
- `tests/FamilyHome.Client.Tests/SyncIndicatorViewModelTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (b5e9a2ed archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: View model and raw view
- Do: as decided.
- Check: tests pass; `scripts/security-gate.sh --quick` → green.

### Step 2: Specification
- Do: Kap. 7: rejected changes are listed in the sync details with a readable reason. English text.
- Check: `grep -c 'rejected changes' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`SyncIndicatorViewModelTests`: each kind → icon and text; every reason string used by the server push code has a resx
entry (test reads a constant list exported by the push package or duplicates it with a comment).

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 7: step 2.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.

### Owner verification
Phone in flight mode: add an item → indicator "1 change waiting"; flight mode off → "synced". **UI design needed** for the
indicator and the details flyout.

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
