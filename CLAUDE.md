# FamilyHome – Hinweise für Claude

Familien-App für Android (Kalender, Todos/Einkauf, People-Graph, Links, „Wo ist was?“) mit eigenem Server und Live-Sync.
Open Source (Apache-2.0). **Eine Familie pro Server**, selbst gehostet; die App ist kostenlos (Play + GitHub Releases).
**Maßgeblich sind [docs/SPEZIFIKATION.md](docs/SPEZIFIKATION.md) und [docs/SICHERHEIT.md](docs/SICHERHEIT.md).** Vor größeren Änderungen das passende Kapitel lesen. Wenn eine Entscheidung davon abweicht, die Spezifikation im selben Zug anpassen.

## Stack
- .NET 10, C# latest, Nullable an, Central Package Management (`Directory.Packages.props`, dort alle Versionen pflegen)
- App: Avalonia 12 + CommunityToolkit.Mvvm (`[ObservableProperty] public partial …`, `[RelayCommand]`), compiled Bindings
- Server: ASP.NET Core Minimal APIs + SignalR, EF Core + Npgsql
- Tests: xUnit v3 auf Microsoft.Testing.Platform (`dotnet test --project tests/…`)

## Projekte
| Pfad | Zweck |
|---|---|
| `src/FamilyHome.Shared` | Entitäten, Sync-Verträge, Rechte (`PermissionRules`), Feiertage – keine UI-/Server-Abhängigkeiten |
| `src/FamilyHome.Server` | API (`/api/v1`), Geräte-Auth per Zertifikat (`Auth/`), Familien-CA (`Security/`), `SyncService`, `SyncHub`, `DavSyncWorker` |
| `src/FamilyHome.Client` | Avalonia-UI, ViewModels, lokale SQLite-DB, `SyncEngine`, `IPlatformServices` |
| `src/FamilyHome.Client.Android` | Android-Kopf, Namespace `FamilyHome.Client.Droid` (nicht `.Android`, sonst Kollision mit dem `Android.*`-Namespace) |
| `src/FamilyHome.Client.Desktop` | Desktop-Kopf, nur für schnelle UI-Iteration |

## Befehle (im DevContainer)
```bash
dotnet build FamilyHome.slnx
dotnet test --project tests/FamilyHome.Shared.Tests
dotnet test --project tests/FamilyHome.Server.Tests       # inkl. Sicherheitstests
scripts/security-gate.sh                                   # Security Gate komplett, nur im DevContainer (--quick: nur .NET)
dotnet run --project src/FamilyHome.Server                 # http://localhost:5080, DB = Service "db"
dotnet run --project src/FamilyHome.Client.Desktop         # Anzeige im noVNC-Desktop (Port 6080)
dotnet build src/FamilyHome.Client.Android -t:Install      # APK auf verbundenes Gerät (adb)
```

## Konventionen
- Code-Bezeichner Englisch, Kommentare und Doku derzeit Deutsch, UI-Texte nur über `Resources/Strings*.resx` (DE neutral, EN). Beschlossen ist die Umstellung des ganzen Repos auf Englisch (Work Package `bd2b179e`); bis es umgesetzt ist, gilt der bestehende Stand der jeweiligen Datei
- Plattformcode nur hinter Interfaces aus `FamilyHome.Client/Platform`; das gemeinsame Projekt kennt kein `Android.*`
- Jede synchronisierte Entität erbt von `EntityBase`; IDs mit `Guid.CreateVersion7()` auf dem Client
- Änderungen gehen immer über die Outbox bzw. den `SyncService`, nie direkt an der DB vorbei (sonst fehlen ChangeLog und Seq)
- Rechte werden auf dem Server mit `PermissionRules` geprüft; der Client nutzt dieselben Regeln nur zum Ausblenden
- Offene Arbeit ist mit `TODO Phase N` markiert (`grep -rn "TODO Phase" src`)

## Sicherheit (Zero Trust) – verbindlich
Sicherheit und Aktualität haben Vorrang vor Komfort. Im Zweifel nachfragen statt abschwächen.
- **Nie** Geheimnisse ins Repo, in Logs oder in Testdaten (Keystore, Signaturschlüssel, Passwörter, Tokens). `.env` bleibt lokal.
- Jeder neue Endpunkt: `RequireAuthorization()` (Ausnahme nur Setup/Login/Join/Health, und die mit Rate Limit), Rechte pro Objekt über `PermissionRules`, deny by default.
- Es gibt **kein `FamilyId`** und keine Mandanten: ein Server = eine Familie. Nicht wieder einführen.
- Authentifizierung ist **ausschließlich das Gerätezertifikat** (mTLS über Caddy, erneute Prüfung im Server). Keine Bearer-Tokens, Passwörter oder Cookies einführen. Personen-Bestätigung (Login neues Gerät, Step-up) nur per Passkey.
- Middleware-Reihenfolge in `Program.cs` nicht ändern, ohne die Tests in `EndpointSecurityTests` zu erweitern (Header-Filter → Forwarded Headers → Zertifikat).
- Öffentliche Endpunkte nur über `DeviceEndpoints.PublicRoutes`; der Endpunkt-Inventar-Test erzwingt das.
- Server-Code: Zeit nur über `TimeProvider`, HTTP nur über `IHttpClientFactory` (BannedSymbols).
- Eingaben validieren (Länge, Format); Deep-Link- und Join-Parameter gelten als feindlich.
- Keine neuen Pakete ohne Grund. Version nur in `Directory.Packages.props`, Lizenz prüfen (keine GPL/AGPL), danach `dotnet restore` ausführen, damit `packages.lock.json` aktuell ist.
- GitHub Actions nur per Commit-SHA pinnen (`uses: owner/action@<sha> # vX.Y.Z`), `permissions` minimal, `persist-credentials: false`.
- Keine Telemetrie- oder Tracking-SDKs, kein Klartext-HTTP außer localhost.
- Sicherheitsrelevante Änderungen (Auth, Rechte, Krypto, Pipeline, Deployment) im PR ausdrücklich als solche kennzeichnen.
- Arbeit auf Feature-Branches mit PR; nie direkt auf `main` pushen. Commits mit `-s` (DCO).

## Work packages (`work/`)
Self-contained tasks live as work packages in `work/wp-<work-id>-<short-name>.md` (work ID: 8 hex characters, `openssl rand -hex 4`), template: `work/workpackage.template.md`. **`work/README.md` is binding** for workers and authors: claiming, commits, general stop conditions, completion, log format, authoring rules and the dependency overview.
- Work packages and all other instructions for worker AIs are written in English (front matter values: `open | in-progress | blocked | done`).
- Only start a package if the claiming conditions in `work/README.md` hold: `status: open`, everything in `depends_on` is in `work/archive/`, `requires` is fulfilled, no branch or PR exists yet, and no package in progress `touches` the same files. Claiming = create the branch, set `status: in-progress`, push.
- The package is the assignment: change only the allowed files, work through steps and checks in order. On a stop condition, set `status: blocked` and ask; do not improvise.
- One package = one PR. At completion the worker sets `done` and moves the package to `work/archive/` in the PR; merging the PR is the owner's acceptance (or the owner asks for changes, or closes it). Every PR has a section "Testing by the owner" (see `work/README.md`).
- Writing packages: no open decisions (settle them with the owner first); steps are prose with at most a few targeted snippets (signatures, exact strings, commands), **never complete files, scripts or patches**; `depends_on`, `touches`, `base` and `size` are filled in, packages above size L are split.
- New or changed work packages are written only on the long-lived branch `work-package-management` and reach `main` via PR from there (never on feature or `wp/…` branches; the worker's own status updates on its `wp/…` branch are the exception). Before adding to it, bring it up to date: `git switch work-package-management && git pull --ff-only && git merge origin/main`. The branch is never deleted.

## Security Gate – vor jedem PR Pflicht (docs/SICHERHEIT.md Kap. 7)
1. `scripts/security-gate.sh` muss grün sein. Befunde beheben, nicht unterdrücken. Eine Unterdrückung (`#pragma`, `.editorconfig`, Semgrep-/zizmor-Ignore) nur mit Begründung im Code und im PR.
2. Bei Architektur- oder Schnittstellenänderungen: `docs/THREAT-MODEL.md` fortschreiben, die ASVS/MASVS-Punkte der PR-Checkliste prüfen und `/security-review` ausführen; das Ergebnis kommt in den PR.
3. Neue Sicherheitslogik bekommt Tests in `tests/FamilyHome.Server.Tests` (positiv **und** negativ).
