---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/c287d9ed-direct-self-updater, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [60993fe4, eb633273, c8a015c5]
requires: [android-device]
touches:
  - src/FamilyHome.Client.Android/Properties/AndroidManifest.xml
  - src/FamilyHome.Client.Android/FamilyHome.Client.Android.csproj
  - src/FamilyHome.Client.Android/Platform/AndroidAppUpdater.cs
  - docs/SPEZIFIKATION.md
  - docs/SICHERHEIT.md
base: e3c69a4
size: M
security_relevant: true  # installing APKs
---

# Self-updater for the Direct (GitHub) variant

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The Direct variant checks the family server's update manifest, downloads a newer APK, verifies manifest signature and
APK hash, and installs it with a `PackageInstaller` session — silently after the first confirmed update on Android 12+.
The Play variant has none of this and no `REQUEST_INSTALL_PACKAGES` (`docs/SICHERHEIT.md` Kap. 5.1).

## Read first
- `docs/SICHERHEIT.md` Kap. 5.1; `docs/SPEZIFIKATION.md` Kap. 8 "Varianten".
- `src/FamilyHome.Shared/Updates/UpdateManifest.cs` (60993fe4), `IAppUpdater` and the `Distribution` property (eb633273),
  the background worker (c8a015c5).

## Background and decisions
- **Manifest per variant:** `REQUEST_INSTALL_PACKAGES` moves from the main manifest into a Direct-only manifest overlay
  (MSBuild condition on `DISTRIBUTION_DIRECT`; Play builds must not contain it — a CI check with `aapt2 dump permissions`
  or `apkanalyzer` on both builds).
- **Check:** daily in the background worker and at app start (Direct only): `GET /api/v1/app/latest` through the mTLS
  client → `UpdateManifest.Verify` with the embedded key → newer `versionCode` than installed? → download from `url`
  (must be `https://github.com/<repo>/releases/download/…` — host and path prefix checked; the download uses a plain
  `HttpClient` without client certificate, at most 200 MB, to the app's cache directory) → SHA-256 equals `sha256`
  (constant-time compare) → install.
- **Install:** `PackageInstaller.SessionParams(Mode.FullInstall)` with `SetRequireUserAction(USER_ACTION_NOT_REQUIRED)`
  (API 31+; first update still asks the user, Android's rule) and `SetPackageSource(PACKAGE_SOURCE_DOWNLOADED_FILE)`;
  commit with an explicit, immutable `PendingIntent` to a non-exported receiver that handles `STATUS_PENDING_USER_ACTION`
  by starting the confirmation intent. Android verifies the signing certificate matches (same key).
- **UI:** "More → About" shows the version and "Update available" with a button; a forced update (`AppTooOld` from
  eb633273) starts the download at once. The downloaded file is deleted after install or failure.
- **Never** install from any other source; no "check GitHub directly" fallback.

## Out of scope
- Play variant updates (store link from eb633273); the advisory manifest.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (docs: only Kap. 5.1 / Kap. 8 implementation notes)
- `src/FamilyHome.Client.Android/Properties/AndroidManifest.Direct.xml`, `src/FamilyHome.Client.Android/Platform/ApkInstall*.cs`,
  `src/FamilyHome.Client/Updates/*.cs` (new)
- `.github/workflows/ci.yml` (only the permission check job for both variants)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Update…`)
- `tests/FamilyHome.Client.Tests/UpdateCheckerTests.cs` (new)

## Preconditions
- [ ] `requires: android-device`: an Android 14+ device is connected (`adb devices` lists it).
- [ ] Claiming conditions in `work/README.md` are met (60993fe4, eb633273, c8a015c5 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'REQUEST_INSTALL_PACKAGES' src/FamilyHome.Client.Android/Properties/AndroidManifest.xml` → `1`.

## Steps

### Step 1: Update checker (platform-independent)
- Do: `UpdateChecker` (manifest, version compare, URL rule, hash check) with an injectable downloader.
- Check: `UpdateCheckerTests` pass.

### Step 2: Android install and manifest split
- Do: installer, receiver, Direct-only manifest, CI permission check.
- Check: both variants build; the Play APK has no `REQUEST_INSTALL_PACKAGES`; `scripts/security-gate.sh --quick` → green.

### Step 3: Device test
- Do: install Direct build N, serve a manifest for N+1 from the dev server (test key in DEBUG only), update.
- Check: the first update asks, the second does not; a tampered APK (one byte) is rejected before installing.

## Tests
`UpdateCheckerTests`: newer version → download; same → nothing; URL on another host → rejected; hash mismatch → file
deleted, error; expired manifest → nothing; 201 MB → aborted.

## Documentation to update
- `docs/SICHERHEIT.md` Kap. 5.1, `docs/SPEZIFIKATION.md` Kap. 8.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and lists the device test.

### Owner verification
After the next two releases: a phone with the GitHub build updates itself; the second time without a prompt.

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
