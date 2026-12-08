---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/b58f64ee-app-signin-existing-account, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [dc8b5fd5, 3d934f9b, 5be04f05]
requires: []
touches:
  - src/FamilyHome.Client/ViewModels/WelcomeViewModel.cs
  - src/FamilyHome.Client/ViewModels/MainViewModel.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: M
security_relevant: true  # sign-in of a further device, expired certificate handling
---

# App: sign in on a new device with an existing passkey; expired certificate

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
On a new phone, a family member chooses "I already have an account", confirms the server, signs in with their passkey
and waits with the comparison code until one of their own devices (or an admin) confirms. The same path rescues a device
whose certificate expired because it was offline for more than a week (`docs/SPEZIFIKATION.md` Kap. 5.4 stage 0).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.4.
- `src/FamilyHome.Shared/Api/EnrollmentContracts.cs` (dc8b5fd5: `LoginBeginResponse`, `LoginCompleteRequest`,
  `LoginCompleteResponse`).
- `src/FamilyHome.Client/Enrollment/` (join wizard and its shared steps, 3d934f9b), `PendingDevicesViewModel` (5be04f05).
- `IDeviceIdentity.CertificateNotAfter` (628dba23).

## Background and decisions
- **Welcome screen:** a third choice "I already have an account". Steps: server confirmation (shared step) →
  `login/begin` → `IPasskeyAuthenticator.GetAsync` → new device key with the attestation challenge → CSR →
  `login/complete` → waiting screen (c8a3d987) with the text "Confirm on one of your other devices (More → Waiting
  devices). If you have none, ask an admin."
- **Approving on the own other device:** `PendingDevicesViewModel` already lists what the caller may decide; it shows
  "your new device" for `SignInOfExistingAccount` actions of the own account. Nothing else changes there except the
  text.
- **Expired certificate:** at start and before each sync, if `CertificateNotAfter < now` (renewal is impossible with an
  expired certificate), the app shows a full-screen "This device has been offline too long. Sign in again with your
  passkey." → the same flow with the stored server (the server step is skipped), a **new** device key (the old one is
  deleted), and the local data kept (it is the same account; the first sync after approval is a resync from 0 because
  the server sees a new device: the outbox is kept and pushed). Children without passkey get "Ask a parent to invite
  this device again" instead. The old device record on the server stays until an admin removes it (a later cleanup
  package removes devices unseen for 90 days; listed in the notes).
- `401 device-unknown` while waiting → "The request was rejected or has expired" (c8a3d987 behaviour).

## Out of scope
- Stage 1–3 screens; cleanup of stale device records.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`MainViewModel.cs`: only the expired-certificate switch; docs: only Kap. 5.4 stage 0)
- `src/FamilyHome.Client/Enrollment/SignIn*.cs`, `src/FamilyHome.Client/Views/SignIn/*` (new)
- `src/FamilyHome.Client/Family/PendingDevicesViewModel.cs` (only the text for own sign-ins)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `SignIn…`)
- `tests/FamilyHome.Client.Tests/SignInWizardTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (dc8b5fd5, 3d934f9b, 5be04f05 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'record LoginCompleteResponse' src/FamilyHome.Shared/Api/EnrollmentContracts.cs` → `1`.

## Steps

### Step 1: Wizard and expired-certificate path
- Do: as decided.
- Check: `SignInWizardTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 2: End-to-end on the dev stack
- Do: desktop profile A set up (63eda24d); profile B signs in with the same software passkey (DEBUG authenticator, if
  the desktop has one; otherwise note it and test on devices).
- Check: A approves; B enters the main app.

### Step 3: Specification
- Do: Kap. 5.4 stage 0: the app path and the expired-certificate case (offline longer than the certificate lifetime →
  sign in again; children → new invitation). English text.
- Check: `grep -c 'offline too long\|offline for longer' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`SignInWizardTests`: no request before confirmation; happy path → waiting state; passkey `NoCredential` → text "No
passkey for this server found on this device"; expired certificate → the rescue screen, server step skipped, old key
deleted, outbox kept; child without passkey → the invitation text.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 5.4: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and contains screenshots.

### Owner verification
Second phone with the same password manager: "I already have an account" → passkey → code; first phone → More →
Waiting devices → type the code. **UI design needed** for the sign-in steps and the "offline too long" screen.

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
