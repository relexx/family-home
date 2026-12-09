---
status: in-progress
assignee: agent
depends_on: []
scope:
  - src/FamilyHome.Client/
  - src/FamilyHome.Client.Desktop/
  - tests/
size: S
security_relevant: false
---

# Clean-up: template leftovers, honest stubs, client feature folders

**Worker:** read `CLAUDE.md`, `docs/GUIDELINES.md` and `work/README.md` first.

## Goal
The client follows docs/GUIDELINES.md before the walking skeleton is built on it: no template leftovers, no stub that
reports success, and the four tabs live in feature folders with one type per file.

## Context and decisions
- `Views/MainWindow.axaml` uses `Assets/avalonia-logo.ico` (175 KB, from the project template) as window icon; the
  app icon is `Assets/Icon.png`. Use the PNG and delete the ICO.
- `Sync/SyncEngine.cs` `SyncNowAsync` returns `true` without syncing and swallows every exception. It must not report
  success: the unfinished part throws `NotImplementedException` with the message `"Sync is built in the walking
  skeleton (work/BACKLOG.md, S6)"`, and the `catch (Exception)` is removed. `MoreViewModel.SyncNowAsync` is the UI
  boundary: it catches the exception and shows `Strings.SyncFailed`. The early `return false` when no server is set
  stays.
- Feature folders (docs/GUIDELINES.md §2): `Features/Today/`, `Features/Calendar/`, `Features/Lists/`,
  `Features/More/`, each with `<Tab>ViewModel.cs`, `<Tab>View.axaml` and `<Tab>View.axaml.cs`; namespace
  `FamilyHome.Client.Features.<Tab>`. `ViewModels/TabViewModels.cs` and `Views/PlaceholderViews.axaml.cs` disappear;
  `CalendarMode` gets its own file in `Features/Calendar/`. `MainView`, `MainWindow`, `MainViewModel` and
  `ViewModelBase` stay where they are; they and `App.axaml.cs` only get updated namespaces.
- Comments in files you move are translated to English.

## Steps
### 1. Window icon
Point the window icon to `Icon.png`, delete the ICO. Check: `git grep -n avalonia-logo -- src` → no output;
`dotnet build FamilyHome.slnx` → no warnings.

### 2. Honest sync stub
Change `SyncEngine.SyncNowAsync` and `MoreViewModel` as described. Check: build without warnings.

### 3. Feature folders
Move the tab view models and views as described; update the `xmlns` of the four tab views in `MainView.axaml`,
the `using`s in `MainViewModel.cs` and `App.axaml.cs`, and the `x:Class`/`x:DataType` of the moved views.
Check: build without warnings; `dotnet run --project src/FamilyHome.Client.Desktop` shows all four tabs as before
(noVNC, port 6080); "Sync now" in "More" shows the "failed" text.

## Tests
None: no new behaviour; the build and the manual run in step 3 cover the move.

## Done when
- [ ] `git grep -n "class .*ViewModel" -- src/FamilyHome.Client/ViewModels` lists only `MainViewModel` and
      `ViewModelBase`.
- [ ] `scripts/security-gate.sh` is green.
- [ ] Owner testing: optional, start the desktop app and click through the four tabs.

## Stop if
The tabs do not render after the move and the cause is not a namespace in `MainView.axaml`.

## Log
- Status history:
- Checks not run, with reason:
- Questions and deviations:
