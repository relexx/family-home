# FamilyHome

[![Lizenz: Apache 2.0](https://img.shields.io/badge/Lizenz-Apache_2.0-blue.svg)](LICENSE)
[![Status: in Entwicklung](https://img.shields.io/badge/Status-in_Entwicklung-orange.svg)](docs/SPECIFICATION.md#10-phasenplan)
[![Plattform: Android 14+](https://img.shields.io/badge/Android-14%2B-3DDC84.svg?logo=android&logoColor=white)](#2-die-app-installieren)
[![.NET 10](https://img.shields.io/badge/.NET-10_LTS-512BD4.svg?logo=dotnet&logoColor=white)](global.json)
[![Kein Tracking](https://img.shields.io/badge/Tracking-keins-success.svg)](docs/SECURITY-CONCEPT.md#4-daten)

[![CI](https://github.com/relexx/family-home/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/relexx/family-home/actions/workflows/ci.yml)
[![Security Lint](https://github.com/relexx/family-home/actions/workflows/security-lint.yml/badge.svg?branch=main)](https://github.com/relexx/family-home/actions/workflows/security-lint.yml)
[![CodeQL](https://github.com/relexx/family-home/actions/workflows/codeql.yml/badge.svg?branch=main)](https://github.com/relexx/family-home/actions/workflows/codeql.yml)
[![Server container](https://github.com/relexx/family-home/actions/workflows/container.yml/badge.svg?branch=main)](https://github.com/relexx/family-home/actions/workflows/container.yml)
[![OpenSSF Scorecard](https://api.securityscorecards.dev/projects/github.com/relexx/family-home/badge)](https://securityscorecards.dev/viewer/?uri=github.com/relexx/family-home)
[![Release](https://img.shields.io/github/v/release/relexx/family-home?include_prereleases&label=Release)](https://github.com/relexx/family-home/releases)

**Der gemeinsame Familienplaner für Android: Termine, Einkaufslisten, Freunde der Kinder und alles, was ihr im Alltag sucht, an einem Ort und nur bei euch.**

> 🚧 **FamilyHome ist noch in Entwicklung und noch nicht nutzbar.** Diese Seite beschreibt, wie es werden soll. Stellen mit *(folgt)* werden ergänzt, sobald es so weit ist.

<!-- TODO: Screenshot bzw. kurzes Vorschaubild der App einfügen -->
*(Screenshots folgen)*

---

## Was ist FamilyHome?

FamilyHome ist eine App, mit der eure ganze Familie den Alltag gemeinsam organisiert. Alle sehen dieselben Termine und Listen. Was einer einträgt, erscheint sofort auf den Handys der anderen.

Das Besondere: Eure Daten liegen **nicht bei einem fremden Unternehmen**, sondern auf einem kleinen Server **bei euch zu Hause**. Das kann eine NAS, ein Raspberry Pi oder ein alter PC sein. Man kann es sich vorstellen wie einen eigenen Briefkasten im Haus statt eines Postfachs bei einer fremden Firma.

- ✅ **Kostenlos** und ohne Abo
- ✅ **Keine Werbung, kein Tracking**: Niemand wertet aus, was eure Familie plant
- ✅ **Kein Chat**: FamilyHome ist ein Planer, kein weiterer Messenger
- ✅ **Funktioniert auch offline**, zum Beispiel die Einkaufsliste im Supermarkt-Funkloch
- ✅ **Offener Quellcode**: Jeder kann nachprüfen, was die App tut

## Was kann die App?

| | Funktion | Wofür? | Geplant ab |
|---|---|---|---|
| 📅 | **Familienkalender** | Termine aller Familienmitglieder mit eigener Farbe pro Person, Kategorien (Schule, Sport, Arzt …), Monats-, Wochen- und Tagesansicht, wiederkehrende Termine, Erinnerungen, Feiertage und Schulferien. Auf Wunsch mit Fahrdienst: Wer bringt, wer holt ab? | erste Version |
| 🛒 | **Listen & Einkauf** | Einkaufsliste sortiert nach Ladenreihenfolge, Packlisten für den Urlaub, Aufgaben. Wiederverwendbare Vorlagen („Skiurlaub“, „Kindergeburtstag“). Listen lassen sich mit Terminen verknüpfen. Dazu **private Listen**, die nur ihr selbst seht, und eine Suche über alle Listen und Termine | erste Version |
| 👫 | **Leute** | Wer ist mit wem befreundet? Die Freunde eurer Kinder und deren Eltern als übersichtliches Netz, mit Telefonnummer, Adresse und Allergien. Mit einem Fingerdruck anrufen oder schreiben | später |
| 🔗 | **Schnellzugriff** | Eure wichtigsten Apps und Webseiten an einem Ort (Schul-App, Kita-Portal, Wetter …) | später |
| 🏠 | **Startseite & Widgets** | „Was steht heute an?“ auf einen Blick, auch direkt auf dem Homescreen | später |
| 🔎 | **Wo ist was?** | Wo ist eigentlich der Staubsauger, die Weihnachtsdeko, das Zelt? Mit Foto und Ort ablegen und später einfach suchen | später |
| 🍝 | **Essensplan** | Wochenplan fürs Essen; die Zutaten landen mit einem Fingerdruck auf der Einkaufsliste | später |
| 🩹 | **Notfallkarte** | Kinderarzt, Notfallnummern, Impfungen und Kleidergrößen, besonders geschützt | später |
| 🎁 | **Geschenkideen** | Ideen pro Person sammeln, mit Erinnerung vor dem Geburtstag | später |

Eure vorhandenen Kalender und Kontakte, zum Beispiel aus Nextcloud oder einem anderen Dienst mit CalDAV/CardDAV, könnt ihr einbinden.

## So kommt FamilyHome zu euch

Es sind drei Schritte. Den ersten erledigt **einmalig eine Person**, meist die technikaffinste in der Familie.

### 1. Den Familien-Server einrichten (einmalig, ca. 30–60 Minuten)

**Ihr braucht:**
- ein Gerät, das dauerhaft läuft und auf dem Docker funktioniert, z. B. eine NAS (Synology, QNAP …), einen Raspberry Pi 4/5 oder einen alten PC;
- eine Internet-Adresse für euren Server, z. B. über einen kostenlosen DynDNS-Dienst oder eine eigene Domain;
- in eurem Router eine Freigabe für zwei Anschlüsse („Ports“ 443 und 80). Die Anleitung zeigt, wie das geht.

**Ihr braucht nicht:** ein VPN, einen Cloud-Vertrag oder Programmierkenntnisse.

Der Server holt sich danach **selbstständig Sicherheits-Updates** und prüft dabei, dass sie wirklich vom FamilyHome-Projekt stammen.

📖 Schritt-für-Schritt-Anleitung: *(folgt)*
<!-- TODO: docs/anleitung/server-einrichten.md mit Screenshots für Synology, Raspberry Pi und Linux-PC -->

### 2. Die App installieren

- **Google Play Store:** *(Link folgt)*
- **Direkt als Datei (APK)** von der [Release-Seite](../../releases) *(folgt)*. Diese Variante aktualisiert sich selbst.

Voraussetzung ist ein Android-Handy ab **Android 14** mit einem Passkey-Dienst (z. B. Google Passwortmanager, Bitwarden oder 1Password) oder ein Hardware-Sicherheitsschlüssel. Eine iPhone-Version ist derzeit nicht geplant.

### 3. Die Familie einladen

1. Die Person, die den Server eingerichtet hat, öffnet die App und meldet sich als **erstes Elternteil** an. Dieses Konto ist zugleich **Admin**, darf also Familienmitglieder und Geräte verwalten.
2. Unter **Mehr → Verwaltung** erzeugt ein Admin eine **Einladung** für ein Familienmitglied. Sie erscheint als QR-Code.
3. Das Familienmitglied installiert die App und **scannt den QR-Code**.
4. Zur Anmeldung wird ein **Passkey** angelegt. Das heißt: Entsperren mit Fingerabdruck, Gesicht oder Displaysperre wie beim Handy selbst. Es gibt **kein Passwort**, das man vergessen kann.
5. Das neue Handy zeigt einen sechsstelligen Code. Der Admin **tippt ihn ein** und bestätigt damit das neue Gerät, und fertig.

**Tipp:** Macht mindestens **zwei Personen zu Admins**, z. B. beide Eltern. Verliert der einzige Admin alles, hilft sonst nur noch die Konsole des Servers. Wer den Server betreut, aber nicht zur Familie gehört, bekommt ein **reines Admin-Konto**: Damit lassen sich Konten und Geräte verwalten, aber keine Termine oder Listen sehen.

**Kinder** bekommen eigene, eingeschränkte Zugänge: Sie sehen die Familientermine und können zum Beispiel Einkäufe abhaken, aber nichts Wichtiges löschen. Für jüngere Kinder ohne eigene Displaysperre können Eltern den Passkey abschalten.

<!-- TODO: Screenshots der Einladung (QR-Code) und der Bestätigung -->

## So benutzt ihr die App

<!-- TODO: Screenshots je Bereich -->

Unten in der App gibt es fünf Bereiche:

| Bereich | Was ihr dort macht |
|---|---|
| **Heute** | Alles für heute und morgen auf einen Blick: Termine, fällige Aufgaben, Geburtstage |
| **Kalender** | Termine ansehen und mit dem **+** neue anlegen. Oben wechselt ihr zwischen Monat, Woche und Tag. Über den Filter seht ihr z. B. nur die Termine eines Kindes |
| **Listen** | Einkaufsliste, Packlisten und Aufgaben. Einträge abhaken, neue Listen anlegen, aus einer Vorlage starten |
| **Leute** | Freunde, Eltern und wichtige Kontakte *(später)* |
| **Mehr** | Schnellzugriff, Notfallkarte, „Wo ist was?“, Familie & Geräte, Einstellungen, für Admins die Verwaltung |

**Ein paar Beispiele:**
- *„Fußball jeden Dienstag um 17 Uhr“*: Termin anlegen, „wiederholen: wöchentlich“ wählen, Kind und Kategorie „Sport“ zuordnen. Alle Eltern bekommen eine Erinnerung.
- *„Wir brauchen Milch“*: Eintrag in die Einkaufsliste. Wer gerade im Laden ist, sieht ihn sofort und hakt ihn ab.
- *„Sommerurlaub“*: Packliste aus der Vorlage „Urlaub“ erstellen und mit dem Urlaubstermin im Kalender verknüpfen.

📖 Ausführliche Bedienungsanleitung: *(folgt)*

## Häufige Fragen

**Kostet FamilyHome etwas?**
Nein. App und Server sind kostenlos. Ihr braucht nur ein Gerät für den Server; der Stromverbrauch einer NAS oder eines Raspberry Pi ist gering. Wer das Projekt unterstützen möchte, kann freiwillig spenden (siehe unten).

**Braucht man immer Internet?**
Nein. Die App funktioniert auch offline. Änderungen werden übertragen, sobald wieder eine Verbindung besteht.

**Wer kann unsere Daten sehen?**
Nur eure Familie. Die Daten liegen auf eurem eigenen Server. Nur Geräte, die ihr eingeladen und bestätigt habt, kommen überhaupt an den Server heran. Es gibt keine Werbung, kein Tracking und keine Weitergabe an Dritte. Private Listen und Termine sieht nur, wer sie angelegt hat (bei privaten Terminen auch, wer daran teilnimmt), nicht einmal die anderen Eltern. Wer den Server betreibt, kann technisch allerdings auf alle Daten zugreifen.

**Was ist, wenn ein Handy verloren geht?**
Sperrt das Gerät unter **Mehr → Familie & Geräte** mit einem Fingerdruck. Das darf jede Person für die eigenen Geräte, Eltern auch für die ihrer Kinder. Ab dann hat es keinen Zugriff mehr. Die Daten auf dem Handy selbst sind verschlüsselt.

**Und wie komme ich wieder rein?**
- Ist euer Passkey im Passwortmanager gespeichert (z. B. Google), meldet ihr euch auf dem neuen Handy damit an; ein Admin bestätigt das.
- Sonst setzt ein Admin euer Konto **im persönlichen Treffen** zurück, und ihr legt sofort einen neuen Passkey an.
- Oder ihr nutzt euren ausgedruckten **Wiederherstellungscode**. Das dauert aus Sicherheitsgründen 72 Stunden.

Am besten habt ihr zwei Wege in Reserve: z. B. ein zweites Gerät oder einen Sicherheitsschlüssel, dazu den Code an einem sicheren Ort.

**Was passiert, wenn der Server kaputtgeht?**
Der Server legt automatisch tägliche Sicherungen an. Wie ihr eine Kopie außer Haus ablegt und wiederherstellt, beschreibt die Anleitung *(folgt)*.

**Können wir unseren bisherigen Kalender weiter nutzen?**
Ja, wenn er CalDAV unterstützt (z. B. Nextcloud, mailbox.org, Posteo). Er wird in beide Richtungen abgeglichen. Für Google-Kalender ist das noch offen.

**Gibt es FamilyHome fürs iPhone?**
Derzeit nicht. Die App ist für Android ab Version 14 gemacht.

**Ich habe keinen Server und kenne mich damit nicht aus. Was nun?**
Fragt jemanden im Bekanntenkreis, der eine NAS oder einen Raspberry Pi betreibt: Die Einrichtung ist einmalig, danach läuft alles von selbst. Ein fertig gehostetes Angebot ist für die erste Version nicht geplant.

## Mitmachen & Unterstützen

- ❤️ **Spenden:** Patreon *(Link folgt)*
- 🐞 **Fehler melden oder Ideen einbringen:** über die [Issues](../../issues)
- 🔒 **Sicherheitslücke gefunden?** Bitte nicht öffentlich melden, sondern wie in [SECURITY.md](SECURITY.md) beschrieben
- 👩‍💻 **Mitentwickeln:** siehe [CONTRIBUTING.md](CONTRIBUTING.md)

---

## Für Entwickler & Technikinteressierte

- **Open Source** unter der [Apache License 2.0](LICENSE).
- **Selbst gehostet:** Jede Familie betreibt ihren eigenen Server aus dem offiziellen, signierten Docker-Image (eine Familie pro Server).
- **Verteilung:** Google Play und GitHub Releases.
- Spezifikation und Phasenplan: [docs/SPECIFICATION.md](docs/SPECIFICATION.md)
- Sicherheit, Updates und GitHub-Prüfroutinen: [docs/SECURITY-CONCEPT.md](docs/SECURITY-CONCEPT.md), Meldungen: [SECURITY.md](SECURITY.md)
- Instructions for coding agents (Claude Code, Cline, Kilo Code): [AGENTS.md](AGENTS.md); requirements and planned changes: [openspec/](openspec/)
- Engineering guidelines (structure, code rules, Definition of Done): [docs/GUIDELINES.md](docs/GUIDELINES.md)

**Stand:** Phase 0, Grundgerüst. Server, Shared, Desktop-App und Tests bauen; das Security Gate ist eingerichtet. Das Android-Projekt baut nur im DevContainer, wo die Android-Toolchain installiert ist.

### Development in the DevContainer

Prerequisite: Docker and VS Code with the "Dev Containers" extension (or the `devcontainer` CLI).

1. Open the folder in VS Code and choose **"Reopen in Container"**. The first build takes longer, because it installs
   the .NET Android workload and the Android SDK.
2. The container contains:
   - .NET 10 SDK with the Android workload, JDK 21, Android SDK (API 36), `adb`, `dotnet-ef`
   - Claude Code (CLI and VS Code extension)
   - GitHub CLI `gh`
   - PostgreSQL 18 (service `db`) and Radicale as a CalDAV/CardDAV test server (service `radicale`, port 5232)
   - a lightweight desktop via noVNC on <http://localhost:6080> (password `vscode`) for the Avalonia desktop variant
   - the Security Gate scanners (gitleaks, Semgrep, zizmor, actionlint, hadolint, ShellCheck) in the versions used by the CI
3. Start Claude: run `claude` in the container's terminal.

The required behaviour of the container is specified in
[openspec/specs/dev-environment/spec.md](openspec/specs/dev-environment/spec.md): outbound traffic only to an allow
list, no Docker, no `sudo`, no access to host secrets. Additional tools belong in `.devcontainer/Dockerfile`; after
changes there, rebuild the container. The full Security Gate (`scripts/security-gate.sh`) runs only in the
DevContainer, because the scanners are installed there.

#### Named volumes

State that must survive a rebuild lives in named volumes outside the workspace, so that git never sees it. The
Dockerfile creates every mount point under `/home/vscode` owned by `vscode`, and `devcontainer.yml` checks that in the
step "Volume mount points belong to vscode".

| Volume | Mount point | Holds |
|---|---|---|
| `nuget-cache` | `/home/vscode/.nuget` | NuGet packages |
| `claude-config` | `/home/vscode/.claude` | Claude Code login and configuration |
| `git-signing` | `/home/vscode/.signing` | the SSH commit signing key |
| `gh-config` | `/home/vscode/.config/gh` | the GitHub CLI login (`hosts.yml`, OAuth token in plain text) |
| `dataprotection` | `/home/vscode/.aspnet/DataProtection-Keys` | the dev server's Data Protection key ring, which encrypts the family CA stored in `pg-data`; without it a rebuild leaves the server unable to decrypt the CA |
| `pg-data` | `/var/lib/postgresql` | the development database |
| `radicale-data` | `/data` | the CalDAV/CardDAV test data |
| `dev-ca-export` | `/familyhome-ca` | the family CA certificate for the dev Caddy (tmpfs, exported again on every start) |

#### Commit signing key

`.devcontainer/setup-signing.sh` creates a dedicated SSH key that can only sign, once, and keeps it on the volume
`git-signing`. Register it on GitHub by hand as a *Signing Key* (Settings -> SSH and GPG keys -> New SSH key -> Key
type: Signing Key); the container never registers keys itself.

Rotate it by deleting the volume (`docker volume rm familyhome-dev_git-signing`), rebuilding, running
`bash .devcontainer/setup-signing.sh`, registering the new key on GitHub and removing the old one.

#### GitHub CLI login

`gh` keeps its OAuth token in plain text in `~/.config/gh/hosts.yml` (there is no keyring in the container). That
directory is the volume `gh-config`, so the login survives rebuilds and stays outside the workspace. Scopes are those
granted at login (`repo`, `gist`, `read:org`; no `workflow`).

`gh auth login` must not stay git's credential helper, because pushes then carry a token without the `workflow` scope:
run `git config --global --unset-all credential.https://github.com.helper` after a login.

Revoke the login with `gh auth logout`, or by deleting the volume (`docker volume rm familyhome-dev_gh-config`, then
rebuild), and on GitHub under *Settings -> Applications -> Authorized OAuth Apps -> GitHub CLI -> Revoke*.

#### Wayland socket

VS Code mounts its Wayland socket into containers by default. Recommended in your VS Code user settings:
`"dev.containers.mountWaylandSocket": false`, because the desktop runs via noVNC.

#### Testing on the phone

No Android emulator runs in the container, because it would need KVM.

The container has no access to the LAN (egress firewall, openspec/specs/dev-environment/spec.md). The phone is therefore always connected through the **adb server on the host**, via USB or wireless debugging:

1. On the host: `adb -a nodaemon server start` (for wireless debugging, first `adb pair <ip>:<pair-port>` and `adb connect <ip>:<port>` on the host).
2. In the container: `export ADB_SERVER_SOCKET=tcp:host.docker.internal:5037`, then `dotnet build src/FamilyHome.Client.Android -t:Install`.

`adb -a` listens on all interfaces of the host. The host firewall must block port 5037 from the LAN.

VS Code forwards ports only to `localhost` on the host, never to the LAN. The phone reaches the development server only through the development Caddy (mTLS, `.devcontainer/Caddyfile.dev`, the same rules as production) via `adb reverse tcp:8443 tcp:8443`. Port 5080 (plain HTTP, no client certificate) is never reachable from the phone or the network.

1. In the container: start the server (`dotnet run --project src/FamilyHome.Server`). It exports the family CA, which Caddy needs for the client certificates.
2. Caddy starts with the container and restarts by itself until the server has exported the family CA; nothing to do.
3. Once per container (Caddy creates a new local CA when its container is recreated): on the host, copy Caddy's local root CA out of its data directory and into the workspace container: `docker compose -p familyhome-dev cp caddy:/data/caddy/pki/authorities/local/root.crt caddy-root.crt`, then `docker compose -p familyhome-dev cp caddy-root.crt workspace:/home/vscode/.familyhome/dev-devices/caddy-root.crt`. Debug builds of the app trust this root for `localhost` only, inside the app; do not install it on the phone as a CA certificate (a user CA installed by earlier versions of this guide can be removed under Settings → Security → Encryption & credentials → User credentials).
4. On the host: `adb reverse tcp:8443 tcp:8443`. The app then reaches the server at `https://localhost:8443`.

**Development device (no enrollment yet).** `dotnet run --project src/FamilyHome.Server -- dev-device --name pixel --account "Parent A"` creates the account (if no active account has that name), its person and a device, and writes a device certificate of the family CA with its private key to `~/.familyhome/dev-devices/pixel.p12` (no password, mode 600; outside the repository, because the Security Gate reports private keys anywhere in the working copy). Options: `--role parent|child` (default parent) and `--out <dir>`. The command works only in the Development environment. The certificate is valid for 7 days; running the command again with the same name renews it and makes the old one invalid. Use the same `--account` for the phone and the desktop so they belong to one account. Debug builds of the app use it to sync with the development server (`https://localhost:8443`, through the development Caddy); release builds never do ([openspec/specs/client-dev-connection/spec.md](openspec/specs/client-dev-connection/spec.md)).

- **Desktop:** run the command with `--name desktop`; the app reads `~/.familyhome/dev-devices/desktop.p12` and `caddy-root.crt` (step 3) and shows "Synced" on the "More" tab.
- **Phone** (debug build installed, started once): copy both files into the app's private storage, in the container:

  ```bash
  adb exec-in "run-as app.familyhome sh -c 'mkdir -p files && cat > files/dev-device.p12'" < ~/.familyhome/dev-devices/pixel.p12
  adb exec-in "run-as app.familyhome sh -c 'cat > files/caddy-root.crt'" < ~/.familyhome/dev-devices/caddy-root.crt
  adb shell "run-as app.familyhome chmod 600 files/dev-device.p12 files/caddy-root.crt"
  adb shell "run-as app.familyhome ls -l files"
  ```

  Keep the outer double quotes: adb joins its arguments into one command line for the phone's shell, so without them
  `sh -c` gets only `mkdir` and the files never reach the app. The private key never lies in a shared folder of the
  phone, and `chmod 600` makes both files readable by the app only (the shell creates them readable for everyone).
  Restart the app after copying; the "More" tab then shows the sync status ("Synced" when the connection works). If
  it says "Not connected" after the app was reinstalled, check with the last command that both files are still there
  and copy them again. Why a sync fails ("Server not reachable", "Sync failed") is in the log of debug builds:
  `adb logcat -d | grep "FamilyHome:"`.

  If `adb devices` lists the phone twice with wireless debugging (once by IP, once by its mDNS name), add
  `-s <ip>:<port>` to every `adb` command. When `dotnet build -t:Install` fails ("Selected device is not running",
  "No available device"), build an APK with the assemblies inside and install it directly; without
  `-p:EmbedAssembliesIntoApk=true` the debug APK expects Fast Deployment and the app closes at once on start:
  `dotnet build src/FamilyHome.Client.Android -p:EmbedAssembliesIntoApk=true -o /tmp/apk`, then
  `adb -s <ip>:<port> install -r --user 0 /tmp/apk/app.familyhome-Signed.apk` (`--user 0` installs into the
  personal profile only, which matters on a phone with a work profile).

**Shopping list across devices.** With the phone and the desktop connected as above (same `--account`): on the "Lists" tab, press "Create shopping list" ("Einkaufsliste anlegen" in German) on one device (only once; the other device shows the same list after it syncs). Add an item on the phone; it appears on the desktop within a few seconds without pressing anything. Tick it off on the desktop and delete it on the phone; both changes show on the other device ([openspec/specs/shopping-list/spec.md](openspec/specs/shopping-list/spec.md)).

### GitHub-Repository und Regeln

Repository: <https://github.com/relexx/family-home> (öffentlich). Der Owner `relexx` ist in `.github/CODEOWNERS`, `deploy/.env.example` und den Badges eingetragen.

**Aktiv unter Settings → Code security:** Dependabot Alerts und Security Updates, Secret Scanning mit Push Protection, Private Vulnerability Reporting.

**Ruleset „Protect main“** (Settings → Rules):
- Änderungen nur per **Pull Request**; Löschen und Force-Push sind verboten, der Verlauf bleibt linear.
- **Signierte Commits** auf `main`. Erlaubt ist nur **Squash-Merge**; den Squash-Commit signiert GitHub selbst, sodass auch PRs mit unsignierten Einzelcommits gemergt werden können.
- **No required review:** FamilyHome currently has a single maintainer, so the controls are the required checks and the owner's merge. Comment threads must be resolved, and reviews are dismissed on new pushes. As soon as there is a second maintainer, a CODEOWNER review becomes required.
- Repo admins may bypass the ruleset **only through a PR**. Direct pushes to `main` stay blocked, also for admins.
- **Pflicht-Checks**, und der PR muss auf dem aktuellen Stand von `main` sein:
  - Build (analyzers as errors), format, audit, test und Android APK (debug);
  - Secrets (gitleaks), Semgrep, Workflows (zizmor, actionlint), Dockerfiles and scripts (hadolint, ShellCheck);
  - CodeQL (C# und Actions), Dependency Review;
  - **DCO**: Jeder Commit braucht `Signed-off-by` mit der Autor-E-Mail (`git commit -s`). Bots wie Dependabot sind ausgenommen.
- **Auto-Merge** ist erlaubt. Dependabot patch updates are merged automatically **as soon as all required checks are green**; minor and major updates are merged by hand.

**Environment `release`** (Settings → Environments): the owner is the required reviewer (self-review allowed, otherwise a single maintainer could never release), admins cannot bypass the approval, and deployments are allowed only from tags `v*`.

**Tag rulesets for `v*`** (Settings → Rules), split in two because a bypass always applies to a whole ruleset:
- „Immutable release tags“: release tags cannot be deleted or moved, without exception. A wrong tag stays; the fix is a new version.
- „Release tags by admins only“: only repo admins can create release tags.

**Still to do: secrets in the environment `release`** (only by the owner, never through the DevContainer):
- `ANDROID_KEYSTORE_BASE64`, `ANDROID_KEY_ALIAS`, `ANDROID_KEYSTORE_PASS`;
- `UPDATE_MANIFEST_ED25519_PEM`, erzeugt mit `openssl genpkey -algorithm ed25519`. Der öffentliche Teil kommt in die App.

### Selbst hosten (Entwurf)

Voraussetzungen:
- ein Rechner mit Docker (amd64 oder arm64, also auch NAS oder Raspberry Pi);
- eine Domain bzw. DynDNS;
- Portfreigabe 443 und 80 auf diesen Rechner.

Ein VPN ist **nicht** nötig. Caddy holt automatisch ein Let's-Encrypt-Zertifikat und lässt nur Geräte mit gültigem Gerätezertifikat eurer Familie durch (mutual TLS). Ohne Zertifikat sind nur die Ersteinrichtung (bis sie erledigt ist), der Beitritt per Einladung, die Wiederherstellung eines Kontos und eine statische Datei für Passkeys erreichbar.

**Tipps für die Einrichtung:**
- Wählt einen Hostnamen, der nichts über eure Familie verrät (nicht „mueller-familie.…“). Jedes Let's-Encrypt-Zertifikat wird mit dem Hostnamen öffentlich protokolliert (Certificate Transparency).
- `deploy/.env` enthält Passwörter: Besitzer root, Rechte `600`. Wer in der Gruppe `docker` ist, hat faktisch Root-Rechte auf dem Rechner.
- Bis die verschlüsselten Backups kommen (Phase 1), legt `update.sh` unverschlüsselte Datenbank-Sicherungen in `deploy/backups` ab: Verzeichnis nur für root (`700`).

```bash
cd deploy && cp .env.example .env && ./update.sh
```

`update.sh` rollt das Server-Image nur aus, wenn die cosign-Signatur aus genau diesem Repository stammt. Nach dem Rollout prüft es den Healthcheck und rollt bei einem Fehlschlag automatisch zurück. Richtet es als täglichen systemd-Timer ein. Details stehen in [docs/SECURITY-CONCEPT.md](docs/SECURITY-CONCEPT.md), Kap. 3 und 5.2.
