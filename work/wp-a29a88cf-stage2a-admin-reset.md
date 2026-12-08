---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/a29a88cf-stage2a-admin-reset, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [c6e2c588]
requires: []
touches:
  - src/FamilyHome.Server/Recovery/RecoveryEndpoints.cs
  - src/FamilyHome.Shared/Api/RecoveryContracts.cs
  - docs/SPEZIFIKATION.md
  - docs/THREAT-MODEL.md
base: e3c69a4
size: M
security_relevant: true  # an admin restores another person's access
---

# Recovery stage 2a: admin reset by presence ceremony (server)

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
A person with neither an active device nor a passkey nor a recovery code, standing next to an admin, gets their access
back: the admin's device shows a short-lived ceremony token as a QR code (or a typed code), the new device redeems it,
both show a comparison code that the admin types, and the person immediately creates their own passkey. The admin never
learns a secret of the account (`docs/SPEZIFIKATION.md` Kap. 5.4 stage 2a, Kap. 9 `POST /api/v1/accounts/{id}/reset`).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.4 (stage 2a, R1, R2, R4, R7), 5.5 (row "Wege der Wiederherstellung").
- `src/FamilyHome.Server/Recovery/` and `CodeRecoveryHandler` (c6e2c588: pending passkey, R4 execution — reuse it).
- `EnrollmentCodes` (typed-code format), `NewDeviceHandler` (comparison code typed by the approver).

## Background and decisions
- **Start:** `POST /api/v1/accounts/{id}/reset` (admin, step-up `account.reset`, resource = id) → `ResetCeremonyResponse(Token, TypedCode, ExpiresAt)`;
  10 minutes valid, single use. Refused if: the policy says "only code" (`RecoveryPaths = CodeOnly`) → `409`; the target
  is the caller (`409`, Kap. 5.1: no self-reset); the account has active devices (R1: `409` `has-active-devices` — they
  must use stage 1 or answer a stage-2b request); R2 lock (`409 recovery-locked`); R7 limits (shared counter with 2b).
  Creates an `AdminReset` action (`RequestedBy` = admin) in state `Pending`, not auto-executing.
- **Redeem** on the new device (public): `POST /api/v1/recovery/begin` accepts the ceremony token or typed code as an
  alternative to the recovery code (`RecoveryBeginRequest` gets `CeremonyCode?`; exactly one of the two), then
  `recovery/complete` as in 2b. The response contains a **comparison code**, which the new device shows.
- **Confirm:** the admin types the comparison code on their device (`POST /api/v1/security-actions/{id}/approve` with
  the code, step-up `account.reset.confirm`); three wrong codes cancel the action. On success the action executes at
  once with the R4 steps of 2b (`LastResetVia = "admin"`), and **all admins** are notified (signal + audit).
- **Typed ceremony code** (for admins whose phone cannot show a QR code to a scanner yet — the scanner is edf330b1): the
  same format as invitation typed codes, 40-bit secret, 5 failed attempts lock it, 10-minute lifetime.
- The admin never sees the recovery code, the passkey or the device key of the target.

## Out of scope
- App screens (56cc0580); QR display/scan (edf330b1).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (docs: only Kap. 5.4 stage 2a, Kap. 9 reset line, threat-model rows)
- `src/FamilyHome.Server/SecurityActions/AdminResetHandler.cs`, `src/FamilyHome.Server/Recovery/ResetCeremony*.cs` (new)
- `src/FamilyHome.Server/Data/FamilyHomeDbContext.cs` (only the ceremony table), `src/FamilyHome.Server/Program.cs` (only mapping)
- `tests/FamilyHome.Server.Tests/StageTwoAResetTests.cs` (new), `EndpointSecurityTests.cs` (inventory only)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (c6e2c588 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'recovery/begin' src/FamilyHome.Server/Recovery/RecoveryEndpoints.cs` → at least `1`.

## Steps

### Step 1: Start and redeem
- Do: reset route, ceremony table, `recovery/begin` alternative.
- Check: tests pass.

### Step 2: Confirmation and execution
- Do: `AdminResetHandler` (approve with code, R4 via the shared execution).
- Check: `StageTwoAResetTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Documentation
- Do: Kap. 5.4 stage 2a (typed ceremony code, 10 minutes, refusals); threat model row "malicious admin takes over an
  account" (alarm to all admins, audit, banner R4, R1 blocks it while the person has active devices).
- Check: `grep -c 'account.reset.confirm' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`StageTwoAResetTests`: admin starts, new device redeems, admin types the code → executed, old devices revoked, all
admins notified; non-admin → `403`; without step-up → `428`; self-reset → `409`; target with an active device → `409`;
policy `CodeOnly` → `409`; ceremony after 10 minutes → generic `400`; three wrong comparison codes → cancelled; the
admin's responses contain no secret of the target (assert on the JSON).

## Documentation to update
- `docs/SPEZIFIKATION.md`, `docs/THREAT-MODEL.md`: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant with the `/security-review` result.

### Owner verification
None before merging (app screens: 56cc0580).

## Stop conditions (in addition to `work/README.md`)
- None beyond `work/README.md` and the rule "never weaken a Kap. 5.4 rule".

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
