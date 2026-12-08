---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/0547cf32-reminder-planner, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [32f39afd, b5e9a2ed, 63a65391]
requires: []
touches:
  - src/FamilyHome.Client/Platform/IPlatformServices.cs
  - src/FamilyHome.Client/Platform/DesktopPlatformServices.cs
  - src/FamilyHome.Client/Data/LocalDbContext.cs
  - src/FamilyHome.Client/App.axaml.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: M
security_relevant: true  # what appears on the lock screen
---

# Reminder planner: which alarms the device sets for the next 14 days

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
After every sync, at startup and on a time-zone change, the app computes all reminders of the next 14 days from the
local database and hands them to `IReminderScheduler.ReplaceAllAsync`. Reminders that fell due while the app or device
was off are caught up once. Each reminder says whether its content is sensitive, so the Android notification can hide it
on the lock screen (`docs/SPEZIFIKATION.md` Kap. 2.1 "Erinnerungen", 2.2 "Erinnerungen", 8).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 2.1, 2.2 ("Erinnerungen", "Verpasste Erinnerungen"), 5.5 (row "`Family`-Inhalte auf dem
  Sperrbildschirm"), 8 ("Erinnerungen", "Benachrichtigungen").
- `src/FamilyHome.Client/Platform/IPlatformServices.cs` (`IReminderScheduler`, `ScheduledReminder`).
- `src/FamilyHome.Shared/Calendar/RecurrenceExpander.cs` (63a65391).
- `src/FamilyHome.Client/Data/LocalStore.cs`, `ICurrentAccount.cs` (32f39afd); `src/FamilyHome.Client/Sync/ISyncListener.cs` (b5e9a2ed).
- `src/FamilyHome.Shared/Model/Calendar.cs` (`Reminder`), `Todos.cs` (`TodoItem.DueAt`), `Enums.cs` (`Visibility`).

## Background and decisions
- **Contract change** (`IPlatformServices.cs`): `ScheduledReminder` becomes
  `ScheduledReminder(string Key, DateTimeOffset FireAt, ReminderChannel Channel, string Title, string? Body, bool IsSensitive, string DeepLink)`.
  - `Key`: stable per reminder **and** occurrence: `"<reminderId>:<occurrence start UTC as yyyyMMddTHHmmssZ>"` (for
    todo items `"<reminderId>:due"`). The Android side derives its alarm request code from it, so re-planning replaces
    instead of duplicating.
  - `ReminderChannel`: `Events`, `Tasks` (matching the channels of Kap. 8; `Birthdays` and `SyncNotices` come later).
  - `IsSensitive` = the owner object is `Private` or `ParentsOnly` (event or the item's list), **or** the policy value
    `FamilyContentOnLockScreen` is false (`SecurityPolicyValues.Balanced` from 2be3b239 until the policy is synced;
    if 2be3b239 is not merged, treat it as true and note it).
  - `DeepLink`: `familyhome://event/<eventId>?at=<occurrence start UTC>` or `familyhome://item/<itemId>`; ids only,
    no titles.
- **Planner** (`src/FamilyHome.Client/Reminders/ReminderPlanner.cs`): `Task<IReadOnlyList<ScheduledReminder>> PlanAsync(DateTimeOffset now, CancellationToken ct)`,
  window `[now, now + 14 days)`. Reads the local database only (it holds only what the device may see).
  - Applies to a reminder: `AccountId == null` (for everyone who sees the owner) or `AccountId == ICurrentAccount.Current.AccountId`.
    Without a current account nothing is planned.
  - Event reminders: expand the event with `RecurrenceExpander.Expand` over `[now, now + 14 days + max offset)`; fire
    time = occurrence `StartUtc − OffsetMinutes`, or `AbsoluteAt` (only for non-recurring events). All-day events:
    the offset counts from 09:00 local time of the device on that day (a fixed, documented choice; most family
    calendars do the same).
  - Todo reminders: only for items with `DueAt` that are not done and whose list is not archived; fire time =
    `DueAt − OffsetMinutes` or `AbsoluteAt`.
  - Skips deleted objects, cancelled occurrences, fire times outside the window.
  - Title = event or item title; body = start time (formatted with the device culture) and location for events, list
    name for items. Texts are composed from resx strings (`Reminder…` keys).
  - Sort by `FireAt`, then `Key`. At most 500 reminders (Android alarm limits); if more, keep the earliest and log the
    number dropped.
- **Catch-up:** a local table `FiredReminder` (`Key` PK, `FiredAt`) records shown reminders (the Android side calls
  `IReminderLog.MarkFiredAsync(key)` when it shows one; desktop does it in its stub). `PlanAsync` also returns reminders
  whose fire time lies in `[lastPlannedAt, now)` and that are not in `FiredReminder`, with `FireAt = now` — at most 20,
  the rest are summarized by the Android package. `lastPlannedAt` is stored in `SyncState`. Entries older than 30 days
  are deleted on each run.
- **Triggers** (`ReminderCoordinator`, singleton): registered as `ISyncListener`; also runs at startup and when the
  platform reports a time-zone change (new `event EventHandler? TimeZoneChanged` on `IReminderScheduler`; the Android
  package wires the broadcast). Runs are serialized; a second request during a run sets a "run again" flag.
- **Desktop:** `DesktopPlatformServices`' scheduler logs the number of planned reminders, nothing else.

## Out of scope
- Android alarms, notifications, channels, actions "Done"/"Snooze", boot receiver (2d5cf086).
- Birthday reminders (Phase 2), notification settings per account (`AccountPreferences`, later).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`LocalDbContext.cs`: only `FiredReminder` and the `SyncState` field;
  `App.axaml.cs`: only registrations; `docs/SPEZIFIKATION.md`: only Kap. 2.1 "Erinnerungen" and Kap. 8 "Erinnerungen")
- `src/FamilyHome.Client/Reminders/*.cs` (new)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Reminder…`)
- `tests/FamilyHome.Client.Tests/ReminderPlannerTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (32f39afd, b5e9a2ed, 63a65391 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'public sealed record ScheduledReminder(' src/FamilyHome.Client/Platform/IPlatformServices.cs` → `1`;
      `grep -c 'public static IReadOnlyList<EventOccurrence> Expand' src/FamilyHome.Shared/Calendar/RecurrenceExpander.cs` → `1`;
      `grep -c 'interface ISyncListener' src/FamilyHome.Client/Sync/ISyncListener.cs` → `1`.

## Steps

### Step 1: Contract and planner
- Do: new `ScheduledReminder`, `ReminderChannel`, `ReminderPlanner`.
- Check: `ReminderPlannerTests` for planning pass.

### Step 2: Catch-up and triggers
- Do: `FiredReminder`, `IReminderLog`, `ReminderCoordinator`, `TimeZoneChanged`, desktop stub, registration.
- Check: tests pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Specification
- Do: Kap. 2.1 "Erinnerungen": all-day offset from 09:00 local; window 14 days; at most 500. Kap. 8 "Erinnerungen": key
  per occurrence, catch-up of at most 20. English text.
- Check: `grep -c '09:00' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`ReminderPlannerTests` (temporary local database, fixed `now`):
- weekly event 08:00 Europe/Berlin with a 15-minute reminder across the DST change → fire times 06:45 UTC before and
  05:45 UTC after the change; keys differ per occurrence.
- cancelled occurrence (override) → no reminder for it; an EXDATE → none.
- personal reminder of another account → not planned; of the current account → planned.
- todo item done or in an archived list → not planned.
- event `Private` → `IsSensitive` true; `Family` with `FamilyContentOnLockScreen` true → false.
- all-day event with offset 60 → fires 08:00 local that day.
- 600 candidates → 500 planned, earliest kept.
- catch-up: reminder due 2 h ago, not fired → returned with `FireAt = now`; after `MarkFiredAsync` → not returned again.
- deep links contain only ids and times (assert with a regex).

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 2.1 and 8: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant (lock screen content).

### Owner verification
None before merging (no visible change; the device test follows with 2d5cf086).

## Stop conditions (in addition to `work/README.md`)
- The visibility of an item's list or of an event is not available in the local database (ask).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
