---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/c05024bc-list-templates, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [f68270c8]
requires: []
touches:
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: S
security_relevant: false
---

# Lists: templates and "reset all ticks"

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Any list can be saved as a template; a new list can be created from a template (packing list "Ski holiday",
"Children's birthday"); packing lists and templates have "reset all ticks" instead of automatic cleanup
(`docs/SPEZIFIKATION.md` Kap. 2.2 "Vorlagen", "Automatisches Aufräumen").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 2.2.
- `src/FamilyHome.Client/Lists/` (acbb0333, f68270c8), `LocalStore`, `PermissionRules.CanCreateList`.

## Background and decisions
- **Save as template:** copies the list (new ids, `IsTemplate = true`, name "<name> (template)" editable, same kind,
  icon, color, description; visibility: the original's if the user may create it, otherwise the dialog makes the user choose an
  allowed one) and its **open and done** items with
  `IsDone = false`, without assignee, due date and reminders. One `LocalStore` call per entity; the order of the outbox
  keeps the list before its items.
- **New list from template:** in the overview's "new" action, a choice "empty" or one of the visible templates; the copy
  rules are the same in reverse (`IsTemplate = false`).
- **Templates section** in the overview, collapsed, below "Archived".
- **Reset all ticks:** menu action for `Packing` lists and templates: sets `IsDone = false` on all done items (one save
  per item; the confirmation dialog says how many).
- Large lists: at most 500 items are copied; more → message and no copy (a family list is rarely larger).

## Out of scope
- Server-side copy (not needed: the client writes normal creates).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (docs: only Kap. 2.2 "Vorlagen")
- `src/FamilyHome.Client/Lists/Template*.cs`, `src/FamilyHome.Client/Lists/ListsViewModel.cs` and the overview views
  (only the templates section and the "new from template" choice)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Template…`)
- `tests/FamilyHome.Client.Tests/TemplateServiceTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (f68270c8 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: Template service and UI
- Do: `TemplateService` (copy both ways, reset ticks), overview changes.
- Check: `TemplateServiceTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 2: Specification
- Do: Kap. 2.2 "Vorlagen": what is copied (no assignee, due date, reminders), visibility choice, 500 cap. English text.
- Check: `grep -c '500 items' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`TemplateServiceTests`: copy has new ids, `IsDone` false, no assignee/due/reminders; a child without the private-lists
setting copying its own private list must choose `Family`; reset ticks unticks all; 501 items → refused.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 2.2: step 2.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.

### Owner verification
Phone: make a packing list, save it as a template, create a new list from it, tick items, "reset all ticks".
**UI design needed** for the template choice.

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
