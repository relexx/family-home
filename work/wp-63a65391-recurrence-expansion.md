---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/63a65391-recurrence-expansion, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: []
requires: []
touches:
  - src/FamilyHome.Shared/FamilyHome.Shared.csproj
  - src/FamilyHome.Shared/packages.lock.json
  - src/FamilyHome.Server/FamilyHome.Server.csproj
  - src/FamilyHome.Server/packages.lock.json
  - src/FamilyHome.Client/packages.lock.json
  - src/FamilyHome.Client.Desktop/packages.lock.json
  - tests/FamilyHome.Shared.Tests/packages.lock.json
  - tests/FamilyHome.Server.Tests/packages.lock.json
base: e3c69a4
size: M
security_relevant: false
---

# Recurrence expansion and RRULE validation in Shared

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Client and server expand recurring events the same way (RFC 5545: RRULE, EXDATE, overrides per RECURRENCE-ID),
correctly across daylight saving time, and both reject recurrence rules that would be expensive or nonsensical. The
calendar views, reminders and the CalDAV sync build on it (`docs/SPEZIFIKATION.md` Kap. 2.1, 3.1, 4.3).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 2.1 (recurrence, all-day), 4.3 ("Wiederholte Termine"), 6 (`Event`, `EventOverride`,
  "Zeiten").
- `src/FamilyHome.Shared/Model/Calendar.cs`: `CalendarEvent` (`StartLocal`, `EndLocal`, `TimeZoneId`, `IsAllDay`,
  `RRule`, `ExDates`) and `EventOverride` (`RecurrenceId`, `IsCancelled`, nullable fields).
- `src/FamilyHome.Shared/Holidays/GermanHolidays.cs` and its tests: style of pure logic in Shared.

## Background and decisions
- **Library:** `Ical.Net` (already in `Directory.Packages.props`, 5.2.3, MIT) moves from the server project to
  `FamilyHome.Shared` (the server keeps it transitively; remove its direct reference). Verified by the author with
  5.2.3: `CalDateTime(y, m, d, h, min, s, "Europe/Berlin")` with a weekly RRULE keeps 08:00 wall time across the DST
  change (UTC 07:00 → 06:00); an EXDATE removes that instance and COUNT still counts it; all-day events created with
  `CalDateTime(DateOnly)` expand to dates without time (`HasTime == false`). `RecurringComponent.RecurrenceRules` is
  obsolete in 5.x: use the single `RecurrenceRule` property. Ical.Net accepts `FREQ=SECONDLY`; our own validation must
  reject it.
- **Public API** in namespace `FamilyHome.Shared.Calendar` (new folder `src/FamilyHome.Shared/Calendar/`):

```csharp
public sealed record EventOccurrence(
    Guid EventId, DateTime RecurrenceId, Guid? OverrideId,
    DateTime StartLocal, DateTime EndLocal, DateTimeOffset StartUtc, DateTimeOffset EndUtc,
    bool IsAllDay, string Title, string? Location);

public static class RecurrenceExpander
{
    public const int MaxOccurrences = 1000;
    public static IReadOnlyList<EventOccurrence> Expand(
        CalendarEvent ev, IReadOnlyCollection<EventOverride> overrides,
        DateTimeOffset rangeStartUtc, DateTimeOffset rangeEndUtc);
}

public static class RecurrenceRules
{
    public static bool IsValid(string? rrule, out string? reason);
}
```

- **Expansion rules:**
  - Range: an occurrence is returned if it overlaps `[rangeStartUtc, rangeEndUtc)`. A non-recurring event yields at most
    one occurrence (itself), with `RecurrenceId = StartLocal`.
  - `RecurrenceId` is the **original** local start of the instance (wall time in the event's time zone; for all-day the
    date at midnight), so it matches `EventOverride.RecurrenceId`.
  - `ExDates` (local wall times like `RecurrenceId`) remove instances. An override with `IsCancelled` removes its
    instance. An override with other values replaces the instance's start/end/title/location where the override field
    is not null; `OverrideId` is then set. An override that moves an instance into the range is returned even if the
    original start lies outside the range; an override that moves it out of the range is not returned.
  - Times: wall time in `TimeZoneId` (IANA); UTC values computed per instance (DST correct). All-day: `StartLocal` and
    `EndLocal` are dates at midnight; `StartUtc`/`EndUtc` are those dates at midnight UTC (all-day events are
    floating, the same date everywhere). Duration of each instance = `EndLocal - StartLocal` of the series.
  - At most `MaxOccurrences` results; the list is sorted by `StartUtc`, then `EventId`.
  - Invalid data (invalid RRULE, unknown time zone, end before start) never throws to the caller: the series is treated
    as a single event, and the method returns that one occurrence. (Validation on input is `RecurrenceRules.IsValid`.)
- **Validation (`RecurrenceRules.IsValid`)** — used by the sync registry on push and by the CalDAV import:
  - `null` or empty → valid (no recurrence). Longer than 500 characters → invalid.
  - Must parse with Ical.Net. No `RRULE:` prefix (stored without it, as the model comment says).
  - `FREQ` only `DAILY`, `WEEKLY`, `MONTHLY`, `YEARLY` (reason: SECONDLY/MINUTELY/HOURLY make no sense for a family
    calendar and can produce huge expansions).
  - `INTERVAL` 1–999; `COUNT` 1–5000; `COUNT` and `UNTIL` not both. `BYSECOND`, `BYMINUTE`, `BYHOUR` not allowed.
  - `reason` is a short English machine string (`"too-long"`, `"unparsable"`, `"frequency"`, `"interval"`, `"count"`,
    `"count-and-until"`, `"by-time-part"`), never user text.
- **Model:** unchanged. Do not touch `Calendar.cs`.

## Out of scope
- Storing or computing `StartUtc`/`EndUtc` of the series on save (the calendar store package does that with this API).
- Range queries in databases; views; reminders; CalDAV mapping.
- Recurring to-do items (Phase 2).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (csproj files: only the `Ical.Net` reference; lock files: only by `dotnet restore`)
- `src/FamilyHome.Shared/Calendar/*.cs` (new)
- `tests/FamilyHome.Shared.Tests/RecurrenceExpanderTests.cs`, `tests/FamilyHome.Shared.Tests/RecurrenceRulesTests.cs` (new)
- if they exist on `main` when you start (from 8b943d5b and 3399485c): `tests/FamilyHome.Client.Tests/packages.lock.json`
  and `src/FamilyHome.Client.Android/packages.lock.json` (only by `dotnet restore`)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (status, `depends_on`, nobody else, `touches`).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c '<PackageReference Include="Ical.Net" />' src/FamilyHome.Server/FamilyHome.Server.csproj` → `1`;
      `grep -c 'Include="Ical.Net" Version="5.2.3"' Directory.Packages.props` → `1`;
      `grep -c 'public List<DateTime> ExDates' src/FamilyHome.Shared/Model/Calendar.cs` → `1`.

## Steps

### Step 1: Move the package reference
- Do: reference `Ical.Net` from `FamilyHome.Shared`, remove it from the server project, `dotnet restore` all projects.
- Check: `dotnet build FamilyHome.slnx -warnaserror` → 0 warnings (Android included).

### Step 2: Validation
- Do: `RecurrenceRules` with its tests.
- Check: `dotnet test --project tests/FamilyHome.Shared.Tests` → all pass.

### Step 3: Expansion
- Do: `RecurrenceExpander` and `EventOccurrence` with their tests. Use `RecurrenceRule` (not the obsolete
  `RecurrenceRules`); no obsolete API, no warning suppression.
- Check: `dotnet test --project tests/FamilyHome.Shared.Tests` → all pass.

## Tests
`RecurrenceRulesTests` (each as a separate `[Theory]` row or test):
- positive: `null`, `""`, `FREQ=WEEKLY;BYDAY=TU`, `FREQ=MONTHLY;BYMONTHDAY=15;COUNT=12`, `FREQ=YEARLY;UNTIL=20301231T000000Z`.
- negative: `FREQ=SECONDLY`, `FREQ=MINUTELY`, `FREQ=HOURLY`, `FREQ=DAILY;INTERVAL=0`, `FREQ=DAILY;INTERVAL=1000`,
  `FREQ=DAILY;COUNT=5001`, `FREQ=DAILY;COUNT=3;UNTIL=20301231T000000Z`, `FREQ=DAILY;BYHOUR=8`, `RRULE:FREQ=DAILY`,
  `FOO=BAR`, a 501-character string; each with the expected `reason`.

`RecurrenceExpanderTests`:
- weekly Sunday 08:00–09:00 Europe/Berlin from 2026-03-22, COUNT=4: UTC starts 07:00, 06:00, 06:00, 06:00 (DST);
  `RecurrenceId` keeps 08:00 local.
- the same with an ExDate on 2026-04-05 08:00 → three occurrences.
- override with `IsCancelled` → instance gone; override with a new title and start → `OverrideId` set, values replaced.
- override that moves an instance from outside the range into it → returned; moves it out → not returned.
- all-day yearly 2026-12-24, COUNT=2 → two occurrences, dates only, `StartUtc` at 00:00 UTC.
- non-recurring event inside the range → one occurrence; outside → none.
- daily without end over a 100-year range → exactly `MaxOccurrences` results, no exception.
- invalid RRULE stored in an event (e.g. `FREQ=SECONDLY`) → one occurrence, no exception; unknown time zone → no exception.

## Documentation to update
None: `docs/SPEZIFIKATION.md` Kap. 3.1 already places recurrence expansion in Shared; the limits are code-level
details documented in the XML comments of `RecurrenceRules`.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `grep -rn 'RecurrenceRules\b' src --include=*.cs | grep -v 'class RecurrenceRules\|RecurrenceRules\.'` → no use
      of Ical.Net's obsolete `RecurrenceRules` property.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.

### Owner verification
None.

## Stop conditions (in addition to `work/README.md`)
- Ical.Net 5.2.3 does not keep the wall time across DST or treats all-day dates differently than described above.
- A newer Ical.Net version is required to build (do not update it in this package).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
