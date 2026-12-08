---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/f68270c8-list-items, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [acbb0333]
requires: []
touches:
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: L
security_relevant: false
---

# Lists: items, quick add, detail view, reminders on items (raw UI)

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Opening a list shows its items; people add items in one line, tick them off (who and when is recorded by the server),
reorder them, and edit every field in a detail view: title, quantity and unit, category, note, assignee, due date,
reminders (`docs/SPEZIFIKATION.md` Kap. 2.2 "Eintrag", "Erinnerungen").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 2.2, 5.2.
- `src/FamilyHome.Client/Lists/` (acbb0333), `LocalStore`, `PermissionRules` (`CanAddItem`, `CanCheckItem`, item edit
  rules), the registry fields of `todoItem` and `reminder`.

## Background and decisions
- **List view** (`ListDetailViewModel`): open items by `SortOrder`, then done items (collapsed "Done (n)" section,
  newest `DoneAt` first). Quick-add line at the top: title only, Enter adds (`SortOrder` before the first open item).
  Tick: `IsDone` toggle via `SaveAsync` (the server sets `DoneAt`/`DoneBy`). Move up/down buttons (drag and drop is
  design work). Filter "only mine" (assignee = own person).
- **Detail view** (`ItemDetailViewModel`): every `todoItem` field of the registry; quantity with up to 3 decimals and the
  culture's separator; unit free text (≤ 20); category picker (family-wide `TodoCategory`, with "new category" inline
  and the hint that category names are visible to the whole family, Kap. 2.2); assignee picker: family members with an
  account — **in a private list only the owner** (Kap. 2.2); due date and time (`DueAt`); reminders: add/remove with
  offsets (at due, 15 min, 1 h, 1 day before) or an absolute time, personal (`AccountId` = me) or for everyone who sees
  the list. Delete item (no trash for single items; an "Undo" snackbar for 5 seconds that re-creates it with the same
  id is **not** possible after a tombstone — so the delete asks for confirmation instead).
- **Sensitive input:** note and title fields in `Private`/`ParentsOnly` lists set the Avalonia text input options
  "sensitive / no suggestions" (the hardening package 4420b0dc verifies the Android mapping).
- All writes through `LocalStore`; hidden actions per rules.

## Out of scope
- Shopping grouping, duplicates, suggestions (8c4ea6e1); linking to events (472a499a); Phase 2 item features.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (docs: only Kap. 2.2 "Eintrag" wording of the delete confirmation)
- `src/FamilyHome.Client/Lists/Item*.cs`, `ListDetail*.cs`, `src/FamilyHome.Client/Views/Lists/*` (new or changed)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Item…`)
- `tests/FamilyHome.Client.Tests/ListDetailViewModelTests.cs`, `ItemDetailViewModelTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (acbb0333 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `test -d src/FamilyHome.Client/Lists && echo yes` → `yes`.

## Steps

### Step 1: View models
- Do: `ListDetailViewModel`, `ItemDetailViewModel`.
- Check: tests pass.

### Step 2: Raw views
- Do: list and detail views, navigation from the overview.
- Check: desktop app: add, tick, edit, reorder, delete; `scripts/security-gate.sh --quick` → green.

### Step 3: Specification
- Do: Kap. 2.2: deleting an item asks for confirmation (no undo). English text.
- Check: `grep -c 'asks for confirmation' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
- `ListDetailViewModelTests`: ordering; quick add puts the item first; tick moves it to done; "only mine" filter.
- `ItemDetailViewModelTests`: private list → assignee list contains only the owner; quantity `1,5` in German culture →
  1.5; reminder presets create the right `offsetMinutes`; a personal reminder gets the own account id; a child cannot
  edit an item in a parents-only list (no such list on its device anyway — assert the rule call).

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 2.2: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR contains screenshots.

### Owner verification
Phone: open a list, add three items in a row, tick one, open one and set a due date with a reminder in 2 minutes;
the reminder rings (with 2d5cf086). **UI design needed** for the list view, quick add and the item detail view.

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
