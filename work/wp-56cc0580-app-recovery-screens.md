---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/56cc0580-app-recovery-screens, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [c6e2c588, a29a88cf, b58f64ee]
requires: []
touches:
  - src/FamilyHome.Client/ViewModels/WelcomeViewModel.cs
  - src/FamilyHome.Client/ViewModels/MainViewModel.cs
  - src/FamilyHome.Client/ViewModels/TabViewModels.cs
  - src/FamilyHome.Client/Family/PendingDevicesViewModel.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: L
security_relevant: true  # recovery flows, decisions on recovery requests, reset banner
---

# App: recovery with code, admin reset ceremony, security actions, reset banner

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The app covers the remaining recovery paths of Kap. 5.4: redeeming a recovery code (2b) or an admin's ceremony code (2a)
on a new device, the admin side of the ceremony, deciding and objecting to recovery requests, and the R4 banner after a
reset. The waiting screen shows when a recovery takes effect.

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.4, 7 ("Verwaltung": "ausstehende Sicherheitsaktionen").
- `src/FamilyHome.Shared/Api/RecoveryContracts.cs` (c6e2c588, a29a88cf), the security-actions DTO (0ad3e711: `CanApprove`,
  `CanReject`, `CanObject`, `ExecutableAfter`).
- The sign-in wizard and shared steps (b58f64ee, 3d934f9b), `PendingDevicesViewModel` (5be04f05), the step-up dialog.

## Background and decisions
- **Welcome screen → "I already have an account" → "I have no device and no passkey"** leads to a choice:
  "I have my recovery code" (2b) or "An admin is with me" (2a). Both: server confirmation → code input (normalised) →
  passkey creation → `recovery/complete` → waiting screen with "Takes effect on *date* unless you confirm it on one of
  your devices or an admin objects" (2b) or the comparison code for the admin (2a). After execution: retrieve and show
  the **new recovery code** with the same screen and rules as setup (63eda24d: secure screen, type the last group).
- **Admin side of 2a:** in "Verwaltung" → accounts list (minimal: the `GET /api/v1/invitations/people` data is enough
  to pick a person with an account; full account management is later) → "Reset access" → step-up dialog (local text
  `account.reset`) → shows the **typed** ceremony code large (QR later with edf330b1) → then the pending action appears
  with a code input (as for new devices) → step-up `account.reset.confirm`.
- **Security actions screen:** "Waiting devices" from 5be04f05 becomes "Pending security actions" and lists every kind
  the caller may see, with the kind's text, target, requested by, "takes effect on" and the allowed buttons
  (`CanApprove`, `CanReject`, `CanObject`). Every decision of a recovery-related kind runs the step-up dialog (local text
  per action name).
- **R4 banner:** if `/me` has `LastResetAt` newer than the last banner the device dismissed, show "Your account was
  reset on *date* via *code/admin/console*. Check the audit log if this was not you." (audit log screen is later; the
  text says "ask an admin").
- **One-admin hint** (Kap. 5.1): if the caller is admin and the people list shows only one active admin, a permanent
  hint "Set up a second admin" in "Verwaltung" (no enforcement).

## Out of scope
- Audit log screen, account management (roles, deactivation: c37e2454, 4edddacd), QR codes.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (docs: only Kap. 5.4 app paths and Kap. 7 "Verwaltung")
- `src/FamilyHome.Client/Recovery/*.cs`, `src/FamilyHome.Client/Views/Recovery/*`, `src/FamilyHome.Client/Admin/*.cs`,
  `src/FamilyHome.Client/Views/Admin/*` (new); the views of 5be04f05 for the renamed list
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Recovery…`, `Admin…`, `SecurityAction…`)
- `tests/FamilyHome.Client.Tests/RecoveryWizardTests.cs`, `SecurityActionsViewModelTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (c6e2c588, a29a88cf, b58f64ee archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'CeremonyCode' src/FamilyHome.Shared/Api/RecoveryContracts.cs` → at least `1`.

## Steps

### Step 1: Recovery wizard (2b, 2a new-device side)
- Do: as decided.
- Check: `RecoveryWizardTests` pass.

### Step 2: Admin ceremony side, security actions screen, banners
- Do: as decided.
- Check: `SecurityActionsViewModelTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Specification
- Do: Kap. 5.4: app paths for 2a/2b; Kap. 7 "Verwaltung": pending security actions, reset access, one-admin hint.
  English text.
- Check: `grep -c 'Pending security actions' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
- `RecoveryWizardTests`: 2b happy path to waiting with the date; 2a shows the comparison code; generic error texts;
  new recovery code shown once with the last-group confirmation.
- `SecurityActionsViewModelTests`: buttons follow the DTO flags; every recovery-kind decision calls step-up with the
  right action; R4 banner once per reset; one-admin hint only for admins with a single admin.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 5.4, 7: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and contains screenshots.

### Owner verification
Two phones and the test server: (1) admin resets a test account's access with the typed ceremony code; (2) a recovery
with the code shows "takes effect on …" and the admin can object. **UI design needed** for every recovery screen, the
security actions list, the banners.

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
