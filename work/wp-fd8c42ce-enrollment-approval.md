---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/fd8c42ce-enrollment-approval, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [861ffbbc]   # waiting devices and pending actions come from the join
requires: []
touches:
  - src/FamilyHome.Shared/Api/EnrollmentContracts.cs
  - src/FamilyHome.Shared/Security/PermissionRules.cs
  - src/FamilyHome.Shared/Sync/SyncContracts.cs
  - src/FamilyHome.Server/Sync/SyncHub.cs
  - src/FamilyHome.Server/Enrollment/EnrollmentService.cs
  - src/FamilyHome.Server/Program.cs
  - tests/FamilyHome.Shared.Tests/PermissionRulesTests.cs
base: c4aac23
size: M
security_relevant: true  # authorization, device approval
---

# Enrollment: approval with comparison code, rejection, expiry

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
An admin (for a child also a parent) approves a waiting device by typing the six-digit comparison code the new device
shows, or rejects it; unanswered requests expire after 48 hours. Connected admins and parents get a signal when the list
changes. Server only.

Specification: `docs/SPEZIFIKATION.md` Kap. 5.1 ("Anmeldung"), 5.4, 6; `docs/SICHERHEIT.md` Kap. 2.1.

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.1 and 5.4 (pending security actions).
- From 861ffbbc: `JoinCompleteResponse`, how the `PendingSecurityAction` and the waiting device are created.
- From 674503b1: `PendingSecurityAction`, `EnrollmentCodes` (hash, constant-time comparison).
- `src/FamilyHome.Server/Sync/SyncHub.cs` and `SyncHubMethods` in `src/FamilyHome.Shared/Sync/SyncContracts.cs`.
- `DavSyncWorker` (registered in `Program.cs`): the pattern for a hosted service with `TimeProvider`.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Routes** (new `src/FamilyHome.Server/Api/SecurityActionEndpoints.cs`):
  - `GET /api/v1/security-actions` → the pending actions the caller may decide (only `NewDevice` here) as
    `SecurityActionDto(Id, Kind, TargetAccountId, TargetDisplayName, TargetRole, TargetIsAdmin, DeviceName, RequestedAt, ExpiresAt)`.
  - `POST /api/v1/security-actions/{id}/approve` with `ApproveSecurityActionRequest(ComparisonCode)`, step-up action
    `device.approve`, resource = the action ID.
  - `POST /api/v1/security-actions/{id}/reject`, **no step-up**: it only removes access, like blocking a device.
  Records go into `EnrollmentContracts.cs`.
- **Who decides:** new pure rule `PermissionRules.CanApproveNewDevice(Actor actor, Role targetRole, bool targetIsAdmin)`:
  admins always; parents only for a target with role `Child` (not admin); everyone else no. The same rule applies to
  reject and to the list.
- **Approve:** the person approving **types** the code. Wrong code: increment `FailedCodeAttempts`, answer `400`; at 3
  the action is rejected exactly like `reject`, with audit `enrollment.code-mismatch`. Right code: set
  `Device.ApprovedAt`, the action `Approved`/`Executed`, `Person.AccountId` via `AppendServerChangeAsync`, audit
  `enrollment.approved`. Codes are compared in constant time on the hashes.
- **Reject:** deletes the waiting device and, if the account was created by this join (`CreatedAccount`) and has no
  other device, the account and its passkeys. Audit `enrollment.rejected`. The device's next request then fails
  authentication, which the client reads as "rejected or expired".
- **Expiry:** hosted service `EnrollmentCleanup` (`src/FamilyHome.Server/Enrollment/`), hourly, `TimeProvider`: deletes
  enrollments older than one hour; every pending `NewDevice` action past `ExpiresAt` is handled like reject, with status
  `Cancelled` and audit `enrollment.expired`.
- **Notification:** whenever a `NewDevice` action is created (861ffbbc's code path) or decided, the server sends the
  SignalR message `SecurityActionsChanged` (no payload; constant in `SyncHubMethods`) to the hub groups `admins` and
  `parents`. `SyncHub.OnConnectedAsync` adds the connection to these groups from the claims. The message is only a
  signal; the list endpoint enforces the permissions. Push notifications come in Phase 2.
- **Audit** only through `AuditTrail`.

## Out of scope
- Other kinds of pending actions (recovery, admin reset, policy); push notifications; app screens.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`EnrollmentService.cs`: only sending the signal when an action is created;
  `Program.cs`: only registrations and mapping)
- `src/FamilyHome.Server/Api/SecurityActionEndpoints.cs` (new), `src/FamilyHome.Server/Enrollment/EnrollmentCleanup.cs` (new)
- `tests/FamilyHome.Server.Tests/ApprovalTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (861ffbbc archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'public class SyncHub : Hub;' src/FamilyHome.Server/Sync/SyncHub.cs` → `1`;
      `grep -c 'class SyncHubMethods' src/FamilyHome.Shared/Sync/SyncContracts.cs` → `1`;
      `grep -c 'record JoinCompleteResponse' src/FamilyHome.Shared/Api/EnrollmentContracts.cs` → `1`.

## Steps

### Step 1: Rule and contracts
- Do: `CanApproveNewDevice`, the records.
- Check: `dotnet test --project tests/FamilyHome.Shared.Tests` green.

### Step 2: Endpoints
- Do: list, approve, reject as decided.
- Check: build succeeds; endpoint inventory test green.

### Step 3: Expiry and notification
- Do: `EnrollmentCleanup`, hub groups, the signal.
- Check: build succeeds.

### Step 4: Tests
- Do: the tests below.
- Check: all test projects green.

## Tests
- `PermissionRulesTests.cs` (`CanApproveNewDevice`): admin → any target; parent → child target yes, parent or admin
  target no; child → no; admin-only → yes.
- `ApprovalTests.cs`:
  - positive: an admin approves with the right code → the device works on sync, `Person.AccountId` is set with a change
    log entry; after approval `/device/renew` issues a 7-day certificate; a parent approves a child; wrong code twice,
    then right → approved; reject without step-up works; rejecting a child device bound to an existing account keeps the
    account; the list shows only what the caller may decide; a connected admin receives `SecurityActionsChanged`.
  - negative: a parent approves a parent or an admin → `403`; a child approves → `403`; three wrong codes → rejected,
    device and new account deleted, and the waiting device then gets `401` on `/enrollment/status`; approve without
    step-up → `428`; a step-up for another action ID → `403`; expiry after 48 hours (`FakeTimeProvider`) behaves like
    reject with status `Cancelled`; a connected child does not receive `SecurityActionsChanged`.

## Documentation to update
- none: Kap. 5.1/5.4 describe the flow.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `DeviceEndpoints.PublicRoutes` unchanged.
- [ ] `git diff origin/main...HEAD -- src | grep -n "Migrations"` → no output.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] `/security-review` was run; the result is in the PR.
- [ ] The PR is marked security-relevant.

### Owner verification
None.

## Stop conditions (in addition to `work/README.md`)
- Reject would need a step-up, or approve could work without one.

## Log (filled in by the worker)
- Status history:
- Assignee and model:
- PR:
- Time spent:
- Output of the checks (shortened):
- Result of `/security-review`:
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
