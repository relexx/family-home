---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/3b118a4b-calendar-views, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [a2c1f97d]
requires: []
touches:
  - src/FamilyHome.Client/ViewModels/TabViewModels.cs
  - src/FamilyHome.Client/Views/CalendarView.axaml
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: L
security_relevant: false
---

# Calendar: month, week, 3 days, day, agenda; filters (raw UI)

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The "Calendar" tab shows the occurrences from `CalendarQuery` in five views with a switcher, swipes or buttons to move
in time, a "today" button, a filter sheet (calendars, persons, categories), and opens an event's detail
(`docs/SPEZIFIKATION.md` Kap. 2.1 "Ansichten", Kap. 7). Raw: correct layout logic and bindings with standard controls;
the owner designs the final look.

## Read first
- `docs/SPEZIFIKATION.md` Kap. 2.1, 7.
- `src/FamilyHome.Client/Calendar/` (a2c1f97d: `CalendarQuery`, `CalendarItem`, `CalendarFilter`, editor).
- `src/FamilyHome.Client/Views/CalendarView.axaml`, `CalendarViewModel` in `TabViewModels.cs`.

## Background and decisions
- **Layout logic in view models, not in views** (so the owner can replace AXAML freely):
  - `MonthLayout.Build(DateOnly month, DayOfWeek firstDay, IReadOnlyList<CalendarItem>)` → 6 × 7 cells with up to 3
    chips each and a "+n" count (the "+NN" overflow idea from competitor apps); multi-day events as bars per week row
    (lane assignment: first fit).
  - `TimeGridLayout.Build(DateOnly firstDay, int days, …)` → all-day row + timed items with column/lane for overlaps
    (standard sweep: sort by start, assign the first free lane, width = 1 / lanes in its cluster).
  - `AgendaLayout.Build(from, days)` → day headers and items, empty days skipped, today marked.
  First day of week from the culture (Monday for de-DE).
- **Views:** a `ViewMode` enum (`Month`, `Week`, `ThreeDays`, `Day`, `Agenda`), switcher, previous/next/today
  commands, persisted per device. Tapping an empty slot in a time grid opens the editor at that time; tapping an item
  opens `EventDetailView` (raw: all fields, attendees, drop-off/pick-up, reminders, "edit", "delete" per rules,
  linked lists from 472a499a when merged).
- **Filter sheet:** calendars (with colors, the read-only ones marked), persons (colored dots), categories; stored per
  device.
- **Performance:** query only the visible range plus one page before and after; re-query on `LocalStore.Changed`.
- **Time zones:** all display in the device's time zone; events in another time zone show their original time in the
  detail view ("17:00 Europe/London").

## Out of scope
- Today tab (6bb903ea), holidays/birthdays sources (4110a2ca), widgets (Phase 2).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`TabViewModels.cs`: only `CalendarViewModel`; docs: only Kap. 2.1 "Ansichten")
- `src/FamilyHome.Client/Calendar/*Layout*.cs`, `src/FamilyHome.Client/Calendar/CalendarPage*.cs`,
  `src/FamilyHome.Client/Views/Calendar/*` (new)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Calendar…`)
- `tests/FamilyHome.Client.Tests/MonthLayoutTests.cs`, `TimeGridLayoutTests.cs`, `AgendaLayoutTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (a2c1f97d archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: Layouts
- Do: the three layout builders.
- Check: layout tests pass.

### Step 2: View model and raw views
- Do: modes, navigation, filter sheet, detail view.
- Check: desktop app shows all five views with test data; `scripts/security-gate.sh --quick` → green.

### Step 3: Specification
- Do: Kap. 2.1 "Ansichten": "+n" overflow in month cells, first day from the culture, overlap lanes. English text.
- Check: `grep -c 'overflow' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
- `MonthLayoutTests`: February 2027 with Monday start → correct leading days; 5 events on a day → 3 chips and "+2";
  a 3-day event across a week boundary → two bars.
- `TimeGridLayoutTests`: three overlapping events → three lanes; an event 23:00–01:00 split across two days; DST day has
  23 hours.
- `AgendaLayoutTests`: empty days skipped; today marked.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 2.1: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR contains screenshots of all five raw views.

### Owner verification
Phone: switch through the five views; filter by one person. **UI design needed** for all calendar views, the filter
sheet and the event detail view (this is the largest design item).

## Stop conditions (in addition to `work/README.md`)
- Avalonia on Android cannot render a month of 42 cells with chips smoothly with standard controls (measure; note the
  numbers and ask before writing custom drawing).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
