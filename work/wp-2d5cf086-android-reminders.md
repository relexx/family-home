---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/2d5cf086-android-reminders, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [0547cf32]
requires: []
touches:
  - src/FamilyHome.Client.Android/Platform/AlarmReminderScheduler.cs
  - src/FamilyHome.Client.Android/Platform/Receivers.cs
  - src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs
  - src/FamilyHome.Client.Android/MainActivity.cs
  - src/FamilyHome.Client/Data/LocalDbContext.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: M
security_relevant: true  # lock screen content, exported receivers, intents
---

# Android reminders: exact alarms, notifications, actions, reschedule after boot

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The reminders planned by 0547cf32 ring on Android at the right time, also after a reboot or a time-zone change. The
notification hides sensitive content on the lock screen, offers "Done" and "Snooze", and a missed reminder stays until it
is handled (`docs/SPEZIFIKATION.md` Kap. 2.2 "Erinnerungen", Kap. 8 "Erinnerungen", "Benachrichtigungen", "Härtung").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 2.2, 8; `docs/SICHERHEIT.md` Kap. 4 (local data).
- `src/FamilyHome.Client.Android/Platform/AlarmReminderScheduler.cs`, `Receivers.cs`, `AndroidPlatformServices.cs`.
- `src/FamilyHome.Client/Reminders/` (0547cf32): `ReminderPlanner`, `ReminderCoordinator`, `IReminderLog`;
  `IPlatformServices.cs` (`ScheduledReminder` with `Key`, `Channel`, `IsSensitive`).
- `src/FamilyHome.Client/Data/LocalStore.cs` (marking an item done).

## Background and decisions
- **Only the key leaves the encrypted database.** Today the alarm intent carries title and body as extras. New: the
  scheduler stores the current plan in a local table `PlannedReminder` (`Key` PK, `FireAt`, `Channel`, `Title`, `Body`,
  `IsSensitive`, `DeepLink`), replaced as a whole on each `ReplaceAllAsync`; the alarm intent carries only the key. The
  receiver loads the row (with `goAsync()`, the receiver has ~10 s) and shows the notification. Reason: no content of
  private objects in intents, which other system components and logs can see.
- **Stable codes:** request codes and notification ids are the first 4 bytes of SHA-256 of the key as `int` (never
  `string.GetHashCode()`, which differs per process in .NET). Collisions are tolerated (one alarm replaces another);
  a test asserts the function is stable.
- **Exact alarms:** `SetExactAndAllowWhileIdle(RtcWakeup, …)`; `USE_EXACT_ALARM` is already declared (min API 34 after
  225cf580, so `canScheduleExactAlarms` is always true; assert it once at startup and log if false).
- **Notification** (`NotificationChannels.Show` is replaced by a `ReminderNotifications` class):
  - channel from `Channel` (`events`/`tasks`); channel names from the resx strings (today hard-coded German).
  - `IsSensitive` → `VISIBILITY_PRIVATE` with a public version whose title is the resx string "New reminder" and no
    body; otherwise `VISIBILITY_PRIVATE` too, but without a public version (Android then shows the full content only
    if the user's lock-screen setting allows it).
  - Actions: **Done** (only for `tasks`: marks the item done through `LocalStore`, then a sync request), **Snooze**
    (10 minutes: a new one-off alarm with key `<key>:snooze`, stored in `PlannedReminder`), **OK** (dismiss). Action
    intents are explicit (component set), immutable, and carry only the key and the action name.
  - Content intent opens `MainActivity` with the deep link from the row; `MainActivity` validates it (scheme
    `familyhome`, host `event` or `item`, GUID, optional `at` as UTC timestamp; anything else is ignored).
  - After showing, `IReminderLog.MarkFiredAsync(key)`.
- **Missed reminders** (catch-up results from 0547cf32, `FireAt = now`) are shown with `setOngoing(true)` and a delete
  intent that marks them acknowledged. Android 14 lets users swipe away ongoing notifications; a swipe counts as
  "acknowledged" (spec text adjusted). More than 20 catch-up reminders → one summary notification ("n missed
  reminders"), opening the "Today" tab.
- **Reschedule:** `RescheduleReceiver` (boot, time zone, package replaced) enqueues a one-off WorkManager job — if the
  WorkManager package (c8a015c5) is not merged yet, it uses `goAsync()` and calls `ReminderCoordinator` directly
  with a 9-second timeout. `ACTION_TIMEZONE_CHANGED` also raises `IReminderScheduler.TimeZoneChanged` when the app runs.
- **Exported receivers:** `ReminderReceiver` and the new action receiver are `Exported = false`. `RescheduleReceiver`
  must be exported for system broadcasts; it ignores the intent's extras and only triggers re-planning.
- **Notification permission:** requested once after the first successful sync with an account (not at first start,
  before the user knows what the app does). If refused, the "More" tab shows a hint with a button to the system
  settings (raw).

## Out of scope
- Planning logic (0547cf32); birthday and sync-notice channels' content; per-account snooze setting (later with
  `AccountPreferences`); widgets.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`LocalDbContext.cs`: only `PlannedReminder`; `MainActivity.cs`: only deep-link
  validation and the permission request; `docs/SPEZIFIKATION.md`: only Kap. 8 "Erinnerungen" and "Benachrichtigungen")
- `src/FamilyHome.Client.Android/Platform/Reminder*.cs` (new)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Notification…`)
- `src/FamilyHome.Client/ViewModels/TabViewModels.cs` (only the permission hint in `MoreViewModel`), `src/FamilyHome.Client/Views/MoreView.axaml`
- `tests/FamilyHome.Client.Tests/ReminderKeyTests.cs`, `DeepLinkTests.cs` (new; key hashing and deep-link validation
  live in `FamilyHome.Client` so they are testable without Android)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (0547cf32 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] An Android device or emulator with API 34+ is reachable over `adb` for step 4 (otherwise step 4 is left to the
      owner and noted).
- [ ] Anchor checks: `grep -c 'ExtraTitle' src/FamilyHome.Client.Android/Platform/Receivers.cs` → at least `1`;
      `grep -c 'string Key' src/FamilyHome.Client/Platform/IPlatformServices.cs` → `1`.

## Steps

### Step 1: Plan table, stable codes, deep-link validation
- Do: `PlannedReminder`, key hash, deep-link parser (in `FamilyHome.Client`, used by `MainActivity`).
- Check: `ReminderKeyTests`, `DeepLinkTests` pass.

### Step 2: Scheduler and receivers
- Do: `AlarmReminderScheduler` with keys only, `ReminderReceiver` with `goAsync()`, `ReminderNotifications`, actions,
  snooze, missed reminders, reschedule.
- Check: `dotnet build src/FamilyHome.Client.Android` → 0 warnings; `scripts/security-gate.sh --quick` → green.

### Step 3: Permission and hint
- Do: request after the first sync; hint in "More".
- Check: builds.

### Step 4: Device test
- Do: on the device, with a test reminder planned 2 minutes ahead (debug-only helper in `MoreViewModel` under `#if DEBUG`):
  wait for it with the screen locked; reboot before a second one; change the time zone.
- Check: the notification appears with hidden content for a sensitive test reminder; after reboot the second one still
  rings; `adb shell dumpsys alarm | grep familyhome` shows the alarms and no titles.

### Step 5: Specification
- Do: Kap. 8: only the key in alarm intents; swipe = acknowledged on Android 14+; summary for more than 20 missed.
  English text.
- Check: `grep -c 'PlannedReminder\|only the key' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
- `ReminderKeyTests`: same key → same code across calls and processes (fixed expected values); different keys of one
  reminder (occurrences, `:snooze`) → different codes in a sample of 10 000 keys except for expected rare collisions
  (assert < 3).
- `DeepLinkTests`: valid event and item links accepted; other scheme, unknown host, non-GUID, extra path segments,
  2 000-character input, `at` not a timestamp → rejected.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 8: step 5.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `grep -n 'PutExtra' src/FamilyHome.Client.Android/Platform/*.cs` → only key and action extras.
- [ ] `grep -n 'GetHashCode' src/FamilyHome.Client.Android/Platform/*.cs` → no output.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and lists the device-test results (or "left to the owner").

### Owner verification
On your phone (debug build): More → (debug) "Test reminder in 2 min" for a private list item; lock the screen. Expected:
"New reminder" on the lock screen without the title; after unlocking, the title; "Done" ticks the item. Reboot with a
second test reminder pending: it still rings.

## Stop conditions (in addition to `work/README.md`)
- The encrypted local database cannot be opened inside a broadcast receiver within the time limit (ask about a
  different design rather than putting titles back into intents).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
