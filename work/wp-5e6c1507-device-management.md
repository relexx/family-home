---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/5e6c1507-device-management, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [fd8c42ce, ede82fc9]
requires: []
touches:
  - src/FamilyHome.Server/Data/FamilyHomeDbContext.cs
  - src/FamilyHome.Server/Auth/DeviceAuthentication.cs
  - src/FamilyHome.Server/Sync/HubConnectionRegistry.cs
  - src/FamilyHome.Server/Program.cs
  - src/FamilyHome.Shared/Security/PermissionRules.cs
  - src/FamilyHome.Shared/Sync/SyncContracts.cs
  - docs/SPEZIFIKATION.md
  - docs/SICHERHEIT.md
  - docs/THREAT-MODEL.md
base: e3c69a4
size: L
security_relevant: true  # blocking and unblocking devices, authentication failure signals
---

# Device management: list, block, unblock; explicit "revoked" signal

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
People see and block devices (a lost phone), admins unblock them, and a blocked or revoked device learns this
unambiguously, so the app can wipe its local data (15c7bae5) without ever wiping on an ordinary error
(`docs/SPEZIFIKATION.md` Kap. 5.1 "Geräteverwaltung", Kap. 9; `docs/SICHERHEIT.md` Kap. 2.1 "Sperren wirkt sofort").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.1 ("Geräteverwaltung"), 5.4 (R2), 6 (`Device`), 9 (devices routes).
- `src/FamilyHome.Server/Auth/DeviceAuthentication.cs` (lookup by thumbprint, `IsActive`).
- `src/FamilyHome.Server/Sync/HubConnectionRegistry.cs` (ede82fc9: `DisconnectDeviceAsync`).
- `src/FamilyHome.Server/Auth/StepUp.cs` (749e9d04: `RequireStepUp`), `src/FamilyHome.Server/Data/AuditTrail.cs` (c3d5d6cb).
- `src/FamilyHome.Server/Api/SecurityActionEndpoints.cs` (fd8c42ce, style of the routes and DTOs).

## Background and decisions
- **Model** (`Device`): keep `IsActive` (= neither blocked nor revoked; authentication keeps using it), add
  `DateTimeOffset? BlockedAt`, `Guid? BlockedByAccountId`, `DateTimeOffset? RevokedAt`. **Blocked** is reversible;
  **revoked** is permanent (set by later packages: account reset R4, leaving the family). Blocking sets
  `IsActive = false`, unblocking sets it back only if `RevokedAt` is null.
- **Explicit signal to the device:** when the certificate chain is valid and the thumbprint belongs to a device with
  `IsActive = false` (or whose account is inactive), authentication fails as today, **and** the challenge response is
  `401` with problem details `type` = `"device-revoked"`. Unknown thumbprints (deleted waiting devices, rejected or
  expired enrollments) get `type` = `"device-unknown"`. Shared constants in `src/FamilyHome.Shared/Api/ProblemTypes.cs`
  (new). The client wipes only on `device-revoked` or the hub's `DeviceRevoked` (b5e9a2ed reads the type; it no longer
  treats every 401 as revoked). Telling the certificate holder "you are blocked" leaks nothing they do not know.
- **Routes** (`src/FamilyHome.Server/Api/DeviceManagementEndpoints.cs`, default policy = approved devices):
  - `GET /api/v1/devices` → `DeviceDto(Id, AccountId, AccountDisplayName, Name, AttestationLevel, ApprovedAt, LastSeenAt, CertNotAfter, State, BlockedAt, BlockedByDisplayName, IsCurrent)`
    with `State` ∈ `Waiting`, `Active`, `Blocked`, `Revoked`. Visible: own devices; parents also their children's;
    admins all. Admin-only accounts see all (they administer devices, which is not content).
  - `POST /api/v1/devices/{id}/block` — **no step-up** (blocking only removes access, Kap. 5.1). Allowed: the device's
    own account, a parent for a child's device, any admin. Effects in one transaction: `BlockedAt`, `BlockedByAccountId`,
    `IsActive = false`, audit `device.blocked`; after commit `HubConnectionRegistry.DisconnectDeviceAsync`. Blocking
    the device the request comes from is allowed (the response is still sent). Blocking a waiting device is the same as
    rejecting its enrollment and is refused with `409` (use reject).
  - `POST /api/v1/devices/{id}/unblock` — step-up action `device.unblock`, resource = device id. Allowed: admins; and
    the device's own account **from another active device** within 7 days after `BlockedAt` if someone else blocked it
    (Kap. 5.1). Not allowed for revoked devices (`409`). Effects: clear `BlockedAt`/`BlockedByAccountId`,
    `IsActive = true`, audit `device.unblocked`. The unblocked device has wiped its data and resyncs from 0.
  - Rules as pure functions in `PermissionRules`: `CanSeeDevice(Actor, Guid deviceAccountId, Role deviceAccountRole)`,
    `CanBlockDevice(…)` (same as see), `CanUnblockDevice(Actor, Guid deviceAccountId, Guid? blockedBy, DateTimeOffset? blockedAt, DateTimeOffset now)`.
- **Notification of an adult whose device someone else blocked:** hub message `DevicesChanged` (no payload, constant in
  `SyncHubMethods`) to every connection of the affected account (new `HubConnectionRegistry.SendToAccountAsync`; the
  registry learns the account id of each connection). The app shows the device list then (raw view in 5be04f05).
  Push notifications come in Phase 2.
- **R2 data:** the recovery package (c6e2c588) checks "a device of this account was blocked by another account within
  the last 7 days" from `BlockedAt`/`BlockedByAccountId`; nothing more is needed here.
- **Rate limit:** block and unblock use the existing global limiter; no extra limiter.

## Out of scope
- The app screens (5be04f05); wiping on the device (15c7bae5); revoking (R4, leaving the family); self-unblock through
  the public recovery endpoint when **all** devices of an account are blocked (c6e2c588).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`Program.cs`: only mapping the endpoints; `SyncContracts.cs`: only `SyncHubMethods`;
  `DeviceAuthentication.cs`: only the challenge problem types and reading the new fields; docs: only the passages in step 4)
- `src/FamilyHome.Server/Api/DeviceManagementEndpoints.cs`, `src/FamilyHome.Shared/Api/ProblemTypes.cs`,
  `src/FamilyHome.Shared/Api/DeviceContracts.cs` (new)
- `tests/FamilyHome.Server.Tests/DeviceManagementTests.cs` (new), `tests/FamilyHome.Shared.Tests/PermissionRulesTests.cs`
  (new cases only), `tests/FamilyHome.Server.Tests/EndpointSecurityTests.cs` (inventory entries only)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (fd8c42ce, ede82fc9 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'd.IsActive' src/FamilyHome.Server/Auth/DeviceAuthentication.cs` → at least `1`;
      `grep -c 'DisconnectDeviceAsync' src/FamilyHome.Server/Sync/HubConnectionRegistry.cs` → at least `1`;
      `grep -c 'RequireStepUp' src/FamilyHome.Server/Auth/StepUp.cs` → at least `1`.

## Steps

### Step 1: Model, problem types in authentication
- Do: fields, `ProblemTypes`, challenge responses.
- Check: tests for `device-revoked` / `device-unknown` pass.

### Step 2: Rules and routes
- Do: `PermissionRules` functions, the three routes, audit, hub disconnect, `DevicesChanged`.
- Check: `DeviceManagementTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Threat model
- Do: `docs/THREAT-MODEL.md`: rows for "blocking as a denial of service by a family member" (mitigation: self-unblock
  within 7 days, audit, notification) and "device learns it is blocked" (accepted, no information gain).
- Check: `grep -c 'device-revoked' docs/THREAT-MODEL.md` → at least `1`.

### Step 4: Specification and security concept
- Do: `docs/SPEZIFIKATION.md` Kap. 6 `Device` (new fields), Kap. 9 (routes with DTO and rules, problem types);
  `docs/SICHERHEIT.md` Kap. 2.1 "Sperren wirkt sofort": the device gets `device-revoked` and wipes its data.
  English text.
- Check: `grep -c 'device-revoked' docs/SPEZIFIKATION.md docs/SICHERHEIT.md` → at least `1` each.

## Tests
`DeviceManagementTests` (positive and negative):
- child sees own devices only; parent sees own and children's, not the other parent's; admin sees all; admin-only
  account sees all.
- child blocks own device → its next request gets `401` `device-revoked`; its hub connection receives `DeviceRevoked`
  and closes.
- parent blocks child's device → allowed; child blocks parent's device → `403`; parent blocks other parent's device →
  `403` unless admin.
- admin blocks parent B's device → B's other device receives `DevicesChanged`.
- unblock without step-up → `428`; by a non-admin for a device they blocked themselves → `403`; by the owner from
  another device 6 days after someone else blocked it → `204`; 8 days after → `403`; revoked device → `409`.
- blocking a waiting device → `409`.
- a certificate with an unknown thumbprint → `401` `device-unknown`; no certificate → unchanged behaviour.
- audit entries `device.blocked`/`device.unblocked` exist and contain no device name.

## Documentation to update
- `docs/SPEZIFIKATION.md`, `docs/SICHERHEIT.md`, `docs/THREAT-MODEL.md`: steps 3 and 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and says that development databases must be recreated.

### Owner verification
None before merging (no UI yet; the device test follows with 5be04f05 and 15c7bae5).

## Stop conditions (in addition to `work/README.md`)
- The authentication handler cannot set a problem body on the challenge without changing the middleware order (ask).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
