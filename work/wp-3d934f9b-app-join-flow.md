---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/3d934f9b-app-join-flow, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [c8a3d987, 225cf580, fd8c42ce]
requires: []
touches:
  - src/FamilyHome.Client/ViewModels/WelcomeViewModel.cs
  - src/FamilyHome.Client/ViewModels/MainViewModel.cs
  - src/FamilyHome.Client.Android/MainActivity.cs
  - src/FamilyHome.Client.Android/Properties/AndroidManifest.xml
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: M
security_relevant: true  # redeeming invitations, server trust, deep links
---

# App: join the family with a typed invitation code

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
A new family member types the server address and the invitation code (`XXXX-XXXX-XXXX`), confirms the server, sees the
name and role the inviter chose, creates a passkey (unless it is a child without one), and then waits with the
comparison code on screen until an admin or parent approves (`docs/SPEZIFIKATION.md` Kap. 5.1 "Einladung", "Anmeldung").
Scanning the QR code comes later (spike edf330b1); the typed code works for everyone.

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.1 ("Einladung", last bullet about `familyhome://join`), 8 ("Deep-Links", "Härtung").
- `src/FamilyHome.Shared/Api/EnrollmentContracts.cs` (861ffbbc: `JoinBeginRequest`, `JoinCompleteRequest`,
  `JoinCompleteResponse`; fd8c42ce: status).
- `src/FamilyHome.Client/Enrollment/` (c8a3d987), the setup wizard (63eda24d) if merged — reuse its server step and
  passkey step; if not merged, build them here as shared components (`ServerConfirmStep`, `PasskeyStep`) and the setup
  package reuses them.

## Background and decisions
- **Steps** (`JoinWizardViewModel`, raw views in `src/FamilyHome.Client/Views/Join/`):
  1. **Server:** as in setup: address, then the confirmation screen with the host large. Nothing is sent before.
  2. **Code:** input normalised like the server (`EnrollmentCodes`), accepted only in the typed form (lookup id + 8
     characters); a pasted QR payload is rejected with "Scan QR codes in the app (coming soon) or type the short code".
  3. **Who you are:** `join/begin` → show `DisplayName`, role and admin flag from `EnrollmentBeginResponse` ("You are
     joining *Family Name* as *Mama* (parent, admin)"). The user confirms; if it is wrong, "This is not me" cancels
     (nothing redeemed yet: `join/begin` does not use up the invitation).
  4. **Passkey and device:** like setup (attestation challenge, passkey only if `CreationOptionsJson` is not null, CSR,
     `join/complete`, store the chain). The response's comparison code → `IEnrollmentState.SetWaitingAsync`.
  5. The waiting screen from c8a3d987 takes over.
- **Errors:** `400 invalid-code` → "The code is wrong or no longer valid. After 5 wrong attempts the invitation is
  locked." (no counter shown: the server does not reveal it); `404` → "There is no open invitation on this server";
  network → "Server not reachable".
- **Deep link `familyhome://join`:** intent filter in the manifest (`android:autoVerify` not applicable for custom
  schemes). It only opens the app on the welcome screen with the hint "Open *Join my family* and type the code"; **all**
  parameters are ignored and not logged (Kap. 5.1). If the app is already enrolled, the link does nothing.
- **Confirmation dialogs** (server confirmation, step 3) use `filterTouchesWhenObscured` on Android (new
  `IPlatformServices.SetObscuredTouchFilter(bool)` or a view attribute — pick what Avalonia allows; if neither works,
  note it for 4420b0dc and continue).

## Out of scope
- QR scanning (edf330b1); stage 0 sign-in with an existing passkey on a new device (dc8b5fd5); approving (5be04f05).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`MainActivity.cs` and manifest: only the `join` intent filter and its handling;
  docs: only Kap. 5.1 "Einladung" and Kap. 8 "Deep-Links")
- `src/FamilyHome.Client/Enrollment/Join*.cs`, `src/FamilyHome.Client/Enrollment/*Step*.cs`,
  `src/FamilyHome.Client/Views/Join/*` (new)
- `src/FamilyHome.Client/Platform/IPlatformServices.cs`, `DesktopPlatformServices.cs`,
  `src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs` (only the touch filter, if used)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Join…`)
- `tests/FamilyHome.Client.Tests/JoinWizardTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (c8a3d987, 225cf580, fd8c42ce archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'record JoinCompleteResponse' src/FamilyHome.Shared/Api/EnrollmentContracts.cs` → `1`.

## Steps

### Step 1: Wizard logic
- Do: `JoinWizardViewModel` (sharing steps with setup as described).
- Check: `JoinWizardTests` pass.

### Step 2: Views and deep link
- Do: raw views; intent filter; link handling.
- Check: `adb shell am start -a android.intent.action.VIEW -d 'familyhome://join?code=AAAA-BBBB-CCCC'` opens the welcome
  screen with the hint and no code anywhere (`adb logcat | grep -c AAAA` → `0`); `scripts/security-gate.sh --quick` → green.

### Step 3: End-to-end on the dev stack
- Do: create an invitation on the dev server (test helper or `curl` with the admin's step-up, as the server tests do;
  or with 5be04f05 if merged), join with the desktop app.
- Check: the desktop app shows the comparison code; the server lists the pending action.

### Step 4: Specification
- Do: Kap. 5.1 "Einladung": step 3 (who you are) before the invitation is used up; pasted QR payloads are rejected.
  English text.
- Check: `grep -c 'This is not me' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`JoinWizardTests`: no request before confirmation; happy path for a parent (passkey created) and for a child without
passkey (no passkey call); "This is not me" → no `join/complete`; `invalid-code` text; `404` text; QR payload rejected
without a request.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 5.1, 8: step 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and contains screenshots of the raw join steps.

### Owner verification
With the test server: create an invitation as admin (5be04f05, or ask for the `curl` script in the PR), install the debug
APK on a second phone, "Join my family", type the code. Expected: your chosen name is shown, passkey prompt, then the
six-digit code. **UI design needed** for the join steps.

## Stop conditions (in addition to `work/README.md`)
- `join/begin` uses up the invitation (contradicts step 3; ask).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
