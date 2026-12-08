---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/c6e2c588-stage2b-recovery-code, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [0ad3e711, dc8b5fd5]
requires: []
touches:
  - src/FamilyHome.Server/Api/DeviceEndpoints.cs
  - src/FamilyHome.Server/Data/FamilyHomeDbContext.cs
  - src/FamilyHome.Shared/Api/EnrollmentContracts.cs
  - .devcontainer/Caddyfile.dev
  - deploy/Caddyfile
  - docs/SPEZIFIKATION.md
  - docs/SICHERHEIT.md
  - docs/THREAT-MODEL.md
base: e3c69a4
size: L
security_relevant: true  # account recovery without any device or passkey: the most attacked path
---

# Recovery stage 2b: recovery code with R1, R2, R4, R7 (server)

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Someone with neither an active device nor a passkey redeems their recovery code on a new device at the public
`/api/v1/recovery` endpoint. The request becomes a `CodeRecovery` security action that takes effect after the policy
delay (72 h), or is decided by the account's active devices (R1), is refused while someone else blocked the account's
devices recently (R2), and on execution revokes all old passkeys and devices and issues a new code (R4). All admins are
informed and may object (`docs/SPEZIFIKATION.md` Kap. 5.4).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.4 (whole chapter, especially R1–R4, R7, "Einspruch der Admins"), 5.5, 9 (`/recovery`).
- `src/FamilyHome.Server/SecurityActions/` (0ad3e711), the login routes (dc8b5fd5; their structure is reused),
  `EnrollmentCodes` (674503b1), `Device.BlockedAt/BlockedByAccountId/RevokedAt` (5e6c1507).

## Background and decisions
- **Routes** in `src/FamilyHome.Server/Recovery/RecoveryEndpoints.cs` (public, `auth` rate limit plus a dedicated `recovery` limiter: per IP /64 3 per hour and global 20 per
  hour; 64 KB body limit):
  - `POST /api/v1/recovery/begin` with `RecoveryBeginRequest(RecoveryCode)` → if the code matches an active account's
    hash (constant time over **all** accounts' hashes: there are few accounts; compute every comparison):
    `RecoveryBeginResponse(RecoveryId, CreationOptionsJson, KeyAttestationChallenge)`; otherwise generic `400`
    `invalid-code`. The account's display name is **not** returned.
  - `POST /api/v1/recovery/complete` with `RecoveryCompleteRequest(RecoveryId, AttestationResponseJson, CsrPem, KeyAttestationChainPem, DeviceName)`
    → `RecoveryCompleteResponse(CertificateChainPem, State, ExecutableAfter)`: a waiting device (certificate until the
    action's `ExpiresAt`), the new passkey stored **pending** (new field `Passkey.PendingActionId`; every verification ignores
    a passkey with this field set until execution), and a `CodeRecovery` action. The code is **used up** now (hash cleared): a second attempt needs a new code via stage 3.
  - `PublicRoutes` and both Caddyfiles: `/api/v1/recovery/begin`, `/api/v1/recovery/complete`.
- **R2:** if any device of the account was blocked by **another** account within the last 7 days → `409`
  `recovery-locked` (after the code matched; the response does not reveal more than "locked for now").
- **R7:** at most one open `CodeRecovery` per account (another → `409` `request-open`), at most 3 per week (the 4th →
  `429` `too-many-requests`).
- **R1 — active devices first:** if the account has active devices (Kap. 5.4 definition), the action is **not**
  auto-executing within `CodeRecoveryDelay`; instead those devices may approve (immediately effective) or reject
  (cancel + alarm to all admins); with no answer it executes after `ActiveDeviceNoAnswerDelay` (7 days). Without active
  devices: auto-executes after `CodeRecoveryDelay` (72 h). Approve/reject by the account's devices need a passkey
  step-up (R3; the device's passkey must still exist — if the person had a passkey they would not be here, so in
  practice this is the "someone else is using my code" case).
- **Objection:** any admin except the target, step-up, the 30-day rule from 0ad3e711.
- **R4 — execution:** one transaction: revoke all other passkeys (`RevokedAt`) and set every other device
  `RevokedAt` + `IsActive = false` (they wipe on next contact; hub disconnect), activate the new passkey, approve the
  new device, replace the account's `WebAuthnUserHandle` with the new one (Kap. 6: new on every reset; `recovery/begin`
  creates the registration options with a **new** random user handle, stored with the recovery request, so the new
  passkey already belongs to it and old synced passkeys no longer match the account); issue a **new
  recovery code** (returned once through `GET /api/v1/recovery/new-code`, reachable only by the new device, once, within
  1 h after execution), set `Account.LastResetAt`/`LastResetVia = "code"`, audit `recovery.executed`.
- **Banner data:** `GET /api/v1/me` (c8a3d987) gets `LastResetAt` and `LastResetVia` so the app can show the R4 banner
  (the app part is 56cc0580).
- **Status for the waiting device:** `GET /api/v1/enrollment/status` returns `Pending` with `ExecutableAfter` for
  recovery devices (extend the response with an optional field).

## Out of scope
- Stage 2a, stage 3 (console issuing a new code: 9077508f); the app screens (56cc0580).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`DeviceEndpoints.cs`: only `PublicRoutes`; `FamilyHomeDbContext.cs`: only the new
  passkey field and account fields if missing; Caddyfiles: only `@public`; docs: only the passages in step 4)
- `src/FamilyHome.Server/Recovery/*.cs`, `src/FamilyHome.Server/SecurityActions/CodeRecoveryHandler.cs`,
  `src/FamilyHome.Shared/Api/RecoveryContracts.cs` (new); `src/FamilyHome.Server/Security/SecurityExtensions.cs` (only
  the new limiter); the `/me` contract (only the two fields)
- `tests/FamilyHome.Server.Tests/StageTwoBRecoveryTests.cs` (new), `EndpointSecurityTests.cs` (inventory only),
  `scripts/test-caddy.sh` (only new paths, if present)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (0ad3e711, dc8b5fd5 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'RecoveryCodeHash' src/FamilyHome.Shared/Model/People.cs` → at least `1`;
      `grep -c 'BlockedByAccountId' src/FamilyHome.Server/Data/FamilyHomeDbContext.cs` → at least `1`.

## Steps

### Step 1: Routes, code check, waiting device
- Do: begin/complete, limiter, public routes, Caddyfiles, pending passkey.
- Check: tests for these pass.

### Step 2: Handler with R1, R2, R7, objection, R4
- Do: `CodeRecoveryHandler`, execution, new code retrieval.
- Check: `StageTwoBRecoveryTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Threat model
- Do: rows: "stolen recovery code" (delay, R1, admin objection, alarm), "lock-out then take-over" (R2), "brute force of
  the code" (128 bits, limiter), "denial of recovery by a thief with the old phone" (R3).
- Check: `grep -c 'recovery/begin' docs/THREAT-MODEL.md` → at least `1`.

### Step 4: Documentation
- Do: Kap. 5.4 (routes, pending passkey, R1 numbers, R4 steps, new code retrieval), Kap. 9; `docs/SICHERHEIT.md` Kap. 3.1
  (limiter numbers). English text.
- Check: `grep -c 'recovery-locked' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`StageTwoBRecoveryTests` (fake time, software authenticator):
- wrong code, code of an inactive account, used code → the same `400`.
- no active devices → auto-executes after 72 h; old passkeys and devices revoked, old device's next request →
  `device-revoked`; new device approved; new code retrievable once, not twice, not after 1 h, not by another device.
- with an active device: no execution at 72 h; approval by that device with step-up → immediate; rejection → cancelled,
  admins notified; no answer → executes after 7 days.
- R2: a device blocked by another account 3 days ago → `409 recovery-locked`; by the account itself → allowed.
- R7: second open request → `409 request-open`; 4th in a week → `429 too-many-requests`.
- objection by an admin → cancelled; the same admin cannot object again within 30 days.
- the pending passkey cannot be used for step-up or login before execution.
- limiter: 4th begin from the same /64 within an hour → `429`.

## Documentation to update
- `docs/SPEZIFIKATION.md`, `docs/SICHERHEIT.md`, `docs/THREAT-MODEL.md`: steps 3 and 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant with the `/security-review` result and the threat model diff.

### Owner verification
None before merging (app screens: 56cc0580).

## Stop conditions (in addition to `work/README.md`)
- A rule of Kap. 5.4 cannot be implemented as written (ask; never weaken a rule to make a test pass).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
