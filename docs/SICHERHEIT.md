# FamilyHome – Sicherheit, Aktualität & Prüfroutinen

Stand: 2026-12-03 · Status: **Entwurf zur Review** · ergänzt [SPEZIFIKATION.md](SPEZIFIKATION.md) (Kap. 5)

Leitlinie: **Zero Trust.** Kein Netz, kein Gerät und keine Komponente gilt als vertrauenswürdig, nur weil sie „drinnen“ ist. Jede Anfrage wird mit Gerät, Person und Recht geprüft. Alles wird automatisch aktuell gehalten, und jede Änderung durchläuft das **Security Gate** (Kap. 7), bevor sie auf Server oder Geräte gelangt.

**Betriebsmodell:** FamilyHome ist **Open Source (Apache-2.0)**. Jede Familie betreibt **ihren eigenen Server** (eine Familie pro Server) aus dem offiziellen, signierten Docker-Image. Die App ist kostenlos (Play Store, GitHub Releases), freiwillig unterstützt per Patreon. Ein zentrales Hosting gibt es in Version 1 nicht.

Das hat zwei Folgen für die Sicherheit:
1. Die Server laufen **bei Fremden, in unbekannten Netzen und in unterschiedlichen Versionen**. Sichere Voreinstellungen, die sich nicht abschalten lassen, und Selbst-Updates sind deshalb wichtiger als Konfigurierbarkeit.
2. Der Code ist öffentlich. Sicherheit darf **nie** auf Geheimhaltung des Codes beruhen, sondern nur auf Schlüsseln.

---

## 1. Bedrohungsmodell (kurz)

| Was schützen wir? | Gegen wen/was? |
|---|---|
| Kinderdaten (Termine, Orte, Kontakte, Allergien, Notfallkarte), private Listen und Termine, Tagesabläufe, Wertsachen und ihr Ort, DAV-Zugangsdaten | Angreifer aus dem Internet (der Server ist öffentlich erreichbar), verlorene oder gestohlene Handys, kompromittierte Abhängigkeiten (Supply Chain), Fehlkonfiguration durch Selbst-Hoster, Fehler im eigenen Code, **und Personen aus dem eigenen Haushalt:** neugierige Kinder, Mitbewohner mit Kenntnis der Display-PIN, getrennte oder übergriffige Partner, Gäste und Betreuer |
| Integrität von App und Server-Image | Gefälschte APKs oder Images, gekaperter Build, manipulierte Update-Quelle |
| Verfügbarkeit / Daten | Ausfall, Ransomware, versehentliches Löschen |

**Bewusst nicht im Scope:** Ende-zu-Ende-Verschlüsselung gegenüber dem eigenen Server. Der Server muss die Daten lesen können, um mit CalDAV zu synchronisieren. Er gehört der Familie selbst. Besonders sensible Felder werden zusätzlich auf Feldebene verschlüsselt (Kap. 4). **Restrisiken:** Wer den Server betreibt (meist ein Elternteil, ggf. eine Person mit reinem Admin-Konto), kann technisch auch private Listen und Termine anderer lesen. Ein Admin kann ein Konto über das Zurücksetzen übernehmen. Das lässt sich nicht verhindern, sondern nur erschweren und sichtbar machen (Kap. 2.2). Wer das entsperrte Handy und die Display-PIN einer Person hat, ist für das System diese Person, solange keine starke Biometrie verlangt wird. Ob private Inhalte Ende-zu-Ende verschlüsselt werden, ist ein offener Punkt (SPEZIFIKATION.md Kap. 11).

Das Bedrohungsmodell wird bei **jeder Architekturänderung** fortgeschrieben (STRIDE-Tabelle in `docs/THREAT-MODEL.md`, Kap. 7.1).

---

## 2. Identität & Zugriff (Zero Trust)

### 2.1 Gerätezertifikate statt Tokens
- **Familien-CA:** Jeder Server erzeugt bei der Ersteinrichtung eine **eigene Zertifizierungsstelle** (ECDSA P-256, nur für Geräte-Zertifikate, `pathLen=0`). Der private CA-Schlüssel liegt verschlüsselt (Data Protection) auf dem Server und verlässt ihn nie.
- **Beitritt:**
  - Das Gerät erzeugt ein Schlüsselpaar im **Android Keystore** (hardwaregestützt, StrongBox wenn vorhanden, nicht exportierbar) und sendet nur eine Zertifikatsanfrage (CSR).
  - Der Server stellt ein **kurzlebiges Gerätezertifikat** aus (7 Tage). Die App erneuert es automatisch über die bestehende, bereits authentifizierte Verbindung.
- **Jede Verbindung ist mutual TLS:** Der Reverse Proxy (Caddy) fordert im TLS-Handshake ein Gerätezertifikat an und prüft es gegen die Familien-CA (`client_auth` mit `verify_if_given`). Ohne Zertifikat gelingt der Handshake zwar, damit die öffentlichen Endpunkte erreichbar bleiben; jede andere Anfrage beendet aber **der Proxy selbst** (`abort`), sie erreicht den Server-Code nie (Ausnahmen: Kap. 3.1). Eine strengere Variante mit eigenem Hostnamen für die öffentlichen Endpunkte und `require_and_verify` für alles andere bleibt möglich.
- **Keine Bearer-Tokens:** Die Identität ist das Zertifikat. Es gibt kein Access- oder Refresh-Token, das man abgreifen oder wiederverwenden könnte. SignalR nutzt dieselbe mTLS-Verbindung.
- **Kontinuierliche Prüfung im Server:**
  - Bei jeder Anfrage prüft der Server das weitergereichte Zertifikat erneut gegen die Familien-CA.
  - Er prüft außerdem den Fingerabdruck gegen die Gerätetabelle: Gerät aktiv? Account aktiv? Rolle aktuell?
  - **Sperren wirkt sofort.** Die SignalR-Verbindung wird getrennt, und die nächste Anfrage scheitert.
- **Key Attestation:** Beim Beitritt prüft der Server die Android-Attestierungskette. Damit ist belegt, dass der Schlüssel in Hardware liegt. Ergebnis und Sicherheitsstufe werden pro Gerät angezeigt. Die Sicherheitsrichtlinie kann „nur hardwaregestützte Geräte“ erzwingen. Der Server kennt die aktuellen und die rotierten Attestation-Root-Zertifikate von Google und prüft die Widerrufsliste für Attestierungsschlüssel. Er lädt dafür nur die öffentliche Liste (über `IHttpClientFactory`) und sendet keine Gerätedaten.
- **Fallback, falls ein Spike in Phase 0 zeigt, dass mTLS mit Keystore-Schlüsseln unter .NET Android nicht zuverlässig funktioniert:** signierte Anfragen nach dem DPoP-Prinzip (RFC 9449) mit demselben Keystore-Schlüssel. Technischer Hinweis: Der Weg führt über `AndroidMessageHandler` mit eigener `SSLSocketFactory`/`KeyManager`. SignalR läuft über Server-Sent Events statt WebSockets, weil der managed WebSocket-Stack keine Keystore-Schlüssel verwenden kann.

### 2.2 Personen-Authentifizierung: Passkeys
- **Alle Accounts, Eltern wie Kinder, melden sich mit einem Passkey an** (FIDO2 über Android Credential Manager, Fido2NetLib auf dem Server).
- **Ausnahme Kinder:** Eltern können den Passkey pro Kind **deaktivieren** (z. B. für jüngere Kinder ohne Displaysperre). Dann bindet allein die von Eltern bestätigte Einladung das Gerät. Ein neues Gerät braucht dann immer eine neue Einladung, optional mit einer App-PIN.
- **Wofür der Passkey gebraucht wird:**
  1. beim Beitritt bzw. bei der Anmeldung eines neuen Geräts;
  2. als **Step-up** vor kritischen Aktionen: Geräte hinzufügen oder entfernen, Rollen ändern, DAV-Zugangsdaten ansehen oder ändern, Notfallkarte öffnen, Export, Passkey-Pflicht eines Kindes abschalten;
  3. als **App-Sperre**: Für Eltern standardmäßig an, für Kinder optional. Private Inhalte und die Notfallkarte lassen sich so einstellen, dass sie nur starke Biometrie öffnet, nicht die Display-PIN; denn Passkey und Step-up nutzen die Displaysperre, und die kennen Partner und ältere Kinder oft.
- **Wie Step-up technisch funktioniert** (ohne Token, ohne Sitzung):
  - Der Server erzeugt eine Challenge, gebunden an Gerät, Konto, Aktion, Ressource und den SHA-256 des Request-Bodys (2 min, einmalig).
  - Die signierte Antwort des Passkeys reist im Header der kritischen Anfrage mit. Bestätigt wird also genau das, was ausgeführt wird; ein manipulierter Client kann die Parameter nicht nachträglich tauschen.
  - Verlangt wird immer User Verification. Ein zurückgedrehter Signaturzähler wird abgelehnt und gemeldet; Zähler 0 (synchronisierte Passkeys) ist erlaubt.
  - Der Passkey-Dialog des Systems zeigt nur die Domain. Deshalb zeigt die App **vorher** einen eigenen Bestätigungsdialog mit dem, was freigegeben wird („Einladung anlegen“, „Gerät bestätigen“ …). Der Text stammt aus einer **lokalen Liste** bekannter Aktionen, nie vom Server; eine unbekannte Aktion bricht ab. Der Dialog nutzt `filterTouchesWhenObscured`.
- **User Handle:** Der Passkey kennt das Konto nur über 32 Zufallsbytes, nicht über die Konto-ID (die GUID v7 enthält den Erstellungszeitpunkt). Bei jedem Zurücksetzen wird ein neuer Wert erzeugt, alte Passkeys passen dann nicht mehr. Im Passwortmanager erscheint nur der Anzeigename, kein Familienname, weil synchronisierte Passkeys beim Cloud-Anbieter liegen.
- **Passkeys bei Selbst-Hosting:** Die Relying-Party-ID ist die Domain des Familien-Servers. Der Server liefert dazu automatisch `/.well-known/assetlinks.json` mit den Signatur-Fingerabdrücken der offiziellen App-Builds (Play- und GitHub-Signatur).
- **Admin ist ein Zusatzrecht, kein eigener Zugang** (SPEZIFIKATION.md Kap. 5.1):
  - Jede Admin-Aktion verlangt ein frisches Step-up mit Passkey. Admin-Rechte nützen auf einem gestohlenen, entsperrten Handy also nichts.
  - Kinder sind nie Admin. Reine Admin-Konten (ohne Familienrolle) erhalten keine Inhalte.
  - Grenze, ehrlich benannt: Wer Konten zurücksetzen darf, kann ein Konto übernehmen. Deshalb ist das Zurücksetzen an die Regeln der Wiederherstellung gebunden und immer für alle Admins sichtbar.
- **Kein Passwort-Login. Wiederherstellung in Stufen** (SPEZIFIKATION.md Kap. 5.4). Eine einheitliche Wartefrist mit Benachrichtigung schützt nur, wenn das Opfer noch ein Gerät hat, das in der Frist online kommt. Ohne Push-Dienst ist das nicht garantiert, und bei echtem Totalverlust bekommt niemand die Nachricht. Deshalb:
  - **Stufe 0:** neues Gerät mit vorhandenem (auch synchronisiertem) Passkey. Bestätigung per Vergleichscode am eigenen aktiven Gerät, sonst durch einen Admin.
  - **Stufe 1:** neuer Passkey auf einem eingeschriebenen Gerät, Step-up damit erst nach 24 h.
  - **Stufe 2a:** Admin-Zurücksetzen nur ohne aktive Geräte und nur als Präsenz-Zeremonie (QR + Vergleichscode, Person legt den Passkey selbst an).
  - **Stufe 2b:** Wiederherstellungscode mit 72 h Frist; Admins dürfen Einspruch erheben.
  - **Stufe 3:** Host-Konsole.
  - **Feste Regeln:**
    - R1: Aktive Geräte des Kontos müssen zustimmen oder ablehnen; ohne Antwort 7 Tage.
    - R2: 7 Tage keine Wiederherstellung nach Sperrung durch einen anderen.
    - R3: Ablehnen und Abbrechen nur mit Passkey bzw. `BIOMETRIC_STRONG`, nie mit der Display-PIN.
    - R4: Bei Ausführung werden alle alten Passkeys und Geräte widerrufen, ein neuer Code wird ausgestellt, und das nächste Gerät zeigt ein Banner.
    - R7: Grenzen pro Konto.
  - Der Code ist einmalig nutzbar, wird als Hash gespeichert und nach Gebrauch neu ausgestellt.
  - Synchronisierte Passkeys erkennt der Server am WebAuthn-Flag „Backup Eligible“. Die Richtlinie kann sie ausschließen.
  - Benachrichtigungen kommen nur beim Sync an. Ab Phase 2 gibt es optional E-Mail (eigener SMTP) bzw. ntfy/UnifiedPush, **nur als Benachrichtigung**, nie als Weg zur Wiederherstellung.
- **Gleichberechtigte Eltern und Admins:**
  - Ein Elternteil entfernen oder herabstufen oder einem Admin das Admin-Recht entziehen geht nur mit Bestätigung des Betroffenen oder nach 72 Stunden Wartefrist ohne Widerspruch.
  - Sperrt jemand ein Gerät eines anderen Erwachsenen, kann dieser es 7 Tage lang mit seinem Passkey wieder freischalten.
  - Damit lässt sich niemand, z. B. bei einer Trennung, still aussperren.
- **Sicherheitsrichtlinie** (SPEZIFIKATION.md Kap. 5.5):
  - Voreinstellungen „Streng“, „Ausgewogen“ (Standard) und „Komfort“.
  - Verschärfen wirkt sofort, Lockern erst nach Frist mit Benachrichtigung und Widerspruchsrecht aller Admins.
  - Feste Untergrenzen sind in keiner Voreinstellung abschaltbar.
- **Einladungen:**
  - einmalig nutzbar, 48 h gültig, als Hash gespeichert; der QR-Code trägt mindestens 128 Bit, nach 5 Fehlversuchen insgesamt (nicht nur pro IP) ist die Einladung ungültig;
  - eine Einladung legt immer ein neues Konto an (Ausnahme: neue Geräte für Kinder ohne Passkey); ein weiteres Gerät für ein bestehendes Konto braucht dessen Passkey;
  - der Beitritt wird erst wirksam, wenn ein Admin ihn bestätigt (bei Kindern auch ein Elternteil; Vier-Augen-Prinzip), und zwar mit einem **sechsstelligen Vergleichscode**: Das neue Gerät zeigt ihn, die bestätigende Person tippt ihn ein (3 Versuche). Das deckt auf, wenn jemand eine abfotografierte oder im Messenger weitergeleitete Einladung schneller eingelöst hat;
  - der Einladungscode wird nur in der App eingelesen (eigener QR-Scanner oder Eingabe). Ein `familyhome://join`-Link öffnet höchstens die App mit dem Hinweis, den QR-Code dort zu scannen; den Code aus dem Link übernimmt die App nie, denn jede andere App kann das Custom Scheme ebenfalls registrieren und den Link abfangen;
  - **ab Phase 1** enthält der QR-Code zusätzlich den **SPKI-Fingerabdruck des Server-TLS-Schlüssels** und den Fingerabdruck der Familien-CA, damit die App von Anfang an nur mit dem richtigen Server spricht (Kap. 3.2). Bis dahin verlässt sich der Beitritt auf die System-CAs;
  - ein wartendes Gerät erhält ein Zertifikat nur für die Wartefrist (48 h) und erreicht damit nur den eigenen Status; nach der Bestätigung erneuert es auf die normale Laufzeit;
  - reine Admin-Konten sehen beim Einladen eine Personenliste mit nur ID, Anzeigename, Erstellungsdatum, Rolle und Status, keine weiteren Inhalte.

### 2.3 Autorisierung
- **Prüfung pro Objekt auf dem Server** mit `PermissionRules`, deny by default. Was die UI ausblendet, ist keine Sicherheitsmaßnahme.
- **Ein automatischer Test über alle registrierten Endpunkte** stellt sicher, dass jeder Endpunkt Autorisierung verlangt. Ausnahmen stehen auf einer kleinen, explizit gepflegten Liste (Kap. 7.2).
- **Getrennte DB-Rollen:** `familyhome_migrator` (Eigentümer des Schemas, DDL) und `familyhome_app` (nur DML, kein Owner). Ein Init-Skript des DB-Containers legt beide an. Das Schema legt der Einmal-Befehl `migrate` mit der Migrator-Verbindung an; er läuft in Compose vor jedem Serverstart. Der Server selbst kennt das Migrator-Passwort nicht. Es gibt eine Familie pro Server, deshalb ist keine Mandantentrennung nötig.
- **Manipulationsschutz des Audit-Logs:** `familyhome_app` darf `AuditLog` nicht ändern, löschen oder leeren. Einträge schreibt nur der Dienst `AuditTrail`; er verkettet sie per HMAC-SHA256. Der Schlüssel liegt mit Data Protection verschlüsselt in der DB, sodass jemand mit reinem DB-Zugriff (Backup, Migrator, Owner) keine gültige Kette nachrechnen kann. `verify-audit` prüft die Kette. Grenze: Das Abschneiden der neuesten Einträge samt Zurücksetzen des Kopfes erkennt nur ein externer Anker (offen).
- **Audit-Log** (nur anhängen): Beitritte, Geräte, Rollen, Rechteverweigerungen, Step-ups, Wiederherstellungen, Quellen-Änderungen, Exporte und das Öffnen der Notfallkarte. Es enthält nur IDs und die Aktion, **keine Inhalte** (keine Titel privater Listen). Alle Admins sehen es in der App und werden bei kritischen Ereignissen benachrichtigt; löschen kann es in der App niemand. Die Aufbewahrungsdauer legt die Sicherheitsrichtlinie fest.
- **Sync:** Pull filtert schon die ChangeLog-Einträge nach Sichtbarkeit, sodass ein Gerät auch Typ, ID und Löschstatus privater Objekte anderer nicht erfährt. Die Geräte-ID nimmt der Server nur aus dem Zertifikat, nie aus dem Request-Body.
- **Patches:** Besitz- und Metadaten (`CreatedBy`, `UpdatedBy`, `Seq` …) setzt der Server selbst. Felder, die Zugehörigkeit oder Sichtbarkeit bestimmen, ändert ein Patch nur, wenn das Recht auf dem alten und dem neuen Zustand besteht (SPEZIFIKATION.md Kap. 4.2).

---

## 3. Transport & Netzwerk (ohne VPN)

### 3.1 Öffentlich erreichbar, aber nur mit Gerätezertifikat
```
Internet ──443──► Caddy (Let's Encrypt, TLS 1.3, client_auth: Familien-CA)
                    ├─ /.well-known/assetlinks.json  → öffentlich (für Passkeys)
                    ├─ /api/v1/setup/{begin,complete} → öffentlich, nur bis zur Ersteinrichtung (danach 404)
                    ├─ /api/v1/join/{begin,complete}  → öffentlich, nur wenn eine Einladung offen ist
                    ├─ /api/v1/recovery              → öffentlich, Wiederherstellung (Stufen 2a/2b)
                    ├─ alles mit gültigem Gerätezertifikat → Server (Zertifikat im Header weitergereicht)
                    └─ alles andere                  → Verbindung wird vom Proxy beendet
                  Server ── nur im internen Docker-Netz, kein eigener Port
                  PostgreSQL ── internes Netz ohne Internetzugang
```
- **Für Nutzer unsichtbar:** kein VPN und keine App eines Drittanbieters nötig.
- **Angriffsfläche ohne Gerätezertifikat:**
  - eine statische Datei;
  - die Setup-Endpunkte bis zur Ersteinrichtung: Code mit mindestens 128 Bit, nur per Konsolenkommando im Server-Container abrufbar (nie im Log), 24 h gültig, Prüfung in konstanter Laufzeit;
  - die Join-Endpunkte. Sie antworten nur, solange eine Einladung offen ist (sonst 404), sind stark rate-limitiert und verlangen einen Einmal-Code (5 Fehlversuche pro Einladung). Das neue Gerät erhält sofort sein Zertifikat, erreicht damit bis zur Bestätigung aber nur `/info` und `/enrollment/status` (Default-Policy des Servers verlangt ein bestätigtes Gerät);
  - der Wiederherstellungs-Endpunkt (Code mit Frist oder kurzlebiges Token einer Präsenz-Zeremonie, Wiederfreischaltung per Passkey; Rate Limit auch pro Konto);
  - Caddy selbst (TLS- und HTTP-Parser vor jeder Authentifizierung), deshalb per Digest gepinnt und wöchentlich aktualisiert.
- **Rate Limits:** pro IP-Adresse (IPv6 zusammengefasst je /64-Präfix, weil ein Anschluss meist ein ganzes /64 hat) und zusätzlich **global** pro Einladung, Setup-Code und Wiederherstellung, weil sich Grenzen pro IP über Botnetze umgehen lassen.
- **Größenlimit:** Anfragen an die öffentlichen Endpunkte sind auf 64 KB begrenzt (Caddy und Server), damit vor jeder Authentisierung kein großer Body geparst wird.
- **Auffindbarkeit:** Let's Encrypt trägt jeden Hostnamen in öffentliche Certificate-Transparency-Logs ein, und `assetlinks.json` verrät, dass dort ein FamilyHome-Server läuft. Die Installationsanleitung empfiehlt deshalb einen Hostnamen, der nichts über die Familie verrät (nicht „mueller-familie…“), und bietet optional ein Wildcard-Zertifikat per DNS-Challenge an. Gegen Massenausnutzung einer Lücke helfen nur schnelle Updates (Kap. 5.2).
- **Ausgehende Verbindungen des Servers** (CalDAV, ICS, Attestation-Widerrufsliste) nur per `https`. Ziele in privaten, Loopback- und Link-Local-Netzen sowie Docker-Host und interne Docker-Netze sind gesperrt, außer ein Elternteil gibt ein Ziel im Heimnetz ausdrücklich mit Step-up frei (SSRF-Schutz, SPEZIFIKATION.md Kap. 4.5).
- **Header-Fälschung ausgeschlossen:** Der Server akzeptiert den Zertifikat-Header nur aus dem internen Proxy-Netz. Caddy überschreibt bzw. entfernt den Header bei jeder Anfrage.
- **VPN bleibt optional** für besonders Vorsichtige (Tailscale/Headscale oder WireGuard vor dem Proxy).
- **Selbst-Hosting-Anforderungen:** eine Domain bzw. DynDNS und Portfreigabe 443 (für ACME zusätzlich 80, oder DNS-Challenge). Wer keine Portfreigabe will, nutzt das VPN.

### 3.2 TLS
- TLS 1.3 am Proxy. Proxy → Server läuft im isolierten Docker-Netz. Server → PostgreSQL ist intern, optional mit `sslmode=verify-full`.
- **App:**
  - `network_security_config` ohne Klartext und nur mit System-CAs für den Server; vom Nutzer installierte CAs werden ignoriert. Ausnahme sind Debug-Builds für localhost.
  - **Pinning beim Beitritt (TOFU aus dem QR-Code, Phase 1):** auf den SPKI des Server-Schlüssels plus einen Ersatz-Pin. Voraussetzung ist, dass Caddy den Schlüssel bei Zertifikatsverlängerungen behält (`reuse_private_keys`); das wird mit dem Pinning im Caddyfile gesetzt und per Test abgesichert (Pin übersteht eine Verlängerung). Bei falschem Pin verweigert die App die Verbindung (kein Rückfall auf „ohne Pinning“). Einen geplanten Schlüsselwechsel kündigt der Server vorab an; diese Nachricht ist mit dem alten Schlüssel signiert.
- HSTS, sichere Header (CSP `default-src 'none'`, `nosniff`, `no-referrer`, `frame-ancestors 'none'`), kein `Server`-Header, keine Versionsangaben in Antworten ohne Authentifizierung.

---

## 4. Daten

| Ort | Schutz |
|---|---|
| Gerät | Lokale DB mit **SQLCipher** verschlüsselt (ab Phase 1), der Schlüssel liegt im Android Keystore. Der sichere Schlüsselspeicher der App (`ISecureStorage`) verschlüsselt mit einem Keystore-Schlüssel (AES-GCM); bis das umgesetzt ist, darf dort nichts Vertrauliches abgelegt werden. `allowBackup=false` und `dataExtractionRules` schließen Cloud-Backups aus. App-Sperre (Kap. 2.2). `FLAG_SECURE` auf sensiblen Screens (Notfallkarte, private Listen und Termine, Einladungs-QR, Wiederherstellungscode). Gesperrte Geräte löschen ihre lokalen Daten |
| Android-System | Benachrichtigungen zu privaten und sensiblen Inhalten ohne Inhalt auf dem Sperrbildschirm (`VISIBILITY_PRIVATE`). Sensible Eingabefelder mit `IME_FLAG_NO_PERSONALIZED_LEARNING`, damit Tastatur-Apps nicht mitlernen. Widgets ohne private Inhalte. Bestätigungsdialoge mit `filterTouchesWhenObscured` |
| Fotos und Anhänge | EXIF-Metadaten (insbesondere GPS) werden beim Speichern entfernt |
| Export | Nur mit Step-up, Audit-Log ohne Inhalt, Ablage über das Storage Access Framework, Hinweis „Datei ist unverschlüsselt“ |
| Externe DAV-Anbieter | Private und `ParentsOnly`-Objekte gehen nie dorthin; `X-FAMILYHOME-*`-Felder nur auf ausdrücklichen Wunsch pro Quelle |
| Server-DB | Feldverschlüsselung für Allergien, Notfallkarte und DAV-Passwörter (Data Protection; der Schlüsselring liegt außerhalb der DB in einem eigenen Volume). Der Schlüsselring selbst ist auf dem Host nicht zusätzlich verschlüsselt: Die Feldverschlüsselung schützt also, wenn **nur** die DB bzw. ein DB-Dump abfließt, nicht bei Zugriff auf den ganzen Host. Empfehlung an Selbst-Hoster: Datenträgerverschlüsselung (LUKS) |
| Familien-CA | Privater Schlüssel mit Data Protection verschlüsselt. Nur das öffentliche CA-Zertifikat wird für Caddy exportiert. Der Name der CA ist neutral (zufällige Kennung, kein Familienname), weil Caddy ihn im TLS-Handshake jedem Client mitteilt. **Offen vor Phase 1:** Ablauf für einen CA-Wechsel (neue CA, beide im Trust-Pool von Caddy, Geräte erneuern auf die neue) |
| Backups | **Soll (Phase 1):** täglich `pg_dump` plus Data-Protection-Schlüssel, mit **restic** verschlüsselt, Ziel konfigurierbar, wöchentlich ein automatischer Restore-Test. **Ist:** `update.sh` legt vor jedem Update einen unverschlüsselten `pg_dump` in `deploy/backups` ab, ohne Schlüssel und ohne Rotation. Bis Phase 1 muss das Verzeichnis `700` und die Dumps `600` sein (nur root), alte Dumps werden rotiert |
| Logs | Keine personenbezogenen Inhalte (nur IDs), 30 Tage Aufbewahrung |
| Telemetrie | Keine. **Keine Werbe-, Tracking- oder Analyse-SDKs**, auch keine Absturz-Telemetrie von Drittanbietern |

---

## 5. Aktualität – alles aktualisiert sich selbst

### 5.1 App-Verteilung & Updates

| Kanal | Updates | Besonderheiten |
|---|---|---|
| **Google Play** | über Play; erzwungene Updates per Play In-App-Updates-API | Play verbietet Selbst-Updates außerhalb von Play. Diese Variante hat deshalb kein `REQUEST_INSTALL_PACKAGES` und keinen eigenen Updater. `USE_EXACT_ALARM` wird in der Play Console als Kalender-Kernfunktion deklariert |
| **GitHub Releases** (direkt) | **eigener Selbst-Updater** | Update-Manifest mit **Ed25519-Signatur** (öffentlicher Schlüssel in der App) plus SHA-256 der APK; **ab Phase 1** mit Ausstellungs- und Ablaufdatum, damit niemand dauerhaft ein altes Manifest ausliefern und Updates so unterdrücken kann. Android prüft zusätzlich dasselbe Signaturzertifikat. Installation per `PackageInstaller`-Session; nach dem ersten bestätigten Update still (`USER_ACTION_NOT_REQUIRED`, Android 12+) |
| **F-Droid** (später) | über F-Droid | Setzt reproduzierbare Builds voraus. Ob F-Droid den .NET-Android-Build unterstützt, ist noch zu klären |

- Beide Varianten entstehen aus **einem Code** über die Build-Eigenschaft `-p:Distribution=Play|Direct`. Sie unterscheiden sich nur bei Manifest-Berechtigungen und Updater.
- **Mindestversionen in beide Richtungen:**
  - Der Server meldet `minAppVersion`. Ältere Apps können nur noch aktualisieren.
  - Die App meldet `minServerVersion`. Ist der Server zu alt, zeigt die App den Admins einen deutlichen Hinweis „Server aktualisieren“ mit Anleitung.
  - Die API ist versioniert (`/api/v1/…`), und der Server meldet seine Fähigkeiten (Capabilities). Neue Apps müssen mit Servern der letzten **6 Monate** funktionieren.
- **Spenden:** In der GitHub-Variante gibt es einen Patreon-Link unter „Über“. Für die Play-Variante ist **noch zu prüfen**, ob ein externer Spendenlink mit der Play-Zahlungsrichtlinie vereinbar ist. Bis dahin steht der Link dort nur auf der Projektwebsite bzw. im README.

### 5.2 Server-Updates bei Selbst-Hostern
- **Offizielles Image:**
  - `ghcr.io/relexx/familyhome-server`, **Multi-Arch** (amd64 und arm64 für NAS/Raspberry Pi);
  - chiseled (ohne Shell und Paketmanager), Nicht-Root, Read-only-Root-Dateisystem;
  - **wöchentlich neu gebaut** (Basis-Image-Patches);
  - **cosign-signiert** (keyless, gebunden an den Workflow `container.yml` auf `main` dieses Repos), mit **SBOM + SLSA-Provenance**.
- **`deploy/update.sh`** (täglicher systemd-Timer, in der Installationsanleitung standardmäßig aktiviert):
  1. neuesten Digest holen;
  2. **cosign-Signatur gegen genau diesen Workflow prüfen**;
  3. Backup;
  4. Migration (**Ist:** noch nicht in `update.sh`; Migrationen müssen abwärtskompatibel sein, „expand/contract“, damit das vorige Image auf dem neuen Schema läuft. Sonst spielt der Rollback auch die DB aus dem Backup zurück);
  5. Rollout und Healthcheck;
  6. bei Fehlschlag automatischer Rollback.
- **Gestaffelter Rollout (Phase 1, noch nicht umgesetzt):** `update.sh` soll einen neuen Digest erst übernehmen, wenn er 48 Stunden alt ist; Releases mit dem Label `security` sofort. Wird `main` oder das Konto des Maintainers kompromittiert, bleibt so Zeit zum Zurückziehen, bevor alle Familien das Image haben.
- **Ausbleibende Updates fallen auf:** Scheitert der wöchentliche Build, alarmiert die CI den Maintainer. Die App zeigt den Admins einen Hinweis, wenn das Server-Image älter als 14 Tage ist.
- **Host:** `.env` gehört root und hat die Rechte `600`, weil `update.sh` sie als root einliest. Mitglieder der Gruppe `docker` sind faktisch root; die Anleitung sagt das.
- **Sicherheitsfixes:** Releases mit dem Label `security` werden in der App den Admins angezeigt („Dein Server hat eine bekannte Lücke, Update verfügbar“). Die Grundlage dafür ist ein öffentliches, signiertes Advisory-Manifest im Repo.
- **PostgreSQL:** Minor-Updates automatisch (Digest-PRs im Repo, `update.sh` zieht sie). Major-Updates nur mit Release-Notiz und Upgrade-Skript.
- **Host-OS:** Die Installationsanleitung richtet `unattended-upgrades` ein.

### 5.3 Versionspolitik
- **.NET LTS** (aktuell .NET 10, Support bis Nov. 2028). Der Wechsel auf die nächste LTS erfolgt spätestens 3 Monate nach Erscheinen.
- **Android `targetSdk`** wird jährlich auf die neueste API angehoben; das verlangt auch Google Play.
- **Abhängigkeiten:** Dependabot. Für Patch-Updates ist Auto-Merge aktiviert; they are merged as soon as all required checks are green (no required review while there is a single maintainer, see ch. 6.1). Minor- und Major-Updates mit manuellem Merge.

---

## 6. GitHub-Prüfroutinen (CI/CD)

### 6.1 Repository-Einstellungen
- **Öffentliches Repo** (Apache-2.0). Beiträge mit **DCO** (`Signed-off-by`) statt CLA.
- **Ruleset „main schützen“** (aktiv):
  - PR-Pflicht, alle Pflicht-Checks aus 6.2, Branch muss aktuell sein;
  - signierte Commits, linearer Verlauf, **nur Squash-Merge** (GitHub signiert den Squash-Commit);
  - kein Force-Push, kein Löschen;
  - no required review while there is a single maintainer: the required checks and the owner's merge are the control; a CODEOWNER review becomes required with a second maintainer;
  - gelöste Threads, Reviews verfallen bei neuen Pushes;
  - repo admins may bypass the ruleset **only through a PR**. Direkte Pushes bleiben gesperrt.
- **Secret Scanning + Push Protection**, **Dependabot Alerts + Security Updates**, **Private Vulnerability Reporting** (`SECURITY.md`), **OpenSSF Scorecard** öffentlich.
- **Actions-Härtung:**
  - Actions auf Commit-SHA gepinnt;
  - `permissions: {}` als Standard;
  - `persist-credentials: false`;
  - Harden-Runner (Egress-Audit, ab Phase 2 Allow-List);
  - Prüfung der Workflows mit **zizmor** und **actionlint**.
- **Release-Secrets** (APK-Keystore, Manifest-Signaturschlüssel) liegen nur im GitHub-Environment `release`, mit Pflicht-Freigabe und beschränkt auf Tags `v*`. Admins cannot bypass the approval. Tag rulesets make `v*` tags immutable (no deletion, no move) and let only repo admins create them, so a release tag always points to the commit that was reviewed. Für Play wird **Play App Signing** genutzt; der Upload-Schlüssel liegt im Environment. Der Manifest-Signaturschlüssel würde bei Diebstahl Schadupdates an alle Direct-Nutzer erlauben; die App kennt deshalb einen Ersatzschlüssel für die Rotation.
- **Konto des Maintainers:** GitHub-Anmeldung nur mit Passkey bzw. Hardware-Schlüssel; ein kompromittiertes Konto wäre ein Weg zu allen Familien.

### 6.2 Workflows

| Workflow | Auslöser | Inhalt |
|---|---|---|
| `ci.yml` | PR, Push | Restore im Locked Mode, Build mit **Analyzern als Fehler** (Kap. 7.2), Format, Tests inkl. Sicherheitstests, NuGet-Audit, Android-APK |
| `security-lint.yml` | PR, Push, wöchentlich | **gitleaks** (Secrets, gesamter Verlauf), **Semgrep** (C#-, Secrets-, Dockerfile- und Actions-Regeln), **zizmor** + **actionlint** (Workflows), **hadolint** (Dockerfiles), **ShellCheck** (Skripte); SARIF ins Security-Tab |
| `dco.yml` | PR | Jeder Commit trägt `Signed-off-by` mit der Autor-E-Mail (Bots ausgenommen) |
| `codeql.yml` | PR, Push, wöchentlich | CodeQL für C# und Actions (`security-extended`) |
| `dependency-review.yml` | PR | Blockiert Abhängigkeiten mit Schwachstellen ab „moderate“ sowie inkompatible Lizenzen (GPL/AGPL; Apache-2.0-kompatibel bleiben) |
| `container.yml` | Push `main`, wöchentlich | Multi-Arch-Image, **Grype-Scan** (bricht bei High/Critical ab), GHCR, cosign, SBOM, Provenance |
| `devcontainer.yml` | Änderung an `.devcontainer/` oder `global.json`, wöchentlich | DevContainer-Image bauen und Werkzeuge prüfen (.NET + Android-Workload, JDK, Android SDK). Also checks the hardening: Security Gate scanners present and in the same versions as in `security-lint.yml`, firewall script owned by root, no Docker, no `sudo`, no user-writable directory in the root PATH; SDK version = global.json |
| `release-android.yml` | Tag `v*` (nur auf einem Commit von `main`) | Signierte APK, signiertes Update-Manifest, Provenance, GitHub Release. Getrennte Play-/Direct-Varianten (`-p:Distribution=…`) sind noch nicht umgesetzt |
| `scorecard.yml` | wöchentlich | OpenSSF Scorecard |
| Dependabot | täglich/wöchentlich | NuGet, Actions, Docker, Compose, DevContainer |

**Ab Phase 1 zusätzlich:**
- **OWASP ZAP API-Scan** (DAST) gegen den Server im CI, auf Basis des automatisch erzeugten OpenAPI-Dokuments.
- **MobSF**-Statikanalyse der APK, gemessen an OWASP MASVS.
- **Fuzzing** der iCal-/vCard-Parser (SharpFuzz) im wöchentlichen Lauf.

### 6.3 Supply Chain im Build
- `nuget.config` mit Package Source Mapping (nur nuget.org), Lock-Dateien und Locked Mode in der CI, Central Package Management.
- NuGet-Audit (`all`, Fehler ab „moderate“).
- Images per Digest gepinnt.
- Neue Abhängigkeiten nur mit Begründung im PR. Analyzer werden als `PrivateAssets=all` eingebunden.
- **.NET SDK pinned exactly:** `global.json` is the single source of the SDK version. The DevContainer (`DOTNET_SDK_VERSION`) and the Android CI jobs (`ci.yml`, `release-android.yml`) install and check exactly that version, because the Android lock file contains `Microsoft.NET.ILLink.Tasks` in the runtime version of the SDK and a locked restore fails with any other SDK; `devcontainer.yml` checks that the image matches `global.json`. Updating the SDK (Dependabot `dotnet-sdk` bumps `global.json`): align `DOTNET_SDK_VERSION` in `.devcontainer/Dockerfile`, rebuild the container, run `dotnet restore src/FamilyHome.Client.Android --force-evaluate` and commit the lock file in the same PR. Until then the Android check is red, so auto-merge does not apply.

---

## 7. Security Gate – Pflicht bei jeder Änderung

Jede Code- oder Architekturänderung muss dieses Gate durchlaufen, **lokal vor dem PR** (`scripts/security-gate.sh`) und **identisch in der CI** (Pflicht-Checks). Erst wenn alles grün ist, darf gemergt werden. The full gate runs only in the DevContainer, because the scanners are installed in its image (ch. 8); elsewhere only `scripts/security-gate.sh --quick` (.NET checks) works, and a missing scanner fails the gate instead of being skipped.

### 7.1 Bei Architektur- oder Schnittstellenänderungen zusätzlich (manuell, im PR dokumentiert)
1. **Bedrohungsmodell fortschreiben:** In `docs/THREAT-MODEL.md` die neuen Datenflüsse, Vertrauensgrenzen und STRIDE-Risiken samt Gegenmaßnahmen eintragen.
2. **Abgleich mit Standards:** Server/API gegen **OWASP ASVS 5.0 Level 2**, für Authentisierung, Wiederherstellung, Kryptografie und PKI gegen **Level 3**; App gegen **OWASP MASVS v2 mit Testprofil MAS-L2** (Checkliste im PR-Template).
3. **Datenschutz:** Neue personenbezogene Felder? Klassifizieren (normal/sensibel), Verschlüsselung und Sichtbarkeit (`PermissionRules`) festlegen, Löschkonzept beschreiben.
4. **Review durch CODEOWNER.** Wer mit Claude arbeitet, lässt zusätzlich `/security-review` auf den Branch laufen und fügt das Ergebnis dem PR hinzu.

### 7.2 Automatisch bei jeder Änderung

| Prüfung | Werkzeug | Bricht ab bei |
|---|---|---|
| Statische Codeanalyse | .NET-Analyzer (`AnalysisLevel latest`, **Kategorie Security = Fehler**: SQL-Injection, unsichere Deserialisierung, schwache Krypto, Zertifikatsprüfung, XML/XXE …), **Meziantou.Analyzer**, Nullable-Warnungen | jeder Warnung (CI baut mit `-warnaserror`) |
| Verbotene APIs | **BannedApiAnalyzers** mit `BannedSymbols.txt`: `BinaryFormatter`, MD5/SHA1, `System.Random` für Sicherheitszwecke, `FromSqlRaw`/`ExecuteSqlRaw`, unsichere `ServerCertificateCustomValidationCallback`, `new HttpClient()` im Server, `DateTime.Now` (stattdessen `TimeProvider`) … | Nutzung |
| Semantische Sicherheitsanalyse | CodeQL `security-extended`, Semgrep | neuem Befund ab „warning“ |
| Secrets | gitleaks (Commit + Verlauf), GitHub Push Protection | jedem Fund |
| Abhängigkeiten | NuGet-Audit, Dependency Review, Lizenzprüfung, Lock-Datei-Konsistenz | Schwachstelle ab „moderate“ bzw. Lizenzverstoß |
| Container & IaC | hadolint, Grype (Image), ShellCheck | Fehler bzw. High/Critical |
| Pipelines | zizmor, actionlint | jedem Befund |
| Sicherheitstests | `FamilyHome.Server.Tests`: **Endpunkt-Inventar** (jeder Endpunkt verlangt Autorisierung außer der Allowlist), Rechte-Matrix aus Kap. 5.2 der Spezifikation, Zertifikatsprüfung (fremde CA, abgelaufen, gesperrt), Header-Fälschung | Fehlschlag |
| Format/Stil | `dotnet format --verify-no-changes`, `.editorconfig` | Abweichung |

---

## 8. Entwicklungsumgebung & KI-Agent

- **Ist-Stand (bis PR #23 gemergt ist):** Der DevContainer auf `main` hat über `docker-outside-of-docker` Zugriff auf den Docker-Daemon des Hosts (faktisch Root auf dem Host) und noch **keine** Egress-Firewall. KI-Agenten laufen dort deshalb nur ohne automatische Freigabe von Shell-Befehlen und verarbeiten keine fremden Inhalte. Die folgenden Punkte beschreiben den Soll-Stand.
- Der DevContainer läuft ohne Zugriff auf Host-Geheimnisse und ohne SSH-Agent-Weiterleitung.
- **Commit signing:** `.devcontainer/setup-signing.sh` creates a dedicated SSH key without a passphrase on the volume `git-signing` (once, kept across rebuilds) and configures git to sign every commit. The owner registers it on GitHub by hand as a *Signing Key*; the container may not register keys itself. "Verified" therefore means "created in the owner's DevContainer", not "written by the owner"; required checks and the owner's merge remain the control. Rotation: delete the volume, rebuild, register the new key, remove the old one on GitHub.
- **GitHub CLI login:** `gh` keeps its OAuth token in plain text in `~/.config/gh/hosts.yml` (no keyring in the container). That directory is the named volume `gh-config`, so the login survives rebuilds; it is outside the workspace, so git never sees it. Every process in the container (including an agent) and everyone with Docker access on the host can read it. Scopes as granted at login (`repo`, `gist`, `read:org`; no `workflow`). `gh auth login` must not stay git's credential helper: pushes go through VS Code's helper (`git config --global --unset-all credential.https://github.com.helper` after a login). Revoke: `gh auth logout` or delete the volume (`docker volume rm familyhome-dev_gh-config`, then rebuild), and on GitHub *Settings → Applications → Authorized OAuth Apps → GitHub CLI → Revoke*.
- **Egress firewall:** `.devcontainer/init-firewall.sh` (installed in the image as `/usr/local/bin/familyhome-firewall.sh`, so that the claude-code feature's own `init-firewall.sh` cannot overwrite it), modelled on Anthropic's reference DevContainer, runs as root when the container starts (Compose `command`, capabilities `NET_ADMIN`/`NET_RAW`). Outbound traffic is denied by default (IPv6 completely). Allowed are loopback incl. Docker's DNS, the Compose network (`db`, `radicale`), the host only on ports 5037 (adb) and 47831 (local model server), GitHub (ranges from `api.github.com/meta`) and a fixed domain list: Anthropic, NuGet, .NET downloads, `dl.google.com`/Google Maven, npm, PyPI, `semgrep.dev`, VS Code server and Marketplace. The LAN is not reachable. A self-test (`example.com` blocked, `api.github.com` reachable) must pass, otherwise the container stops; `post-start.sh` waits for the firewall before any project code runs. IPs are resolved at start and again every 15 minutes by the container's main process (root, `--refresh-loop`). A refresh builds a new list for the same domains and swaps it in atomically (`ipset swap`), never touches the rules, and keeps the current list if DNS, `api.github.com/meta` or the self-test fails. The user cannot trigger a refresh; a container restart refreshes immediately. Remaining risk: DNS tunnelling via Docker's resolver. Log: `/var/log/familyhome-firewall.log`.
- **No way out to the host:** no Docker socket (the Security Gate scanners are binaries in the image), no `sudo` for the user `vscode` (tools come only through the Dockerfile; the firewall cannot be switched off from inside). The container is not privileged. Processes started as root (entrypoint, firewall) use a PATH with root-owned directories only; the user's sessions get the full PATH via `remoteEnv`. VS Code mounts its Wayland socket into containers by default; the owner disables this in the user settings (`"dev.containers.mountWaylandSocket": false`), because the desktop runs via noVNC.
- Claude Code runs with `DISABLE_TELEMETRY`, `DISABLE_ERROR_REPORTING` and `DISABLE_AUTOUPDATER`; updates come with a rebuild of the container. Not with `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC`, because it also turns off Remote Control. Remote Control uses only the Anthropic endpoints that are already allowed. Whoever controls the owner's claude.ai account can steer the AI session in the container, within the same limits (firewall, no `sudo`). Trusted Devices cannot be used with `DISABLE_TELEMETRY` (owner's decision: telemetry stays off).
- Agents work on feature branches, run the Security Gate and open PRs. Merges to `main` go only through the required checks and the owner's approval.
- Additional AI workers (VS Code extensions Cline and Kilo Code) follow the same rules via `AGENTS.md` and OpenSpec changes (`openspec/`).
- **OpenSpec CLI:** exact version with a lock file in `.devcontainer/openspec` (integrity hashes, Dependabot). `.devcontainer/setup-openspec.sh` installs it after the firewall is up with `npm ci --ignore-scripts` outside the workspace (`~/.local/share/familyhome-openspec`), so that no file of a checked-out branch lands on PATH. Its usage statistics are off via `OPENSPEC_TELEMETRY=0` and `DO_NOT_TRACK=1` in the image. `tar` is overridden to 8.x, because its dependency `skills` still requires the vulnerable `tar` 7.x (reason in `package.json`). `scripts/security-gate.sh` runs `npm audit` on every tracked `package-lock.json` (threshold moderate, as `dependency-review.yml`). Their model connection is configured only locally in the extension, never in the repo; a model server on the host is reachable from the container via `host.docker.internal` on port 47831 only (egress firewall).
- Release-Signaturschlüssel sind **nie** im DevContainer.

---

## 9. Umsetzung nach Phasen

| Phase | Sicherheit & Aktualität |
|---|---|
| **0** | Security Gate komplett (Analyzer, Banned APIs, Linter-Workflow, Endpunkt-Inventar-Test), Rulesets, Familien-CA + Gerätezertifikate + mTLS über Caddy (inkl. Spike mTLS unter .NET Android), Passkeys (Eltern und Kinder), Step-up, Admin-Zusatzrecht und reine Admin-Konten, Wiederherstellung nach Stufenmodell 0–3 mit R1–R4 und R7 (Richtlinie fest „Ausgewogen“), Vergleichscode beim Beitritt, Prüfung der Patch-Felder, Audit-Log, getrennte DB-Rollen, Multi-Arch-Image, DevContainer-Firewall, `THREAT-MODEL.md` |
| **1** | SQLCipher, Pinning aus dem QR-Code (mit `reuse_private_keys`), App-Sperre, gleichberechtigte Eltern und Admins, Härtung von Benachrichtigungen und Eingabefeldern, lokale Löschung gesperrter Geräte, SSRF-Schutz, gestaffelter Rollout und Alarm bei rotem Build, Selbst-Updater (Direct) bzw. Play In-App Updates, Versions-Aushandlung App↔Server, `update.sh` mit Backup/Migration/Rollback, restic-Backups, ZAP-, MobSF- und Fuzzing-Läufe |
| **2** | Sicherheitsrichtlinie mit Voreinstellungen (Lockerung erst nach Frist), Ampel „Wiederherstellbarkeit“, Benachrichtigung per E-Mail bzw. ntfy/UnifiedPush, Key Attestation erzwingbar, Harden-Runner-Allow-List, Advisory-Manifest + Hinweis in der App, F-Droid-Prüfung |
| **laufend** | wöchentliche Rebuilds, Dependabot, jährlicher Wechsel von `targetSdk` und PostgreSQL-Major-Version, LTS-Wechsel, Bedrohungsmodell pflegen |
