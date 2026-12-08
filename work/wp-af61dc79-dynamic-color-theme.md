---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/af61dc79-dynamic-color-theme, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: []
requires: [android-device]
touches:
  - src/FamilyHome.Client/Theme/MaterialTokens.axaml
  - src/FamilyHome.Client/App.axaml.cs
  - src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: S
security_relevant: false
---

# Theme: Android dynamic color and dark mode wiring

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
On Android 12+ the app's Material 3 color tokens come from the system palette (`IThemeSource.GetDynamicColors`), in
light and dark mode, and switch when the system theme changes; the desktop uses the fixed fallback palette
(`docs/SPEZIFIKATION.md` Kap. 7 "Theme"). This is plumbing only; the owner designs the actual look.

## Read first
- `docs/SPEZIFIKATION.md` Kap. 7 "Theme".
- `src/FamilyHome.Client/Theme/MaterialTokens.axaml`, `IThemeSource` in `IPlatformServices.cs`,
  `AndroidPlatformServices.GetDynamicColors`.

## Background and decisions
- `ThemeService` (`src/FamilyHome.Client/Theme/ThemeService.cs`): at start and on `ActualThemeVariantChanged` reads the
  dynamic colors for the current variant and writes them into the application resources under the existing
  `md.sys.color.*` keys; missing keys keep the fallback. Android maps `system_accent1_*`, `system_accent2_*`,
  `system_accent3_*`, `system_neutral1_*`, `system_neutral2_*` tones to the Material 3 roles with the standard tone
  table (primary = accent1 40 light / 80 dark, etc.); put the mapping table in one place with a comment linking the
  Material 3 color roles documentation.
- A setting "Use system colors" (default on) in "More → Settings" (stored locally).

## Out of scope
- Visual design, typography, icons (owner).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (docs: only Kap. 7 "Theme" one sentence)
- `src/FamilyHome.Client/Theme/ThemeService.cs` (new), `MoreViewModel` (only the setting)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Theme…`)
- `tests/FamilyHome.Client.Tests/ThemeServiceTests.cs` (new)

## Preconditions
- [ ] `requires: android-device`: an Android 12+ device is connected (`adb devices` lists it).
- [ ] Claiming conditions in `work/README.md` are met.
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: Service and mapping
- Do: as decided.
- Check: `ThemeServiceTests` (fake theme source) pass; `scripts/security-gate.sh --quick` → green.

### Step 2: Device check
- Do: change the wallpaper and dark mode on the device.
- Check: the app's primary color follows; screenshots in the PR.

## Tests
`ThemeServiceTests`: dynamic colors applied to the resource keys; `null` from the source → fallback kept; variant change
re-applies.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 7.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.

### Owner verification
Phone: change the wallpaper → the app's accent color follows. **UI design needed** (overall theme).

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
