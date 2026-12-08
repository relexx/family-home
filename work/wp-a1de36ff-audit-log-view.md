---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/a1de36ff-audit-log-view, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [c3d5d6cb, 749e9d04, 56cc0580]
requires: []
touches:
  - src/FamilyHome.Server/Data/AuditTrail.cs
  - src/FamilyHome.Server/Program.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: M
security_relevant: true  # admins read the audit log; chain verification
---

# Audit log: admin endpoint with chain check, and a raw screen

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Admins read the audit log in the app (no content, only who did what when), and the server tells them whether the HMAC
chain is intact; nobody can delete entries in the app (`docs/SPEZIFIKATION.md` Kap. 5.1 "Das Audit-Log sehen alle
Admins", Kap. 9 `GET /api/v1/audit`).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.1, 9; `docs/SICHERHEIT.md` (audit chain).
- `src/FamilyHome.Server/Data/AuditTrail.cs` (c3d5d6cb: chain, verification method if present).

## Background and decisions
- **Route** `GET /api/v1/audit?before=<chainIndex>&limit=<1..200>` (admins only). A step-up is bound to one request, so a
  step-up per page would be unusable: the **first** page needs a step-up (`audit.read`); its response carries a read
  cursor id (random, 10 minutes, bound to the device) that later pages pass instead. Response:
  `AuditEntryDto(ChainIndex, At, ActorDisplayName?, DeviceName?, Action, Details?)` newest first, plus `ChainStatus`
  (`Intact`, `Broken(atIndex)`) from verifying the returned range against the chain head.
  Details are the stored machine details (ids, reason codes), never content.
- **Retention:** policy `AuditRetention` (Balanced 1 year) — a daily job deletes older entries **only** by moving the
  chain's anchor (store the last deleted entry's MAC as the new genesis in `AuditChainHead`), so verification still
  works. If c3d5d6cb's design does not allow this, stop and ask.
- **App:** "Verwaltung → Audit log": list with action texts from a local resx table keyed by action name (unknown →
  the raw name), a red banner if the chain is broken.

## Out of scope
- Export of the audit log; alerting outside the app.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`AuditTrail.cs`: only verification over a range and the retention anchor;
  `Program.cs`: only mapping and the job; docs: only Kap. 9 audit line and Kap. 5.1 one sentence)
- `src/FamilyHome.Server/Api/AuditEndpoints.cs`, `src/FamilyHome.Server/Data/AuditRetentionService.cs`,
  `src/FamilyHome.Shared/Api/AuditContracts.cs` (new)
- `src/FamilyHome.Client/Admin/Audit*.cs`, `src/FamilyHome.Client/Views/Admin/Audit*` (new)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Audit…`)
- `tests/FamilyHome.Server.Tests/AuditEndpointTests.cs` (new), `EndpointSecurityTests.cs` (inventory only)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (c3d5d6cb, 749e9d04, 56cc0580 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: Endpoint, cursor, chain status
- Do: as decided.
- Check: `AuditEndpointTests` pass.

### Step 2: Retention anchor
- Do: job and anchor.
- Check: tests: after deleting old entries, the chain still verifies; `scripts/security-gate.sh --quick` → green.

### Step 3: App screen and documentation
- Do: raw screen; Kap. 9: step-up for the first page, read cursor 10 min; Kap. 5.1: retention keeps the chain verifiable.
- Check: `grep -c 'read cursor' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`AuditEndpointTests`: non-admin `403`; admin without step-up `428`; with step-up → page and cursor; cursor from another
device → `403`; after 10 min → `428` again; a manipulated entry in the database → `Broken(index)`; no content fields in
the DTO (reflection over property names against an allow list).

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 5.1, 9: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant.

### Owner verification
Phone (admin): Verwaltung → Audit log → passkey → entries of your own setup and devices appear. **UI design needed** for
the audit log screen.

## Stop conditions (in addition to `work/README.md`)
- The audit chain cannot be shortened without breaking verification (ask before changing the chain design).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
