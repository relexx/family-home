# FamilyHome – Bedrohungsmodell (STRIDE)

As of 2026-12-07 · Updated on **every** architecture or interface change ([openspec/specs/contribution-workflow/spec.md](../openspec/specs/contribution-workflow/spec.md)).

## Vertrauensgrenzen

```
[Internet] ─TB1─ [Caddy: TLS + Gerätezertifikat] ─TB2─ [Server (internes Netz)] ─TB3─ [PostgreSQL (internes Netz)]
                                                          ├─TB4─ [externe CalDAV/CardDAV/ICS-Server]
                                                          └─TB11─ [Heimnetz / Docker-Host (SSRF)]
[App-Prozess] ─TB5─ [Android Keystore / SQLCipher-DB]     [GitHub CI] ─TB6─ [GHCR / Releases] ─TB7─ [update.sh / Updater]
[App-Prozess] ─TB8─ [Android-System: Benachrichtigungen, Tastatur, Widgets, Export-Dateien, andere Apps]
[Gerät] ─TB9─ [Personen im Haushalt mit Zugriff auf das Gerät bzw. die Display-PIN]
[Server] ─TB10─ [Host und Betreiber: Volumes, Backups, .env, Docker]
[DevContainer: Claude, AI workers, project code, dependencies] ─TB12─ [Host, LAN, Internet]
```

## Datenklassen

| Klasse | Beispiele | Schutz |
|---|---|---|
| **Besonders schützenswert** | Gesundheitsdaten (Allergien, auch von Freunden der Kinder; Impfungen, Blutgruppe), Notfallkarte, private Listen und Termine, Tagesabläufe und Aufenthaltsorte von Kindern (Termine mit Ort, Fahrdienst), Ortsdaten für Ortserinnerungen, Wertsachen und ihr Ort („Wo ist was?“) | Sichtbarkeit pro Objekt, Feldverschlüsselung auf dem Server (Gesundheit, Notfallkarte), `FLAG_SECURE`, kein Inhalt auf dem Sperrbildschirm, private Daten nie zu externen DAV-Anbietern, Ortsdaten nur auf dem Gerät |
| **Sensibel** | Kalender und Listen der Familie, People-Graph (Kontaktdaten Dritter), Fotos, Audit-Log | mTLS, Rechte auf dem Server, SQLCipher, EXIF-Entfernung, verschlüsselte Backups |
| **Geheim (Schlüsselmaterial)** | Familien-CA, Data-Protection-Schlüsselring, DAV-Passwörter, Wiederherstellungscodes, Release- und Manifest-Signaturschlüssel | Data Protection, Hash statt Klartext, GitHub-Environment `release`, nie an Clients bzw. ins Repo |
| **Normal** | Kategorien, Einstellungen, Feiertage | Rechte auf dem Server |

## Risiken

| # | Grenze | STRIDE | Bedrohung | Gegenmaßnahme | Status |
|---|---|---|---|---|---|
| 1 | TB1 | S | A foreign device poses as a family device | mTLS with a device certificate of the family CA, key not exportable in the Keystore | Phase 0 (walking skeleton: debug builds use the `dev-device` key from a file until enrollment, [client-dev-connection](../openspec/specs/client-dev-connection/spec.md)) |
| 2 | TB1 | D | Überlastung bzw. Brute Force auf Join-, Setup- und Wiederherstellungs-Endpunkt | Join nur bei offener Einladung, Rate Limit pro IP **und** global pro Einladung bzw. Code, Einmal-Code mit hoher Entropie, Bestätigung durch Eltern | teilweise (Rate Limit pro IP umgesetzt) |
| 3 | TB2 | S/E | A forged certificate or forwarded header bypasses mTLS | Server only in the internal network; header accepted only from the fixed proxy IP (the filter runs before `UseForwardedHeaders`); Caddy overwrites it, checked in CI against both Caddyfiles (`scripts/test-caddy.sh`); the server checks the certificate again against the CA and the device table | **implemented + tested** |
| 4 | TB2 | E | Kind ändert fremde Termine oder Notfallkarte | `PermissionRules` pro Objekt, Endpunkt-Inventar-Test, Rechte-Matrix-Tests | teilweise |
| 5 | TB3 | T/I | SQL-Injection | Nur EF Core/parametrisiert; `FromSqlRaw`/`ExecuteSqlRaw` verboten (BannedApiAnalyzers); App-Rolle ohne DDL | teilweise (Analyzer umgesetzt, getrennte DB-Rollen offen) |
| 6 | TB4 | I/T | Bösartige iCal/vCard-Antwort (Parser-Exploit, riesige Antwort) | Größen- und Zeitlimits, Fuzzing, keine Ausführung von Inhalten | Phase 1 |
| 7 | TB4 | I | Abfluss von DAV-Passwörtern | Data-Protection-Verschlüsselung, nie an Clients, Step-up zum Ansehen | Phase 1 |
| 8 | TB5 | I | Stolen phone | SQLCipher, Keystore, remote device lock, local wipe on lock, short certificate lifetime (7 days) | Phase 1 (walking skeleton: the local database is unencrypted SQLite and holds no real data; the encrypted database 8b943d5b is required before real family data) |
| 9 | TB6 | T | Kompromittierte Abhängigkeit oder Action | Lock-Dateien, Source Mapping, SHA-gepinnte Actions, zizmor, Dependency Review, NuGet-Audit | **umgesetzt** |
| 10 | TB7 | T | Gefälschtes Server-Image oder gefälschte APK | cosign-Prüfung gegen die Workflow-Identität, Ed25519-Manifest, Android-Signaturprüfung, Signatur-Fingerabdruck veröffentlicht | teilweise |
| 11 | alle | R | Bestreiten kritischer Aktionen | Audit-Log (nur anhängen, ohne Inhalte) mit Gerät und Account | Phase 0 |
| 12 | TB2 | I | Another account (parents too) reads a private list or a private event through pull, search or a calendar link | `Private` takes precedence over the role in `PermissionRules`; pull filters by visibility; revocation when visibility changes; permission matrix tests, positive and negative | partially (pull filter implemented for lists and items: [openspec/specs/sync/spec.md](../openspec/specs/sync/spec.md); revocation on visibility change open) |
| 13 | TB10 | I | Server-Betreiber bzw. Backup liest private Daten | Betreiber ist die Familie selbst: dokumentiertes Restrisiko; Ende-zu-Ende-Verschlüsselung offen (SPECIFICATION.md Kap. 11) | offen |
| 14 | TB5 | I | Ortsdaten (Bewegungsprofil) verlassen das Gerät | Orte nur lokal in SQLCipher, nicht im Sync, `allowBackup=false`, Berechtigung nur bei Nutzung | Phase 3 |
| 15 | TB8 | I | Exportierte Liste liegt unverschlüsselt außerhalb der App | Step-up, Hinweis vor dem Export, nur sichtbare Daten, SAF statt Speicher-Berechtigung, Audit-Log | Phase 1 |
| 16 | TB2 | S/I | Admin setzt ein fremdes Konto zurück bzw. legt ein Gerät dafür an und liest dessen private Daten | Admin-Zurücksetzen nur ohne aktive Geräte des Kontos (R1) und nur als Präsenz-Zeremonie; Alarm an alle Admins, Audit-Log, Banner beim nächsten Gerät (R4); Einladungen legen nur neue Konten an. Restrisiko dokumentiert (SECURITY-CONCEPT.md Kap. 1) | Phase 0 |
| 17 | TB2 | E/D | Ein Elternteil bzw. Admin entfernt, entmachtet oder sperrt das andere still aus (z. B. bei einer Trennung) | Bestätigung oder 72 h Wartefrist mit Widerspruchsrecht, auch beim Entzug des Admin-Rechts; Wiederfreischaltung gesperrter Geräte per Passkey (7 Tage); Audit-Log für alle Admins, nicht löschbar | Phase 1 |
| 18 | TB9 | S | Mitbewohner kennt die Display-PIN und besteht damit Step-up bzw. öffnet die App | App-Sperre für Eltern standardmäßig an; private Inhalte und Notfallkarte wahlweise nur mit `BIOMETRIC_STRONG` | Phase 1 |
| 19 | TB9 | S | Wiederherstellungscode auf Papier wird von Mitbewohnern benutzt | Hat das Opfer aktive Geräte, müssen diese zustimmen (R1, ohne Antwort 7 Tage); sonst 72 h Frist mit Einspruch der Admins; einmalig nutzbar, Neuausstellung | Phase 0 |
| 20 | TB1 | S | Abgefangene Einladung (Screenshot im Messenger, abfotografierter QR-Code), Wettlauf mit dem echten Gerät | Sechsstelliger Vergleichscode, den die bestätigende Person eintippt (3 Versuche), Fehlversuchsgrenze pro Einladung, Name durch den Einladenden festgelegt, Einladung bleibt nach Ablehnung verbraucht, `FLAG_SECURE` auf dem QR-Code | Phase 0 |
| 21 | TB2 | T/E | Patch ändert Besitz- oder Strukturfelder (`CreatedBy`, `ListId`, `Visibility`) und übernimmt bzw. verschiebt fremde Objekte | Server setzt Besitz- und Metadaten selbst; Rechteprüfung auf altem und neuem Zustand | Phase 0 |
| 22 | TB2 | I | Abgeleitete Daten verraten private Inhalte (Einkaufshistorie, Vorschläge, Fortschritt im verknüpften Termin, Kategorienamen) | Historie getrennt nach Sichtbarkeit; Verknüpfungen nur für den Besitzer; Hinweis „Kategorien sind familienweit“ | Phase 1 |
| 23 | TB8 | I | Inhalte auf Sperrbildschirm, in Tastatur-Apps, Widgets, Screenshots und der App-Übersicht | `VISIBILITY_PRIVATE`, `IME_FLAG_NO_PERSONALIZED_LEARNING`, keine privaten Inhalte in Widgets, `FLAG_SECURE` | Phase 1 |
| 24 | TB8 | T | Overlay bzw. Tapjacking bei Bestätigungen (Beitritt, Step-up, Wiederherstellung) | `filterTouchesWhenObscured` | Phase 0 |
| 25 | TB4 | I | Externer CalDAV-Anbieter erhält private, `ParentsOnly`- oder Kinderdaten (Personen, Fahrdienst) | Private und `ParentsOnly`-Objekte nie extern; `X-FAMILYHOME-*` nur auf Wunsch pro Quelle (Standard aus); Hinweis beim Einrichten | Phase 1 |
| 26 | TB11 | I/E | SSRF über DAV- und ICS-URLs ins Heimnetz (Router, NAS) oder auf Docker-Host und DB | Nur `https`; private, Loopback- und Link-Local-Ziele gesperrt, Freigabe nur ausdrücklich mit Step-up; Prüfung der aufgelösten IP bei jeder Verbindung und Weiterleitung | Phase 1 |
| 27 | TB1 | I | Auffinden über Certificate-Transparency-Logs und `assetlinks.json`, danach Massenausnutzung einer Lücke bei allen Familien | Nicht sprechender Hostname bzw. Wildcard-Zertifikat empfohlen; minimale öffentliche Fläche; schnelle, automatische Updates | laufend |
| 28 | TB10 | I | Klartext-Backups auf dem Host; Data-Protection-Schlüsselring liegt neben der DB | Bis Phase 1: Rechte `700`/`600` und Rotation; Phase 1: restic-Verschlüsselung; Restrisiko „ganzer Host“ dokumentiert | teilweise |
| 29 | TB7 | T | Kompromittiertes `main` bzw. Maintainer-Konto rollt ein Schad-Image an alle Familien aus | Gestaffelter Rollout (48 h, außer `security`), Hardware-Schlüssel für das Maintainer-Konto, Environment-Freigabe | Phase 1 |
| 30 | TB7 | D | Sicherheits-Patches bleiben aus, weil der wöchentliche Build scheitert | Alarm bei rotem Build; Hinweis in der App, wenn das Server-Image älter als 14 Tage ist | Phase 1 |
| 31 | TB10 | T/D | Rollback eines Updates läuft auf einem neueren DB-Schema bzw. verliert Daten | Abwärtskompatible Migrationen (expand/contract) oder Rücksicherung der DB beim Rollback | Phase 1 |
| 32 | TB5 | I | Gesperrtes Gerät behält seine lokalen Daten | Lokale Löschung bei `DeviceRevoked`; optional nach n Tagen ohne Sync | Phase 1 |
| 33 | TB8 | E | Intent-Injection über die Linkliste | Nur `https` und Start per Paketname, keine freien Intent-URIs; Links nur durch Eltern | Phase 2 |
| 34 | TB8 | I | GPS-Position in Fotos (EXIF); Memorizer als Einbruchskarte | EXIF-Entfernung beim Speichern; Sichtbarkeit pro Ort und Gegenstand; QR-Etiketten nur mit zufälliger ID | Phase 3 |
| 35 | TB2 | D | Notfallkarte im Notfall ohne Netz nicht verfügbar | Lokales Öffnen per Biometrie bzw. Gerätesperre, Audit-Log wird nachgetragen | Phase 3 |
| 36 | TB7 | T | Manifest-Signaturschlüssel gestohlen, Schadupdate an alle Direct-Nutzer | Schlüssel nur im Environment `release` mit Pflicht-Freigabe; Ersatzschlüssel in der App für die Rotation | Phase 1 |
| 37 | TB9 | I | Gemeinsames Gerät (Küchen-Tablet) oder geteiltes Elternkonto zeigt persönliche Daten | Gerätetyp „gemeinsam“ mit festen Rechten (nur `Family`-Daten); Gastrolle als offener Punkt | Phase 2 |
| 38 | TB2 | I | Nebenkanal: Zeitpunkt und Menge privater Änderungen sind über `Seq`-Sprünge und `ChangesAvailable` erkennbar | Akzeptiertes Restrisiko (keine Inhalte); optional Signal nur an Geräte, die die Änderung sehen dürfen | akzeptiert |
| 39 | TB2 | E | Ausscheidendes Mitglied (Auszug, Trennung) behält Zugriff oder hinterlässt private Daten ohne Regel | Deaktivierung entzieht sofort, Geräte löschen lokal; private Daten 30 Tage später gelöscht, vorher Export durch die Person | Phase 1 |
| 40 | TB9 | D | Dieb oder Finder des verlorenen Handys blockiert mit der bekannten Display-PIN eine legitime Wiederherstellung | Zustimmen, Ablehnen, Abbrechen nur mit Passkey bzw. `BIOMETRIC_STRONG` (R3); Admin sperrt das verlorene Gerät | Phase 0 |
| 41 | TB2 | S/E | Admin sperrt zuerst alle Geräte des Opfers und setzt dann dessen Konto zurück | 7 Tage keine Wiederherstellung nach Sperrung durch einen anderen (R2); Opfer kann in dieser Zeit selbst freischalten; Benachrichtigung beim nächsten Sync | Phase 0 |
| 42 | TB2 | D | Böswilliger Admin blockiert die Wiederherstellung eines anderen dauerhaft per Einspruch | Derselbe Admin kann 30 Tage lang nicht erneut Einspruch erheben; danach nur ein anderer Admin; Host-Konsole als Ausweg | Phase 0 |
| 43 | TB2 | S | Wiederherstellung läuft ungesehen ab, weil das Opfer offline ist (kein Push-Dienst) | Bei aktiven Geräten Zustimmung nötig bzw. 7 Tage ohne Antwort (R1); Einspruch der Admins; ab Phase 2 optional E-Mail bzw. ntfy/UnifiedPush (nur Benachrichtigung) | Phase 0 / 2 |
| 44 | TB9 | S | Synchronisierter Passkey über ein gemeinsam genutztes Google- bzw. Passwortmanager-Konto | Stufe 0 braucht Bestätigung durch ein aktives Gerät oder einen Admin; Hinweis beim Anlegen; Richtlinie „nur gerätegebunden“ (Flag „Backup Eligible“) | Phase 0 / 2 |
| 45 | TB2 | E | Admin-Rechte auf einem gestohlenen, entsperrten Handy | Frisches Step-up mit Passkey bei jeder Admin-Aktion; App-Sperre | Phase 0 |
| 46 | TB2 | I | Reines Admin-Konto (z. B. externe Betreuungsperson) liest Familieninhalte oder richtet Datenabfluss ein | Reine Admin-Konten erhalten über die API keine Inhalte und dürfen keine Quellen bzw. Exporte anlegen (Rechte-Matrix-Tests); Host-Zugriff bleibt Restrisiko (#13) | Phase 0 |
| 47 | TB2 | T/E | Schutzmaßnahmen werden über die Sicherheitsrichtlinie abgeschaltet und sofort ausgenutzt | Lockerung erst nach Frist mit Benachrichtigung und Widerspruch aller Admins; feste Untergrenzen (SPECIFICATION.md Kap. 5.5) | Phase 2 |
| 48 | TB1 | D | Spam-Wiederherstellungsanfragen zur Belästigung oder Verschleierung | Höchstens eine offene Anfrage und drei pro Woche pro Konto (R7), zusätzlich Rate Limits pro IP und global | Phase 0 |
| 49 | TB9 | S | Präsenz-Zeremonie wird ohne die Person durchgeführt (Admin scannt mit eigenem Zweitgerät) | Technisch nicht verhinderbar; Alarm an alle Admins, Audit-Log, Banner beim nächsten Gerät des Opfers (R4); nur ohne aktive Geräte möglich | akzeptiert (erkannt) |
| 50 | TB5 | S | Schadcode im App-Prozess (z. B. kompromittierte Abhängigkeit) nutzt den Gerätesschlüssel, der für den Hintergrund-Sync ohne Nutzer-Authentisierung freigegeben ist | Schlüssel nicht exportierbar; Sperren wirkt sofort; Zertifikat 7 Tage; kritische Aktionen nur mit Step-up per Passkey (UV) | akzeptiert |
| 51 | TB8 | S | Fremde App registriert `familyhome://` und fängt einen Einladungslink samt Code ab | Code nur über den In-App-Scanner bzw. die Eingabe in der App, nie aus einem Link; Vergleichscode und verbrauchte Einladung machen einen Wettlauf sichtbar | Phase 0 |
| 52 | TB1 | I | Jeder TLS-Client erfährt den Namen der Familien-CA (Caddy sendet ihn im Handshake) | Neutraler CA-Name mit zufälliger Kennung, kein Familienname | Phase 0 |
| 53 | TB6 | T | Release aus einem Tag auf einem nicht geprüften Commit | Release-Job bricht ab, wenn der Tag-Commit nicht auf `main` liegt; Environment-Freigabe; Egress-Sperre im Release-Job | Phase 0 |
| 54 | TB2 | E | Unbestätigtes Gerät erreicht Inhalte über einen falsch konfigurierten Endpunkt | Default-Policy verlangt ein bestätigtes Gerät; Inventar-Test für Ausnahmen; Zertifikat des wartenden Geräts gilt nur 48 h | Phase 0 |
| 55 | TB12 | I | Prompt injection or a malicious dependency makes an AI worker or build code send source code, the commit signing key or the Claude login to an attacker | Egress firewall: deny by default, allow list of domains plus GitHub ranges, no LAN, no IPv6, host only on ports 5037/47831; self-test at start and after every refresh (every 15 min, same domain list, rules untouched), `post-start.sh` waits for it; Claude Code without telemetry and error reports. Remaining risk: DNS tunnelling via Docker's resolver, exfiltration through allowed services (GitHub, npm, PyPI); the refresh trusts DNS as much as the start does | implemented (openspec/specs/dev-environment/spec.md) |
| 56 | TB12 | E | Code in the container escapes to the host or switches the firewall off | No Docker socket, no `sudo`, not privileged; firewall script root-owned in the image; its refresh loop runs as root as the container's main process, and the container stops if it dies; processes started as root use a PATH without user-writable directories; `devcontainer.yml` checks all of this. Wayland socket disabled in the VS Code user settings (owner) | implemented (openspec/specs/dev-environment/spec.md) |
| 57 | TB12 | T | Tampered Security Gate scanners report a false green | Scanners copied from images pinned by digest into root-owned paths; same versions as in `security-lint.yml` (checked by `devcontainer.yml`); the CI runs the gate again as required checks | implemented |
| 58 | TB12 | S | Someone who controls the owner's claude.ai account steers an AI session in the DevContainer via Remote Control | Only the owner's own account; the session stays inside the container's limits (egress firewall, no `sudo`, no Docker socket, permission prompts); merges still need the required checks and the owner. Trusted Devices not usable because telemetry stays off (owner's decision 2026-12-05). Remaining risk: a taken-over claude.ai account; the owner protects it with a passkey or second factor | accepted |
| 59 | TB5 | S/I | Development trust or key of debug builds (Caddy's local root, the `dev-device` key file) reaches a release build or a family phone | The whole file path and its registration are compiled only in debug builds (release check: no file names in the Release assembly); the root is trusted only inside the app and only for `localhost`; dev certificates are valid for 7 days; releases are built in Release by CI ([client-dev-connection](../openspec/specs/client-dev-connection/spec.md)) | **implemented** |
