---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/472a499a-list-event-links, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [3b118a4b, f68270c8]
requires: []
touches:
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: M
security_relevant: false
---

# Linking lists and items with events

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
An item or a whole list can be turned into a new event or linked to an existing one (packing list ↔ holiday). The event
detail shows linked lists and items with progress; an item shows its event (`docs/SPEZIFIKATION.md` Kap. 2.2
"Verknüpfung mit dem Kalender").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 2.2 ("Verknüpfung mit dem Kalender"), 5.2.
- Registry fields `todoList.linkedEventId`, `todoItem.linkedEventId` (56ec4108; the push package checks that the referenced
  event is visible to the actor).
- `src/FamilyHome.Client/Calendar/` (editor, detail view), `src/FamilyHome.Client/Lists/` (item detail, list menu).

## Background and decisions
- **"Create event from item/list":** opens the event editor prefilled (title; for an item with `DueAt` the start at
  that time, otherwise tomorrow 09:00, 1 h; for a list all-day today), after saving sets `LinkedEventId` on the item or
  list. The event's visibility defaults to the list's visibility (the editor still applies the rules).
- **"Link to an existing event":** a picker with upcoming events (next 6 months, search by title) the user can see;
  "unlink" clears the field.
- **Event detail:** section "Linked" with lists (open/done counts) and items (tick box). Only what the device has is
  shown, so a link to someone else's private list is invisible by construction (Kap. 2.2 "Verknüpfungen zu einer
  privaten Liste sieht nur deren Besitzer").
- **Deleted events:** a link to a missing or deleted event is shown as nothing (no error) and cleared the next time the
  owner edits the item.

## Out of scope
- Phase 2 quick capture; recurring items.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (docs: only the "Verknüpfung" bullets, wording of defaults)
- `src/FamilyHome.Client/Calendar/*`, `src/FamilyHome.Client/Lists/*`, their views (only the link features)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Link…`)
- `tests/FamilyHome.Client.Tests/LinkServiceTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (3b118a4b, f68270c8 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: Link service and UI
- Do: `LinkService` (create-from, link, unlink, linked-for-event query), menu entries, detail sections.
- Check: `LinkServiceTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 2: Specification
- Do: Kap. 2.2: defaults when creating an event from an item or list. English text.
- Check: `grep -c 'tomorrow 09:00' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`LinkServiceTests`: create from an item with due date → event start = due; list → all-day; linked items listed for the
event with progress; a link to a deleted event → not shown.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 2.2: step 2.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.

### Owner verification
Phone: packing list "Holiday" → "Link to event" → the holiday event; open the event: the list with progress.
**UI design needed** for the linked section and the event picker.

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
