---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/984998b2-caldav-protocol-client, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [44921f73]
requires: []
touches:
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: L
security_relevant: true  # parsing untrusted XML and iCalendar from external servers, credentials
---

# CalDAV protocol client (discovery, sync-collection, multiget, conditional writes)

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
A small, well-tested CalDAV client on top of the guarded `"external"` HTTP client: find the calendars of an account,
fetch changes with `sync-collection` (RFC 6578, fallback ETag comparison), fetch events with `calendar-multiget`, and
write with `PUT`/`DELETE` and `If-Match`. No mapping to FamilyHome entities here (that is bdaac85e)
(`docs/SPEZIFIKATION.md` Kap. 4.5 "Abruf", "Schreiben", "Bibliotheken").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 4.5.
- RFC 4791 (CalDAV) Sections 5–7, RFC 6578 (sync), RFC 6764 (`/.well-known/caldav`), RFC 4918 (PROPFIND, multistatus).
- `src/FamilyHome.Server/Net/OutboundHttp.cs` (44921f73).

## Background and decisions
- **API** (`src/FamilyHome.Server/Dav/CalDavClient.cs`, constructed per source with base URI and credentials):
  - `Task<IReadOnlyList<DavCalendar>> DiscoverAsync(CancellationToken)`: `/.well-known/caldav` (redirects through the
    guard) → `current-user-principal` → `calendar-home-set` → `PROPFIND Depth: 1` → collections with
    `resourcetype` calendar and `supported-calendar-component-set` containing `VEVENT`; `DavCalendar(Href, DisplayName,
    Color?, CTag?, SyncToken?, CanWrite)` (`CanWrite` from `current-user-privilege-set` `write-content`).
  - `Task<DavSyncResult> SyncAsync(string collectionHref, string? syncToken, CancellationToken)` → changed hrefs with
    ETags, deleted hrefs, new token; on `403/409 valid-sync-token` → `TokenInvalid` so the caller does a full
    comparison with `ListEtagsAsync` (`calendar-query` with `getetag` only).
  - `Task<IReadOnlyList<DavResource>> MultigetAsync(string collectionHref, IReadOnlyList<string> hrefs)` in batches of
    50 → `DavResource(Href, ETag, string ICalendar)`.
  - `Task<DavWriteResult> PutAsync(string href, string iCalendar, string? ifMatch)` (`If-None-Match: *` for creates) and
    `DeleteAsync(href, ifMatch)`; `412` → `PreconditionFailed`.
- **Auth:** HTTP Basic over `https` only (the guard enforces https), credentials from the caller; never logged; the
  `Authorization` header is dropped on redirects to another host (the guard does this).
- **XML safety:** `XmlReaderSettings { DtdProcessing = Prohibit, XmlResolver = null, MaxCharactersInDocument = 10 MiB }`;
  only the DAV namespaces read; hrefs resolved relative to the request URI and must stay on the same host and scheme
  (a server pointing hrefs elsewhere is an error).
- **Limits:** at most 10 000 hrefs per sync response; at most 2 000 collections per discovery (both: error beyond).
- **Testing:** a stub `HttpMessageHandler` replaying recorded multistatus responses of **Nextcloud** and **Radicale**
  (write the fixtures by hand from the RFC examples and the projects' documented responses; no real servers, no GPL
  code in the repo — Radicale itself is GPL-3.0 and is not used as a test dependency).

## Out of scope
- Mapping, the sources API for CalDAV, scheduling (bdaac85e); CardDAV (Phase 2).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (docs: only Kap. 4.5 "Bibliotheken" and "Abruf" details)
- `src/FamilyHome.Server/Dav/CalDav*.cs`, `src/FamilyHome.Server/Dav/DavXml.cs` (new)
- `tests/FamilyHome.Server.Tests/CalDavClientTests.cs`, `tests/FamilyHome.Server.Tests/Fixtures/Dav/*` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (44921f73 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: XML helpers and discovery
- Do: `DavXml` (safe reader, multistatus parsing), `DiscoverAsync`.
- Check: discovery tests pass.

### Step 2: Sync, multiget, writes
- Do: the remaining methods.
- Check: `CalDavClientTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Specification
- Do: Kap. 4.5: discovery path, batch sizes, limits, XML safety. English text.
- Check: `grep -c 'calendar-multiget' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`CalDavClientTests`: discovery on Nextcloud- and Radicale-style fixtures; a DTD/entity in a response → rejected; an href
pointing to another host → error; sync with new token, deletions; invalid token → `TokenInvalid`; multiget batches of 50;
`PUT` with `If-Match`, `412` mapped; `Authorization` header present on same-host requests only.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 4.5: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `git grep -n 'DtdProcessing.Parse\|XmlResolver = new' src` → no output.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant.

### Owner verification
None before merging (no visible change).

## Stop conditions (in addition to `work/README.md`)
- None beyond `work/README.md`.

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
