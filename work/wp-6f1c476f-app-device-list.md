---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/6f1c476f-app-device-list, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [5e6c1507, 5be04f05]
requires: []
touches:
  - src/FamilyHome.Client/ViewModels/TabViewModels.cs
  - src/FamilyHome.Client/Views/MoreView.axaml
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: S
security_relevant: true  # blocking and unblocking devices from the app
---

# App: device list, block and unblock

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Everyone sees the devices they may see (own; parents also their children's; admins all) and can block one at once (a
lost phone). Admins unblock with step-up; an adult whose device someone else blocked can unblock it from another own
device within 7 days (`docs/SPEZIFIKATION.md` Kap. 5.1 "Geräteverwaltung").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.1 "Geräteverwaltung", 7.
- `src/FamilyHome.Shared/Api/DeviceContracts.cs` (5e6c1507: `DeviceDto`, states), the routes in
  `src/FamilyHome.Server/Api/DeviceManagementEndpoints.cs`, `PermissionRules.CanUnblockDevice`.
- The step-up dialog and text table from 5be04f05 (`StepUpConfirmView`).

## Background and decisions
- "More" → "Devices": list grouped by account (own first), each with name, state, last seen, "this device" marker,
  and who blocked it.
- **Block:** confirmation dialog ("*Device* can no longer access the family data and deletes its local data when it
  next connects"), no step-up. Blocking **this** device is allowed with an extra warning; afterwards the app runs the
  local wipe on the next sync (15c7bae5).
- **Unblock:** only shown if `CanUnblockDevice` allows it; step-up dialog text key `device.unblock`.
- Hub message `DevicesChanged` → reload the list if visible and show a banner "One of your devices was blocked by
  *Name*" once (until dismissed) — the "notification" for adults in Phase 0/1.
- The waiting-devices entry of 5be04f05 stays separate.

## Out of scope
- Renaming devices; account management.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`TabViewModels.cs`: only the "Devices" entry and the banner; docs: only Kap. 7)
- `src/FamilyHome.Client/Family/Device*.cs`, `src/FamilyHome.Client/Views/Family/Device*` (new)
- `src/FamilyHome.Client/Sync/SyncEngine.cs` (only forwarding `DevicesChanged`)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Devices…`)
- `tests/FamilyHome.Client.Tests/DeviceListViewModelTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (5e6c1507, 5be04f05 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'record DeviceDto' src/FamilyHome.Shared/Api/DeviceContracts.cs` → `1`.

## Steps

### Step 1: View model and view
- Do: as decided.
- Check: `DeviceListViewModelTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 2: Specification
- Do: Kap. 7: "Devices" entry; banner as the Phase 0/1 notification. English text.
- Check: `grep -c 'was blocked by' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`DeviceListViewModelTests`: grouping and order; block calls the route without step-up; unblock button visible only when
the rule allows it and calls step-up with `device.unblock`; `DevicesChanged` → reload and banner once.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 7: step 2.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and contains a screenshot.

### Owner verification
Two phones: A blocks B in "Devices"; B shows the removed screen (with 15c7bae5); A (admin) unblocks B with the passkey;
B can join again via "Start over" (a blocked device wiped its key and must enroll again — the spec says so).
**UI design needed** for the device list.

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
