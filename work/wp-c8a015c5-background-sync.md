---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/c8a015c5-background-sync, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [b5e9a2ed]
requires: []
touches:
  - src/FamilyHome.Client/App.axaml.cs
  - src/FamilyHome.Client.Android/Application.cs
  - src/FamilyHome.Client.Android/MainActivity.cs
  - src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs
  - src/FamilyHome.Client.Android/FamilyHome.Client.Android.csproj
  - src/FamilyHome.Client/Platform/IPlatformServices.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: M
security_relevant: false
---

# Background sync (WorkManager) and app lifecycle

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The app syncs in the background about every 15 minutes when the network is available, also when it was never opened
since boot, so reminders and data stay current. While the app is in the foreground it keeps the live connection; in the
background it closes it (`docs/SPEZIFIKATION.md` Kap. 4.4, 8 "Hintergrund-Sync"; owner decision: local alarms plus
WorkManager about every 15 minutes, live signal only while the app is open, UnifiedPush in Phase 2).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 4.4, 8.
- `src/FamilyHome.Client/App.axaml.cs` (`BuildServices`), `src/FamilyHome.Client.Android/Application.cs`,
  `AndroidPlatformServices.cs` (`EnsureScheduled` TODO).
- `src/FamilyHome.Client/Sync/SyncEngine.cs` after b5e9a2ed (`SyncNowAsync`, `StartLiveAsync`, `StopLiveAsync`).
- `Directory.Packages.props` (`Xamarin.AndroidX.Work.Runtime`, `Xamarin.AndroidX.Lifecycle.Process` are already there).

## Background and decisions
- **Services without UI:** WorkManager can start the process without any activity, so the Avalonia `App` may not be
  initialised. Move the body of `App.BuildServices` into `src/FamilyHome.Client/ClientServices.cs`:
  `static IServiceProvider ClientServices.Get()` builds the provider once (thread-safe, `Lazy<T>`), using
  `App.ConfigurePlatformServices`. `App.OnFrameworkInitializationCompleted` and the worker both call it. Every package
  that registers services afterwards registers them there (note this in the PR description).
- **Worker** (`src/FamilyHome.Client.Android/Platform/SyncWorker.cs`): a `Worker` subclass whose `DoWork` runs
  `SyncEngine.SyncNowAsync` (blocking wait with a 9-minute timeout; WorkManager allows 10). Result: `Success` when the
  sync ran (also when offline: WorkManager's network constraint handles retries), `Retry` on a server 5xx,
  `Failure` never (the periodic job must stay). No sync without an enrolled server (the engine returns early).
- **Scheduling** (`IBackgroundSync.EnsureScheduled`): `PeriodicWorkRequest` every 15 minutes (the minimum), constraint
  `NetworkType.Connected`, unique name `"familyhome.sync"`, policy `Update` (so app updates can change the request
  without duplicates). Called on every app start and after enrollment. `IBackgroundSync` gets `void Cancel()` (used by
  the local wipe 15c7bae5).
- **One-off work:** `IBackgroundSync.RequestSoon()` enqueues a unique one-off job (`"familyhome.sync.once"`, policy
  `Keep`, network constraint). Used by the reminder "Done" action and the reschedule receiver (2d5cf086).
- **Lifecycle:** `ProcessLifecycleOwner` (AndroidX Lifecycle Process): on start (foreground) → `StartLiveAsync` and an
  immediate sync; on stop (background) → `StopLiveAsync` after 30 seconds (short app switches keep the connection).
  New `IAppLifecycle` in `IPlatformServices` with `event Foreground`, `event Background`; desktop raises `Foreground`
  once at start.
- **Doze and battery:** no request to ignore battery optimisations (Play policy and user trust); the 15-minute interval
  is a target, Android may stretch it. The spec says so.

## Out of scope
- Push (UnifiedPush, Phase 2); widgets; the sync logic itself.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`.csproj`: only package references already listed in `Directory.Packages.props`;
  `MainActivity.cs`: nothing but what the lifecycle needs; `docs/SPEZIFIKATION.md`: only Kap. 4.4 and 8 "Hintergrund-Sync")
- `src/FamilyHome.Client/ClientServices.cs`, `src/FamilyHome.Client.Android/Platform/SyncWorker.cs`,
  `src/FamilyHome.Client.Android/Platform/AndroidAppLifecycle.cs` (new)
- `src/FamilyHome.Client/Platform/DesktopPlatformServices.cs` (only `IAppLifecycle` and `IBackgroundSync` stubs)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (b5e9a2ed archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'PeriodicWorkRequest' src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs` → `1`
      (the TODO comment); `grep -c 'StartLiveAsync' src/FamilyHome.Client/Sync/SyncEngine.cs` → at least `1`.

## Steps

### Step 1: Composition root without UI
- Do: `ClientServices.Get()`, `App` uses it.
- Check: `dotnet build FamilyHome.slnx` → 0 warnings; the desktop app starts.

### Step 2: Worker and scheduling
- Do: `SyncWorker`, `EnsureScheduled`, `RequestSoon`, `Cancel`.
- Check: `dotnet build src/FamilyHome.Client.Android` → 0 warnings.

### Step 3: Lifecycle
- Do: `IAppLifecycle`, Android and desktop implementations; the engine is started and stopped from it.
- Check: `scripts/security-gate.sh --quick` → green.

### Step 4: Device test
- Do: on a device: `adb shell dumpsys jobscheduler | grep -A3 familyhome` after start; force the job with
  `adb shell cmd jobscheduler run -f app.familyhome <job id>`; put the app in the background and check in `adb logcat`
  that the live connection closes after about 30 seconds.
- Check: the forced job runs a sync (log line), the live connection closes.

### Step 5: Specification
- Do: Kap. 4.4: live connection only in the foreground, closed 30 s after going to the background. Kap. 8
  "Hintergrund-Sync": unique periodic job, 15 min target, no battery-optimisation exemption. English text.
- Check: `grep -c 'battery' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
No unit tests for the Android classes (no Android test runner in the project). `ClientServices` gets one test in
`tests/FamilyHome.Client.Tests/ClientServicesTests.cs` (new, allowed): two calls return the same provider; the provider
resolves `SyncEngine`.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 4.4 and 8: step 5.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `grep -rn 'REQUEST_IGNORE_BATTERY_OPTIMIZATIONS' src` → no output.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR lists the device-test results (or "left to the owner").

### Owner verification
On your phone: open the app once, then leave it closed for an hour with a change made on another device in between.
Open the app with flight mode on: the change is already there.

## Stop conditions (in addition to `work/README.md`)
- The worker cannot build the service provider without the Avalonia application (ask).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
