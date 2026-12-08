---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/bdaac85e-caldav-sync, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [984998b2, 92ed3b38, 2be3b239, 0ad3e711]
requires: []
touches:
  - src/FamilyHome.Server/Api/SourceEndpoints.cs
  - src/FamilyHome.Server/Dav/DavSyncWorker.cs
  - src/FamilyHome.Server/Sync/SyncService.cs
  - src/FamilyHome.Server/Data/FamilyHomeDbContext.cs
  - src/FamilyHome.Shared/Api/SourceContracts.cs
  - docs/SPEZIFIKATION.md
  - docs/SICHERHEIT.md
  - docs/THREAT-MODEL.md
base: e3c69a4
size: L
security_relevant: true  # data leaving the house, stored credentials, home-network targets
---

# CalDAV sources: bidirectional sync of family calendars (server, plus a raw sources screen)

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Parents connect a CalDAV account (e.g. Nextcloud, mailbox.org, iCloud with an app password), choose collections, and
each becomes a FamilyHome calendar that syncs both ways — only `Family` events ever leave the house. A CalDAV server in
the home network can be released by a parent with step-up (`docs/SPEZIFIKATION.md` Kap. 4.5, 5.5 rows "CalDAV: was darf
hinaus", "`X-FAMILYHOME-*`-Felder", "Ziele im Heimnetz").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 4.5, 5.5; `docs/SICHERHEIT.md` Kap. 4 (Data Protection).
- `src/FamilyHome.Server/Dav/CalDavClient.cs` (984998b2), `IcsImporter` and `SourceEndpoints` (92ed3b38).
- `PermissionRules.CanSendToExternalDav` (0267980f), `ISecurityPolicyStore` (2be3b239), `OutboundHttp.AllowPrivateHostOption`.

## Background and decisions
- **Sources API extension:** `POST /api/v1/sources` accepts `CreateCalDavSourceRequest(Name, Url, Username, AppPassword)`;
  the server runs discovery and returns the collections; `POST /api/v1/sources/{id}/calendars` with the chosen hrefs
  (and `ReadOnly` or `Bidirectional`; bidirectional only if `CanWrite` and the policy's `CalDavOutbound = FamilyOnly`)
  creates one `CalendarInfo` per collection. The app password is stored with
  `IDataProtector("FamilyHome.ExternalSource.v1")` in `SecretProtected` and never returned or logged.
- **Home-network release:** `POST /api/v1/sources/{id}/allow-private-host` (parent, step-up `source.allow-private-host`,
  only if policy `PrivateNetworkTargets = PerSource`) stores the host name; requests of this source then carry
  `AllowPrivateHostOption`. Audit `source.private-host-allowed`; all admins notified (signal). Rationale and limits in
  the threat model.
- **Inbound (pull from DAV):** per collection every `IntervalMinutes` (default 5): `SyncAsync` → multiget → parse like
  the ICS importer (same limits and sanitising; share the code) → map by `ExternalUid` + href → write through the server
  change path (`ExternalHref`, `ExternalEtag` stored). Visibility of imported events is always `Family`.
- **Outbound (push to DAV):** after a client push changes an event in a bidirectional DAV calendar, the worker writes it:
  only if `CanSendToExternalDav(event.Visibility)` (only `Family`; the registry already keeps `ParentsOnly`/`Private`
  out of DAV calendars, this is a second check). Serialise with Ical.Net; `X-FAMILYHOME-*` properties only per policy
  `AppPropertyFields` (Balanced: off). `If-Match` with the stored ETag; on `412`: fetch, merge field by field (the
  remote value wins for fields the app did not change since the last sync; the app value wins otherwise), retry once.
  Deletes → `DELETE` with `If-Match`.
- **Errors:** auth failures stop the source and set `LastError = "auth"` (the app shows "check the app password");
  network failures back off as in 92ed3b38.
- **App (raw):** "More" → "Calendars & sources" for parents: list sources, add CalDAV (URL, user, app password, the
  warning that events of this calendar are stored at the provider), choose collections, remove, allow home-network host
  (step-up dialog). **UI design needed.**

## Out of scope
- CardDAV (Phase 2); OAuth-based providers (Google Calendar API is not CalDAV with app passwords — out).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`SyncService.cs`: only the hook that queues outbound DAV writes;
  `FamilyHomeDbContext.cs`: only source fields; docs: only the passages in step 5)
- `src/FamilyHome.Server/Dav/CalDavSync*.cs`, `src/FamilyHome.Server/Dav/ICalendarMapper.cs` (new; shared with the ICS importer)
- `src/FamilyHome.Client/Sources/*.cs`, `src/FamilyHome.Client/Views/Sources/*` (new); `MoreViewModel` (only the entry)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Sources…`)
- `tests/FamilyHome.Server.Tests/CalDavSyncTests.cs` (new), `SourceEndpointTests.cs` (new cases), `EndpointSecurityTests.cs` (inventory only)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (984998b2, 92ed3b38, 2be3b239, 0ad3e711 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: Sources API for CalDAV and secrets
- Do: create, discover, choose collections, Data Protection, home-network release.
- Check: `SourceEndpointTests` (new cases) pass.

### Step 2: Inbound and outbound sync
- Do: mapper, worker scheduling per collection, outbound queue, 412 merge.
- Check: `CalDavSyncTests` (stubbed CalDAV client) pass; `scripts/security-gate.sh --quick` → green.

### Step 3: App screen
- Do: raw sources screen.
- Check: the desktop app shows the screens with a fake source service (DEBUG); screenshots in the PR.

### Step 4: Threat model
- Do: rows "provider learns family schedule" (only Family events, X- fields off, warning), "stored app password"
  (Data Protection, never returned), "home-network pivot" (explicit per-host release, step-up, audit, no loopback or
  link-local even then).
- Check: `grep -c 'allow-private-host' docs/THREAT-MODEL.md` → at least `1`.

### Step 5: Documentation
- Do: Kap. 4.5 (routes, merge rule, release), Kap. 9 (`/sources` CalDAV parts); `docs/SICHERHEIT.md` Kap. 4 (stored
  secrets). English text.
- Check: `grep -c 'source.allow-private-host' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`CalDavSyncTests`: inbound create/update/delete mapped; a `Private` event in a DAV calendar is never written (and the
push already rejects it — assert both); `X-FAMILYHOME-*` absent with Balanced; `412` → merge → retry once; auth failure
→ source stopped; app password never appears in any DTO or log (assert on captured logs).
`SourceEndpointTests`: child → `403`; secret not returned; allow-private-host without step-up → `428`, with policy
`Blocked` → `409`.

## Documentation to update
- `docs/SPEZIFIKATION.md`, `docs/SICHERHEIT.md`, `docs/THREAT-MODEL.md`: steps 4 and 5.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant with the `/security-review` result; development databases must be recreated.

### Owner verification
With your Nextcloud (or another CalDAV account and an app password): add the source in the app, choose a calendar, create
a family event in FamilyHome → it appears in Nextcloud within 5 minutes; change it in Nextcloud → it changes in the app.

## Stop conditions (in addition to `work/README.md`)
- A field-wise merge on `412` is impossible without storing the last synced remote state (then store it — allowed — and
  note it; stop only if the storage would exceed 1 MB per event).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
