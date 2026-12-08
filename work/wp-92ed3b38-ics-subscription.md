---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/92ed3b38-ics-subscription, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [44921f73, 04c66a07, 63a65391, 2be3b239]
requires: []
touches:
  - src/FamilyHome.Server/Data/FamilyHomeDbContext.cs
  - src/FamilyHome.Server/Dav/DavSyncWorker.cs
  - src/FamilyHome.Server/Program.cs
  - src/FamilyHome.Shared/Security/PermissionRules.cs
  - docs/SPEZIFIKATION.md
  - docs/SICHERHEIT.md
  - docs/THREAT-MODEL.md
base: e3c69a4
size: L
security_relevant: true  # server-side fetching of user-supplied URLs (SSRF), parsing untrusted iCalendar
---

# ICS subscriptions on the server (school holidays and other read-only calendars)

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Parents subscribe the family to an ICS URL (first use: school holidays of the family's federal state, suggested during
setup). The server fetches it through the SSRF guard, parses it defensively and keeps a read-only calendar whose events
reach every device through the normal sync (`docs/SPEZIFIKATION.md` Kap. 2.1 "Feiertage", 4.5; owner decision: school
holidays as a configurable ICS URL fetched by the server, SSRF-protected, with a suggested source).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 2.1, 4.5, 5.5 (row "Ziele im Heimnetz"), 6 (`ExternalSource`, `Calendar`), 9 (`/sources`).
- `src/FamilyHome.Server/Net/OutboundHttp.cs` (44921f73: client `"external"`, `AllowPrivateHostOption`).
- `src/FamilyHome.Server/Dav/DavSyncWorker.cs`, `src/FamilyHome.Server/Sync/SyncService.cs`
  (`AppendServerChangeAsync`, push pipeline from 04c66a07).
- `src/FamilyHome.Shared/Calendar/RecurrenceRules.cs` (63a65391), `src/FamilyHome.Server/Security/SecurityPolicyStore.cs` (2be3b239).

## Background and decisions
- **Routes** (`src/FamilyHome.Server/Api/SourceEndpoints.cs`, default policy; only `Kind = IcsSubscription` in this
  package, CalDAV extends them later):
  - `GET /api/v1/sources` → `SourceDto(Id, Kind, Name, Host, CalendarId, IntervalMinutes, LastSyncAt, LastError, Attribution?)`.
    The full URL is **not** returned (it may contain tokens); `Host` only.
  - `POST /api/v1/sources` with `CreateIcsSourceRequest(Name, Url, Color, Attribution?)` → creates the `ExternalSource`,
    a `CalendarInfo` (`SourceId` set, `Direction = ReadOnly`) recorded via `AppendServerChangeAsync`, triggers a first
    fetch in the background, returns `SourceDto`.
  - `DELETE /api/v1/sources/{id}` → deletes the source; its calendar and events are tombstoned through the server change
    path.
  - Who: parents (`PermissionRules.CanManageSources(Actor)`: role `Parent`; admin-only accounts never, Kap. 5.1). No
    step-up (a subscription only adds family-visible, read-only data; deleting removes it).
  - Contracts in `src/FamilyHome.Shared/Api/SourceContracts.cs` (new).
- **URL validation** (`IcsUrl.TryValidate`): `https` only, at most 2 000 characters, no user info, host not an IP literal
  of a blocked range (the guard checks again at connect time). Two placeholders are allowed and replaced at each fetch:
  `{validFrom}` = 1 January of the previous year, `{validTo}` = 31 December of the next year (ISO dates, server time
  zone of the family). Reason: some sources (below) need a date range.
- **Home-network targets:** the policy value `PrivateNetworkTargets` ("Balanced": per source). Releasing a private host
  needs an admin with step-up; that UI is Phase 2. In this package **private targets are always refused** (the guard's
  default); the PR says so.
- **Fetching** (in `DavSyncWorker`, which becomes the scheduler for all sources): due sources (`LastSyncAt +
  IntervalMinutes`; ICS default 1 440 minutes, minimum 60) are fetched with `Accept: text/calendar`, `If-None-Match` /
  `If-Modified-Since` from the last response (new fields `ETag`, `LastModified` on `ExternalSource`). One source at a
  time; failures set `LastError` (a short machine reason, no response body) and back off (double the interval, at most
  7 days).
- **Parsing untrusted iCalendar** (`IcsImporter`, pure apart from its inputs):
  - size limit from the guard (10 MiB); at most 5 000 `VEVENT`s, otherwise the whole fetch fails (`too-many-events`);
  - every event: `UID` required (at most 255 characters); `SUMMARY` at most 200 characters, `DESCRIPTION` 4 000,
    `LOCATION` 500 (longer → truncated); `DTSTART` required; `DTEND`/`DURATION` optional (all-day default 1 day, timed
    default 1 hour); `RRULE` must pass `RecurrenceRules.IsValid`, else the event is imported without recurrence;
    unknown `TZID` → treated as the family time zone;
  - only events overlapping `[now − 1 year, now + 2 years]` are kept;
  - no attachments, alarms, attendees, URLs or `X-` properties are imported; HTML is not interpreted (plain text).
  - Mapping: `CalendarEvent` in the source's calendar, `Visibility = Family`, `ExternalUid` = UID; recurrence
    exceptions (`RECURRENCE-ID`) → `EventOverride`. The importer computes the set difference to the stored events by
    UID and writes creates, updates and tombstones through `SyncService` (server change path, `UpdatedBy = null` meaning
    "system"), in one transaction per fetch.
- **Suggested source for school holidays:** OpenHolidays API (data licence ODbL-1.0, no key, operated by a German
  company): `https://openholidaysapi.org/SchoolHolidays?countryIsoCode=DE&subdivisionCode=DE-<state>&languageIsoCode=DE&validFrom={validFrom}&validTo={validTo}`
  with `Accept: text/calendar`. Attribution text: `Schulferien: OpenHolidays API (ODbL)`, stored in `Attribution` and
  shown with the calendar. The author could not reach the API from the night environment; **verify in step 1** that it
  returns iCalendar for this request. If not, use the fallback `https://schulferiendaten.de/api/v1/ical/<state lower case>.ics`
  ("free with attribution", attribution `Schulferien: schulferiendaten.de`) and say so in the PR. Put the chosen
  template in `src/FamilyHome.Shared/Holidays/SchoolHolidaySources.cs` (`string SuggestedUrl(FederalState)`,
  `string Attribution`), so the setup screen (63eda24d) can use it.
- **Model changes:** `ExternalSource` gets `CalendarId`, `ETag?`, `LastModified?`, `Attribution?`, `FailureCount`.
  `CalendarInfo` stays as is.

## Out of scope
- CalDAV (984998b2, bdaac85e); releasing private hosts (Phase 2); client screens for sources (the setup screen offers
  the school-holiday subscription; a sources screen comes with the CalDAV packages).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`Program.cs`: only mapping the endpoints; `FamilyHomeDbContext.cs`: only
  `ExternalSource` fields; docs: only the passages in steps 4 and 5)
- `src/FamilyHome.Server/Api/SourceEndpoints.cs`, `src/FamilyHome.Server/Dav/IcsImporter.cs`, `IcsUrl.cs`,
  `src/FamilyHome.Shared/Api/SourceContracts.cs`, `src/FamilyHome.Shared/Holidays/SchoolHolidaySources.cs` (new)
- `tests/FamilyHome.Server.Tests/IcsImporterTests.cs`, `SourceEndpointTests.cs` (new),
  `tests/FamilyHome.Server.Tests/Fixtures/*.ics` (new, synthetic data only), `EndpointSecurityTests.cs` (inventory only)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (44921f73, 04c66a07, 63a65391, 2be3b239 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'ClientName' src/FamilyHome.Server/Net/OutboundHttp.cs` → at least `1`;
      `grep -c 'TODO Phase 1' src/FamilyHome.Server/Dav/DavSyncWorker.cs` → at least `1`.

## Steps

### Step 1: Verify the suggested source
- Do: request the OpenHolidays URL for `DE-BY` with `Accept: text/calendar` (`curl`). The DevContainer firewall may
  block it; then add the host temporarily **only for this check** if the firewall script allows it, otherwise note
  "not verifiable here" and keep both URLs for the owner to check.
- Check: the response starts with `BEGIN:VCALENDAR`, or the log says why it could not be checked.

### Step 2: Importer
- Do: `IcsImporter` with all limits; fixtures (synthetic: a holiday file, a file with 6 000 events, malformed lines,
  `FREQ=SECONDLY`, a 1 MB description, unknown `TZID`, `RECURRENCE-ID`).
- Check: `IcsImporterTests` pass.

### Step 3: Routes, scheduling, source suggestion
- Do: endpoints, `IcsUrl`, worker scheduling with back-off, `SchoolHolidaySources`.
- Check: `SourceEndpointTests` pass (outbound HTTP replaced by a stub handler on the named client); `scripts/security-gate.sh --quick` → green.

### Step 4: Threat model
- Do: rows for "malicious ICS file" (limits, no HTML, no attachments) and "ICS URL leaks tokens to other family members"
  (URL never returned, only the host).
- Check: `grep -c 'ICS' docs/THREAT-MODEL.md` → at least `2`.

### Step 5: Specification and security concept
- Do: `docs/SPEZIFIKATION.md` Kap. 2.1 (school holidays: suggested source and attribution), 4.5 (ICS: limits, interval,
  back-off, placeholders), 6 (`ExternalSource` fields), 9 (`/sources` for parents; URL not returned);
  `docs/SICHERHEIT.md` Kap. 3 (outbound requests) one sentence on ICS. English text.
- Check: `grep -c 'validFrom' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`IcsImporterTests`: valid file → events and overrides; second import with one UID removed → one tombstone, unchanged
events not rewritten; limits (count, lengths, RRULE, TZID) as described; output never contains `X-` data.
`SourceEndpointTests`: parent creates, lists (no URL in the JSON), deletes; child → `403`; admin-only → `403`;
`http://` URL, `https://10.0.0.1/x`, URL with user info, 3 000 characters → `400`; a fetch blocked by the guard sets
`LastError` and does not throw; placeholders replaced with the expected dates (fixed `FakeTimeProvider`).

## Documentation to update
- `docs/SPEZIFIKATION.md`, `docs/SICHERHEIT.md`, `docs/THREAT-MODEL.md`: steps 4 and 5.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `git grep -n 'new HttpClient' src/FamilyHome.Server` → no output.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant, says which school-holiday source was verified (or that neither could be),
      and that development databases must be recreated.

### Owner verification
After merging, on the dev server: create a source with the suggested URL for your state (e.g. with the setup screen once
63eda24d is merged, or with `curl` through the dev proxy). Within a minute the server log shows the import, and a
synced device has the "Schulferien" calendar.

## Stop conditions (in addition to `work/README.md`)
- Neither suggested source returns usable iCalendar data (ask for another source).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
