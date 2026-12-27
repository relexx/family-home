# FamilyHome – Spezifikation

Stand: 2026-12-03 · Status: **Entwurf zur Review**

FamilyHome ist eine Familien-App für Android mit eigenem Server und Live-Sync. Das Projekt ist **Open Source (Apache-2.0)**: Jede Familie betreibt ihren **eigenen Server** aus dem offiziellen Docker-Image, und die App ist kostenlos. Sie bündelt Kalender, Todos/Einkaufslisten, ein Beziehungsnetz der Kinder und ihrer Freunde, Links und Familieninfos. **Ein Messenger ist ausdrücklich nicht Teil der App.**

---

## 1. Rahmenbedingungen

| Thema | Anforderung |
|---|---|
| Plattform | Android, Mindestversion **Android 14 (API 34)**, Ziel-API 36. Erst ab Android 14 nutzt der Credential Manager den Passkey-Dienst des Systems, sodass die App ohne Google-Play-Services-Bibliothek auskommt (Kap. 8) |
| App-Stack | **Avalonia 12** (C#/XAML, MVVM mit CommunityToolkit.Mvvm), Android-Kopfprojekt für Plattformfunktionen, Desktop-Kopfprojekt nur für schnelle Entwicklung |
| Server | **ASP.NET Core 10** + **SignalR** (Live-Sync) + **EF Core** + **PostgreSQL**, als Docker-Container |
| Gemeinsamer Code | `FamilyHome.Shared`: Modelle, DTOs, Sync-Verträge, Wiederholungslogik |
| Datenquellen | Kalender und Kontakte **getrennt konfigurierbar**: eigener Server oder CalDAV/CardDAV. DAV wird **bidirektional vom Server** synchronisiert; die App spricht nur mit dem eigenen Server |
| Offline | **Voll offline-fähig**: lokale SQLite-Kopie und Ausgangswarteschlange (Outbox) |
| Nutzer | Eigene Accounts im Server. Rollen **Eltern** (untereinander gleichberechtigt) und **Kinder** (eingeschränkte Rechte). **Admin** ist ein Zusatzrecht für die Verwaltung von Konten, Geräten und Wiederherstellung; es haben Eltern oder reine Admin-Konten ohne Zugriff auf Inhalte. Geräte werden per QR-Code bzw. Einladungscode eingeladen. Eine App-Installation ist an genau einen Server gebunden; Patchwork-Familien mit zwei Servern sind für Version 1 ausgeschlossen |
| Erinnerungen | **Lokal auf dem Gerät geplant** (AlarmManager), keine Google-Dienste |
| Design | **Material 3** mit **Dynamic Color** (Material You), Hell/Dunkel automatisch |
| Sprache | **Deutsch + Englisch** von Anfang an (resx) |
| Betriebsmodell | **Open Source, Apache-2.0** (Server, Shared und App im öffentlichen Repo `relexx/family-home`). **Eine Familie pro Server**, selbst gehostet aus dem offiziellen, signierten Docker-Image. Zentrales Hosting ist für Version 1 nicht geplant |
| Verteilung | **Kostenlos**: Google Play und GitHub Releases (später ggf. F-Droid). Unterstützung freiwillig per **Patreon-Link** |
| Sicherheit | **Zero Trust**: Gerätezertifikate (Schlüssel im Android Keystore) und **mTLS** statt Tokens, **Passkeys** für Eltern und Kinder (für Kinder durch die Eltern abschaltbar), Server-Pinning, Security Gate bei jeder Änderung; Details in [SECURITY-CONCEPT.md](SECURITY-CONCEPT.md) |
| Aktualität | Play-Variante über Play-Updates, GitHub-Variante mit eigenem Selbst-Updater (signiertes Manifest). Server-Images werden signiert, wöchentlich neu gebaut und bei Selbst-Hostern mit Prüfung ausgerollt; Dependabot + GitHub-Prüfroutinen |
| Deployment | `docker-compose` mit **Caddy** (Let's Encrypt + Prüfung der Gerätezertifikate). Öffentlich erreichbar **ohne VPN**; nur Geräte mit gültigem Zertifikat erreichen den Server. VPN bleibt optional |
| MVP | **Kalender + Erinnerungen**, **Todos + Einkaufsliste** |
| Aufgaben | Neben Familienlisten gibt es persönliche, **private Listen** (Kap. 2.2) |
| Sichtbarkeit | Listen, Termine, Links und Memorizer-Einträge haben dasselbe Modell: `Family`, `ParentsOnly`, `Private` (Kap. 2.2, 5.2) |

---

## 2. Funktionsumfang

### 2.1 Kalender (MVP)
- **Ansichten:** Monat, Woche, 3 Tage, Tag, Agenda (Liste). Zwischen den Ansichten wechselt man per Wischgeste bzw. Umschalter.
- **Mehrere Kalender** pro Familie, jeweils mit Farbe und Quelle (Server oder CalDAV-Collection). Kalender lassen sich ein- und ausblenden.
- **Kategorien** (zum Beispiel Schule, Sport, Arzt, Feier) mit Icon und Farbe. Kategorien sind familienweit und unabhängig vom Kalender.
- **Sichtbarkeit** wie bei Listen (Kap. 2.2): `Family` (Standard), `ParentsOnly` oder `Private`. Einen privaten Termin sehen nur der Account, der ihn angelegt hat, und die Accounts der teilnehmenden Personen. Bearbeiten, löschen und die Sichtbarkeit ändern darf bei einem privaten Termin nur, wer ihn angelegt hat; Teilnehmende lesen nur. Ob Kinder private Termine anlegen dürfen, legt die Server-Einstellung `ChildrenMayCreatePrivateEvents` fest (Standard: aus). Kinder legen nie `ParentsOnly`-Termine an. Termine mit `ParentsOnly` oder `Private` liegen immer in einem Server-Kalender, nie in einem CalDAV-Kalender (Kap. 4.5).
- **Personenzuordnung:** Ein Termin hat 0..n teilnehmende Personen. Jede Person hat eine Farbe, und es gibt einen Filter nach Person.
- **Fahrdienst:** optional ein Feld „bringt“ und eines „holt ab“ (jeweils eine Person, auch externe aus dem People-Graph).
- **Wiederholungen** nach RFC 5545 (RRULE, EXDATE, Ausnahmen per RECURRENCE-ID), damit es verlustfrei zu CalDAV passt.
- **Erinnerungen:** 0..n Erinnerungen pro Termin (Versatz in Minuten, oder absolut). Auch persönliche Erinnerungen, die nur für einen Nutzer gelten.
- **Feiertage** pro Bundesland werden lokal berechnet (eigene Implementierung mit Osterformel, keine Lizenzabhängigkeit). **Schulferien** kommen über ein abonniertes ICS (nur lesend).
- **Geburtstage** stammen aus Personen (ab Phase 2 aus dem People-Graph). Sie werden als virtueller Kalender eingeblendet, mit Vorlauf-Erinnerung (z. B. 7 Tage vorher: „Geschenk besorgen“).
- **Anhänge** (Fotos von Einladungen, PDFs von Elternbriefen) sind für Phase 3 vorgesehen.

### 2.2 Todos & Einkauf (MVP)
FamilyHome deckt Familienlisten **und** persönliche Aufgaben ab. Was nicht ausdrücklich einer späteren Phase zugeordnet ist, gehört zum MVP.

- **Listen** haben einen **Typ**: `General`, `Shopping`, `Packing` (Urlaub) und `Project`. Der Typ steuert Darstellung und Funktionen.
- **Gruppen** sind die Listen selbst (Einkauf, Urlaub Sommer 2027 usw.). Eine Liste hat Name, optionale **Beschreibung**, Icon und Farbe. Listen lassen sich umbenennen, archivieren und löschen. Die Übersicht zeigt pro Liste die Zahl der offenen und erledigten Einträge.
- **Sichtbarkeit** pro Liste:
  - `Family`: alle Familienmitglieder (Standard);
  - `ParentsOnly`: nur Eltern;
  - `Private`: nur der Account, der die Liste angelegt hat. **Auch Eltern sehen fremde private Listen nicht.** Verwalten und die Sichtbarkeit ändern darf bei einer privaten Liste nur, wer sie angelegt hat. Ob Kinder private Listen anlegen dürfen, legt die Server-Einstellung `ChildrenMayCreatePrivateLists` fest (Standard: aus). Wird sie abgeschaltet, bleiben bestehende private Listen privat; es entstehen nur keine neuen.
  - Einträge, Erinnerungen und Kalender-Verknüpfungen erben die Sichtbarkeit ihrer Liste. Wechselt die Sichtbarkeit, entzieht der Server die Liste den Geräten, die sie nicht mehr sehen dürfen (Kap. 4.3).
  - „Privat“ schützt vor anderen Accounts, nicht vor dem Betreiber des Servers (Kap. 5.3). Bei Kindern ohne Passkey schützt es nur vor Geschwistern, weil die Eltern neue Geräte an das Kinderkonto binden (Kap. 5.1); die App sagt das beim Anlegen.
- **Papierkorb:** Gelöschte Listen bleiben 30 Tage wiederherstellbar. Wiederherstellen darf, wer die Liste löschen durfte.
- **Kategorien** für Einträge (Obst, Gemüse, Winter, Hygiene …). Sie sind familienweit (ihre Namen sieht die ganze Familie, darauf weist die App beim Anlegen hin), haben Icon/Farbe und eine **Sortierreihenfolge**, die im Supermarkt der Ladenreihenfolge entspricht.
- **Eintrag:** Titel, Menge + Einheit, Kategorie, Notiz, erledigt (von wem und wann), zugewiesene Person, Fälligkeit, Erinnerung, Position. Einträge werden in einer **Detailansicht** vollständig bearbeitet und per Drag & Drop sortiert. In privaten Listen kann nur der Besitzer zugewiesen werden.
- **Erinnerungen** an Einträgen funktionieren wie bei Terminen (lokal geplant). **Schlummern** ist pro Account abschaltbar (Standard: an). **Verpasste Erinnerungen** bleiben als dauerhafte Benachrichtigung stehen, bis der Eintrag erledigt oder die Benachrichtigung bestätigt ist; Erinnerungen, die fällig wurden, während das Gerät aus war, werden nach dem Start nachgeholt. Benachrichtigungen zu privaten und `ParentsOnly`-Inhalten zeigen auf dem Sperrbildschirm keinen Inhalt (Kap. 8).
- **Automatisches Aufräumen:** Pro Liste ist einstellbar, nach wie vielen Tagen erledigte Einträge gelöscht werden (`PurgeDoneAfterDays`, 0 = nie; Standard: Einkauf 7 Tage, sonst nie). Es löscht ein Hintergrund-Job **auf dem Server**, nicht jedes Gerät für sich. Die Einkaufshistorie für Vorschläge bleibt erhalten. Für Packlisten und Vorlagen gibt es stattdessen „Alle Häkchen zurücksetzen“.
- **Export:** Eine Liste lässt sich als JSON-Datei exportieren (System-Dialog „Speichern unter“). Exportieren kann, wer die Liste sehen darf; der Export verlangt eine erneute Passkey-Bestätigung (Step-up) und wird ohne Inhalt im Audit-Log vermerkt. Vor dem Export weist die App darauf hin, dass die Datei unverschlüsselt ist.
- **Suche:** Volltextsuche lokal auf dem Gerät (SQLite FTS5) über Listen und Einträge (Titel, Notiz) sowie Termine (Titel, Beschreibung, Ort), **global oder innerhalb einer Liste**. Sie startet ab 2 Zeichen mit 300 ms Verzögerung (Debounce) und gruppiert die Treffer nach Art. Ab Phase 3 sucht sie auch in „Wo ist was?“. Die lokale DB enthält nur, was das Gerät sehen darf; die Suche kann deshalb nichts Fremdes preisgeben.
- **Shopping list:**
  - what the app does today (one shopping list: create, add, tick off, delete, order, live updates) is specified in [openspec/specs/shopping-list/spec.md](../openspec/specs/shopping-list/spec.md); still planned: items grouped by category in store order;
  - "recently bought" suggestions with autocomplete from the history. The history is separated by visibility: items from private lists go only into their owner's history, items from `ParentsOnly` lists only into the parents' history;
  - duplicates are merged ("milk" is already on the list, so its quantity goes up).
- **Vorlagen:** Jede Liste kann als Vorlage gespeichert werden. Aus einer Vorlage entsteht eine neue Liste (Packliste „Skiurlaub“, „Kindergeburtstag“).
- **Verknüpfung mit dem Kalender:**
  - Ein Eintrag oder eine ganze Liste kann **als Termin übernommen** werden. Dabei entsteht ein neuer Termin mit Verweis.
  - Ein Eintrag oder eine Liste kann mit einem **bestehenden Termin verknüpft** werden (Packliste ↔ Urlaubstermin).
  - Im Termin werden verknüpfte Listen/Einträge mit Fortschritt angezeigt. Im Eintrag wird der Termin angezeigt. Verknüpfungen zu einer privaten Liste sieht nur deren Besitzer.
  - Ein Eintrag mit Fälligkeit erscheint optional als Aufgabe in der Agenda-Ansicht.
- **Phase 2:**
  - **Wiederkehrende Einträge**, entweder nach festem Rhythmus (RRULE wie bei Terminen: täglich, wöchentlich …) oder „n Tage nach Erledigung“. Beim Abhaken entsteht die nächste Instanz als neuer Eintrag. Ihre ID wird aus Serie und laufender Nummer abgeleitet (UUIDv5), damit zwei Geräte, die offline gleichzeitig abhaken, dieselbe Folgeinstanz erzeugen statt zwei.
  - **Prioritäten** (`None`, `Low`, `Normal`, `High`), sortier- und filterbar; nicht bei Einkaufslisten.
  - **Unteraufgaben** in genau einer Ebene unter einem Eintrag, mit Fortschritt („2/5“) am Eintrag. Wird der Eintrag abgehakt, fragt die App, ob offene Unteraufgaben mit erledigt werden. Nicht bei Einkaufslisten.
  - **Automatische Listenzuordnung:** Bei der Schnellerfassung schlägt die App die passende Liste vor (bei Einkauf auch die Kategorie). Grundlage sind Name und Beschreibung der Listen (die Beschreibung dient als Anweisung) und die bisherigen Einträge. Das Modell ist vorgegeben und läuft **vollständig offline auf dem Gerät**. Vorgeschlagen werden nur Listen, in denen der Nutzer Einträge anlegen darf.
  - **Vorschläge aus dem Verlauf** für alle Listentypen (bisher nur „Zuletzt gekauft“), später auch Vorschläge für weitere Einträge anhand bisheriger.
- **Phase 3: Ortsbasierte Erinnerungen** (beim Betreten oder Verlassen eines Orts, z. B. „Supermarkt“). Sie sind persönlich und bleiben **nur auf dem Gerät**: Orte und Ortserinnerungen werden nicht synchronisiert und verlassen das Gerät nie. Umsetzung ohne Google Play Services über die Android-Standortdienste (Kap. 8); vorher ist ein Spike zu Akku und Genauigkeit nötig.

### 2.3 People-Graph (Phase 2)
- **Person:** Name, Spitzname, Foto, Geburtstag, Telefon, E-Mail, Adresse, **Allergien/Unverträglichkeiten**, Notizen, Kleidergrößen (nur für Familienmitglieder). Allergien sind Gesundheitsdaten, auch die von Freunden der Kinder; sie werden serverseitig zusätzlich verschlüsselt (Datenklassen in [THREAT-MODEL.md](THREAT-MODEL.md)).
- **Beziehungen** sind typisiert und gerichtet bzw. symmetrisch: `Elternteil von`, `Geschwister`, `befreundet mit`, `Partner`, `Großelternteil von`, `Betreuer/Trainer von`, frei definierbare Typen.
- **Gruppen/Cluster:** Kita, Schule/Klasse, Verein, Nachbarn. Eine Person kann mehreren Gruppen angehören.
- **Darstellung:** Graph-Ansicht mit Force-Directed-Layout, selbst gezeichnet mit Skia. Zoomen, Verschieben, Fokus auf eine Person (Nachbarschaft 1–2 Ebenen), Filter nach Gruppe. Zusätzlich gibt es eine Listenansicht.
- **Aktionen:** Anrufen, SMS, E-Mail und Navigation öffnen jeweils die System-Apps. Es gibt keinen eigenen Messenger.
- **Kontaktquelle:** Server oder CardDAV-Adressbuch. Wird ein CardDAV-Adressbuch genutzt, werden graph-spezifische Daten (Beziehungen, Gruppen, Allergien) im eigenen Server gehalten und per vCard-UID verknüpft.
- **Geschenkideen** pro Person (Phase 3, Sichtbarkeit Kap. 2.6).

### 2.4 Linkliste (Phase 2)
- Links zu Webseiten (`https://…`) und **Apps** (Android-Paketname → Launch-Intent). Freie Intent-URIs (`intent:` mit Komponente oder Extras) sind ausgeschlossen, weil sie beliebige Funktionen anderer Apps auslösen könnten.
- Ordner/Gruppen, Icon (Favicon, App-Icon oder eigenes), Sortierung per Drag & Drop.
- Sichtbarkeit wie bei Listen (`Family`, `ParentsOnly`, `Private`), z. B. Banking nur für Eltern. Links anlegen und ändern dürfen nur Eltern.
- Homescreen-Widget „Schnellzugriff“.

### 2.5 Dashboard & Widgets (Phase 2)
- Startseite: heutige und morgige Termine, offene Todos (mir zugewiesen bzw. fällig), nächste Geburtstage, Essen heute.
- Android-Widgets (RemoteViews): „Heute“ (Termine) und „Einkaufsliste“ (abhaken direkt im Widget).
- Widgets zeigen nie private oder `ParentsOnly`-Inhalte, weil der Startbildschirm für jeden sichtbar ist, der das Handy in der Hand hat.

### 2.6 Weitere Module (Phase 3)
- **Essensplan:** Woche mit Mahlzeiten pro Tag. Gerichte mit Zutaten, und ein Klick überträgt die Zutaten in die Einkaufsliste.
- **Notfall- und Infokarte:** Kinderarzt, Notfallnummern, Versicherungsnummern, Impfungen, Blutgruppe, Größen. Diese Daten sind besonders geschützt (siehe 5.3). Sie sind auch **ohne Netz** verfügbar: Dann öffnet die App sie lokal per Biometrie bzw. Gerätesperre und trägt den Zugriff beim nächsten Sync im Audit-Log nach.
- **Geschenkideen** pro Person (verknüpft mit dem Graph und dem Geburtstag). Die beschenkte Person sieht die Ideen für sich nie; Standard-Sichtbarkeit ist `Private`.
- **Anhänge** an Terminen und Todos (Dateispeicher auf dem Server). Sie haben die Sichtbarkeit ihres Objekts. Metadaten von Fotos (EXIF, insbesondere GPS-Position) werden beim Speichern entfernt.

### 2.7 „Wo ist was?“ – Haushalts-Memorizer (Phase 3)
Ein durchsuchbares Verzeichnis, in dem steht, wo sich was im Haus befindet (z. B. „Staubsauger → Schrank im Flur, EG“).
- **Orte als Hierarchie:** Gebäude/Etage → Raum → Möbel/Behälter → Fach (z. B. *EG → Flur → Garderobenschrank → unten links*). Orte haben selbst ein Foto, damit man „die blaue Kiste im Keller“ wiedererkennt.
- **Gegenstand:** Name, Ort, ein oder mehrere **Fotos**, Notiz, Menge, optional „verliehen an“ (Person aus dem Graph) und „zuletzt gesehen am“.
- **Keywords:**
  - manuell vergebene Schlagwörter;
  - **automatisch aus dem Text:** Normalisierung, Wortstamm, zusammengesetzte Wörter zerlegt (*Winterreifen → Winter, Reifen*), Synonym-Liste (*Staubsauger ↔ Sauger*);
  - **automatisch aus dem Foto:** Bilderkennung schlägt Labels vor (*vacuum cleaner → Staubsauger*), die der Nutzer bestätigt oder verwirft. Die Variante ist noch offen: on-device (ML Kit Image Labeling mit gebündeltem Modell, ohne Google-Konto) oder serverseitig (selbst gehostetes ONNX-Modell, z. B. CLIP).
- **Suche:** Volltextsuche über Name, Ort, Keywords und Notiz. Sie ist fehlertolerant (Tippfehler) und funktioniert offline (SQLite FTS5 lokal, PostgreSQL-Volltext/`pg_trgm` auf dem Server). Treffer zeigen Foto und den kompletten Ortspfad.
- **Schnellerfassung:** Foto aufnehmen, Ort aus den zuletzt genutzten wählen, Keywords werden vorgeschlagen, speichern.
- **Umzug/Aufräumen:** Ganze Behälter verschieben, und alle Gegenstände darin wandern mit.
- Optional: QR-Etiketten für Kisten. Das Etikett enthält nur eine zufällige ID; den Inhalt zeigt erst die App eines Familienmitglieds.
- **Schutz:** Ein Verzeichnis von Wertsachen samt Ort wäre bei einem Datenabfluss eine Einbruchskarte. Orte und Gegenstände haben deshalb eine Sichtbarkeit (`Family`, `ParentsOnly`, `Private`), und EXIF-Metadaten der Fotos werden beim Speichern entfernt.

---

## 3. Architektur

> Target architecture. What the code does today is specified in [openspec/specs/](../openspec/specs/). The platform
> services (3.2), the Android parts of chapter 8 and the DAV and ICS workers come with their features
> ([docs/BACKLOG.md](BACKLOG.md)).

```
┌──────────────────────────── Android-Gerät ────────────────────────────┐
│  FamilyHome.Client (Avalonia, MVVM)                                   │
│   Views ─ ViewModels ─ Services ─┬─ LocalStore (SQLite/EF Core)       │
│                                  ├─ SyncEngine (Outbox, Pull, SignalR)│
│                                  └─ Platform/: one interface per      │
│                                     feature (planned, 3.2)            │
│  FamilyHome.Client.Android: one implementation per feature, added     │
│                         with the feature (planned, 3.2)               │
└───────────────────────────────┬───────────────────────────────────────┘
                                │ mTLS mit Gerätezertifikat (REST + SignalR)
                          ┌─────▼─────┐
                          │   Caddy   │ Let's Encrypt, prüft Gerätezertifikat
                          └─────┬─────┘
┌───────────────────────────────▼───────────────────────────────────────┐
│  FamilyHome.Server (ASP.NET Core)                                     │
│   Geräte-Auth (Zertifikat) · Familien-CA · Sync-API · SyncHub         │
│   Domain-Services · EF Core ─► PostgreSQL                             │
│   DavSyncWorker (BackgroundService) ◄──► CalDAV/CardDAV-Server        │
│   IcsSubscriptionWorker (Schulferien etc., nur lesend)                │
└───────────────────────────────────────────────────────────────────────┘
```

### 3.1 Projekte

| Projekt | Ziel-Framework | Inhalt |
|---|---|---|
| `FamilyHome.Shared` | `net10.0` | Entitäts-Records, DTOs, Enums, Sync-Verträge (`SyncChange`, `PushRequest` …), Wiederholungsexpansion, Feiertagsberechnung, Berechtigungsregeln |
| `FamilyHome.Server` | `net10.0` | Web-API, SignalR-Hub, EF Core (Npgsql), DAV-Sync, Auth |
| `FamilyHome.Client` | `net10.0` | Avalonia-UI (Views, ViewModels, Controls wie Kalender und Graph), lokale DB, Sync-Engine, Lokalisierung |
| `FamilyHome.Client.Android` | `net10.0-android` | Android-Kopfprojekt; platform implementations, added per feature (3.2) |
| `FamilyHome.Client.Desktop` | `net10.0` | Desktop-Kopfprojekt für schnelle UI-Iteration (kein Produktziel) |
| `tests/*` | `net10.0` | xUnit v3: Shared-Logik, Server (WebApplicationFactory; Testcontainers/PostgreSQL geplant – the DevContainer has no Docker (openspec/specs/dev-environment/spec.md), so such tests would run only in the CI; locally the Compose service `db` is available) |

### 3.2 Plattform-Abstraktion

Planned. Platform code stays behind interfaces in `FamilyHome.Client/Platform`, one per feature, added when the
feature is built, with one implementation per head ([docs/GUIDELINES.md](GUIDELINES.md) §3). There are none yet. The
services planned so far:

- reminders (Android: AlarmManager; desktop: timer)
- notifications
- app launcher (URLs, app intents, phone, mail, maps)
- theme source (dynamic color palette)
- background sync (WorkManager)
- secure storage for keys and secrets (Android Keystore)
- widget updates

---

## 4. Synchronisation

### 4.1 Grundprinzip
- **Der Server ist die Wahrheit**, die Geräte halten eine vollständige lokale Kopie der Familiendaten, die sie sehen dürfen.
- **IDs werden auf dem Client erzeugt** (UUIDv7, `Guid.CreateVersion7()`). Neue Objekte lassen sich so offline anlegen und sofort verknüpfen.
- **Änderungen sind Patches** (nur geänderte Felder) und keine ganzen Objekte. Zwei Personen, die verschiedene Felder desselben Eintrags ändern, erzeugen dadurch keinen Konflikt.
- **Reihenfolge:** Der Server vergibt eine streng monotone **Sequenznummer** (`Seq`, `bigint`). Jede angenommene Änderung bekommt eine `Seq`.

### 4.2 Ablauf
1. **Local change:** it is written to the local database (the UI updates immediately) and placed into the **outbox** as a `PendingChange`; the local store, its outbox and the rebuild rules are specified in [openspec/specs/client-store/spec.md](../openspec/specs/client-store/spec.md).
2. **Push:** `POST /api/v1/sync/push` mit den Outbox-Einträgen (`ChangeId`, `EntityType`, `EntityId`, `Operation` = Upsert/Delete, `Patch` als JSON, `BaseSeq`). Der Server prüft die Rechte, wendet die Änderungen in einer Transaktion an, vergibt `Seq` und antwortet pro `ChangeId` mit „angenommen“, „abgelehnt + Grund“ oder „zusammengeführt“. Pushes sind **idempotent** über `ChangeId`.
3. **Broadcast:** Nach dem Commit sendet der Server per SignalR an alle verbundenen Geräte das Signal `ChangesAvailable(latestSeq)`.
4. **Pull:** `GET /api/v1/sync/pull` pages through the change log filtered by permissions, with a cursor and tombstones for deletions; see [openspec/specs/sync/spec.md](../openspec/specs/sync/spec.md).
5. **Erster Start:** Pull ab `since=0` (bzw. ein Snapshot-Endpunkt, falls die Datenmenge wächst).

**Prüfung der Patches auf dem Server:**
- `Seq`, `CreatedAt`, `CreatedBy`, `UpdatedAt` und `UpdatedBy` setzt der Server selbst; Werte vom Client dafür werden ignoriert. Besitz lässt sich also nicht per Patch übernehmen.
- Felder, die Zugehörigkeit oder Sichtbarkeit bestimmen (`ListId`, `ParentItemId`, `CalendarId`, `Visibility`), darf ein Patch nur ändern, wenn das Recht auf dem alten **und** auf dem neuen Zustand besteht. `Private` setzt nur der Besitzer, `ParentsOnly` nur ein Elternteil.
- Größe eines Patches und Zahl der Änderungen pro Push sind begrenzt; Texte werden auf Länge und Format geprüft.

### 4.3 Konflikte
- **Feldweise gilt: Wer zuletzt beim Server ankommt, gewinnt.** Die Server-Reihenfolge entscheidet.
- **Löschen gegen Bearbeiten:** Löschen gewinnt, die bearbeitende Seite bekommt einen Hinweis, wer gelöscht hat, und kann die Liste, falls berechtigt, aus dem Papierkorb wiederherstellen. Ausnahme: Ein abgehakter Einkaufseintrag, der gleichzeitig gelöscht wurde, bleibt gelöscht.
- **Wiederholte Termine:** Die Bearbeitung einer einzelnen Instanz erzeugt eine Ausnahme-Entität und keinen Patch an der Serie.
- **Zähler/Mengen:** Bei der Zusammenführung von Duplikaten sendet der Client eine „+n“-Operation statt eines absoluten Werts (`Operation = Increment`).
- **Löschungen** werden als Tombstones (`DeletedAt`) 90 Tage gehalten, danach bereinigt. Ein Client mit einem älteren Cursor macht einen vollständigen Resync. Der Papierkorb (30 Tage) liegt innerhalb dieser Frist; eine Wiederherstellung ist eine normale Änderung mit neuer `Seq`.
- **Entzug der Sichtbarkeit:** Verliert ein Account das Recht, ein Objekt zu sehen (z. B. Liste wird `Private` oder `ParentsOnly`), liefert der Pull dafür einen Entzug, der wie ein Tombstone wirkt. Das Gerät löscht das Objekt samt Einträgen, Erinnerungen und Suchindex lokal. Dasselbe gilt bei einem Rollenwechsel und für alle Daten eines deaktivierten Accounts.
- **Gesperrtes Gerät:** Erhält die App `DeviceRevoked` (oder lehnt der Server ihr Zertifikat ab, weil das Gerät gesperrt ist), löscht sie alle lokalen Daten samt Schlüsseln. Optional, von den Eltern einstellbar (Standard: aus), löscht die App ihre Daten auch selbst, wenn sie n Tage lang nicht synchronisieren konnte; ungesendete Änderungen in der Outbox gehen dabei verloren, darauf weist die App vorher hin.

### 4.4 Verbindung
- **App in the foreground:** the SignalR connection stays open (automatic reconnect); the order of push and pull, the live signal, failures and the sync status are specified in [openspec/specs/client-sync/spec.md](../openspec/specs/client-sync/spec.md). Still to come: a sync when the app returns to the foreground, and pull-to-refresh (ch. 7).
- **App im Hintergrund:** WorkManager synchronisiert periodisch (alle 15 Minuten, Android-Minimum) und bei Netzwechsel. Da Erinnerungen lokal geplant werden, ist die Verzögerung im Hintergrund akzeptabel.
- **Nach jedem Sync** werden die Alarme der nächsten 14 Tage neu geplant und die Widgets aktualisiert.

### 4.5 CalDAV/CardDAV (serverseitig)
- **Quelle** (`ExternalSource`): Typ (`CalDav` bzw. `CardDav`), Basis-URL, Benutzername, App-Passwort (verschlüsselt mit ASP.NET Data Protection), Sync-Intervall.
- **Zuordnung:** Je DAV-Collection wird ein App-Kalender bzw. -Adressbuch angelegt, mit Richtung `Bidirectional` oder `ReadOnly`.
- **Die Konfiguration ist getrennt:** Kalender können z. B. aus Nextcloud kommen, während Kontakte nur im eigenen Server liegen, oder umgekehrt.
- **Abruf:** WebDAV-Sync (RFC 6578, `sync-collection`) mit `sync-token`. Fallback ist ein ETag-Vergleich via `calendar-query`. Das Intervall beträgt standardmäßig 5 Minuten.
- **Schreiben:** Änderungen aus der App an DAV-gebundenen Objekten schreibt der Server per `PUT` mit `If-Match: <etag>` zurück. Bei `412` holt er neu, führt feldweise zusammen und versucht es erneut.
- **App-spezifische Felder** (Kategorie-ID, Personen, Fahrdienst, verknüpfte Todos) werden immer in der eigenen DB gehalten. Als `X-FAMILYHOME-*`-Properties ins iCal schreibt der Server sie nur, wenn das für die Quelle eingeschaltet ist (Standard: **aus**), denn sie verraten Namen und Tagesabläufe der Kinder an den Anbieter. Fremde Clients ignorieren sie.
- **Was das Haus verlässt:** Private und `ParentsOnly`-Objekte werden nie in externe Collections geschrieben. Beim Einrichten einer Quelle weist die App darauf hin, dass die Termine dieses Kalenders beim Anbieter liegen.
- **Erreichbare Ziele (SSRF-Schutz):** DAV- und ICS-Adressen müssen `https` sein. Ziele in privaten, Loopback- und Link-Local-Netzen, der Docker-Host und die internen Docker-Netze sind standardmäßig gesperrt. Ein Ziel im Heimnetz (z. B. die eigene Nextcloud) gibt ein Elternteil ausdrücklich mit Step-up frei, soweit die Sicherheitsrichtlinie das zulässt (Kap. 5.5). Geprüft wird die aufgelöste IP-Adresse, und zwar bei jeder Verbindung und jeder Weiterleitung erneut.
- **Bibliotheken:** `Ical.Net` (iCalendar); vCard per eigenem schlanken Parser oder `FolkerKinzel.VCards`. Das DAV-Protokoll wird selbst mit `HttpClient` umgesetzt, weil es keine reife .NET-CalDAV-Bibliothek gibt.

---

## 5. Benutzer, Rollen & Sicherheit

### 5.1 Accounts
- **Familie:** **Ein Server gehört genau einer Familie.** Es gibt keine Mandantentrennung im Datenmodell (kein `FamilyId`); die Familieneinstellungen sind ein einzelner Datensatz.
- **Benutzer** (`Account`): Anzeigename, Rolle, Admin-Recht, verknüpfte `Person`, `PasskeyRequired` (bei Kindern durch Eltern abschaltbar), registrierte Passkeys. **Es gibt kein Passwort.**
- **Rollen und Admin-Recht:**
  - Rollen sind `Parent` (Eltern), `Child` (Kind) und `None` (keine Familienrolle).
  - **Admin** ist ein Zusatzrecht. Es erlaubt Mitglieder einladen, Rollen und Admin-Recht ändern, Konten zurücksetzen (Kap. 5.4), Geräte entsperren, die Sicherheitsrichtlinie ändern (Kap. 5.5) und das Audit-Log lesen. **Jede Admin-Aktion verlangt ein frisches Step-up mit Passkey** (wie `sudo`). So nützen Admin-Rechte auf einem gestohlenen, entsperrten Handy nichts.
  - Ein Elternteil kann Admin sein. Kinder sind **nie** Admin.
  - **Reine Admin-Konten** (Rolle `None` + Admin) sind für Personen gedacht, die den Server betreuen, aber nicht zur Familie gehören. Sie erhalten über die API **keine Inhalte** (Termine, Listen, Personen, Notfallkarte usw.), sondern nur Konten, Geräte, Richtlinie und Audit-Log. Sie können deshalb auch keine Datenflüsse einrichten (Quellen, Export). Wer Zugriff auf den Host hat, sieht trotzdem die Datenbank (SECURITY-CONCEPT.md Kap. 1, Restrisiko „Betreiber“).
  - Wichtig: Wer Konten zurücksetzen darf, kann ein Konto übernehmen und dann dessen Inhalte sehen. Das lässt sich nicht verhindern, nur erschweren und sichtbar machen (Kap. 5.4: Stufen, R1–R4, Alarm an alle Admins, Audit-Log, Banner).
  - Ein Admin kann sich nicht selbst zurücksetzen (dafür Kap. 5.4, Stufe 3). **Der letzte aktive Admin** kann das Admin-Recht nie verlieren, nicht zum Kind herabgestuft und nicht deaktiviert werden; der Server verweigert das. Empfohlen sind mindestens **zwei Admins**; mit nur einem zeigt die App dauerhaft den Hinweis „Zweiten Admin einrichten“, erzwingt ihn aber nicht.
- **Ersteinrichtung:**
  - Der erste Start des Servers erzeugt die Familien-CA. Den Einrichtungscode erzeugt das Konsolenkommando `docker compose exec server dotnet FamilyHome.Server.dll setup-code`; er erscheint nur dort und **nie im Log**. Jeder Aufruf ersetzt den vorherigen Code, ein Code gilt 24 h.
  - Mit dem Code legt man das erste Konto samt Passkey an. Es ist **Elternteil und Admin**. Man erhält einmalig einen **Wiederherstellungscode** zum Ausdrucken.
  - Der Einrichtungscode hat mindestens 128 Bit Entropie, wird in konstanter Laufzeit geprüft und ist nach der Einrichtung ungültig; `/api/v1/setup/*` antwortet danach mit 404.
- **Einladung:**
  - Ein Admin erzeugt in der App eine Einladung (Rolle, Admin-Recht, Person, Passkey ja/nein, Gültigkeit 48 h). Neue Geräte für Kinder ohne Passkey darf auch ein Elternteil einladen. Sie wird als QR-Code (Server-Adresse und Code; Geheimnis mit 128 Bit), den nur der Scanner **in der App** einliest, oder als kürzerer Code zum Abtippen (`XXXX-XXXX-XXXX`, Geheimnis mit 40 Bit) angezeigt. Beide Codes beginnen mit einer Kennung der Einladung, damit Fehlversuche der richtigen Einladung zugeordnet werden.
  - **Den Anzeigenamen legt der Einladende fest** (bestehende Person verknüpfen oder neue anlegen; bei reinen Admin-Konten direkt in der Einladung). Wer beitritt, kann ihn nicht wählen; so kann sich niemand mit einer abgefangenen Einladung als „Mama“ ausgeben.
  - Für Eltern und Admins ist ein Passkey Pflicht. Bei Kindern ist er voreingestellt und abwählbar.
  - Eine Einladung ist mit dem Beitritt verbraucht, auch wenn der Beitritt danach abgelehnt wird oder abläuft.
  - Eine Einladung legt immer ein **neues** Konto an. Ein weiteres Gerät für ein bestehendes Konto meldet sich mit dessen eigenem Passkey an (Kap. 5.4, Stufe 0). Ausnahme: Kinder ohne Passkey, deren neue Geräte ein Elternteil oder Admin per Einladung an das bestehende Kinderkonto bindet.
  - Nach 5 Fehlversuchen insgesamt (über alle IP-Adressen) wird die Einladung ungültig.
  - **Vergleichscode:** Das neue Gerät zeigt einen sechsstelligen Code. Die bestätigende Person (Admin, bei Kindern auch ein Elternteil) **tippt ihn ein**; nach drei falschen Eingaben ist der Beitritt abgelehnt. Bloßes Vergleichen und „Ja“ tippen reicht nicht, denn das passiert oft ohne genaues Hinsehen. So fällt auf, wenn jemand eine abfotografierte oder weitergeleitete Einladung schneller eingelöst hat.
  - Bis zur Bestätigung hat das neue Gerät ein Zertifikat, das nur bis zum Ende der Wartefrist gilt, und erreicht damit nur die Abfrage des eigenen Status. Nach der Bestätigung erneuert es auf die normale Laufzeit. Ohne Bestätigung innerhalb von 48 h oder nach Ablehnung werden Gerät und neu angelegtes Konto gelöscht.
  - Ein Link `familyhome://join` öffnet höchstens die App mit dem Hinweis, den QR-Code dort zu scannen. Den Code übernimmt die App nie aus einem Link, denn das Custom Scheme kann jede andere App ebenfalls registrieren und den Link abfangen. Vor dem Beitritt zeigt die App den Servernamen groß an und verlangt eine Bestätigung. Eine App, die schon mit einem Server verbunden ist, wechselt nie den Server.
  - Reine Admin-Konten sehen beim Einladen eine Personenliste mit nur ID, Anzeigename, Erstellungsdatum, Rolle und Status (`GET /api/v1/invitations/people`), keine weiteren Inhalte.
- **Geräte-Identität:**
  - Jedes Gerät erhält beim Beitritt ein **kurzlebiges Zertifikat** der Familien-CA (7 Tage, automatisch erneuert). Der private Schlüssel liegt im Android Keystore.
  - Jede Verbindung ist **mutual TLS**; es gibt keine Access- oder Refresh-Tokens. Details in [SECURITY-CONCEPT.md](SECURITY-CONCEPT.md), Kap. 2.1.
- **Anmeldung:**
  - **Eltern und Kinder** melden sich mit **Passkey** an. Für Kinder können die Eltern den Passkey **deaktivieren**; dann bindet allein die von den Eltern bestätigte Einladung das Gerät.
  - Kritische Aktionen verlangen eine erneute Passkey-Bestätigung (Step-up). Jeder Beitritt wird bestätigt: ein neues Konto durch einen Admin (Kinder auch durch ein Elternteil), ein weiteres Gerät eines bestehenden Kontos nach Kap. 5.4, Stufe 0.
- **Geräteverwaltung:**
  - Admins sehen alle Geräte; Eltern sehen die eigenen und die ihrer Kinder.
  - **Sperren** (verlorenes Handy) wirkt sofort und darf eine breite Gruppe: jede Person für die eigenen Geräte, jedes Elternteil für die Geräte der Kinder, jeder Admin für alle Geräte. Sperren verschärft nur, deshalb ist es bewusst niedrigschwellig.
  - **Entsperren** und alles andere, was Zugang öffnet, darf nur ein Admin.
  - Sperrt jemand ein Gerät eines anderen Erwachsenen (Elternteil oder Admin), wird dieser benachrichtigt und kann das Gerät 7 Tage lang mit seinem Passkey selbst wieder freischalten. In dieser Zeit ist keine Wiederherstellung seines Kontos möglich (Kap. 5.4, R2).
- **Wiederherstellung des Zugangs:** gestuft nach dem, was der Person noch bleibt (Kap. 5.4).
- **Eltern und Admins sind gleichberechtigt:** Ein Elternteil zu entfernen oder zum Kind herabzustufen und einem Admin das Admin-Recht zu entziehen braucht die Bestätigung des Betroffenen oder eine Wartefrist von 72 Stunden mit Benachrichtigung (einstellbar, Kap. 5.5). Widerspricht der Betroffene in dieser Zeit, wird die Aktion abgebrochen. Das Audit-Log sehen alle Admins; niemand kann es in der App löschen.
- **App-Sperre:** Für Eltern und Admins ist sie standardmäßig an (einstellbar, Kap. 5.5). Private Inhalte und die Notfallkarte lassen sich so einstellen, dass sie sich nur mit starker Biometrie öffnen (`BIOMETRIC_STRONG`), nicht mit der Display-PIN. Das schützt vor Mitbewohnern, die die PIN kennen.
- **Gemeinsame Geräte (Phase 2):** Ein Gerät kann als „gemeinsam“ beitreten (z. B. Küchen-Tablet). Es gehört zu keinem Konto und keiner Person, sieht nur `Family`-Daten, bekommt keine persönlichen Erinnerungen und darf Einträge anlegen und abhaken, aber nichts löschen und nichts verwalten.
- **Mitglieder verlassen die Familie** (Auszug, Volljährigkeit, Trennung): Vor der Deaktivierung kann die Person ihre privaten Daten exportieren. Ihre privaten Listen und Termine werden 30 Tage nach der Deaktivierung gelöscht und nicht an andere übertragen; gemeinsame Daten bleiben. Ihre Geräte verlieren sofort den Zugriff und löschen ihre lokalen Daten. Für Eltern und Admins gilt zusätzlich die Regel „gleichberechtigt“.

### 5.2 Rechte

| Aktion | Eltern | Kind |
|---|---|---|
| Termine sehen | alle außer fremden privaten, an denen es nicht teilnimmt | `Family`-Termine, eigene und private, an denen es teilnimmt; keine `ParentsOnly`-Termine |
| Termine anlegen/ändern | alle sichtbaren; fremde private nicht | eigene + solche, an denen es teilnimmt (konfigurierbar); fremde private nicht |
| Termine löschen | alle sichtbaren; fremde private nicht | nur selbst angelegte |
| Eigene Termine anlegen | ja, jede Sichtbarkeit | ja; `Private` nur, wenn `ChildrenMayCreatePrivateEvents` an ist; nie `ParentsOnly` |
| Sichtbarkeit ändern | eigene Objekte frei; fremde nicht private zwischen `Family` und `ParentsOnly`; nach oder von `Private` nur der Ersteller | eigene Objekte zwischen `Family` und `Private` (gemäß Einstellung) |
| Todo-Listen sehen | alle außer fremden privaten | `Family`-Listen und eigene; keine `ParentsOnly`- und keine fremden privaten |
| Todo-Einträge abhaken | in allen sichtbaren Listen | in allen sichtbaren Listen |
| Todo-Einträge anlegen | in allen sichtbaren Listen | Einkauf + eigene Listen |
| Eigene Listen anlegen | ja, jede Sichtbarkeit | ja; `Private` nur, wenn `ChildrenMayCreatePrivateLists` an ist; nie `ParentsOnly` |
| Fremde Listen, Kategorien, Vorlagen verwalten | ja (außer fremden privaten) | nein |
| Aufräumfrist einer Liste einstellen | alle sichtbaren Listen | nur eigene Listen |
| Liste aus dem Papierkorb wiederherstellen | wer sie löschen durfte | wer sie löschen durfte |
| Einstellungen „Kinder dürfen private Listen anlegen“ und „… private Termine anlegen“ | ja | nein |
| Export einer Liste | sichtbare Listen, mit Step-up | sichtbare Listen, mit Step-up (Richtlinie „Streng“: nur Eltern) |
| Termin-Kategorien verwalten | ja | nein |
| Personen/Graph bearbeiten | ja | nur lesen (Phase 2) |
| Links anlegen/ändern | ja | nein, nur sichtbare nutzen (Phase 2) |
| Geschenkideen | anlegen; sehen außer den Ideen für sich selbst | eigene Ideen; nie die Ideen für sich selbst (Phase 3) |
| Essensplan | ja | lesen (Phase 3) |
| „Wo ist was?“ | gemäß Sichtbarkeit lesen und schreiben | gemäß Sichtbarkeit lesen, eigene Gegenstände anlegen (Phase 3) |
| Anhänge | wie das Objekt, an dem sie hängen | wie das Objekt, an dem sie hängen |
| Notfallkarte | lesen/schreiben (Step-up) | eigene Karte lesen |
| Quellen (DAV/ICS) | ja, mit Step-up | nein |
| Geräte sperren | eigene und die der Kinder | eigene |
| Beitritt eines Kindes bestätigen, neue Geräte für Kinder ohne Passkey einladen | ja | nein |
| Passkey-Pflicht eines Kindes abschalten, Kinder-Einstellungen | ja, mit Step-up | nein |

**Admin-Recht** (Zusatzrecht, jede Aktion mit frischem Step-up; Kap. 5.1):

| Aktion | Admin |
|---|---|
| Mitglieder einladen, Rollen ändern, Admin-Recht vergeben | ja; Entfernen, Herabstufen und Entzug des Admin-Rechts nur mit Bestätigung oder nach Wartefrist (Kap. 5.1) |
| Alle Geräte sehen und sperren | ja |
| Geräte entsperren | ja |
| Konto zurücksetzen bzw. Wiederherstellung bestätigen, ablehnen, Einspruch erheben | nach Kap. 5.4 |
| Sicherheitsrichtlinie ändern | ja; Lockerungen erst nach Frist (Kap. 5.5) |
| Audit-Log sehen | ja (enthält keine Inhalte) |
| Inhalte | nur über die Familienrolle; ein reines Admin-Konto sieht keine |

`Private` geht vor der Rolle: Für fremde private Listen und Termine gibt es keine Eltern- und keine Admin-Ausnahme. Gemeinsame Geräte (Kap. 5.1) haben feste Rechte: nur `Family`-Daten, anlegen und abhaken, nichts löschen oder verwalten.

Die Rechte werden **auf dem Server** durchgesetzt; die UI blendet nur aus. Die Regeln liegen in `FamilyHome.Shared` (`PermissionRules`), damit Client und Server dieselbe Logik nutzen.

### 5.3 Sicherheit & Datenschutz
Das vollständige Sicherheitskonzept steht in **[SECURITY-CONCEPT.md](SECURITY-CONCEPT.md)**: Bedrohungsmodell, Zero Trust, Transport, Datenverschlüsselung, Self-Updates, GitHub-Prüfroutinen und DevContainer. Die Kurzfassung:
- Öffentlich erreichbar ohne VPN, aber nur Geräte mit gültigem Zertifikat der Familien-CA erreichen den Server (mTLS am Proxy); Pinning des Server-Schlüssels beim Beitritt
- Rechte pro Objekt auf dem Server (deny by default, automatisch per Endpunkt-Inventar getestet), getrennte DB-Rollen, Audit-Log
- Jede Änderung durchläuft das **Security Gate** (Analyzer, Banned APIs, CodeQL, Semgrep, gitleaks, Linter für Container und Pipelines, Sicherheitstests)
- Lokale DB mit SQLCipher verschlüsselt (ab Phase 1), sensible Felder serverseitig zusätzlich verschlüsselt, verschlüsselte Backups mit Restore-Test
- Keine Telemetrie, keine Drittanbieter-SDKs
- Private Listen sind vor anderen Accounts geschützt (Server, Pull, Suche, Verknüpfungen), **nicht vor dem Betreiber** des Servers (DB-Zugriff, Backups). Ende-zu-Ende-Verschlüsselung ist ein offener Punkt (Kap. 11)
- Ortsdaten für Ortserinnerungen (Phase 3) bleiben auf dem Gerät und werden nicht synchronisiert
- Bedroht ist die Familie nicht nur von außen: Mitbewohner mit Kenntnis der Display-PIN, getrennte Partner und neugierige Kinder sind ausdrücklich Teil des Bedrohungsmodells (gestufte Wiederherstellung, Wartefristen bei Rollenänderungen, App-Sperre, gleichberechtigte Eltern und Admins; Kap. 5.1, 5.4)
- Daten verlassen den eigenen Server nur dort, wo die Familie es eingerichtet hat (CalDAV-Quellen, Export), und private bzw. `ParentsOnly`-Daten nie über CalDAV (Kap. 4.5)
- Wie streng Wiederherstellung, Datenflüsse und Gerätesperren sind, legt eine Sicherheitsrichtlinie mit Voreinstellungen fest; feste Untergrenzen lassen sich nicht abschalten (Kap. 5.5)

### 5.4 Wiederherstellung des Zugangs

Grundgedanke: **Wiederherstellung ist der Fall „nichts mehr da“.** Wer noch ein Gerät oder einen Passkey hat, nimmt einen leichteren, sicheren Weg. Bei echtem Totalverlust erreicht eine Benachrichtigung niemanden; dort braucht es eine Bestätigung durch einen Menschen (Admin, persönlich) oder die Host-Konsole. Begriffe: Ein **aktives Gerät** ist nicht gesperrt und hat in den letzten 14 Tagen synchronisiert. „Überall abmelden“ heißt: Das Konto hat kein aktives Gerät mehr.

| Stufe | Voraussetzung | Ablauf | Frist („Ausgewogen“) |
|---|---|---|---|
| **0 – Neues Gerät** | Passkey vorhanden (auch synchronisiert, z. B. im Passwortmanager) | Das neue Gerät meldet sich mit dem Passkey an. Bestätigt wird per Vergleichscode an einem aktiven Gerät desselben Kontos; hat das Konto keines, bestätigt ein Admin. Kann niemand bestätigen (einziger Admin ohne aktives Gerät), gilt die Frist der Stufe 2b. | keine |
| **1 – Neuer Passkey** | Aktives Gerät vorhanden, Passkey verloren oder gelöscht | Auf dem eingeschriebenen Gerät einen neuen Passkey anlegen, nach Entsperren von Gerät und App-Sperre. Weitere Geräte des Kontos und das Audit-Log werden benachrichtigt. | sofort; Step-up mit dem neuen Passkey erst nach 24 h |
| **2a – Admin-Zurücksetzen** | Kein aktives Gerät **und** kein Passkey; ein anderer Admin ist da | **Präsenz-Zeremonie:** Das Admin-Gerät zeigt einen QR-Code, das neue Gerät scannt ihn, beide zeigen einen Vergleichscode, die Person legt sofort ihren eigenen Passkey an. Der Admin kennt nie ein Geheimnis des Kontos. | keine; alle Admins werden informiert |
| **2b – Wiederherstellungscode** | Kein aktives Gerät und kein Passkey; Code vorhanden | Code am öffentlichen Endpunkt einlösen, neuen Passkey anlegen | 72 h; alle Admins werden informiert und dürfen Einspruch erheben |
| **3 – Host-Konsole** | Kein anderer Admin erreichbar und kein Code | Kommando im Server-Container stellt einen neuen Wiederherstellungscode aus | keine (wer den Host hat, hat ohnehin alles); Audit-Log |

Kinder ohne Passkey brauchen keine Wiederherstellung: Ein Elternteil oder Admin lädt ein neues Gerät an das bestehende Kinderkonto ein (Kap. 5.1).

**Regeln, die immer gelten** (nicht abschaltbar, Kap. 5.5):
- **R1 – Aktive Geräte zuerst fragen:** Hat das Konto aktive Geräte, ist Stufe 2a ausgeschlossen. Stufe 2b wird zur **Anfrage an diese Geräte**:
  - Zustimmung: sofort wirksam.
  - Ablehnung: abgebrochen, Alarm an alle Admins.
  - Keine Antwort: wirksam nach 7 Tagen. Das ist länger als übliche Offline-Zeiten wie Urlaub ohne Netz. Admins dürfen Einspruch erheben.
- **R2 – Keine Abkürzung über das Sperren:** Hat jemand anderes die Geräte eines Erwachsenen gesperrt, ist eine Wiederherstellung dieses Kontos 7 Tage lang gesperrt. Diese 7 Tage hat die Person, um ihre Geräte selbst wieder freizuschalten. So verhindert R2 „erst aussperren, dann übernehmen“.
- **R3 – Ablehnen nur mit starkem Faktor:** Zustimmen, Ablehnen, Einspruch und Abbruch gehen nur mit Passkey bzw. `BIOMETRIC_STRONG`, nie mit der Display-PIN allein. Ein gestohlenes Handy mit bekannter PIN kann eine legitime Wiederherstellung so nicht blockieren.
- **R4 – Bei Ausführung:**
  - Alle alten Passkeys und Geräte des Kontos werden widerrufen.
  - Ein neuer Wiederherstellungscode wird ausgestellt.
  - Beim nächsten Gerät des Kontos zeigt die App ein Banner: „Dein Konto wurde am … über … zurückgesetzt“, mit Hinweis auf das Audit-Log.
- **R5 – Vorsorge (Phase 2):**
  - Die App zeigt pro Konto eine Ampel „Wiederherstellbarkeit“.
  - Geprüft werden: zweites Gerät, zweiter Passkey (z. B. Sicherheitsschlüssel), Code als ausgedruckt bestätigt, zweiter Admin in der Familie.
  - Bei Rot fragt die App nach.
- **R6 – Benachrichtigung ehrlich:**
  - Ohne Push-Dienst erreichen Hinweise ein Gerät nur, wenn es synchronisiert; die App sagt das so.
  - Ab Phase 2 lässt sich ein zweiter Kanal einrichten: E-Mail über einen eigenen SMTP-Server oder selbst gehostetes Push (ntfy/UnifiedPush). Er dient **nur der Benachrichtigung**, nie als Weg zur Wiederherstellung.
- **R7 – Grenzen pro Konto:** höchstens eine offene Anfrage und drei pro Woche, zusätzlich zu den Rate Limits pro IP und global (SECURITY-CONCEPT.md Kap. 3.1).

**Einspruch der Admins (Stufe 2b):** Ein Einspruch bricht die Anfrage ab. Gegen eine neue Anfrage für dasselbe Konto kann derselbe Admin innerhalb von 30 Tagen nicht erneut Einspruch erheben; das kann dann nur ein anderer Admin. Ein einzelner Admin kann eine Wiederherstellung also nicht dauerhaft blockieren. Gibt es keinen anderen Admin, bleibt die Host-Konsole.

**Synchronisierte Passkeys:**
- Sie sind erlaubt und machen viele Wiederherstellungen überflüssig, z. B. beim Handywechsel.
- Beim Anlegen weist die App darauf hin: Wer das Konto des Passwortmanagers kontrolliert (z. B. ein gemeinsam genutztes Google-Konto), hat auch den Passkey.
- Der Server erkennt synchronisierbare Passkeys am WebAuthn-Flag „Backup Eligible“. Die Richtlinie kann „nur gerätegebundene Passkeys“ verlangen (Kap. 5.5).

Der Wiederherstellungscode ist einmalig nutzbar, wird als Hash gespeichert und nach Gebrauch neu ausgestellt. Die App empfiehlt, ihn nicht offen im Haushalt aufzubewahren. Jeder Schritt steht im Audit-Log.

**Restrisiko:** Wer das entsperrte Handy **und** die Display-PIN einer Person hat, ist für das System diese Person, solange keine starke Biometrie verlangt wird (App-Sperre, Kap. 5.1).

### 5.5 Sicherheitsrichtlinie

Die Familie wählt eine **Voreinstellung** und kann einzelne Punkte anpassen. Der Server speichert die Richtlinie und setzt sie durch. Ändern dürfen sie nur Admins, jede Änderung mit Step-up. Ausnahmen sind die Einstellungen „Kinder dürfen private Listen anlegen“ und „Kinder dürfen private Termine anlegen“; sie stellen die Eltern ein (Kap. 5.2).

- **Verschärfen wirkt sofort.**
- **Lockern wirkt erst nach der aktuell geltenden Frist der Stufe 2b** (bei „Ausgewogen“ 72 h). Alle Admins werden benachrichtigt, und jeder Admin kann widersprechen. Sonst könnte man jede Schutzmaßnahme erst abschalten und dann ausnutzen.

**Phasen:** In Phase 0/1 gilt fest „Ausgewogen“. Die Richtlinie wird gespeichert, ist aber in der App noch nicht änderbar. Ab Phase 2 gibt es die Oberfläche mit Voreinstellungen.

| Einstellung | Optionen | Streng | **Ausgewogen (Standard)** | Komfort |
|---|---|---|---|---|
| Wege der Wiederherstellung | nur Code (2b) / Code und Admin (2a + 2b) | nur Code | Code und Admin | Code und Admin |
| Frist der Stufe 2b | 24 h / 72 h / 7 Tage | 7 Tage | 72 h | 24 h |
| Frist ohne Antwort aktiver Geräte (R1) | 7 / 14 Tage | 14 Tage | 7 Tage | 7 Tage |
| Step-up mit neuem Passkey nach Stufe 1 | nach 24 h / 72 h | 72 h | 24 h | 24 h |
| Notfallzugang über die Host-Konsole | an / aus | aus | an | an |
| Synchronisierte Passkeys | erlaubt / nur gerätegebunden | nur gerätegebunden | erlaubt (mit Hinweis) | erlaubt (mit Hinweis) |
| Elternteil oder Admin entfernen, herabstufen, Admin-Recht entziehen | nur Bestätigung / Bestätigung oder 72 h / Zustimmung eines zweiten Admins | nur Bestätigung | Bestätigung oder 72 h | Zustimmung eines zweiten Admins |
| CalDAV: was darf hinaus | nichts (nur lesen) / nur `Family` | nur lesen | nur `Family` | nur `Family` |
| `X-FAMILYHOME-*`-Felder | aus / nur Kategorie / alle | aus | aus | alle |
| Ziele im Heimnetz (SSRF, Kap. 4.5) | gesperrt / einzeln freigegeben / alle privaten Netze | gesperrt | einzeln freigegeben | alle privaten Netze |
| Export einer Liste | nur Eltern / alle mit Sichtrecht | nur Eltern | alle mit Sichtrecht | alle mit Sichtrecht |
| App-Sperre | aus / Eltern und Admins / alle; Sperre nach 1, 5 oder 15 min | alle, 1 min | Eltern und Admins, 5 min | aus |
| Private Inhalte nur mit starker Biometrie | aus / pro Person wählbar / Pflicht | Pflicht | pro Person | aus |
| Lokale Löschung ohne Sync (Kap. 4.3) | aus / 14 / 30 / 90 Tage | 14 Tage | aus | aus |
| `Family`-Inhalte auf dem Sperrbildschirm | zeigen / ausblenden | ausblenden | zeigen | zeigen |
| Nur hardwaregestützte Geräte | an / aus | an | aus | aus |
| Kinder dürfen private Listen anlegen | an / aus | aus | aus | an |
| Kinder dürfen private Termine anlegen | an / aus | aus | aus | an |
| Server-Updates übernehmen (Sicherheits-Releases immer sofort) | sofort / nach 48 h / nach 7 Tagen | 48 h | 48 h | sofort |
| Aufbewahrung des Audit-Logs | 90 Tage / 1 Jahr / unbegrenzt | unbegrenzt | 1 Jahr | 90 Tage |

**Feste Untergrenzen** (in keiner Voreinstellung abschaltbar):
- mTLS mit Gerätezertifikat und die Rechteprüfung auf dem Server
- Step-up bei jeder Admin-Aktion und beim Export
- Regeln R1–R4 und R7 der Wiederherstellung (Kap. 5.4); die Frist der Stufe 2b beträgt mindestens 24 h
- Audit-Log und Benachrichtigung aller Admins bei jeder Wiederherstellung, Rollenänderung, Vergabe oder jedem Entzug des Admin-Rechts und jeder Lockerung der Richtlinie
- Private und `ParentsOnly`-Objekte gehen nie zu externen DAV-Anbietern
- Kein Inhalt auf dem Sperrbildschirm bei privaten, `ParentsOnly`- und Notfallkarten-Inhalten
- Reine Admin-Konten erhalten keine Inhalte

Damit bleibt auch die lockerste Voreinstellung „Komfort“ nachvollziehbar und nie still.

---

## 6. Datenmodell (MVP)

Gemeinsame Basisfelder jeder synchronisierten Entität:
`Id (Guid v7)`, `Seq (long)`, `CreatedAt`, `CreatedBy`, `UpdatedAt`, `UpdatedBy`, `DeletedAt?`

```
FamilySettings  Name, TimeZone, Bundesland (für Feiertage),
                ChildrenMayCreatePrivateLists, ChildrenMayCreatePrivateEvents   (genau ein Datensatz)
AccountPreferences  AccountId, SnoozeEnabled, AppLockEnabled, BiometricOnlyForPrivate
                                                                   (nur für den eigenen Account sichtbar)
Person          DisplayName, Color, Birthday?, IsFamilyMember, AccountId?
SecurityPolicy  Preset(Strict|Balanced|Comfort), einzelne Werte gemäß Kap. 5.5,
                PendingRelaxation?                     (genau ein Datensatz, nur Server; Admins lesen)
Account         DisplayName, Role(Parent|Child|None), IsAdmin, PersonId?, PasskeyRequired, IsActive,
                DeactivatedAt?, RecoveryCodeHash (nur Server), LastResetAt?, LastResetVia?,
                WebAuthnUserHandle (32 Zufallsbytes, eindeutig, neu bei jedem Zurücksetzen; nur Server)
Passkey         AccountId, CredentialId, PublicKey, SignCount, AaGuid, BackupEligible, BackupState, Transports,
                Name, CreatedAt, LastUsedAt?, NotForStepUpBefore?, RevokedAt?          (nur Server)
WebAuthnChallenge  Purpose(Registration|StepUp|DeviceLogin), Challenge, AccountId?, DeviceId?, Action?,
                ResourceId?, BodyHash?, CreatedAt, ExpiresAt, UsedAt?       (nur Server, 2 min, einmalig)
Device          Kind(Personal|Shared), AccountId? (leer bei Shared), Name, CertThumbprint, CertNotAfter,
                AttestationLevel, IsActive, RevokedBy?, LastSeenAt,
                PreviousCertThumbprint?, PreviousCertNotAfter? (Überlappung nach Erneuerung, gilt bis zur
                ersten Nutzung des neuen Zertifikats oder bis zum Ablauf), LastRenewedAt?,
                ApprovedAt? (leer = wartet auf Bestätigung)
Invitation      LookupId, QrSecretHash, TypedSecretHash, Role, IsAdmin, PersonId?, DisplayName,
                PasskeyRequired, TargetAccountId? (weiteres Gerät für Kind ohne Passkey), CreatedBy,
                CreatedAt, ExpiresAt, RedeemedAt?, RevokedAt?, FailedAttempts          (nur Server)
Enrollment      Kind(Setup|Invitation), InvitationId?, WebAuthnUserHandle, WebAuthnChallengeId?,
                KeyAttestationChallenge, CreatedAt, ExpiresAt, UsedAt?     (nur Server, 5 min, einmalig)
ServerState     SetupCodeHash?, SetupCodeExpiresAt?, SetupCompletedAt?     (genau ein Datensatz, nur Server)

Calendar        Name, Color, SourceId?, ExternalHref?, Direction, IsVisibleByDefault
EventCategory   Name, Color, Icon, SortOrder
Event           CalendarId, Title, Description, Location, Start, End, IsAllDay,
                TimeZone, RRule?, ExDates[], CategoryId?, Visibility(Family|ParentsOnly|Private),
                DropOffPersonId?, PickUpPersonId?, ExternalUid?, ExternalEtag?
EventOverride   EventId, RecurrenceId, (gleiche Felder wie Event, nullable) , IsCancelled
EventAttendee   EventId, PersonId
Reminder        OwnerType(Event|TodoItem), OwnerId, OffsetMinutes?, AbsoluteAt?, AccountId? (persönlich)

TodoList        Name, Description?, Kind(General|Shopping|Packing|Project), Icon, Color,
                IsTemplate, IsArchived, Visibility(Family|ParentsOnly|Private),
                PurgeDoneAfterDays, SortOrder, LinkedEventId?
TodoCategory    Name, Icon, Color, StoreSortOrder
TodoItem        ListId, Title, Quantity?, Unit?, CategoryId?, Note, IsDone, DoneAt?, DoneBy?,
                AssigneePersonId?, DueAt?, LinkedEventId?, SortOrder,
                Priority, ParentItemId?,                                        (Phase 2)
                RRule?, RecurrenceMode?(Schedule|AfterCompletion), SeriesId?, OccurrenceIndex?  (Phase 2)
PurchaseHistory Title, CategoryId?, Unit?, LastUsedAt, UseCount, Scope(Family|Parents|Account),
                OwnerAccountId?        (für Vorschläge, getrennt nach Sichtbarkeit; ab Phase 2 + ListId? für alle Listentypen)

ExternalSource  Kind(CalDav|CardDav|IcsSubscription), Url, Username, SecretProtected,
                SyncToken?, LastSyncAt, IntervalMinutes, WriteAppProperties, AllowPrivateNetwork
                                                               (nur Server, nie an Clients)
PendingSecurityAction  Kind(NewDevice|CodeRecovery|AdminReset|RemoveMember|DemoteParent|RevokeAdmin|RelaxPolicy),
                TargetAccountId?, DeviceId?, RequestedBy?, RequestedAt, ExecutableAfter, ExpiresAt,
                ComparisonCodeHash?, FailedCodeAttempts, CreatedAccount,
                Status(Pending|Approved|Rejected|Objected|Cancelled|Executed), DecidedBy?, DecidedAt?
                                                                   (nur Server; Kap. 5.4, 5.5)

ChangeLog       Seq, EntityType, EntityId, ChangedFields, Visibility  (nur Server)
AuditLog        ChainIndex, At, AccountId?, DeviceId?, Action, Details?, Mac
                                                                   (nur Server, nur anhängen, HMAC-Kette)
AuditChainHead  LastIndex, LastMac, KeyProtected, CreatedAt     (nur Server, genau eine Zeile)
```

Nur lokal auf dem Gerät (nie synchronisiert, Phase 3): `Place` (Name, Lat, Lon, Radius) und `LocationReminder` (TodoItemId, PlaceId, Trigger Enter|Exit).

Zeiten: Termine werden mit Zeitzone (IANA) gespeichert, intern zusätzlich als UTC (`StartUtc`/`EndUtc`) für Abfragen. Ganztägige Termine sind `DateOnly`.

---

## 7. UI-Struktur

Untere Navigationsleiste (Material 3 Navigation Bar):

1. **Heute**: im MVP eine einfache Agenda für heute/morgen plus fällige Todos, später das Dashboard
2. **Kalender**: Ansichtsumschalter oben, FAB „Neuer Termin“, Filter-Sheet (Kalender, Personen, Kategorien)
3. **Listen**: Übersicht der Listen nach Typ, FAB „Neue Liste / aus Vorlage“
4. **Leute**: ab Phase 2
5. **Mehr**: Links (Phase 2), Notfallkarte und „Wo ist was?“ (Phase 3), Einstellungen, Quellen, Familie & Geräte, für Admins zusätzlich **Verwaltung** (Konten, alle Geräte, ausstehende Sicherheitsaktionen, Audit-Log, ab Phase 2 Sicherheitsrichtlinie und Ampel „Wiederherstellbarkeit“). Ein reines Admin-Konto sieht nur „Verwaltung“ und „Einstellungen“

**Überall:** In der oberen App-Leiste zeigt ein Symbol den Sync-Status (synchron, n Änderungen ausstehend, offline, Fehler); Antippen startet den Sync. Daneben öffnet die Lupe die globale Suche (Kap. 2.2). Die Listen-Übersicht hat zusätzlich den Papierkorb, jede Liste eine Suche innerhalb der Liste, jeder Eintrag eine Detailansicht.

**Gemeinsames Gerät (Phase 2):** nur Heute, Kalender und Listen mit `Family`-Daten; unter „Mehr“ nur Info.

Prinzipien: einhändig bedienbar, schnelles Erfassen (Einkaufseintrag in einer Zeile mit Autovervollständigung, Termin-Schnellerfassung „Morgen 15 Uhr Fußball Max“ in Phase 2), große Touch-Ziele, Dark Mode.

**Theme:** Avalonia FluentTheme as the base with our own Material 3 styles (resource tokens `md.sys.color.*`). Planned (3.2): on Android a theme source will supply the system palette (`android.R.color.system_accent1_*` and so on), and the desktop will use a fixed fallback palette; until then every head uses the fixed palette.

---

## 8. Android-Spezifika

> Target design; only parts of it are in the code (for example the hardening row). Reminders, notifications, background
> sync, widgets, deep links and external apps are not: their unused placeholders were removed together with their
> permissions. Each comes back with its feature, together with the manifest entries it needs.

| Thema | Umsetzung |
|---|---|
| Erinnerungen | `AlarmManager.setExactAndAllowWhileIdle`, Berechtigung `USE_EXACT_ALARM` (zulässig für Kalender-Apps), Neuplanung bei `BOOT_COMPLETED`, `TIMEZONE_CHANGED` und nach jedem Sync |
| Benachrichtigungen | Kanäle „Termine“, „Aufgaben“, „Geburtstage“, „Sync-Hinweise“. Laufzeitberechtigung `POST_NOTIFICATIONS` (API 33). Aktionen: „Erledigt“, „Schlummern“ (pro Account abschaltbar). Verpasste Erinnerungen bleiben als dauerhafte Benachrichtigung (`setOngoing`) bis zur Erledigung oder Bestätigung. Benachrichtigungen zu privaten, `ParentsOnly`- und Notfallkarten-Inhalten: `VISIBILITY_PRIVATE` mit neutraler öffentlicher Version („Neue Erinnerung“) |
| Export | Storage Access Framework (`ACTION_CREATE_DOCUMENT`), keine Speicher-Berechtigung |
| Ortserinnerungen (Phase 3) | Ohne Google Play Services: `LocationManager` (z. B. `addProximityAlert` oder eigene Prüfung mit dem Fused-/Network-Provider des Systems), Berechtigungen `ACCESS_FINE_LOCATION` + `ACCESS_BACKGROUND_LOCATION` nur bei Nutzung der Funktion. Orte nur in der lokalen SQLCipher-DB, nicht im Sync. Play: Deklaration „Standort im Hintergrund“ nötig |
| Hintergrund-Sync | WorkManager (`Xamarin.AndroidX.Work.Runtime`): periodisch und auf Netz-Constraint |
| Widgets | `AppWidgetProvider` + `RemoteViews`/`RemoteViewsService` (native Android-Layouts im Kopfprojekt) |
| Deep-Links | Intent-Filter `familyhome://` (Termin öffnen; `join` nur als Hinweis auf den In-App-Scanner, ohne Code). Alle Parameter gelten als feindlich und werden auf Länge und Format geprüft |
| Externe Apps | `PackageManager.GetLaunchIntentForPackage`; `<queries>` im Manifest für Paket-Sichtbarkeit. Keine freien Intent-URIs (Kap. 2.4) |
| App-Sperre | `BiometricPrompt`; für private Inhalte und Notfallkarte wahlweise nur `BIOMETRIC_STRONG` (Kap. 5.1) |
| Varianten | Ein Code, zwei Builds über `-p:Distribution=Play\|Direct`. **Play:** Updates über Play (In-App-Updates-API für Pflicht-Updates), kein `REQUEST_INSTALL_PACKAGES`. **Direct** (GitHub Releases): eigener Selbst-Updater mit Ed25519-signiertem Manifest, Installation per `PackageInstaller`-Session, nach dem ersten Update still (SECURITY-CONCEPT.md, Kap. 5.1) |
| Passkeys | AndroidX Credential Manager (`Xamarin.AndroidX.Credentials`) **ohne** `credentials-play-services-auth`, also ohne Google-SDK. Der Nutzer wählt den Passkey-Anbieter selbst (Google Passwortmanager, Bitwarden, 1Password …) oder einen Hardware-Sicherheitsschlüssel. Hat ein Gerät keinen Anbieter, sagt die App das klar und nennt diese Alternativen; eine Anmeldung ohne Passkey gibt es für Erwachsene nicht. Die Relying-Party-ID ist die Domain des Familien-Servers, der `/.well-known/assetlinks.json` automatisch ausliefert |
| Gerätezertifikat | Schlüssel im Android Keystore (StrongBox, falls vorhanden), CSR beim Beitritt, mTLS über `AndroidMessageHandler` mit eigenem `KeyManager`; SignalR über Server-Sent Events (Spike in Phase 0) |
| Play-Richtlinien | `USE_EXACT_ALARM` als Kalender-Kernfunktion deklarieren. Zielgruppe „Eltern“ (Familien-Richtlinie prüfen, da Kinder die App mitnutzen). Datensicherheits-Formular: keine Datenweitergabe, kein Tracking |
| Härtung | `network_security_config` ohne Klartext, `allowBackup=false`, `FLAG_SECURE` auf sensiblen Screens (Notfallkarte, private Listen und Termine, Einladungs-QR, Wiederherstellungscode), nur nötige Komponenten exportiert, der Beitritt zeigt den Server und verlangt eine Bestätigung. Vor jedem Step-up ein eigener Dialog mit der Aktion (Text aus einer lokalen Liste, nie vom Server). Eingabefelder für private und sensible Inhalte mit `IME_FLAG_NO_PERSONALIZED_LEARNING` (Tastatur-Apps lernen nicht mit). Bestätigungsdialoge (Beitritt, Step-up, Wiederherstellung) mit `filterTouchesWhenObscured` gegen Overlays |
| Signierung | APK Signature Scheme v3. Play: Play App Signing, der Upload-Schlüssel liegt im GitHub-Environment `release`. Direct: eigener Release-Schlüssel ebenfalls nur dort, nie im Repo oder im DevContainer |

---

## 9. Server-API (MVP, Überblick)

Alle Pfade außer den als **öffentlich** markierten verlangen ein gültiges Gerätezertifikat (mTLS am Proxy plus Prüfung im Server).

```
öffentlich  GET  /.well-known/assetlinks.json   für Passkeys (statisch)
öffentlich  POST /api/v1/setup/begin            Ersteinrichtung, Runde 1: Setup-Code, Familien- und Anzeigename →
                                                Passkey-Optionen + Attestation-Challenge (danach dauerhaft 404)
öffentlich  POST /api/v1/setup/complete         Runde 2: Passkey-Registrierung + CSR + Attestierungskette →
                                                Gerätezertifikat + Wiederherstellungscode (einmalig)
öffentlich  POST /api/v1/join/begin             Einladung einlösen, Runde 1: Code → Name, Rolle, Passkey-Optionen
                                                (fehlen bei Kind ohne Passkey) + Attestation-Challenge
öffentlich  POST /api/v1/join/complete          Runde 2: Passkey-Registrierung + CSR → Gerätezertifikat (Gerät wartet)
                                                + Vergleichscode. Beide Join-Routen nur erreichbar, solange eine
                                                Einladung offen ist. Neues Gerät mit vorhandenem Passkey (Stufe 0):
                                                eigene Routen, Kap. 5.4
öffentlich  POST /api/v1/recovery               Wiederherstellung per Code (Stufe 2b) oder Zeremonie-Token (Stufe 2a),
                                                Wiederfreischaltung eines gesperrten Geräts per Passkey; Rate Limit
                                                pro IP, global und pro Konto (R7)

GET  /api/v1/info                     Server-Version, API-Version, Capabilities, minAppVersion (auch wartende Geräte)
GET  /api/v1/enrollment/status        Pending | Approved (nur dieser Endpunkt und /info sind für ein wartendes
                                      Gerät erreichbar; abgelehnte oder abgelaufene Geräte sind gelöscht → 401)
POST /api/v1/device/renew             neues Zertifikat per CSR (automatisch ab < 3 Tagen Restlaufzeit); nur mit
                                      demselben Schlüssel, max. 1×/Stunde je Gerät, CSR ≤ 4 KB
POST /api/v1/stepup/begin            Challenge für eine kritische Aktion, gebunden an Gerät, Konto, Aktion,
                                      Ressource und SHA-256 des Request-Bodys; 2 min, einmalig. Die Assertion
                                      reist im Header X-FamilyHome-StepUp der kritischen Anfrage mit (kein
                                      Token, kein /finish); fehlt sie: 428, ist sie ungültig: 403 + Audit-Log
POST /api/v1/passkeys                 neuer Passkey auf einem eingeschriebenen Gerät (Stufe 1)
GET  /api/v1/devices · POST /api/v1/devices/{id}/block   sehen bzw. sperren (eigene; Eltern: auch Kinder; Admin: alle)
POST /api/v1/devices/{id}/unblock     (Admin, Step-up; eigenes Gerät 7 Tage lang per Passkey)
GET  /api/v1/security-actions         ausstehende Aktionen, die das eigene Konto betreffen; Admin: alle
POST /api/v1/security-actions/{id}/approve · /reject   (betroffenes Konto bzw. bei Stufe 0 bestätigender Admin;
                                      Passkey oder BIOMETRIC_STRONG, R3). Beitritt: approve mit eingetipptem
                                      Vergleichscode und Step-up (Admin, bei Kindern auch Eltern); reject ohne
                                      Step-up, weil es nur Zugang entzieht
POST /api/v1/security-actions/{id}/object              (Admin, Step-up; Einspruch nach Kap. 5.4)

Admin (jede Aktion mit frischem Step-up):
POST /api/v1/invitations              (Kinder-Geräte ohne Passkey auch Eltern); Codes nur in dieser Antwort
GET  /api/v1/invitations · DELETE /api/v1/invitations/{id}   offene Einladungen ohne Codes; widerrufen
                                      (Eltern: nur eigene)
GET  /api/v1/invitations/people       Personenliste zum Einladen: nur ID, Anzeigename, Erstellungsdatum, Rolle,
                                      Status (auch für reine Admin-Konten)
GET/PATCH /api/v1/accounts            Rollen, Admin-Recht, Deaktivierung (Wartefristen nach Kap. 5.1)
POST /api/v1/accounts/{id}/reset      Präsenz-Zeremonie Stufe 2a starten → kurzlebiges Zeremonie-Token als QR
GET/PUT /api/v1/security-policy       Richtlinie (Kap. 5.5; Lockerung erst nach Frist)
GET  /api/v1/audit                    Audit-Log (ohne Inhalte)

GET  /api/v1/sync/pull?since=&limit=
POST /api/v1/sync/push
GET  /api/v1/sync/snapshot            (Erst-Sync, optional)

GET/POST/PUT/DELETE /api/v1/sources   (Eltern; DAV-/ICS-Quellen konfigurieren, Collections entdecken)
GET  /api/v1/app/latest               (nur Direct-Variante) signiertes Update-Manifest

SignalR: /hubs/sync   Server→Client: ChangesAvailable(long seq), SourceSyncStatus(...), DeviceRevoked
                      Transport: Server-Sent Events (mTLS-fähig), Client→Server: keine Daten
intern   GET  /health                 nur im Container-Netz (Docker-Healthcheck), nicht über den Proxy
```

---

## 10. Phasenplan

| Phase | Inhalt | Ergebnis |
|---|---|---|
| **0 – Fundament** | DevContainer (mit Egress-Firewall), Solution, **Security Gate** und GitHub-Prüfroutinen (SECURITY-CONCEPT.md Kap. 6–7), Familien-CA, Gerätezertifikate + mTLS über Caddy (inkl. Spike unter .NET Android), Passkeys, Audit-Log, Ersteinrichtung, Sync-Kern (Push/Pull/SignalR) mit Tests inkl. Prüfung der Patch-Felder, Step-up, Admin-Zusatzrecht und reine Admin-Konten, Wiederherstellung nach Stufenmodell 0–3 mit R1–R4 und R7 (Richtlinie fest „Ausgewogen“), Vergleichscode beim Beitritt, App-Shell mit Navigation, Login/Join, lokale DB, Theme, DE/EN | Gerät kann sich verbinden, Daten fließen |
| **1 – MVP** | Kalender (alle Ansichten, Kategorien, Personen, Wiederholungen, Erinnerungen, Feiertage), Todos & Einkauf (Listen, Kategorien, Vorlagen, Vorschläge, Kalender-Verknüpfung, Sichtbarkeit inkl. privater Listen, Detailansicht, Suche über Todos und Termine, automatisches Aufräumen, Export, Papierkorb, Sync-Anzeige), Sichtbarkeit für Termine, App-Sperre, gleichberechtigte Eltern, Mitglieder verlassen die Familie, Härtung von Benachrichtigungen und Eingabefeldern, lokale Löschung gesperrter Geräte, CalDAV bidirektional (ohne private Daten, mit SSRF-Schutz), Schulferien-ICS, Notifications, Hintergrund-Sync, SQLCipher, Updates (Play bzw. Selbst-Updater), Versions-Aushandlung App↔Server, signiertes Server-Deployment mit Rollback, Backups | Familie nutzt die App täglich |
| **2** | People-Graph inkl. CardDAV, Geburtstage aus dem Graph, Fahrdienst, Linkliste, Dashboard, Widgets, Schnellerfassung, gemeinsame Geräte, Sicherheitsrichtlinie mit Voreinstellungen und Oberfläche (Kap. 5.5), Ampel „Wiederherstellbarkeit“, Benachrichtigung per E-Mail (eigener SMTP) bzw. ntfy/UnifiedPush; Todos: Wiederholungen, Prioritäten, Unteraufgaben, automatische Listenzuordnung (offline), Vorschläge aus dem Verlauf | |
| **3** | Essensplan, Notfallkarte, Geschenkideen, Anhänge, „Wo ist was?“ (Memorizer mit Fotos und Auto-Keywords), ortsbasierte Erinnerungen (nur auf dem Gerät) | |

---

## 11. Offene Punkte
- Projektwebsite, Patreon-Seite
- Ist ein Patreon-Link **in der Play-Variante** mit der Play-Zahlungsrichtlinie vereinbar? Bis zur Klärung steht er nur in der Direct-Variante, im README und auf der Website
- F-Droid: Unterstützt deren Build-Infrastruktur .NET Android? Sind reproduzierbare Builds machbar?
- Eigener Testserver für die Entwicklung (Homeserver/NAS/VPS mit Domain und Portfreigabe 443). Er ist auch Voraussetzung für die manuelle Prüfung von Passkeys auf einem echten Gerät, weil Android Passkeys nur für eine Domain mit passender `assetlinks.json` anlegt
- Bundesland für die Feiertage und die Quelle für das Schulferien-ICS
- Gibt es bereits einen CalDAV-Server (Nextcloud o. ä.) für erste Integrationstests? Im DevContainer läuft zum Testen ein **Radicale**.
- Welche Familienmitglieder bekommen Geräte bzw. Accounts (für Seed-/Testdaten)
- ML-Laufzeit, gemeinsam für „Wo ist was?“ (Bilderkennung) und die automatische Listenzuordnung (Textklassifikation, muss offline auf dem Gerät laufen): ONNX Runtime on-device, ML Kit (Google-SDK, Spannung zu „keine Drittanbieter-SDKs“) oder für den Memorizer serverseitig (ONNX)? Modellgröße gegen APK-Größe abwägen
- Ende-zu-Ende-Verschlüsselung privater Listen und Termine (Schutz auch vor dem Server-Betreiber) – nötig oder akzeptiertes Restrisiko? Bis zur Entscheidung gilt SECURITY-CONCEPT.md Kap. 1 (Restrisiko, dokumentiert)
- Gastrolle für Großeltern, Babysitter und Betreuer (eingeschränkte, zeitlich begrenzte Sicht), damit niemand ein Elternkonto teilt
- Patchwork-Familien (ein Kind in zwei Haushalten mit zwei Servern): für Version 1 ausgeschlossen, Konzept für später
- Wiederherstellung per E-Mail (nach Phase 2): Ob und mit welchen Einstellungen E-Mail mehr sein darf als ein Benachrichtigungskanal, z. B. als zusätzliches Signal, das eine Frist verkürzt oder mit „Das war ich nicht“ abbricht. E-Mail allein darf nie zur Wiederherstellung reichen, weil ein übernommenes oder gemeinsam genutztes Postfach sonst das Konto übernimmt
- Ortserinnerungen: Ist die Play-Deklaration „Standort im Hintergrund“ für diese Funktion genehmigungsfähig, oder nur in der Direct-Variante?
- Backup-Ziel außer Haus für restic (z. B. zweiter Standort, S3-kompatibler Speicher)
