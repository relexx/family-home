---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/861ffbbc-enrollment-join, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [14aab0cb, 749e9d04]   # setup (contracts, EnrollmentService, public group); step-up filter
requires: []
touches:
  - src/FamilyHome.Server/Api/DeviceEndpoints.cs
  - src/FamilyHome.Server/Api/EnrollmentEndpoints.cs
  - src/FamilyHome.Server/Enrollment/EnrollmentService.cs
  - src/FamilyHome.Shared/Api/EnrollmentContracts.cs
  - src/FamilyHome.Shared/Security/PermissionRules.cs
  - src/FamilyHome.Server/Security/FamilyCertificateAuthority.cs
  - src/FamilyHome.Server/Program.cs
  - deploy/Caddyfile
  - .devcontainer/Caddyfile.dev
  - tests/FamilyHome.Server.Tests/FamilyCertificateAuthorityTests.cs
  - tests/FamilyHome.Server.Tests/DeviceApprovalPolicyTests.cs
  - tests/FamilyHome.Shared.Tests/PermissionRulesTests.cs
base: c4aac23
size: L
security_relevant: true  # public endpoints, authorization, certificates, deployment
---

# Enrollment: invitations and join

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Admins (and, for children's devices, parents) create invitations; a new device redeems one, gets a short-lived
certificate and waits for approval (fd8c42ce). Server only.

Specification: `docs/SPEZIFIKATION.md` Kap. 5.1 ("Einladung", "Anmeldung"), 6, 9; `docs/SICHERHEIT.md` Kap. 2.1, 3.1;
threat model row 20.

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.1 (invitations, roles, `PasskeyRequired`).
- From 14aab0cb: `EnrollmentContracts`, `EnrollmentService`, `EnrollmentEndpoints`, the public group with 64 KB limit,
  `PasskeyService.BeginRegistration(userHandle, displayName)` / `VerifyRegistration`.
- From 674503b1: `EnrollmentCodes`, `Invitation`, `PendingSecurityAction`, `AnyDeviceState` and its inventory test.
- From 749e9d04: `RequireStepUp`. From 20729c23: `AccountInvariants`, `Actor`.
- `src/FamilyHome.Server/Api/DeviceEndpoints.cs`: the `/join` stub (returns `404` without an open invitation).

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Routes** (replace the `/join` stub; records go into `EnrollmentContracts.cs`; `JoinRequest` is removed):

  | Route | Request → Response | Who |
  |---|---|---|
  | `POST /api/v1/invitations` | `CreateInvitationRequest(Role, IsAdmin, PersonId?, NewPersonName?, DisplayName?, PasskeyRequired, TargetAccountId?)` → `CreateInvitationResponse(Id, QrCode, TypedCode, ExpiresAt)` | see permissions; step-up `invitation.create` |
  | `GET /api/v1/invitations` | → open invitations without secrets | admins all, parents their own |
  | `DELETE /api/v1/invitations/{id}` | sets `RevokedAt` | admins any, parents their own; step-up `invitation.revoke`, resource = ID |
  | `GET /api/v1/invitations/people` | → `InvitationPersonDto(Id, DisplayName, CreatedAt, Role?, Status)` list | admins only (`CanManageAccounts`), no step-up |
  | `POST /api/v1/join/begin` (public) | `JoinBeginRequest(InvitationCode)` → `EnrollmentBeginResponse` | anyone with a code |
  | `POST /api/v1/join/complete` (public) | `JoinCompleteRequest(EnrollmentId, AttestationResponseJson?, CsrPem, KeyAttestationChainPem, DeviceName)` → `JoinCompleteResponse(CertificateChainPem, ComparisonCode)` | anyone with a code |
  | `GET /api/v1/enrollment/status` | → `EnrollmentStatusResponse(State)`, `Pending` or `Approved` | policy `AnyDeviceState` |

- **Invitations:**
  - The display name is fixed by the inviter; the person joining cannot choose it.
  - New account with a family role: exactly one of `PersonId` (an existing family member without an account) or
    `NewPersonName` (the server creates the person via `AppendServerChangeAsync`). Admin-only (`None` + admin):
    `DisplayName` required, no person. All combinations must satisfy `AccountInvariants.IsValid`.
  - `PasskeyRequired` is always `true` for `Parent` and admins (`false` → `400`); for `Child` it defaults to `true` and
    may be `false`.
  - New device for an existing child without a passkey: only `TargetAccountId`, which must be an active `Child` with
    `PasskeyRequired = false` (otherwise `400`); role, person, display name and passkey setting come from that account.
  - Permissions, deny by default, as a new pure rule `PermissionRules.CanCreateInvitation(Actor actor, Role role, bool isAdmin, bool isTargetAccountKind)`:
    admins every kind; parents only the `TargetAccountId` kind; everyone else `403`.
  - Validity 48 hours. Codes are returned once; only their hashes are stored.
  - People list: family members (`IsFamilyMember`, not deleted) with `Status` from `InvitationPersonStatus`:
    `NoAccount`, `InvitationOpen`, `WaitingForApproval`, `Active`, `Deactivated`; `Role` is the linked account's role or
    `null`. **Exactly these five fields**: admin-only accounts use this endpoint and must not receive any other content.
- **Redeeming codes:** the length of the secret part decides which hash is compared. A wrong secret for an existing
  `LookupId` increments `FailedAttempts`; at 5 the invitation is revoked (audit `invitation.locked`). Every failure answers
  the same `400` (`invalid-code`), whether the lookup ID exists or not. With no open invitation at all, all `/join/*`
  routes answer `404`. An invitation is used up by a successful `join/complete`, even if the join is later rejected or
  expires; it is never released again.
- **Join result:** the certificate is issued at once and the `Device` created with `ApprovedAt = null`.
  - New account: the `Account` with the invitation's values and the enrollment's `WebAuthnUserHandle`, the `Passkey` if
    required, the waiting `Device`. `Person.AccountId` is set only on approval (fd8c42ce).
  - Existing child account: only the waiting `Device`.
  - In both cases a `PendingSecurityAction` (`Kind = NewDevice`, `TargetAccountId`, `DeviceId`, `ExecutableAfter = now`,
    `ExpiresAt = now + 48 h`, `CreatedAccount`) with the hash of a random six-digit comparison code; the code is returned
    to the new device only. Audit `enrollment.requested`.
  - A child with `PasskeyRequired = true` that sends no attestation → `400`.
- **Short-lived certificate:** `IssueDeviceCertificate` gets an optional `DateTimeOffset? notAfter` that may only shorten
  the 7-day lifetime (later values capped at 7 days; a value in the past throws). A waiting device's certificate ends at
  the action's `ExpiresAt`. After approval the device renews via `/device/renew` and gets 7 days.
- **Enrollment status:** `/enrollment/status` is the second route with `AnyDeviceState`; the inventory test in
  `DeviceApprovalPolicyTests` is extended to exactly `/api/v1/info` and `/api/v1/enrollment/status`.
- **Public routes:** `PublicRoutes` and both Caddyfiles list `/api/v1/join/begin` and `/api/v1/join/complete` instead of
  `/api/v1/join`. Same input limits as setup; `DeviceName` 1–64, `NewPersonName` 1–64.
- **Audit** only through `AuditTrail`.

## Out of scope
- Approval, rejection, expiry, notifications (fd8c42ce); stage 0; key attestation verification; app screens.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`Program.cs`: only mapping the new endpoints; Caddyfiles: only `@public`)
- `src/FamilyHome.Server/Api/InvitationEndpoints.cs` (new)
- `tests/FamilyHome.Server.Tests/InvitationTests.cs` (new), `tests/FamilyHome.Server.Tests/JoinTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (14aab0cb and 749e9d04 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'ApiVersions.Prefix + "/join"' src/FamilyHome.Server/Api/DeviceEndpoints.cs` → `1`;
      `grep -c 'record EnrollmentBeginResponse' src/FamilyHome.Shared/Api/EnrollmentContracts.cs` → `1`;
      `grep -c 'IssueDeviceCertificate(string csrPem, Guid deviceId)' src/FamilyHome.Server/Security/FamilyCertificateAuthority.cs` → `1`.

## Steps

### Step 1: Short-lived certificates
- Do: `notAfter` as decided, with its tests.
- Check: `dotnet test --project tests/FamilyHome.Server.Tests` green.

### Step 2: Invitations
- Do: `CanCreateInvitation`, `InvitationEndpoints`, the people list.
- Check: build succeeds; endpoint inventory test green.

### Step 3: Join and enrollment status
- Do: join routes, `EnrollmentService` join part, `/enrollment/status`, `PublicRoutes`, Caddyfiles.
- Check: `grep -n '@public' deploy/Caddyfile .devcontainer/Caddyfile.dev` lists the same paths as `PublicRoutes`
  (without `/health`).

### Step 4: Tests
- Do: the tests below.
- Check: all test projects green.

## Tests
- `FamilyCertificateAuthorityTests.cs`: `notAfter` shortens; beyond 7 days → capped; in the past → throws.
- `PermissionRulesTests.cs` (`CanCreateInvitation`): admin parent and admin-only → every kind; parent without admin →
  only the target-account kind; child → nothing.
- `InvitationTests.cs`: positive: each kind is created and returns both codes once; the list never contains hashes or
  codes; the people list returns exactly the properties `id`, `displayName`, `createdAt`, `role`, `status` (compare the
  property names), excludes non-members and deleted persons, and has a case for every `Status` value. negative: invalid
  combinations (`None` without admin, `Child` with admin, `Parent` with `PasskeyRequired = false`, both `PersonId` and
  `NewPersonName`, a person who already has an account) → `400`; `TargetAccountId` pointing to a parent, a child with a
  passkey or an inactive account → `400`; missing step-up → `428`; revoke by another parent → `403`; people list for a
  parent without admin and for a child → `403`.
- `JoinTests.cs` (with `SoftwareAuthenticator`): positive: QR code and typed code both work; a child without a passkey
  gets no creation options and completes without an attestation; the account's display name comes from the invitation;
  the waiting device's certificate ends at the action's `ExpiresAt`; `/enrollment/status` → `Pending`. negative: a child
  with a passkey that sends no attestation → `400`; a second redeem → `400`; 5 wrong secrets lock the invitation, also
  for a 6th try with the right secret; an unknown lookup ID and a wrong secret answer identically; revoked and expired
  invitations → `400`; with no open invitation, all `/join/*` → `404`; a body over 64 KB → `413`; the WebAuthn options
  never contain the family name.
- `DeviceApprovalPolicyTests.cs`: the inventory now expects exactly `/api/v1/info` and `/api/v1/enrollment/status`.

## Documentation to update
- none: Kap. 5.1 describes the flow; the routes match it.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `PublicRoutes` contains exactly `/.well-known/assetlinks.json`, the four enrollment paths and `/health`.
- [ ] `git diff origin/main...HEAD -- src | grep -n "Migrations"` → no output.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] `/security-review` was run; the result is in the PR.
- [ ] The PR is marked security-relevant and mentions the new public routes, the Caddyfile change and the short-lived
      certificate of waiting devices.

### Owner verification
None.

## Stop conditions (in addition to `work/README.md`)
- A third route would need `AnyDeviceState`.
- The people list cannot be limited to the five fields with the existing serialization.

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
