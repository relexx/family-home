---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/b6a48355-app-lock, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [c8a3d987, 2be3b239, c8a015c5]
requires: [android-device]
touches:
  - src/FamilyHome.Client/Platform/IPlatformServices.cs
  - src/FamilyHome.Client/Platform/DesktopPlatformServices.cs
  - src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs
  - src/FamilyHome.Client.Android/FamilyHome.Client.Android.csproj
  - src/FamilyHome.Client/ViewModels/MainViewModel.cs
  - docs/SPEZIFIKATION.md
  - docs/SICHERHEIT.md
base: e3c69a4
size: M
security_relevant: true  # local access control, biometrics
---

# App lock with biometrics; strong biometrics for private content

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
For parents and admins the app locks after 5 minutes in the background (policy "Balanced") and opens with biometrics or
the device credential. Per person, private content can require **strong** biometrics only (not the display PIN)
(`docs/SPEZIFIKATION.md` Kap. 5.1 "App-Sperre", 5.5 rows "App-Sperre", "Private Inhalte nur mit starker Biometrie",
Kap. 8 "App-Sperre").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.1, 5.4 ("Restrisiko"), 5.5, 8.
- `SecurityPolicyValues.Balanced` (2be3b239: `AppLock`, `AppLockAfter`, `StrongBiometricForPrivate`).
- `IAppLifecycle` (c8a015c5), `IEnrollmentState.Me` (c8a3d987).

## Background and decisions
- **Library:** `Xamarin.AndroidX.Biometric` (newest stable on nuget.org on 2026-12-08: `1.1.0.33`, binding of
  androidx.biometric 1.1.0; check for a newer stable one and its licence, MIT/Apache; add to `Directory.Packages.props`,
  Android item group, then `dotnet restore`). It does not depend on Google Play Services. `BiometricPrompt` with
  `BIOMETRIC_STRONG | DEVICE_CREDENTIAL` for the app lock, `BIOMETRIC_STRONG` only for private content.
- **Platform interface** `IAppLockAuthenticator`: `Task<AppLockResult> AuthenticateAsync(AppLockLevel level, string reason, CancellationToken)`
  with `AppLockLevel` `DeviceCredentialOrBiometric`, `StrongBiometricOnly`; results `Success`, `Cancelled`,
  `NotAvailable`, `Failed`. Desktop: always `Success` in DEBUG, `NotAvailable` otherwise.
- **When the lock applies:** from the policy (Phase 0/1: `SecurityPolicyValues.Balanced` from Shared, because the
  policy is not synced): `AppLock = ParentsAndAdmins` → accounts with role `Parent` or `IsAdmin`; children not.
  After `AppLockAfter` (5 min) in the background (`IAppLifecycle.Background` timestamp), the next `Foreground` shows the
  `LockView` (full screen, content hidden; `FLAG_SECURE` while locked so the recent-apps thumbnail shows nothing).
- **Personal setting** "Private content only with strong biometrics" (`AccountPreferences.BiometricOnlyForPrivate` in
  Kap. 6 — store it locally for now in secure storage, the synced preferences come later): opening a `Private` or
  `ParentsOnly` list or event then asks `StrongBiometricOnly` once per foreground session. If the device has no strong
  biometrics, the setting cannot be turned on (explained).
- **No lock bypass:** `NotAvailable` for the app lock (no biometrics and no screen lock on the device) → the app shows
  "Set up a screen lock to use FamilyHome" for accounts that need the lock (parents/admins).
- **Background work** (sync, reminders) is not affected by the lock.

## Out of scope
- Making the policy changeable (Phase 2); shared devices.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`.csproj`: only the package reference; `MainViewModel.cs`: only showing the lock;
  docs: only the passages in step 3)
- `Directory.Packages.props` (only the new package), `src/FamilyHome.Client.Android/packages.lock.json` (restore)
- `src/FamilyHome.Client/Security/AppLock*.cs`, `src/FamilyHome.Client/Views/LockView.axaml(.cs)`,
  `src/FamilyHome.Client.Android/Platform/AndroidAppLockAuthenticator.cs` (new); the list and event detail view models
  (only the strong-biometric gate)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `AppLock…`)
- `tests/FamilyHome.Client.Tests/AppLockServiceTests.cs` (new)

## Preconditions
- [ ] `requires: android-device`: an Android 14+ device is connected (`adb devices` lists it).
- [ ] Claiming conditions in `work/README.md` are met (c8a3d987, 2be3b239, c8a015c5 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: Service and platform
- Do: `AppLockService` (timing, who), `IAppLockAuthenticator`, Android implementation, package.
- Check: `AppLockServiceTests` pass; `dotnet build src/FamilyHome.Client.Android` → 0 warnings.

### Step 2: Lock screen and private gate
- Do: `LockView`, gate in detail view models, setting in "More".
- Check: `scripts/security-gate.sh --quick` → green.

### Step 3: Documentation
- Do: Kap. 5.1 "App-Sperre" and Kap. 8: no lock bypass without screen lock; the private gate once per foreground
  session; `docs/SICHERHEIT.md` Kap. 4 one sentence. English text.
- Check: `grep -c 'foreground session' docs/SPEZIFIKATION.md` → at least `1`.

### Step 4: Device test
- Do: on a device with fingerprint: lock after 5 min (use a DEBUG override of 10 s), unlock with PIN and fingerprint;
  private list with the strong setting: PIN not offered.
- Check: as described; the recent-apps thumbnail is blank while locked.

## Tests
`AppLockServiceTests` (fake time and lifecycle): parent locked after 5 min, not after 4; child never; `NotAvailable` for
a parent → the "set up a screen lock" state; strong gate asked once per foreground session.

## Documentation to update
- `docs/SPEZIFIKATION.md`, `docs/SICHERHEIT.md`: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] Licence of the new package recorded in the PR (no GPL/AGPL).

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and lists the device-test result.

### Owner verification
Phone: leave the app for 5 minutes, come back → lock screen; turn on "Private content only with strong biometrics",
open a private list → only fingerprint/face offered. **UI design needed** for the lock screen.

## Stop conditions (in addition to `work/README.md`)
- The biometric package needs Google Play Services (it must not; ask).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
