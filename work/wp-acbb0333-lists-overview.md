---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/acbb0333-lists-overview, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [32f39afd, 3e2cd614, c8a3d987]
requires: []
touches:
  - src/FamilyHome.Shared/Model/Todos.cs
  - src/FamilyHome.Shared/Sync/SyncEntityRegistry.cs
  - src/FamilyHome.Client/ViewModels/TabViewModels.cs
  - src/FamilyHome.Client/Views/ListsView.axaml
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: M
security_relevant: false
---

# Lists: overview and list management (raw UI)

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The "Lists" tab shows the lists the device has, grouped by kind, with open and done counts, and lets people create,
edit (name, description, kind, icon, color, visibility, cleanup period), archive and reorder lists, within the rules of
`PermissionRules` (`docs/SPEZIFIKATION.md` Kap. 2.2 "Listen", "Gruppen", "Sichtbarkeit", Kap. 7). Raw Fluent views; the
owner designs later, the view models stay.

## Read first
- `docs/SPEZIFIKATION.md` Kap. 2.2, 5.2, 7.
- `src/FamilyHome.Shared/Model/Todos.cs`, `src/FamilyHome.Shared/Sync/SyncEntityRegistry.cs` (56ec4108, completeness test).
- `src/FamilyHome.Client/Data/LocalStore.cs` (`SaveAsync`, `Changed`), `ICurrentAccount`, `IFamilySettingsReader` (3e2cd614).
- `src/FamilyHome.Shared/Security/PermissionRules.cs` (`CanCreateList`, `CanManageList`, `CanChangeListVisibility`).
- `src/FamilyHome.Client/ViewModels/TabViewModels.cs` (`ListsViewModel`), `src/FamilyHome.Client/Views/ListsView.axaml`.

## Background and decisions
- **Model fields missing from Kap. 6:** `TodoList.Description` (`string?`, registry `Text 1000`, `Patchable`) and
  `TodoList.PurgeDoneAfterDays` (`int`, registry `Int 0–365`, `Patchable`; default on create: 7 for `Shopping`, 0
  otherwise — set by the client view model, the server accepts any valid value).
- **Overview** (`ListsViewModel`): sections per `TodoListKind` in the order Shopping, General, Packing, Project; inside by
  `SortOrder` then name; archived lists in a collapsed "Archived" section; templates are not shown here (c05024bc).
  Each row: icon, color, name, visibility marker (Family/ParentsOnly/Private), "open / done" counts. Reloads on
  `LocalStore.Changed` for `todoList`/`todoItem`.
- **Create/edit** (`ListEditorViewModel`, one dialog for both): name (1–100), description, kind (only on create), icon
  (fixed set of 24 names from the existing icon resource, no free input), color (fixed palette of 12), visibility (only
  the options `CanCreateList`/`CanChangeListVisibility` allow; for `Private` show the hint from Kap. 2.2 about the server
  operator and, for children without passkey, about parents), cleanup period (0, 1, 3, 7, 14, 30 days; label "never" for
  0). Saving goes through `LocalStore.SaveAsync`.
- **Archive/unarchive:** `IsArchived` (manage right). **Delete** is in the trash package (9ba2be17); until then the
  menu entry is absent.
- **Reorder:** move up/down buttons in the raw view (drag and drop is design work) updating `SortOrder` in steps of 1000.
- Actions the user may not do are hidden (rules from `PermissionRules`; the server enforces). A rejected change shows
  the `RejectedChange` count in the sync status (b5e9a2ed) — nothing extra here.

## Out of scope
- Items (f68270c8), shopping specifics (8c4ea6e1), templates (c05024bc), trash and delete (9ba2be17), export (d631cbed).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`TabViewModels.cs`: only `ListsViewModel`; docs: only Kap. 6 `TodoList` and Kap. 2.2
  one sentence on the cleanup options)
- `src/FamilyHome.Client/Lists/*.cs`, `src/FamilyHome.Client/Views/Lists/*` (new)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Lists…`, `ListKind_…`, `Visibility_…`)
- `tests/FamilyHome.Client.Tests/ListsViewModelTests.cs`, `ListEditorViewModelTests.cs` (new); registry tests (new cases)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (32f39afd, 3e2cd614, c8a3d987 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'Description' src/FamilyHome.Shared/Model/Todos.cs` → `0`;
      `grep -c 'class ListsViewModel' src/FamilyHome.Client/ViewModels/TabViewModels.cs` → `1`.

## Steps

### Step 1: Model fields
- Do: the two fields, registry entries.
- Check: `dotnet test --project tests/FamilyHome.Shared.Tests` → all pass (completeness test included).

### Step 2: View models
- Do: `ListsViewModel`, `ListEditorViewModel`.
- Check: the two test classes pass.

### Step 3: Raw views
- Do: overview and editor views.
- Check: desktop app: create, edit, archive, reorder lists; `scripts/security-gate.sh --quick` → green.

### Step 4: Specification
- Do: Kap. 6 `TodoList` gets `Description`, `PurgeDoneAfterDays` (already there in text — check names match), Kap. 2.2
  cleanup options. English text.
- Check: `grep -c 'PurgeDoneAfterDays' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
- `ListsViewModelTests`: grouping and order; archived section; counts; reload on `Changed`.
- `ListEditorViewModelTests`: a child without `ChildrenMayCreatePrivateLists` gets only `Family`; with it `Family` and
  `Private`; a parent gets all three; changing a private list of another account is impossible (fields read-only); new
  shopping list defaults to 7 days, others to 0; name of 101 characters → validation error, no save.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 2.2, 6: step 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR contains screenshots of the raw overview and editor.

### Owner verification
App on your phone: Lists → new list "Test" (shopping) → it appears on a second device within seconds. **UI design needed**
for the list overview and the list editor.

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
