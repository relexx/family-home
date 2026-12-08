---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/eb633273-version-negotiation, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [674503b1]
requires: []
touches:
  - src/FamilyHome.Shared/Api/ServerInfo.cs
  - src/FamilyHome.Server/Api/DeviceEndpoints.cs
  - src/FamilyHome.Server/FamilyHome.Server.csproj
  - src/FamilyHome.Client/Platform/IPlatformServices.cs
  - src/FamilyHome.Client/Platform/DesktopPlatformServices.cs
  - src/FamilyHome.Client.Android/FamilyHome.Client.Android.csproj
  - docs/SPEZIFIKATION.md
  - docs/SICHERHEIT.md
base: e3c69a4
size: M
security_relevant: true  # forcing outdated apps to update; update hints for admins
---

# Version negotiation between app and server

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
App and server check each other's versions in both directions (`docs/SICHERHEIT.md` Kap. 5.1 "Mindestversionen in
beide Richtungen", Kap. 5.2 "Ausbleibende Updates fallen auf"):
- an app older than the server's `minAppVersion` can only update;
- a server older than the app's `MinServerApiVersion` makes the app show a clear "update the server" hint (admins get
  instructions, everyone else "tell your admin");
- a server image older than 14 days shows admins a hint.

## Read first
- `docs/SICHERHEIT.md` Kap. 5.1, 5.2, 5.3; `docs/SPEZIFIKATION.md` Kap. 8 ("Varianten"), Kap. 9 (`/info`).
- `src/FamilyHome.Shared/Api/ServerInfo.cs`, `src/FamilyHome.Server/Api/DeviceEndpoints.cs` (`/info`, which uses the
  `AnyDeviceState` policy after 674503b1), `SecurityOptions.MinAppVersion` in
  `src/FamilyHome.Server/Security/CertificateAuthorityProvider.cs`.
- `src/FamilyHome.Client/Platform/IPlatformServices.cs`, `src/FamilyHome.Client.Android/FamilyHome.Client.Android.csproj`
  (`Distribution` property).

## Background and decisions
- **Contract:** `ServerInfo` gets `DateTimeOffset BuiltAt` (when the server binary was built). The server writes it at
  build time into an `AssemblyMetadata("BuiltAt", …)` attribute (MSBuild property, ISO 8601 UTC; reproducible builds:
  use `SOURCE_DATE_EPOCH` if set, otherwise the commit time of `HEAD`, never the wall clock). Everything else of
  `ServerInfo` keeps its meaning. Compatibility rule for the contract: new fields only at the end, never remove one
  within API version 1.
- **Pure check in Shared** (`src/FamilyHome.Shared/Api/Compatibility.cs`):
  `CompatibilityResult Compatibility.Check(ServerInfo server, Version appVersion, int minServerApiVersion)` →
  `Compatible`, `AppTooOld` (app < `MinAppVersion`), `ServerTooOld` (server `ApiVersion` < `minServerApiVersion`) or
  `ServerUnknownApi` (server `ApiVersion` > the highest the app knows **and** the app is not too old: fine, log only).
  `bool Compatibility.IsServerStale(ServerInfo server, DateTimeOffset now)` → `BuiltAt` older than 14 days.
  Version strings are parsed strictly (`major.minor.patch`, optional `-suffix` ignored); an unparsable `MinAppVersion`
  counts as `AppTooOld` (fail closed) and is logged.
- **Constants:** `ApiVersions.MinServerApiVersion = 1` (the app's minimum, raised by the PR that drops support). The app
  version comes from the client assembly's informational version.
- **When the app checks:** at startup (if a server is configured) and before every sync run (b5e9a2ed calls
  `ICompatibilityService.EnsureAsync`; if that package is not merged yet, only at startup and the sync loop package
  wires it). The last result is cached for 1 hour; a `426` or a parse failure clears the cache.
- **`ICompatibilityService`** (`src/FamilyHome.Client/Versioning/CompatibilityService.cs`): calls `GET api/v1/info`
  through the same `HttpClient` as the sync (mTLS), exposes `Result` and `event Changed`. `AppTooOld` and
  `ServerTooOld` stop the sync engine from pushing or pulling (it reports status `Error` with a reason); local use of the
  app keeps working for `ServerTooOld`, only the update screen is shown for `AppTooOld`.
- **App update path** (new platform interface `IAppUpdater` in `IPlatformServices`): `bool CanUpdateInApp { get; }`,
  `Task OpenUpdateAsync()`.
  - Play variant: opens `https://play.google.com/store/apps/details?id=<package>` via `IAppLauncher`. **No Play Core /
    In-App-Updates library:** it is a closed-source Google SDK, and the project already avoids Google SDKs for passkeys
    (Kap. 8 "Passkeys"). The blocking screen plus the store link reaches the same goal. The spec text "In-App-Updates-API"
    is changed accordingly.
  - Direct variant: opens the GitHub releases page until the self-updater package (c287d9ed) replaces it.
  - Desktop: no-op, `CanUpdateInApp = false`.
  - The Android project has no `Distribution` property yet: add `<Distribution Condition="'$(Distribution)' == ''">Direct</Distribution>`,
    fail the build for any value other than `Play` or `Direct`, and define the constants `DISTRIBUTION_PLAY` or
    `DISTRIBUTION_DIRECT`. Manifest differences (`REQUEST_INSTALL_PACKAGES`) come with c287d9ed.
- **Screens** (raw, Fluent standard controls, strings in resx; the owner designs them later):
  - `UpdateRequiredView` (full screen, no navigation): text, the app's and the required version, button "Update".
  - a banner in `MainView` for `ServerTooOld` and for a stale server (stale: only for admins, which the app knows from
    the enrollment state; until that exists, nobody sees the stale hint). Text for admins points to the
    installation guide by the URL constant `https://github.com/relexx/family-home/blob/main/docs/INSTALL.md` (the
    guide comes with 1d87ccc8; a dead link until then is acceptable); text for others: "Ask your admin to update the server".
- **No server-side refusal of old apps:** a header with the app version could be faked, and the server's input
  validation protects the data anyway. This is a usability check, not a security boundary; the PR says so.

## Out of scope
- The self-updater and the signed manifest (c287d9ed, 60993fe4); the advisory manifest for security releases (later);
  `update.sh` (26e5d124).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`DeviceEndpoints.cs`: only `/info`; `.csproj` files: only the build metadata and the
  update URL constants; `IPlatformServices.cs`/`DesktopPlatformServices.cs`: only `IAppUpdater`; docs: only the passages
  in step 4)
- `src/FamilyHome.Shared/Api/Compatibility.cs`, `src/FamilyHome.Client/Versioning/*.cs`,
  `src/FamilyHome.Client/Views/UpdateRequiredView.axaml(.cs)`, `src/FamilyHome.Client.Android/Platform/AndroidAppUpdater.cs` (new)
- `src/FamilyHome.Client/Views/MainView.axaml`, `src/FamilyHome.Client/ViewModels/MainViewModel.cs` (only the banner and
  the switch to the update screen), `src/FamilyHome.Client/App.axaml.cs` (only registrations)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Update…`, `ServerOutdated…`)
- `tests/FamilyHome.Shared.Tests/CompatibilityTests.cs`, `tests/FamilyHome.Server.Tests/ServerInfoTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (674503b1 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'public sealed record ServerInfo(' src/FamilyHome.Shared/Api/ServerInfo.cs` → `1`;
      `grep -c 'In-App-Updates' docs/SPEZIFIKATION.md docs/SICHERHEIT.md` → at least `1` each.

## Steps

### Step 1: Contract and server
- Do: `BuiltAt` in `ServerInfo`, the build metadata, `/info`.
- Check: `ServerInfoTests` pass; `dotnet build FamilyHome.slnx` twice in a row gives the same `BuiltAt`.

### Step 2: Compatibility check
- Do: `Compatibility`, `ApiVersions.MinServerApiVersion`.
- Check: `CompatibilityTests` pass.

### Step 3: Client service, updater, screens
- Do: `ICompatibilityService`, `Distribution` property, `IAppUpdater` (Android Play/Direct, desktop),
  `UpdateRequiredView`, banner.
- Check: `dotnet build src/FamilyHome.Client.Android -p:Distribution=Play` and `-p:Distribution=Direct` succeed,
  `-p:Distribution=Foo` fails; the desktop app with a server whose `MinAppVersion` is `99.0.0` (environment variable
  `Security__MinAppVersion` of the dev server) shows the update screen; `scripts/security-gate.sh --quick` → green.

### Step 4: Documentation
- Do: `docs/SICHERHEIT.md` Kap. 5.1 table and `docs/SPEZIFIKATION.md` Kap. 8 "Varianten": Play variant = blocking
  screen with store link, no In-App-Updates library, with the reason; Kap. 9 `/info`: `BuiltAt`. English text.
- Check: `grep -c 'In-App-Updates' docs/SPEZIFIKATION.md docs/SICHERHEIT.md` → `0` each, or only in a sentence that
  says it is not used.

## Tests
`CompatibilityTests`: app = min → compatible; app < min → `AppTooOld`; server API 0 with app minimum 1 →
`ServerTooOld`; unparsable `MinAppVersion` → `AppTooOld`; `1.2.3-beta` parses as 1.2.3; stale at 14 days + 1 s, not at
13 days.
`ServerInfoTests`: `/info` returns `BuiltAt` and is reachable for a waiting device (existing policy), not without a
certificate.

## Documentation to update
- `docs/SICHERHEIT.md` Kap. 5.1, `docs/SPEZIFIKATION.md` Kap. 8 and 9: step 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `grep -rn 'Xamarin.Google.Android.Play\|play-core\|app-update' Directory.Packages.props src` → no output.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and contains a screenshot of the raw update screen and banner (desktop).

### Owner verification
After merging, with the dev server: set `Security__MinAppVersion=99.0.0` in `.env`, restart the server, start the
desktop app → update screen. Remove the variable → normal app.

## Stop conditions (in addition to `work/README.md`)
- A reproducible `BuiltAt` is not possible in the container build (ask; do not use the wall clock).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
