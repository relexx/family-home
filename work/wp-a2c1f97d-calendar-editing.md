---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/a2c1f97d-calendar-editing, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [32f39afd, 63a65391, 3e2cd614, c8a3d987]
requires: []
touches:
  - src/FamilyHome.Client/ViewModels/TabViewModels.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: L
security_relevant: false
---

# Calendar: occurrence queries and event editing incl. series (view models, raw editor)

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The client can query all occurrences in a time range (all visible calendars, with category, attendees, colors) and
create and edit events: one-off and recurring, all-day and timed, with attendees, drop-off/pick-up, category,
visibility, reminders; editing a series offers "this event", "this and following", "all events"
(`docs/SPEZIFIKATION.md` Kap. 2.1). The calendar views (3b118a4b) and the Today tab (6bb903ea) build on this.

## Read first
- `docs/SPEZIFIKATION.md` Kap. 2.1, 5.2 (event rules), 6 (`Event`, `EventOverride`, `EventAttendee`, `Reminder`).
- `src/FamilyHome.Shared/Calendar/RecurrenceExpander.cs`, `RecurrenceRules.cs` (63a65391).
- `src/FamilyHome.Client/Data/LocalStore.cs`, `PermissionRules` (`CanCreateEvent`, `CanEditEvent`, `CanDeleteEvent`,
  `CanChangeEventVisibility`), `IFamilySettingsReader`.

## Background and decisions
- **`CalendarQuery`** (`src/FamilyHome.Client/Calendar/CalendarQuery.cs`):
  `Task<IReadOnlyList<CalendarItem>> GetAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CalendarFilter filter, CancellationToken)`.
  Loads events whose `[StartUtc, EndUtc]` or whose series may overlap (recurring events: `StartUtc <= toUtc`), expands
  them with their overrides, joins calendar color, category, attendee person ids and colors. `CalendarFilter`: hidden
  calendar ids, person ids (an event matches if any attendee matches), category ids. `CalendarItem` = occurrence +
  display data. Virtual items (holidays, birthdays) are added by `ICalendarItemSource` implementations registered in DI
  (4110a2ca adds holidays) — this package defines the interface.
- **Editor** (`EventEditorViewModel`): fields of the registry; time zone default = family time zone; all-day toggle;
  recurrence presets (none, daily, weekly on the start's weekday, every 2 weeks, monthly on the day, yearly) plus "custom"
  (weekly with weekday picker, interval, end: never / on date / after n) — the RRULE is built by a pure
  `RecurrenceBuilder` and validated with `RecurrenceRules.IsValid`; unsupported existing RRULEs (from CalDAV) are shown
  read-only as text with "keep as is".
  Visibility options from the rules (children: never `ParentsOnly`; `Private` only with the family setting). Calendars:
  only server calendars for `ParentsOnly`/`Private` (Kap. 2.1), read-only calendars (`Direction = ReadOnly`) not
  selectable.
- **Series edits** (`SeriesEditService`, pure logic over entities, then `LocalStore` writes):
  - *this event*: create or update an `EventOverride` for the occurrence's `RecurrenceId`; delete = override with
    `IsCancelled` (or `ExDates` entry — use the override, it syncs as one entity).
  - *this and following*: set `UNTIL` on the original series to just before the occurrence (in the event's time zone,
    as UTC per RFC 5545 for timed events, date for all-day), create a new series starting at the occurrence with the
    edited values and the remaining `COUNT` if the original had one; overrides after the split move to the new series
    (re-created with the new event id; the old ones deleted).
  - *all events*: change the series; if the start time changes, existing overrides keep their own times.
- **Attendees:** a list of family persons (and later contacts); for `Private` events the hint "attendees can see this
  event" (Kap. 2.1).
- **Delete:** with the same three choices for series.

## Out of scope
- The calendar views and the today tab (3b118a4b, 6bb903ea); holidays and birthdays (4110a2ca); linking to lists
  (472a499a); CalDAV specifics.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`TabViewModels.cs`: only the "new event" command on `CalendarViewModel`; docs: only
  Kap. 2.1 "Wiederholungen")
- `src/FamilyHome.Client/Calendar/*.cs`, `src/FamilyHome.Client/Views/Calendar/EventEditor*` (new)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Event…`, `Recurrence…`)
- `tests/FamilyHome.Client.Tests/CalendarQueryTests.cs`, `SeriesEditServiceTests.cs`, `RecurrenceBuilderTests.cs`,
  `EventEditorViewModelTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (32f39afd, 63a65391, 3e2cd614, c8a3d987 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: Query
- Do: `CalendarQuery`, `CalendarFilter`, `ICalendarItemSource`.
- Check: `CalendarQueryTests` pass.

### Step 2: Recurrence builder and series edits
- Do: `RecurrenceBuilder`, `SeriesEditService`.
- Check: tests pass.

### Step 3: Editor
- Do: view model and raw view.
- Check: `EventEditorViewModelTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 4: Specification
- Do: Kap. 2.1 "Wiederholungen": the three edit modes and how "this and following" splits; unsupported RRULEs kept
  read-only. English text.
- Check: `grep -c 'this and following' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
- `CalendarQueryTests`: weekly series over a DST change in range; hidden calendar filtered; person filter; overrides
  applied; an all-day event on the range's last day included.
- `RecurrenceBuilderTests`: each preset → expected RRULE; custom weekly MO,WE every 2 weeks until a date; parsing back an
  RRULE the builder produced gives the same settings; `FREQ=SECONDLY` from CalDAV → "unsupported, keep".
- `SeriesEditServiceTests`: split a 10-count series at the 4th → old COUNT/UNTIL ends before, new has 7; override after
  the split moves; "this event" → one override; "all" keeps overrides.
- `EventEditorViewModelTests`: visibility options per role and setting; read-only calendars not offered.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 2.1: step 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR contains screenshots of the raw editor.

### Owner verification
Phone (with 3b118a4b for viewing): create "Football" weekly on Tuesday 17:00, move one week to 18:00 ("this event"),
change the rest from next month ("this and following"). **UI design needed** for the event editor and the recurrence
picker.

## Stop conditions (in addition to `work/README.md`)
- Ical.Net cannot write an RRULE with `UNTIL` in the needed form (ask).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
