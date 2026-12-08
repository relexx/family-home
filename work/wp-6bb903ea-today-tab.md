---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/6bb903ea-today-tab, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [a2c1f97d, f68270c8]
requires: []
touches:
  - src/FamilyHome.Client/ViewModels/TabViewModels.cs
  - src/FamilyHome.Client/Views/TodayView.axaml
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: S
security_relevant: false
---

# Today tab: agenda for today and tomorrow plus due items

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The "Today" tab shows today's and tomorrow's occurrences and the open items that are due today, overdue, or assigned to
me with a due date in the next 2 days; ticking an item works right there (`docs/SPEZIFIKATION.md` Kap. 7 "Heute",
Kap. 2.2 "Ein Eintrag mit Fälligkeit erscheint optional als Aufgabe in der Agenda-Ansicht").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 2.2 (last "Verknüpfung" bullet), 7.
- `src/FamilyHome.Client/Calendar/CalendarQuery.cs` (a2c1f97d), the list item view models (f68270c8).

## Background and decisions
- `TodayViewModel`: section "Today" (occurrences overlapping today, all-day first), section "Tomorrow", section "Due"
  (overdue first, then today, then assigned to me within 2 days; done items hidden). Refresh at midnight (a timer from
  `TimeProvider`) and on `LocalStore.Changed`.
- Holidays and birthdays appear automatically once their sources exist (4110a2ca).
- Greeting line with the date only (no weather or other data sources).

## Out of scope
- Dashboard (Phase 2), widgets.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`TabViewModels.cs`: only `TodayViewModel`; docs: only Kap. 7 "Heute")
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Today…`)
- `tests/FamilyHome.Client.Tests/TodayViewModelTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (a2c1f97d, f68270c8 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: View model and raw view
- Do: as decided.
- Check: `TodayViewModelTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 2: Specification
- Do: Kap. 7 "Heute": the three sections and the 2-day rule. English text.
- Check: `grep -c 'Tomorrow' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`TodayViewModelTests` (fake time): sections filled correctly; an overdue item first; an item due in 3 days assigned to
me → not shown; midnight rollover moves tomorrow to today.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 7: step 2.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.

### Owner verification
Phone: the Today tab shows today's events and a due item; ticking it removes it. **UI design needed** for the Today tab.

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
