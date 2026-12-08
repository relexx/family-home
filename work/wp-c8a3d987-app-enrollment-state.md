---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/c8a3d987-app-enrollment-state, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [628dba23, 861ffbbc, 32f39afd]
requires: []
touches:
  - src/FamilyHome.Client/ViewModels/MainViewModel.cs
  - src/FamilyHome.Client/Views/MainView.axaml
  - src/FamilyHome.Client/App.axaml.cs
  - src/FamilyHome.Client/Sync/SyncEngine.cs
  - src/FamilyHome.Server/Api/DeviceEndpoints.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: M
security_relevant: true  # which server the app talks to; account identity on the device
---

# App enrollment state, "who am I", start screen routing

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The app knows whether it is connected to a server, which one, whether the device still waits for approval, and which
account it belongs to. Depending on that it shows the start screen, the waiting screen or the main app. The setup
(63eda24d) and join (3d934f9b) screens build on this (`docs/SPEZIFIKATION.md` Kap. 5.1 "Einladung" last bullet,
"Anmeldung"; Kap. 7).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.1, 7, 9.
- `src/FamilyHome.Client/ViewModels/MainViewModel.cs`, `src/FamilyHome.Client/Views/MainView.axaml`,
  `src/FamilyHome.Client/App.axaml.cs`.
- `src/FamilyHome.Client/Sync/SyncEngine.cs` (`ConnectAsync(Uri)` after b5e9a2ed, if merged).
- `src/FamilyHome.Client/Data/ICurrentAccount.cs` (32f39afd), `IDeviceIdentity` (628dba23).
- `src/FamilyHome.Shared/Api/EnrollmentContracts.cs` (14aab0cb, 861ffbbc: `EnrollmentStatusResponse`).

## Background and decisions
- **Server endpoint `GET /api/v1/me`** (default policy, approved devices): `MeResponse(Guid AccountId, Guid DeviceId,
  string DisplayName, Role Role, bool IsAdmin, Guid? PersonId, string FamilyName)` from the authenticated claims plus
  one query. Record in `src/FamilyHome.Shared/Api/AccountContracts.cs` (new). Tests: positive for an approved device,
  `403` for a waiting one, `401` without a certificate.
- **`IEnrollmentState`** (`src/FamilyHome.Client/Enrollment/EnrollmentState.cs`), singleton, persisted as one JSON value
  in `ISecureStorage` under `enrollment.state` (not in the local database, which can be recreated):
  `EnrollmentPhase Phase` (`NotEnrolled`, `Waiting`, `Enrolled`), `Uri? ServerUrl`, `string? ServerDisplayName` (host
  name shown to the user), `string? ComparisonCode` (only while `Waiting`), `MeResponse? Me` (only while `Enrolled`),
  `event Changed`, `Task SetWaitingAsync(Uri, string comparisonCode)`, `Task SetEnrolledAsync(MeResponse)`,
  `Task UpdateMeAsync(MeResponse)`, `Task ResetAsync()`.
- **Server URL rules** (`ServerAddress.TryParse(string input, out Uri? url, out string? error)` in
  `src/FamilyHome.Client/Enrollment/ServerAddress.cs`, pure): accepts `host`, `host:port`, `https://host[:port]`;
  adds `https://`; rejects any other scheme, user info, query, fragment, a path other than `/`, IP literals other than
  loopback in DEBUG builds, more than 253 characters; lower-cases the host; IDN hosts are converted to punycode and the
  punycode form is shown next to the Unicode form (look-alike protection). `http://` is accepted **only** for
  `localhost`/`127.0.0.1` and only in DEBUG builds.
- **One server per app:** once `Phase != NotEnrolled`, nothing in the app can change `ServerUrl` except `ResetAsync`
  (wipe or "start over"). Deep links never set it (Kap. 5.1).
- **`ICurrentAccount`** implementation reads `Me` from the state (replaces the default from 32f39afd).
- **Routing** (`MainViewModel.CurrentPage`):
  - `NotEnrolled` → `WelcomeView` (raw): app name, two buttons "Set up a new family server" (→ 63eda24d) and "Join
    my family" (→ 3d934f9b); until those packages exist, the buttons are disabled.
  - `Waiting` → `WaitingForApprovalView` (raw): the comparison code very large, the explanation "Ask an admin (for a
    child: a parent) to type this code on their device", the server name; polls `GET /api/v1/enrollment/status` every
    5 s while visible (and on the hub signal later); `Approved` → renew the certificate (`CertificateRenewal`, it now has
    the full lifetime), call `/me`, `SetEnrolledAsync`, first sync. A `401` with type `device-unknown` → "The request was
    rejected or has expired" with a button "Start over" (`ResetAsync`, delete the device key).
  - `Enrolled` → today's tab view. Admin-only accounts (`Role == None`) see only "More" (Kap. 7); the tabs are hidden
    by the view model, not just disabled.
- **Sync engine:** gets its server URL from the state; `ConnectAsync(Uri)` stays for the desktop development path only
  under `#if DEBUG`. After each successful sync, `/me` refreshes `Me` (role or admin changes).

## Out of scope
- The setup and join flows themselves (63eda24d, 3d934f9b); approvals by admins (5be04f05); wipe (15c7bae5).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`DeviceEndpoints.cs`: only `/me`; `SyncEngine.cs`: only the server URL source and
  the `/me` refresh; `App.axaml.cs`: only registrations; `docs/SPEZIFIKATION.md`: only Kap. 5.1 last "Einladung" bullet,
  Kap. 7 and Kap. 9 `/me`)
- `src/FamilyHome.Shared/Api/AccountContracts.cs`, `src/FamilyHome.Client/Enrollment/*.cs`,
  `src/FamilyHome.Client/Views/WelcomeView.axaml(.cs)`, `WaitingForApprovalView.axaml(.cs)`,
  `src/FamilyHome.Client/ViewModels/WelcomeViewModel.cs`, `WaitingForApprovalViewModel.cs` (new)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Welcome…`, `Waiting…`)
- `tests/FamilyHome.Client.Tests/ServerAddressTests.cs`, `EnrollmentStateTests.cs`,
  `tests/FamilyHome.Server.Tests/MeEndpointTests.cs` (new); `EndpointSecurityTests.cs` (inventory entry only)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (628dba23, 861ffbbc, 32f39afd archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'EnrollmentStatusResponse' src/FamilyHome.Shared/Api/EnrollmentContracts.cs` → at least `1`;
      `grep -c 'interface IDeviceIdentity' src/FamilyHome.Client/Platform/IPlatformServices.cs` → `1`.

## Steps

### Step 1: `/me`
- Do: endpoint and contract.
- Check: `MeEndpointTests` pass.

### Step 2: State and address
- Do: `IEnrollmentState`, `ServerAddress`, `ICurrentAccount` implementation.
- Check: `ServerAddressTests`, `EnrollmentStateTests` pass.

### Step 3: Routing and screens
- Do: `WelcomeView`, `WaitingForApprovalView`, routing in `MainViewModel`, sync engine source of the URL.
- Check: the desktop app without state shows the welcome screen; `scripts/security-gate.sh --quick` → green.

### Step 4: Specification
- Do: Kap. 5.1: server address rules (punycode shown, no other scheme, no change after enrollment). Kap. 7: welcome
  and waiting screens; admin-only accounts see only "More". Kap. 9: `GET /api/v1/me`. English text.
- Check: `grep -c '/api/v1/me' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
- `ServerAddressTests`: `familyho.me` → `https://familyho.me/`; `https://familyho.me:8443` ok; `http://familyho.me` →
  error; `http://localhost:5080` ok only in DEBUG; `ftp://x`, `https://user@x`, `https://x/path`, `https://x?q`,
  `https://x#f`, 300 characters → error; `https://bücher.example` → punycode host plus Unicode display.
- `EnrollmentStateTests` (in-memory secure storage): round trip of each phase; `ResetAsync` clears everything; a
  corrupted stored value → `NotEnrolled` and a logged warning without the value.
- `MeEndpointTests`: as described above.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 5.1, 7, 9: step 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and contains screenshots of the raw welcome and waiting screens (desktop).

### Owner verification
Desktop app after merging: first start shows the welcome screen with two buttons. **UI design needed** (welcome and
waiting screens are raw).

## Stop conditions (in addition to `work/README.md`)
- `ISecureStorage` on Android (760084d4) is not merged; then use it anyway through the interface, but say in the PR that
  the Android values are not yet encrypted. Stop only if the interface itself is missing.

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
