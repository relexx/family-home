---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/63eda24d-app-setup-flow, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [c8a3d987, 14aab0cb, 225cf580, 3e2cd614]
requires: []
touches:
  - src/FamilyHome.Client/ViewModels/WelcomeViewModel.cs
  - src/FamilyHome.Client/ViewModels/MainViewModel.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: L
security_relevant: true  # first account, recovery code display, server trust on first contact
---

# App: set up a new family server

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
On a fresh server, the owner types the server address and the setup code from the console, names the family and
themselves, creates a passkey and the device certificate, writes down the recovery code, and chooses the federal state
and (optionally) the school-holiday subscription. Afterwards the app is enrolled as parent and admin
(`docs/SPEZIFIKATION.md` Kap. 5.1 "Ersteinrichtung"; owner decision: federal state and school-holiday ICS in setup).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.1, 5.4 (recovery code), 8 ("Härtung": `FLAG_SECURE`, confirmation dialogs).
- `src/FamilyHome.Shared/Api/EnrollmentContracts.cs` (14aab0cb: `SetupBeginRequest`, `EnrollmentBeginResponse`,
  `SetupCompleteRequest`, `SetupCompleteResponse`).
- `src/FamilyHome.Client/Enrollment/` (c8a3d987: `IEnrollmentState`, `ServerAddress`), `IDeviceIdentity` (628dba23),
  `IPasskeyAuthenticator` (225cf580).
- `src/FamilyHome.Shared/Holidays/SchoolHolidaySources.cs` and `POST /api/v1/sources` (92ed3b38) — optional, see below.

## Background and decisions
- **Wizard** (`SetupWizardViewModel` in `src/FamilyHome.Client/Enrollment/`, raw views in `src/FamilyHome.Client/Views/Setup/`),
  steps:
  1. **Server:** address field (`ServerAddress.TryParse`), then a confirmation screen with the host shown large (and the
     punycode form if it differs), "Is this your server?" → continue only after confirming. The app calls nothing
     before this confirmation.
  2. **Setup code:** input normalised like the server's `EnrollmentCodes` (upper case, spaces and hyphens dropped,
     `I`/`L` → `1`, `O` → `0`), shown in groups of 4; family name (1–100) and own display name (1–64).
  3. **Passkey and device:** `setup/begin` (public route, plain TLS without client certificate; a dedicated
     `HttpClient` with the default handler, no cookies) → `IDeviceIdentity.EnsureKeyAsync(KeyAttestationChallenge)` →
     `IPasskeyAuthenticator.CreateAsync(CreationOptionsJson)` → `CreateCsrPemAsync` → `setup/complete` with the device
     name (default: the device model from the platform, editable, 1–64) → `StoreCertificateChainAsync`.
     Passkey error kinds map to texts (`NoProvider`: explain password managers and security keys, Kap. 8 "Passkeys";
     `Cancelled`: back to the step). A note before creating: synced passkeys are fine, but whoever controls the password
     manager account controls the passkey (Kap. 5.4).
  4. **Recovery code:** shown once, large, in groups; `FLAG_SECURE` on this screen (new platform method
     `IPlatformServices.SetSecureScreen(bool)`; Android: `Window.AddFlags(WindowManagerFlags.Secure)`, desktop no-op);
     the user must type the **last group** to confirm they wrote it down; hint "do not keep it openly in the household".
     The code exists only in the view model's memory and is cleared when leaving the step; never logged, never stored.
  5. **Family settings:** federal state (16 entries, display names from resx), time zone (default the device's), then
     the school-holiday subscription: checkbox (default on) with the suggested URL from `SchoolHolidaySources` for the
     chosen state and its attribution, editable URL. Saved after enrollment: `FamilySettings` through `LocalStore`, then
     `POST /api/v1/sources` (if 92ed3b38 is not merged, the checkbox is hidden and the PR says so).
  6. **Done:** `/me`, `SetEnrolledAsync`, first sync, main app.
- **Errors:** setup code wrong or expired → one text ("The setup code is invalid or expired. Create a new one on the
  server: …" with the console command from Kap. 5.1); `404` on `setup/*` → "This server is already set up. Ask your
  admin for an invitation."; network/TLS errors → "Server not reachable" with the host. No server error body is shown.
- **Abort and resume:** leaving the wizard before step 3 completes keeps nothing. After step 3 the device is enrolled; if
  the app is killed during step 4, the recovery code is lost — the wizard says so before showing it, and the admin can
  issue a new one later (stage 3 console, 9077508f). This is accepted and documented.
- **Input fields** for codes: no autocorrect, no suggestions, no personalized learning (Avalonia `TextInputOptions`:
  content type and `IsSensitive`; on Android this maps to `IME_FLAG_NO_PERSONALIZED_LEARNING` where Avalonia supports
  it — if not, note it for 4420b0dc).

## Out of scope
- Join (3d934f9b); scanning QR codes (edf330b1); the final design (owner).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`MainViewModel.cs`: only routing to the wizard; docs: only Kap. 5.1 "Ersteinrichtung")
- `src/FamilyHome.Client/Enrollment/Setup*.cs`, `src/FamilyHome.Client/Views/Setup/*` (new)
- `src/FamilyHome.Client/Platform/IPlatformServices.cs`, `DesktopPlatformServices.cs`,
  `src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs` (only `SetSecureScreen`)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Setup…`, `FederalState_…`)
- `tests/FamilyHome.Client.Tests/SetupWizardTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (c8a3d987, 14aab0cb, 225cf580, 3e2cd614 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'record SetupCompleteResponse' src/FamilyHome.Shared/Api/EnrollmentContracts.cs` → `1`;
      `grep -c 'interface IPasskeyAuthenticator' src/FamilyHome.Client/Platform/*.cs` → at least `1`.

## Steps

### Step 1: Wizard logic
- Do: `SetupWizardViewModel` with steps 1–6 against interfaces (HTTP via an injectable handler).
- Check: `SetupWizardTests` pass.

### Step 2: Raw views and secure screen
- Do: views (Fluent standard controls, compiled bindings), `SetSecureScreen`.
- Check: desktop app: wizard reachable from the welcome screen; `scripts/security-gate.sh --quick` → green.

### Step 3: End-to-end on the dev stack
- Do: dev server + dev Caddy (d9c32f8d), desktop app (DEBUG identity); setup code from the console command.
- Check: the wizard completes; the server has one parent-admin account; a second run gets "already set up".

### Step 4: Specification
- Do: Kap. 5.1 "Ersteinrichtung": the six steps, recovery code confirmation by typing the last group, family settings
  and school holidays in setup. English text.
- Check: `grep -c 'last group' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`SetupWizardTests` (stub HTTP handler, fake passkeys and identity):
- no request is sent before the server confirmation.
- happy path → state `Enrolled`, settings saved, source created with the state's suggested URL.
- wrong code → the generic text, still on step 2; `404` → "already set up".
- passkey `Cancelled` → back on step 3, nothing stored; `NoProvider` → the explanation text.
- recovery code: continuing without typing the last group is impossible; after leaving the step the view model no
  longer holds the code (property null).
- the code input normalises `abcd efgh-ijkl` like the server.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 5.1: step 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `git grep -n 'RecoveryCode' src/FamilyHome.Client | grep -i 'log'` → no output.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and contains screenshots of each raw wizard step (desktop).

### Owner verification
After merging, on the test server (or the dev stack): run `docker compose exec server dotnet FamilyHome.Server.dll setup-code`,
install the debug APK, choose "Set up a new family server", follow the wizard. Expected: passkey prompt of your
password manager, recovery code screen cannot be screenshotted, then the empty main app. **UI design needed** for all
wizard steps.

## Stop conditions (in addition to `work/README.md`)
- The public setup routes cannot be reached without a client certificate through the dev Caddy (check 68fe7805 / PR #80).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
