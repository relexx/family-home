---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/4110a2ca-holidays-in-calendar, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [a2c1f97d, 3e2cd614]
requires: []
touches:
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: S
security_relevant: false
---

# Public holidays and birthdays as virtual calendars

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The calendar shows the public holidays of the family's federal state (computed locally with `GermanHolidays`) and the
birthdays of persons as two virtual, read-only calendars that can be hidden like others (`docs/SPEZIFIKATION.md`
Kap. 2.1 "Feiertage", "Geburtstage"). School holidays come from the ICS subscription (92ed3b38) as a normal calendar.

## Read first
- `docs/SPEZIFIKATION.md` Kap. 2.1.
- `src/FamilyHome.Shared/Holidays/GermanHolidays.cs` (`For(year, state)`, `ResourceName(key)`), `Strings.resx` keys `Holiday_…`.
- `ICalendarItemSource` (a2c1f97d), `IFamilySettingsReader` (3e2cd614), `Person.Birthday`.

## Background and decisions
- `HolidayItemSource`: for each year in the range, `GermanHolidays.For(year, settings.FederalState)` → all-day items,
  title from resx (`ResourceName`), fixed color, virtual calendar id `HolidayItemSource.CalendarId` (a constant GUID),
  shown in the filter sheet as "Public holidays (*state*)".
- `BirthdayItemSource`: persons with `Birthday` → yearly all-day items "*Name* (*age*)" (age only if the birth year is not
  1904 — the convention for "year unknown"; document it); 29 February in non-leap years on 28 February. Virtual
  calendar "Birthdays". The 7-day "buy a present" reminder is Phase 2 (with the People graph) and not done here.
- Both are registered as `ICalendarItemSource` and appear in the calendar query and the Today tab, not in search
  (virtual items are not in the index).

## Out of scope
- Birthday reminders (Phase 2); school holidays (92ed3b38).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (docs: only Kap. 2.1 "Geburtstage" year-unknown convention)
- `src/FamilyHome.Client/Calendar/HolidayItemSource.cs`, `BirthdayItemSource.cs` (new); DI registration in
  `src/FamilyHome.Client/ClientServices.cs` or `App.axaml.cs` (only the registration)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Holidays…`, `Birthdays…`)
- `tests/FamilyHome.Client.Tests/HolidayItemSourceTests.cs`, `BirthdayItemSourceTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (a2c1f97d, 3e2cd614 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'interface ICalendarItemSource' -r src/FamilyHome.Client/Calendar` → `1`.

## Steps

### Step 1: Sources
- Do: as decided.
- Check: tests pass; `scripts/security-gate.sh --quick` → green.

### Step 2: Specification
- Do: Kap. 2.1: year 1904 = year unknown; 29 February rule. English text.
- Check: `grep -c '1904' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
- `HolidayItemSourceTests`: Bavaria 2027 contains Epiphany and Corpus Christi, Berlin 2027 contains Women's Day
  (8 March) and not Epiphany; a range across New Year covers both years; every key has a resx entry in both languages.
- `BirthdayItemSourceTests`: age computed; 1904 → no age; 29 February in 2027 → 28 February.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 2.1: step 2.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.

### Owner verification
Phone: month view of next May shows the holidays of your state; a family member's birthday appears.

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
