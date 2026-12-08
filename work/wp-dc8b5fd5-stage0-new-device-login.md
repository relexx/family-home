---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/dc8b5fd5-stage0-new-device-login, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [0ad3e711, 861ffbbc]
requires: []
touches:
  - src/FamilyHome.Server/Api/DeviceEndpoints.cs
  - src/FamilyHome.Shared/Api/EnrollmentContracts.cs
  - .devcontainer/Caddyfile.dev
  - deploy/Caddyfile
  - docs/SPEZIFIKATION.md
  - docs/SICHERHEIT.md
  - docs/THREAT-MODEL.md
base: e3c69a4
size: L
security_relevant: true  # new public routes, sign-in of a further device of an existing account
---

# Recovery stage 0: a new device signs in with an existing passkey (server)

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Someone who has a passkey (also a synced one, e.g. after buying a new phone) adds a device to their existing account.
The new device waits with a comparison code; an active device of the same account confirms it by typing the code with a
passkey step-up; if the account has no active device, an admin confirms; if nobody can, it takes effect after the
stage-2b waiting period (`docs/SPEZIFIKATION.md` Kap. 5.4 table row "0 – Neues Gerät", Kap. 9).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.1 ("Anmeldung"), 5.4 (stage 0, "aktives Gerät", R7), 9 (public routes).
- `src/FamilyHome.Server/Api/DeviceEndpoints.cs` and the join routes (861ffbbc) — the new routes mirror them.
- `src/FamilyHome.Server/SecurityActions/` (0ad3e711), `NewDeviceHandler`.
- `src/FamilyHome.Server/Auth/PasskeyService.cs` (2cf5ed3c: assertion verification), the `auth` rate limit,
  `PublicRoutes`, both Caddyfiles (`@public`).

## Background and decisions
- **Public routes** `POST /api/v1/login/begin` and `POST /api/v1/login/complete`, same group, rate limit, 64 KB body
  limit and input limits as join:
  - `login/begin` with `LoginBeginRequest()` (empty) → `LoginBeginResponse(LoginId, AssertionOptionsJson, KeyAttestationChallenge)`.
    Assertion options **without** `allowCredentials` (discoverable credentials), user verification `required`. No
    account information in the response (no enumeration).
  - `login/complete` with `LoginCompleteRequest(LoginId, AssertionResponseJson, CsrPem, KeyAttestationChainPem, DeviceName)`
    → `LoginCompleteResponse(CertificateChainPem, ComparisonCode)`. The server finds the passkey by credential id,
    verifies the assertion (sign count, user handle = account's `WebAuthnUserHandle`), rejects revoked passkeys and
    inactive accounts with the same generic `400` `invalid-login` as every other failure.
  - `login/*` are always open (unlike `join/*`); they are listed in `PublicRoutes` and in both Caddyfiles' `@public`.
- **Result:** a waiting `Device` (certificate until `ExpiresAt`, like join), a `PendingSecurityAction` `NewDevice` with
  `CreatedAccount = false` and a new flag `SignInOfExistingAccount = true` (field on the action), comparison code hash,
  audit `login.requested`.
- **Who confirms** (`NewDeviceHandler` extended for `SignInOfExistingAccount`):
  - the account has an **active device** (not blocked, approved, last seen within 14 days, Kap. 5.4) → only the
    account itself, from one of those devices (not the waiting one), with the code and step-up `device.approve`;
  - otherwise → any admin (other than the account itself) with the code and step-up;
  - otherwise (the account is the only admin and has no active device) → `ExecutesAutomatically` with
    `ExecutableAfter = now + CodeRecoveryDelay` (policy, 72 h); all admins are notified (there are none besides the
    account: the audit log records it). Kap. 5.4 says exactly this.
  - Rejecting: the same people, without step-up (only removes access).
  - Expiry: 48 h like join, except the auto-executing case (expires `ExecutableAfter + 48 h`).
- **R7:** at most one open stage-0 request per account (a second `login/complete` replaces the first: the first device
  and action are cancelled) and at most 3 per week per account (`429` `too-many-requests` after verification succeeded,
  so it reveals nothing to someone without the passkey).
- **Children without passkey** cannot use this (they have no passkey); their new device comes through an invitation
  (861ffbbc).
- **Key attestation** stays "Unverified" (verification is a later package, see the notes); the attestation challenge is
  stored like join.

## Out of scope
- The app flow (b58f64ee); verifying key attestation; stage 1–3.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`DeviceEndpoints.cs`: only `PublicRoutes`; Caddyfiles: only `@public`; docs: only
  the passages in step 4)
- `src/FamilyHome.Server/Enrollment/LoginEndpoints.cs` (new), `src/FamilyHome.Server/SecurityActions/NewDeviceHandler.cs`,
  `src/FamilyHome.Server/Data/FamilyHomeDbContext.cs` (only the action flag)
- `tests/FamilyHome.Server.Tests/StageZeroLoginTests.cs` (new), `EndpointSecurityTests.cs` (inventory only),
  `scripts/test-caddy.sh` (only new paths, if 68fe7805 is merged)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (0ad3e711, 861ffbbc archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c '/join/complete' src/FamilyHome.Server/Api/DeviceEndpoints.cs` → `1`;
      `grep -c 'class NewDeviceHandler' src/FamilyHome.Server/SecurityActions/NewDeviceHandler.cs` → `1`.

## Steps

### Step 1: Routes and result
- Do: contracts, routes, public route entries, Caddyfiles.
- Check: tests for begin/complete pass; `scripts/test-caddy.sh` (if present) passes.

### Step 2: Confirmation rules and R7
- Do: handler extension, auto-execution case, limits.
- Check: `StageZeroLoginTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Threat model
- Do: rows: "stolen synced passkey adds a device" (mitigation: confirmation on an active device or by an admin, waiting
  period, audit, notification), "enumeration via login" (no account data before verification).
- Check: `grep -c 'login/begin' docs/THREAT-MODEL.md` → at least `1`.

### Step 4: Documentation
- Do: Kap. 5.4 stage 0 (who confirms, auto case, R7 numbers), Kap. 9 (`login/*` routes); `docs/SICHERHEIT.md` Kap. 3.1
  (public routes list). English text.
- Check: `grep -c '/api/v1/login/complete' docs/SPEZIFIKATION.md` → `1`.

## Tests
`StageZeroLoginTests` (software authenticator from 2cf5ed3c):
- account with an active device: login → waiting device; another account's device cannot approve (`404`); the waiting
  device itself cannot approve; the active device approves with the code and step-up → approved.
- account without active device → admin approves; the account itself (no device) cannot.
- sole admin without active device → auto-executes after 72 h (fake time), not before.
- revoked passkey, inactive account, wrong signature, unknown credential → the same `400` body.
- 4th request in a week → `429`; a second open request cancels the first.
- `login/begin` response contains no account data; works without any open invitation.

## Documentation to update
- `docs/SPEZIFIKATION.md`, `docs/SICHERHEIT.md`, `docs/THREAT-MODEL.md`: steps 3 and 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant (new public routes) with the `/security-review` result.

### Owner verification
None before merging (the app part is b58f64ee).

## Stop conditions (in addition to `work/README.md`)
- The passkey library cannot verify a discoverable-credential assertion without knowing the account first (ask).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
