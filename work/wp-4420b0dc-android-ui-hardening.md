---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/4420b0dc-android-ui-hardening, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [63eda24d, 3d934f9b, 5be04f05, f68270c8, a2c1f97d]
requires: [android-device]
touches:
  - src/FamilyHome.Client/Platform/IPlatformServices.cs
  - src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs
  - src/FamilyHome.Client.Android/MainActivity.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: M
security_relevant: true  # screenshots, keyboard learning, overlay attacks
---

# Android UI hardening: secure screens, keyboard learning, overlays

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
All points of `docs/SPEZIFIKATION.md` Kap. 8 "Härtung" hold on a device: `FLAG_SECURE` on sensitive screens, no
personalised keyboard learning in sensitive fields, confirmation dialogs ignore touches through overlays, and a test
proves each.

## Read first
- `docs/SPEZIFIKATION.md` Kap. 8 ("Härtung"), 5.1.
- `SetSecureScreen` (63eda24d), the obscured-touch filter (3d934f9b, if added), the views of setup, join, invite,
  approve, recovery, lists and events.

## Background and decisions
- **Secure screens** (one registry `SecureScreens` listing the view types, applied by the navigation when a view becomes
  visible): recovery code, invitation code, private and `ParentsOnly` list and event detail, lock screen. A test asserts
  the list contains these types.
- **Keyboard:** Avalonia text boxes in sensitive views get an attached property `Sensitive.IsSensitive=True`. On Android
  this must reach `EditorInfo.ImeOptions |= ImeFlagNoPersonalizedLearning` and `InputType` without suggestions. Avalonia
  12's `TextInputOptions` (content type, `IsSensitive`, `ShowSuggestions`) is the first choice; check in the Avalonia
  Android source whether `IsSensitive` sets the flag. If not, implement it in the Android head by a custom
  `IAndroidInputMethod` hook or by subclassing the input connection, whichever Avalonia allows without forking.
- **Overlays:** the Avalonia Android view (`AvaloniaView`) gets `FilterTouchesWhenObscured = true` while a confirmation
  dialog (join confirmation, step-up dialog, recovery decisions) is open — simplest: always on for the whole activity
  view (the app has no legitimate overlay use). Decision: **always on**, documented.
- **Overlay check is manual:** the project has no Android instrumentation tests. The PR lists the manual check:
  install a screen-dimmer overlay app, open the step-up dialog, try to tap "Continue" — nothing happens.

## Out of scope
- Notification visibility (done in 2d5cf086); network hardening.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (docs: only Kap. 8 "Härtung")
- `src/FamilyHome.Client/Security/SecureScreens.cs`, `src/FamilyHome.Client/Security/Sensitive.cs` (new); views listed
  above (only the attached property); `src/FamilyHome.Client.Android/Platform/*Input*.cs` (new, if needed)
- `tests/FamilyHome.Client.Tests/SecureScreensTests.cs` (new)

## Preconditions
- [ ] `requires: android-device`: an Android 14+ device is connected (`adb devices` lists it).
- [ ] Claiming conditions in `work/README.md` are met (63eda24d, 3d934f9b, 5be04f05, f68270c8, a2c1f97d archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`; an Android device for step 3.

## Steps

### Step 1: Secure screens and overlay filter
- Do: registry, navigation hook, `FilterTouchesWhenObscured`.
- Check: `SecureScreensTests` pass.

### Step 2: Keyboard flag
- Do: as decided; note in the log which way was needed.
- Check: `dotnet build src/FamilyHome.Client.Android` → 0 warnings; `scripts/security-gate.sh --quick` → green.

### Step 3: Device checks
- Do: screenshot attempt on each secure screen (`adb shell screencap` → black); Gboard: type a made-up word in a private
  list note, then in a normal field — no suggestion of it; overlay app test.
- Check: results in the log.

### Step 4: Specification
- Do: Kap. 8 "Härtung": list of secure screens; overlay filter always on. English text.
- Check: `grep -c 'always on' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`SecureScreensTests`: the registry contains every view type named above; the attached property exists on the note and
title fields of the item detail view in private lists (view model flag).

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 8: step 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and lists the device checks.

### Owner verification
Phone: try a screenshot on the recovery-code and a private-list screen → blocked. 

## Stop conditions (in addition to `work/README.md`)
- The keyboard flag cannot be set without forking Avalonia (ask; record the finding).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
