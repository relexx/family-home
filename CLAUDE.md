# FamilyHome – notes for agents

Family app for Android (calendar, todos/shopping, people graph, links, "where is what?") with its own server and live
sync. Open source (Apache-2.0). **One family per server**, self-hosted; the app is free (Play + GitHub Releases).

Read before you start:
- [docs/GUIDELINES.md](docs/GUIDELINES.md) – structure, code rules, Definition of Done, working with agents (binding).
- [work/README.md](work/README.md) – if you work on a work package.
- [docs/SPEZIFIKATION.md](docs/SPEZIFIKATION.md) and [docs/SICHERHEIT.md](docs/SICHERHEIT.md) – the chapter that
  matches your change. If a decision deviates from them, update them in the same PR.

## Stack
- .NET 10, C# latest, nullable enabled, Central Package Management (all versions in `Directory.Packages.props`)
- App: Avalonia 12 + CommunityToolkit.Mvvm (`[ObservableProperty] public partial …`, `[RelayCommand]`), compiled bindings
- Server: ASP.NET Core Minimal APIs + SignalR, EF Core + Npgsql
- Tests: xUnit v3 on Microsoft.Testing.Platform (`dotnet test --project tests/…`)

## Projects
| Path | Purpose |
|---|---|
| `src/FamilyHome.Shared` | Entities, sync contracts, permissions (`PermissionRules`), holidays – no UI or server dependencies |
| `src/FamilyHome.Server` | API (`/api/v1`), device auth by certificate (`Auth/`), family CA (`Security/`), `SyncService`, `SyncHub`, `DavSyncWorker` |
| `src/FamilyHome.Client` | Avalonia UI, view models, local SQLite DB, `SyncEngine`, `IPlatformServices` |
| `src/FamilyHome.Client.Android` | Android head, namespace `FamilyHome.Client.Droid` (not `.Android`, which collides with the `Android.*` namespace) |
| `src/FamilyHome.Client.Desktop` | Desktop head, only for fast UI iteration |

## Commands (in the DevContainer)
```bash
dotnet build FamilyHome.slnx
dotnet test --project tests/FamilyHome.Shared.Tests
dotnet test --project tests/FamilyHome.Server.Tests       # includes the security tests
scripts/security-gate.sh                                   # full Security Gate, DevContainer only (--quick: .NET only)
dotnet run --project src/FamilyHome.Server                 # http://localhost:5080, DB = service "db"
dotnet run --project src/FamilyHome.Server -- dev-device --name <device> --account <name>   # dev certificate → ~/.familyhome/dev-devices/
dotnet run --project src/FamilyHome.Client.Desktop         # shown in the noVNC desktop (port 6080)
dotnet build src/FamilyHome.Client.Android -t:Install      # APK to a connected device (adb)
```

## Conventions
- Everything in the repo is English; existing German text is translated when you touch it. UI texts only via
  `Resources/Strings*.resx` (German neutral, English).
- Platform code only behind interfaces in `FamilyHome.Client/Platform`; the shared project knows no `Android.*`.
- Every synchronized entity inherits `EntityBase`; IDs are created with `Guid.CreateVersion7()` on the client.
- Changes always go through the outbox or the `SyncService`, never around them to the database (otherwise ChangeLog
  and Seq are missing).
- Permissions are checked on the server with `PermissionRules`; the client uses the same rules only to hide things.

## Security (zero trust) – binding
Security and being up to date take precedence over convenience. When in doubt, ask instead of weakening anything.
- **Never** put secrets into the repo, logs or test data (keystore, signing keys, passwords, tokens). `.env` stays local.
- Every new endpoint: `RequireAuthorization()` (exceptions only setup/login/join/health, and those with a rate limit),
  per-object permissions via `PermissionRules`, deny by default.
- There is **no `FamilyId`** and no tenants: one server = one family. Do not reintroduce them.
- Authentication is **only the device certificate** (mTLS via Caddy, verified again in the server). No bearer tokens,
  passwords or cookies. Confirming a person (login of a new device, step-up) only by passkey.
- Do not change the middleware order in `Program.cs` without extending the tests in `EndpointSecurityTests`
  (header filter → forwarded headers → certificate).
- Public endpoints only via `DeviceEndpoints.PublicRoutes`; the endpoint inventory test enforces this.
- Server code: time only via `TimeProvider`, HTTP only via `IHttpClientFactory` (BannedSymbols).
- Validate input (length, format); deep-link and join parameters are hostile.
- No new packages without a reason. Version only in `Directory.Packages.props`, check the license (no GPL/AGPL), then
  run `dotnet restore` so that `packages.lock.json` is current.
- GitHub Actions pinned by commit SHA only (`uses: owner/action@<sha> # vX.Y.Z`), minimal `permissions`,
  `persist-credentials: false`.
- No telemetry or tracking SDKs, no cleartext HTTP except localhost.
- Mark security-relevant changes (auth, permissions, crypto, pipeline, deployment) as such in the PR.
- Work on feature branches with a PR; never push to `main` directly. Commits with `-s` (DCO).

## Security Gate – required before every PR (docs/SICHERHEIT.md ch. 7)
1. `scripts/security-gate.sh` must be green. Fix findings, do not suppress them. A suppression (`#pragma`,
   `.editorconfig`, Semgrep/zizmor ignore) only with a reason in the code and in the PR.
2. For architecture or interface changes: update `docs/THREAT-MODEL.md`, check the ASVS/MASVS items of the PR
   checklist and run `/security-review`; the result goes into the PR.
3. New security logic gets tests in `tests/FamilyHome.Server.Tests` (positive **and** negative).
