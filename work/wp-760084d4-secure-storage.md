---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/760084d4-secure-storage, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: []
requires: []
touches:
  - src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs
  - src/FamilyHome.Client/Platform/DesktopPlatformServices.cs
  - src/FamilyHome.Client/Platform/IPlatformServices.cs
  - docs/SICHERHEIT.md
base: e3c69a4
size: S
security_relevant: true  # key storage on the device (Android Keystore)
---

# Secure storage: Android Keystore (AES-GCM) and a development-only desktop store

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
`ISecureStorage` really protects what it stores: on Android every value is encrypted with a non-exportable AES-256 key
in the Android Keystore (AES-GCM); on the desktop development head the values survive a restart (needed for the local
database key, work package 8b943d5b) and exist only in Debug builds. Until now the Android implementation writes plain
text into SharedPreferences and `docs/SICHERHEIT.md` Kap. 4 forbids storing anything confidential there.

## Read first
- `docs/SICHERHEIT.md` Kap. 4 (row "Gerät": what `ISecureStorage` must do).
- `src/FamilyHome.Client/Platform/IPlatformServices.cs`: `ISecureStorage` (`GetAsync`, `SetAsync`, `RemoveAsync`).
- `src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs`: the current SharedPreferences implementation.
- `src/FamilyHome.Client/Platform/DesktopPlatformServices.cs`: the current in-memory implementation.
- `work/wp-628dba23-mtls-client.md` ("Background and decisions"): the same Keystore conventions (alias naming, StrongBox
  with fallback, no user authentication, `#if DEBUG` desktop file store with mode 600). Follow them; do not invent others.

## Background and decisions
- **Who uses it:** first the local database key (8b943d5b). Nothing calls `ISecureStorage` today
  (`grep -rn "SecureStorage\." src --include=*.cs` → only the implementations), so no stored values must be migrated.
- **Android, new class `KeystoreSecureStorage`** in `src/FamilyHome.Client.Android/Platform/KeystoreSecureStorage.cs`:
  - Key: AES-256 in the `AndroidKeyStore` provider, alias `familyhome.securestorage`, purposes encrypt and decrypt, block
    mode GCM, padding none, randomized encryption required (the Keystore picks the IV). Created on first use only if the
    alias does not exist. StrongBox if available (`setIsStrongBoxBacked(true)`); on `StrongBoxUnavailableException`
    create it without StrongBox. Log at Information which one was used (never key material or values).
  - **No user authentication and no "unlocked device" requirement:** the background sync (WorkManager) must open the
    database while the screen is locked. Protection against people who hold the unlocked phone is the app lock, not
    this key.
  - Format of a stored value: Base64 of `IV (12 bytes) || ciphertext with tag`. The **storage key name is the AAD**
    (UTF-8), so a value copied to another name fails to decrypt.
  - Storage: SharedPreferences file `familyhome.securestorage` (private mode). Only ciphertext goes there.
  - `GetAsync` returns `null` when the name does not exist. A value that fails to decrypt (`AEADBadTagException`,
    missing key after a backup restore or a Keystore reset) is **removed** and `null` is returned, with a warning in the
    log naming only the storage key name. Callers then treat it like a missing value (the database package recreates
    its database).
  - Encryption and decryption run off the UI thread (`Task.Run`).
  - Delete the obsolete plain-text file `familyhome.secure` on first use (`DeleteSharedPreferences`), with one log line.
- **Android, `AndroidPlatformServices`:** `SecureStorage` returns one `KeystoreSecureStorage` instance; the
  SharedPreferences code and its TODO are removed; the class no longer implements `ISecureStorage` itself.
- **Desktop, new class `DesktopSecureStorage`** in `src/FamilyHome.Client/Platform/DesktopSecureStorage.cs`, completely
  inside `#if DEBUG` (same rule as `DesktopDeviceIdentity` in 628dba23): a JSON object (name → value) in
  `LocalApplicationData/FamilyHome/secure-storage.json`; on Unix the file is created with mode `600`
  (`File.SetUnixFileMode`). Writes go to a temporary file in the same directory and are then moved over the old one.
  A class comment says: development only, values are stored in plain text, Release builds have no desktop storage.
  In Release, `DesktopPlatformServices.SecureStorage` is an implementation whose methods throw
  `PlatformNotSupportedException`. `DesktopPlatformServices` no longer implements `ISecureStorage` itself.
- **Interface comment:** extend the summary of `ISecureStorage` in `IPlatformServices.cs`: values are encrypted with a
  hardware-backed platform key (Android Keystore, AES-GCM, key name bound as AAD); a value that can no longer be
  decrypted is removed and reads as missing. Signatures stay unchanged.

## Out of scope
- The database key itself and its use (8b943d5b).
- User authentication for keys (app lock, `BIOMETRIC_STRONG`): later packages.
- Device certificate keys (628dba23).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- `src/FamilyHome.Client.Android/Platform/KeystoreSecureStorage.cs` (new)
- `src/FamilyHome.Client/Platform/DesktopSecureStorage.cs` (new)
- `src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs` (only: the secure storage part)
- `src/FamilyHome.Client/Platform/DesktopPlatformServices.cs` (only: the secure storage part)
- `src/FamilyHome.Client/Platform/IPlatformServices.cs` (only: the summary of `ISecureStorage`)
- `docs/SICHERHEIT.md` (only: Kap. 4, row "Gerät")

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (status, `depends_on`, nobody else, `touches`).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'GetSharedPreferences("familyhome.secure"' src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs` → `1`;
      `grep -c 'public interface ISecureStorage' src/FamilyHome.Client/Platform/IPlatformServices.cs` → `1`;
      `grep -c 'bis das umgesetzt ist, darf dort nichts Vertrauliches abgelegt werden' docs/SICHERHEIT.md` → `1`.

## Steps

### Step 1: Android Keystore storage
- Do: `KeystoreSecureStorage` and the change in `AndroidPlatformServices` as decided.
- Check: `dotnet build src/FamilyHome.Client.Android -c Debug -warnaserror` → 0 warnings, 0 errors;
  `grep -c 'familyhome.secure"' src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs` → `0`.

### Step 2: Desktop development storage
- Do: `DesktopSecureStorage` and the change in `DesktopPlatformServices` as decided.
- Check: `dotnet build src/FamilyHome.Client.Desktop -c Debug -warnaserror` and `-c Release -warnaserror` → both 0
  warnings; `grep -c '#if DEBUG' src/FamilyHome.Client/Platform/DesktopSecureStorage.cs` → at least `1`.
- Check (manual, Desktop Debug): start the desktop app once (`dotnet run --project src/FamilyHome.Client.Desktop`) and
  stop it. Nothing writes a value yet, so only check that no exception occurs. Record "started and stopped" in the log.

### Step 3: Documentation
- Do: `docs/SICHERHEIT.md` Kap. 4, row "Gerät": replace the sentence "Der sichere Schlüsselspeicher der App (`ISecureStorage`)
  verschlüsselt mit einem Keystore-Schlüssel (AES-GCM); bis das umgesetzt ist, darf dort nichts Vertrauliches abgelegt
  werden." with an English sentence saying that `ISecureStorage` encrypts every value with a non-exportable AES-256 key
  in the Android Keystore (AES-GCM, StrongBox if available, storage key name as AAD, no user authentication so that the
  background sync works while the device is locked), and that the desktop head stores values in plain text in Debug
  builds only.
- Check: `grep -c 'bis das umgesetzt ist' docs/SICHERHEIT.md` → `0`; `grep -c 'ISecureStorage' docs/SICHERHEIT.md` → at least `1`.

## Tests
No automated tests: there is no Android test project, and the desktop store is development-only code without logic
worth a test (the database package 8b943d5b creates the client test project and tests its own use of the store).
The owner verification on a device is the test, including the negative case (value no longer decryptable).

## Documentation to update
- `docs/SICHERHEIT.md` Kap. 4: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `dotnet build src/FamilyHome.Client.Android -c Release -warnaserror` → 0 warnings.
- [ ] `git grep -n 'GetSharedPreferences' src/FamilyHome.Client.Android` lists only `KeystoreSecureStorage.cs` and
      `AlarmReminderScheduler.cs`.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant (key storage) and lists the owner verification below.

### Owner verification
On a device or emulator with the Debug APK (`dotnet build src/FamilyHome.Client.Android -t:Install`). Nothing writes a
value before 8b943d5b, so this verification is done **together with 8b943d5b's owner verification** if that package is
merged first; otherwise it is "Before merging: not possible" and moves to 8b943d5b. After the app has stored the
database key:
- `adb shell run-as app.familyhome cat shared_prefs/familyhome.securestorage.xml` → only Base64 values, no readable key.
- `adb shell run-as app.familyhome ls shared_prefs` → no `familyhome.secure.xml`.
- `adb logcat -d | grep -i 'securestorage'` → one line saying whether StrongBox or TEE was used, no values.

## Stop conditions (in addition to `work/README.md`)
- The .NET Android bindings do not offer `KeyGenParameterSpec.Builder.SetIsStrongBoxBacked` or GCM in the
  `AndroidKeyStore` provider at the minimum API level of the project.
- Something in the repository already calls `ISecureStorage` and stores a value (then a migration would be needed).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
