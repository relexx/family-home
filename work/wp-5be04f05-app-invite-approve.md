---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/5be04f05-app-invite-approve, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [c8a3d987, fd8c42ce, 225cf580, b5e9a2ed]
requires: []
touches:
  - src/FamilyHome.Client/ViewModels/TabViewModels.cs
  - src/FamilyHome.Client/Views/MoreView.axaml
  - src/FamilyHome.Client/Sync/SyncEngine.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: L
security_relevant: true  # admin actions with step-up, approval by typed comparison code
---

# App: invite members and approve waiting devices

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Admins (and parents, for a further device of a child without passkey) create invitations in the app and see the typed
code to pass on. Admins (and parents, for children) see waiting devices and approve one by typing its comparison code
with a passkey step-up, or reject it (`docs/SPEZIFIKATION.md` Kap. 5.1 "Einladung", Kap. 7 "Mehr" → "Familie & Geräte",
"Verwaltung").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.1, 7, 8 ("Härtung": step-up dialog with a local action text, `FLAG_SECURE` on the
  invitation screen), 9 (invitations and security-actions routes).
- `src/FamilyHome.Shared/Api/EnrollmentContracts.cs` (861ffbbc, fd8c42ce), `src/FamilyHome.Client/Api/StepUpClient.cs`
  (225cf580), `PermissionRules.CanCreateInvitation`, `CanApproveNewDevice`.
- `src/FamilyHome.Client/Enrollment/EnrollmentState.cs` (c8a3d987: `Me`), `SyncEngine` (b5e9a2ed: hub connection).

## Background and decisions
- **Navigation:** "More" gets the entries "Invite" (admins; parents only see the child-device variant) and "Waiting
  devices" with a badge count (everyone allowed by `CanApproveNewDevice` for at least one action). The rules from
  `PermissionRules` decide what is visible; the server enforces.
- **Step-up dialog** (`StepUpConfirmView`, raw): before every step-up the app shows its own dialog with the action text
  from a **local** resx table keyed by the action name (`invitation.create`, `invitation.revoke`, `device.approve`; the
  server never supplies the text, Kap. 8) and the target ("Approve the device *Pixel 9* for *Max*"). Only after "Continue"
  does `StepUpClient` start the passkey assertion.
- **Invite** (`InviteViewModel`):
  - Kinds: new family member (role parent or child, admin flag for parents, existing person without account or a new
    name), admin-only account (display name), further device for a child without passkey (choose the child).
    `PasskeyRequired` toggle only for children (default on), with the explanation from Kap. 2.2 ("Private" protects only
    against siblings without a passkey).
  - Uses `GET /api/v1/invitations/people` for the person list.
  - Result screen: the **typed code** large in groups, validity (48 h), the server address to tell the new member, a
    "Share" button that shares only the text (`IAppLauncher`/platform share; code and address, no link); `FLAG_SECURE`
    on (`SetSecureScreen` from 63eda24d; add it here if 63eda24d is not merged). The QR code follows with edf330b1
    (no QR library in this package).
  - Open invitations list with "Revoke" (step-up).
- **Approve** (`PendingDevicesViewModel`): `GET /api/v1/security-actions`, list of `NewDevice` entries (name, role,
  device name, requested, expires). Approve: input for the six-digit code (digits only, numeric keyboard), then step-up
  dialog, then `POST …/approve`. A `400` shows "Wrong code" and the remaining attempts are **not** shown; on the third
  failure the server rejects and the list refreshes. Reject: a simple confirmation, no step-up.
- **Live refresh:** the sync engine's hub connection forwards `SecurityActionsChanged` as an event
  (`SyncEngine.SecurityActionsChanged`); the view model reloads when visible; the badge count reloads after each sync.

## Out of scope
- QR display and scanning (edf330b1); device list and blocking (6f1c476f); account management (roles, deactivation).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`TabViewModels.cs`: only `MoreViewModel` entries and badge; `SyncEngine.cs`: only
  forwarding the hub message; docs: only Kap. 7 "Mehr")
- `src/FamilyHome.Client/Family/*.cs`, `src/FamilyHome.Client/Views/Family/*`, `src/FamilyHome.Client/Views/StepUpConfirmView.axaml(.cs)` (new)
- `src/FamilyHome.Client/Platform/*` and the Android platform services, only for `SetSecureScreen` if missing and a
  text share method
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Invite…`, `Approve…`, `StepUp…`)
- `tests/FamilyHome.Client.Tests/InviteViewModelTests.cs`, `PendingDevicesViewModelTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (c8a3d987, fd8c42ce, 225cf580, b5e9a2ed archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'SecurityActionsChanged' src/FamilyHome.Shared/Sync/SyncContracts.cs` → `1`;
      `grep -c 'SendWithStepUpAsync' src/FamilyHome.Client/Api/StepUpClient.cs` → at least `1`.

## Steps

### Step 1: View models
- Do: `InviteViewModel`, `PendingDevicesViewModel`, step-up text table, hub event forwarding.
- Check: the two test classes pass.

### Step 2: Raw views
- Do: views and "More" entries with badge.
- Check: `scripts/security-gate.sh --quick` → green.

### Step 3: End-to-end on the dev stack
- Do: desktop app as admin (after 63eda24d) invites; a second desktop profile (another `LocalApplicationData` folder
  via environment variable, DEBUG only) joins (3d934f9b); the first approves.
- Check: the second app switches from waiting to the main app. If 63eda24d/3d934f9b are not merged, note it.

### Step 4: Specification
- Do: Kap. 7 "Mehr": entries "Invite" and "Waiting devices" with who sees them; step-up dialog text is local. English text.
- Check: `grep -c 'Waiting devices' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
- `InviteViewModelTests`: a parent sees only the child-device kind; an admin all; a child no entry; invitation created
  with step-up (fake `StepUpClient`), the code shown once and cleared when leaving; revoke calls step-up with resource =
  id.
- `PendingDevicesViewModelTests`: code input accepts exactly 6 digits; wrong code → message, list unchanged; third
  wrong (server rejects) → item gone after reload; reject without step-up; the step-up dialog text comes from the local
  table for `device.approve` (a server-sent text is never used).

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 7: step 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and contains screenshots of the raw screens.

### Owner verification
With two phones on the test server: phone A (admin) → More → Invite → child; phone B joins with the code; A → More →
Waiting devices → type B's code → passkey → B opens the app. **UI design needed** for invite, code display, waiting
devices and the step-up dialog.

## Stop conditions (in addition to `work/README.md`)
- The server's security-actions list does not contain the target's display name and role (ask; do not query accounts
  separately).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
