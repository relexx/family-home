---
status: open             # open | in-progress | blocked | in-review | done (only the owner sets done)
branch:                  # wp/674503b1-enrollment-server, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [2cf5ed3c, 628dba23]   # passkey service and step-up; device renewal (both change DeviceAuthentication)
security_relevant: true  # public endpoints, authentication, authorization, certificates, deployment
---

# Enrollment on the server: first setup, invitations, join and approval with comparison code

## Language
Everything written into the repo is English: code, string literals, comments, documentation, commit messages, PR texts
and the log below. This also applies where surrounding files are still German. This package adds no UI texts.

## Goal
A FamilyHome server can be set up and can take in new family members. Concretely, the server can:
- create the first account (parent and admin) with a one-time setup code;
- create invitations for new accounts and for new devices of children without a passkey;
- let a new device redeem an invitation, so that it gets a device certificate and waits for approval;
- have an admin (for children also a parent) approve the device by typing the six-digit comparison code the new device shows.

This package is server only. The app screens come in a later package.

Specification:
- `docs/SPEZIFIKATION.md` Kap. 5.1 (Ersteinrichtung, Einladung, Anmeldung), Kap. 6 and Kap. 9;
- security concept: `docs/SICHERHEIT.md` Kap. 2.1 and 3.1;
- threat model row 20.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Audit entries:** write every audit entry through `AuditTrail.AppendAsync` (work package 0953631b), never with `db.AuditLog.Add`; a test enforces this. Action names follow `[a-z0-9.-]{1,64}`, details stay at most 1024 characters and never contain content or secrets.

- **Two rounds per flow:** WebAuthn registration needs a server challenge first. Therefore setup and join each have `begin` and `complete`. These four routes replace `/setup` and `/join`:

  | Route | Request → Response |
  |---|---|
  | `POST /api/v1/setup/begin` | `SetupBeginRequest(SetupCode, FamilyName, DisplayName)` → `EnrollmentBeginResponse` |
  | `POST /api/v1/setup/complete` | `SetupCompleteRequest(EnrollmentId, AttestationResponseJson, CsrPem, KeyAttestationChainPem, DeviceName)` → `SetupCompleteResponse(CertificateChainPem, RecoveryCode)` |
  | `POST /api/v1/join/begin` | `JoinBeginRequest(InvitationCode)` → `EnrollmentBeginResponse` |
  | `POST /api/v1/join/complete` | `JoinCompleteRequest(EnrollmentId, AttestationResponseJson?, CsrPem, KeyAttestationChainPem, DeviceName)` → `JoinCompleteResponse(CertificateChainPem, ComparisonCode)` |

  - `EnrollmentBeginResponse(EnrollmentId, FamilyName, DisplayName, Role, IsAdmin, CreationOptionsJson?, KeyAttestationChallenge)`.
  - `CreationOptionsJson` is `null` only for a child without a passkey.
  - `KeyAttestationChallenge` is 32 random bytes, base64url. It is stored with the enrollment. The key attestation chain is accepted and checked for size here; it is **not verified** in this package. `Device.AttestationLevel` is `"Unverified"`. Verification follows in work package 7 (stage 0 + key attestation).
  - The enrollment ID is a handle for one enrollment. It is valid for 5 minutes, usable once, and not a token: it grants nothing without the WebAuthn response, and both are bound to one TLS request each.
- **Setup code:**
  - It never appears in a log.
  - The console command `docker compose exec server dotnet FamilyHome.Server.dll setup-code` creates a new code (128 bits, Crockford base32, groups of 4), stores its SHA-256 hash with an expiry of 24 hours, and prints the code to stdout only. Each call replaces the previous code.
  - If setup is already done, the command prints a message and exits with code 1.
  - While setup is open, the server logs once at start: `Setup pending. Get the setup code with: docker compose exec server dotnet FamilyHome.Server.dll setup-code`.
  - The code is checked in constant time (`CryptographicOperations.FixedTimeEquals` on the hashes).
  - After setup, all `/setup/*` routes answer `404`.
- **Setup result:** one transaction creates:
  - `FamilySettings.Name`;
  - a `Person` (family member) recorded as a server change, see below;
  - an `Account` (`Parent`, `IsAdmin = true`, `PasskeyRequired = true`) linked to the person;
  - the `Passkey`;
  - an **approved** `Device`;
  - the recovery code hash;
  - `ServerState.SetupCompletedAt`;
  - the audit entry `setup.completed`.

  The recovery code (128 bits, Crockford base32, groups of 4) is returned exactly once and stored only as a SHA-256 hash.
- **Server-side changes to synced entities:**
  - Creating a `Person` on the server must get a `Seq` and a `ChangeLog` entry like a pushed change (CLAUDE.md: never bypass the change log).
  - Add `SyncService.AppendServerChangeAsync(EntityBase entity, Guid? accountId, CancellationToken ct)`. It runs inside the caller's transaction, locks the sequence counter (`SELECT … FOR UPDATE` on PostgreSQL; plain read and update on SQLite in tests), assigns the next `Seq` and writes the `ChangeLogEntry`.
  - `PushAsync` will later use the same private allocation method. Do not implement push itself.
- **Invitations:**
  - `POST /api/v1/invitations` takes `CreateInvitationRequest(Role, IsAdmin, PersonId?, NewPersonName?, DisplayName?, PasskeyRequired, TargetAccountId?)` and returns `CreateInvitationResponse(Id, QrCode, TypedCode, ExpiresAt)`. The codes are returned once only; the server stores only their hashes.
  - The **display name is fixed by the inviter**; the person joining cannot choose it.
  - New account with a family role (`Parent`/`Child`): exactly one of `PersonId` (an existing family member without an account) or `NewPersonName` (the server creates the person as a server change).
  - Admin-only account (`None` + admin): `DisplayName` is required and there is no person.
  - The roles, admin flag and person must satisfy `AccountInvariants.IsValid` (work package `20729c23`).
  - `PasskeyRequired` is always `true` for `Parent` and admin; the server rejects `false` with `400`. For `Child` it defaults to `true` and can be set to `false`.
  - **New device for an existing child without a passkey:** set `TargetAccountId` only. The target must be an active `Child` account with `PasskeyRequired = false`; otherwise `400`. Role, person, display name and passkey setting come from the target account.
  - Permissions, deny by default:
    - an admin may create every kind;
    - a parent may create only the `TargetAccountId` kind;
    - anything else is `403`.
  - Every creation needs step-up action `invitation.create`.
  - `GET /api/v1/invitations` lists open invitations without secrets: admins see all, parents see the ones they created.
  - `DELETE /api/v1/invitations/{id}` revokes an invitation (`RevokedAt`), with step-up action `invitation.revoke` and resource = the ID. Admins may revoke any invitation, parents their own.
  - Validity is 48 hours.
- **Invitation code format:**
  - Each invitation has a `LookupId` of 4 Crockford base32 characters, unique among open invitations, and two independent secrets:
    - **QR code:** `<LookupId>-<26 characters>` (128-bit secret). The app builds `familyhome://join?server=…&code=…` from it.
    - **Typed code:** `<LookupId>-<8 characters>` (40-bit secret), shown as `XXXX-XXXX-XXXX`.
  - Both secrets are stored as SHA-256 hashes.
  - The server normalises input: upper case, drops spaces and hyphens, maps `I`/`L` → `1` and `O` → `0`.
  - The length of the secret part decides which hash is compared.
  - A wrong secret for an existing `LookupId` increments `FailedAttempts`. At 5, the invitation is revoked (audit `invitation.locked`).
  - Every failure answers the same `400` (`invalid-code`), whether the lookup ID exists or not.
  - **An invitation is used up by a successful `join/complete`**, also if that join is later rejected or expires. It is never released again.
- **Waiting device:**
  - `join/complete` issues the certificate at once and creates the `Device` with `ApprovedAt = null`.
  - Authentication adds the claim `fh_device_approved` (`true`/`false`). The **default authorization policy** requires `true`.
  - Only `GET /api/v1/enrollment/status` and `GET /api/v1/info` use the named policy `AnyDeviceState` and accept a waiting device. Everything else, including the SignalR hub, is closed to it.
  - `enrollment/status` returns `EnrollmentStatusResponse(State)` with `Pending` or `Approved`. A rejected or expired device is deleted, so its next request fails authentication; the client reads that as "rejected or expired".
  - **The certificate of a waiting device is only valid until the action's `ExpiresAt` (48 hours)**, not 7 days. `FamilyCertificateAuthority.IssueDeviceCertificate` gets an optional parameter `DateTimeOffset? notAfter`; it may only shorten the normal lifetime, never extend it.
    - After approval the device renews through `/device/renew` (work package `628dba23`). That issues the normal 7-day certificate, and the client renews anyway because less than 3 days are left.
    - A pending device cannot renew: `/device/renew` uses the default policy.
  - **Inventory of the exception:** a test asserts that exactly `/api/v1/info` and `/api/v1/enrollment/status` carry the policy `AnyDeviceState`, the same way the existing test does for `PublicRoutes`. Any further use is a security change that needs the owner's decision.
- **Join result:**
  - New account: the `Account` is created with the values of the invitation and its `WebAuthnUserHandle` from the enrollment, together with the `Passkey` (if required) and the waiting `Device`. `Person.AccountId` is set only on approval.
  - Existing child account: only the waiting `Device` is created.
  - In both cases a `PendingSecurityAction` (`Kind = NewDevice`, `TargetAccountId`, `DeviceId`, `ExecutableAfter = now`, `ExpiresAt = now + 48 h`) is created with the hash of a random six-digit comparison code. The code is returned to the new device in `JoinCompleteResponse` only.
  - Audit entry: `enrollment.requested`.
- **Approval:**
  - `POST /api/v1/security-actions/{id}/approve` with `ApproveSecurityActionRequest(ComparisonCode)` and step-up action `device.approve`, resource = the action ID.
  - Who may approve: an admin; for a target with role `Child`, also a parent. New rule `PermissionRules.CanApproveNewDevice(Actor actor, Role targetRole, bool targetIsAdmin)`.
  - The person approving **types** the code shown on the new device.
  - Wrong code: increment `FailedCodeAttempts` and answer `400`. At 3, the action is rejected exactly like `reject` (below), with the audit entry `enrollment.code-mismatch`.
  - Right code:
    - set `Device.ApprovedAt` and the action `Approved`/`Executed`;
    - set `Person.AccountId` (server change);
    - write the audit entry `enrollment.approved`.
  - `POST /api/v1/security-actions/{id}/reject` has the same permissions and **no step-up**: it only removes access, like blocking a device. It deletes the waiting device and, if the account was created by this join and has no other device, the account and its passkeys. Audit entry: `enrollment.rejected`.
  - `GET /api/v1/security-actions` lists the pending actions the caller may decide (only `NewDevice` in this package) as `SecurityActionDto(Id, Kind, TargetAccountId, TargetDisplayName, TargetRole, TargetIsAdmin, DeviceName, RequestedAt, ExpiresAt)`.
- **Person list for invitations:**
  - `GET /api/v1/invitations/people` returns the family members (`Person.IsFamilyMember = true`, not deleted) as `InvitationPersonDto(Id, DisplayName, CreatedAt, Role?, Status)`, so that the inviter can pick `PersonId`.
  - `Role` is the role of the linked account (`null` without an account).
  - `Status` is `InvitationPersonStatus`: `NoAccount`, `InvitationOpen`, `WaitingForApproval`, `Active` or `Deactivated`.
  - **Exactly these five fields and nothing else.** Admin-only accounts use this endpoint and must not receive any other content (no colour, birthday, contact data or account ID).
  - Allowed for admins only (`PermissionRules.CanManageAccounts`); everyone else gets `403`. Parents do not need it: they only invite devices for existing child accounts, which they know from their synced data.
  - No step-up (read only, no content beyond the five fields).
- **Request size:** all public routes (`/setup/*`, `/join/*`) accept at most **64 KB** request bodies.
  - Set this as endpoint metadata on the public group (`RequestSizeLimitAttribute(65536)` or equivalent); otherwise `413`.
  - Caddy applies the same limit in the `@public` block (`request_body { max_size 64KB }`).
  - The 10 MB global limit stays for authenticated routes.
- **Rate limit partition:**
  - The partition key of both rate limiters (`AuthRateLimitPolicy` and the global limiter) is the client address **reduced to its /64 prefix for IPv6** and the full address for IPv4. IPv4-mapped IPv6 addresses count as IPv4.
  - Put this in one small static helper (`RateLimitPartition.KeyFor(IPAddress?)`) so that it can be tested.
- **Notification:**
  - Whenever a `NewDevice` action is created or decided, the server sends the SignalR message `SecurityActionsChanged` (no payload) to the hub groups `admins` and `parents`.
  - `SyncHub.OnConnectedAsync` adds the connection to these groups from the claims.
  - The message is only a signal; the list endpoint enforces the permissions. Push notifications come in Phase 2.
- **Expiry:** the hosted service `EnrollmentCleanup` runs hourly, using `TimeProvider`:
  - It deletes enrollments older than one hour.
  - For every pending `NewDevice` action past `ExpiresAt`, it does the same as `reject`, with status `Cancelled` and the audit entry `enrollment.expired`.
- **Passkey service:** registration for an account that does not exist yet needs two additions in `PasskeyService`:
  - `BeginRegistration(byte[] userHandle, string displayName)`: the WebAuthn user name and display name are both the person's display name, never the family name. `excludeCredentials` is empty and the challenge has no `AccountId`.
  - `VerifyRegistration(Guid challengeId, string responseJson)`: returns the verified credential **without** storing it.
  - The existing `CompleteRegistration` is refactored to use `VerifyRegistration`. Its behaviour and its tests stay as they are.
- **Input limits** (otherwise `400`):
  - `FamilyName` 1–100 characters, `DisplayName` and `NewPersonName` 1–64, `DeviceName` 1–64;
  - `CsrPem` at most 4096 characters, loaded with signature validation; it must be EC P-256, as `FamilyCertificateAuthority` already requires;
  - key attestation chain at most 10 PEM certificates and 64 KB in total;
  - WebAuthn response at most 16 KB;
  - codes at most 64 characters.

  All public routes keep `AuthRateLimitPolicy`.
- **Out of scope here:**
  - stage 0 (new device with an existing passkey, `Purpose = DeviceLogin`) and key attestation verification (package 7);
  - app screens (package 8);
  - recovery (package 9);
  - the security policy (package 10);
  - push/e-mail notifications;
  - shared devices (`Device.Kind`).

## Out of scope
- Anything listed under "Out of scope here" above, the sync push/pull logic, and any UI.

## Allowed files
Only these files may be changed or created in the PR (plus this work package file itself):
- Server:
  - `src/FamilyHome.Server/Program.cs` (register services, `setup-code` command mode next to `--healthcheck`, startup hint, map endpoints; **do not touch the middleware order**)
  - `src/FamilyHome.Server/Api/DeviceEndpoints.cs` (public routes and `PublicRoutes`; remove the old `SetupRequest`/`JoinRequest`)
  - `src/FamilyHome.Server/Api/EnrollmentEndpoints.cs` (new: setup, join, enrollment status)
  - `src/FamilyHome.Server/Api/InvitationEndpoints.cs` (new)
  - `src/FamilyHome.Server/Api/SecurityActionEndpoints.cs` (new)
  - `src/FamilyHome.Server/Auth/DeviceAuthentication.cs` (claim `fh_device_approved`, policies)
  - `src/FamilyHome.Server/Auth/PasskeyService.cs` (only the two additions above)
  - `src/FamilyHome.Server/Enrollment/EnrollmentService.cs` (new)
  - `src/FamilyHome.Server/Enrollment/EnrollmentCodes.cs` (new: code generation, normalisation, hashing)
  - `src/FamilyHome.Server/Enrollment/SetupCodeCommand.cs` (new)
  - `src/FamilyHome.Server/Enrollment/EnrollmentCleanup.cs` (new)
  - `src/FamilyHome.Server/Data/FamilyHomeDbContext.cs`
  - `src/FamilyHome.Server/Security/FamilyCertificateAuthority.cs` (only the optional `notAfter` parameter)
  - `src/FamilyHome.Server/Security/SecurityExtensions.cs` (only the rate limit partition key)
  - `src/FamilyHome.Server/Security/RateLimitPartition.cs` (new)
  - `src/FamilyHome.Server/Sync/SyncService.cs` (only `AppendServerChangeAsync` and the shared sequence allocation)
  - `src/FamilyHome.Server/Sync/SyncHub.cs` (groups only)
- Shared:
  - `src/FamilyHome.Shared/Api/EnrollmentContracts.cs` (new: all request/response records above)
  - `src/FamilyHome.Shared/Model/People.cs` (`Account.RecoveryCodeHash`)
  - `src/FamilyHome.Shared/Security/PermissionRules.cs` (`CanApproveNewDevice`, `CanCreateInvitation`)
  - `src/FamilyHome.Shared/Sync/SyncHubMethods.cs` (constant `SecurityActionsChanged`)
- Deployment:
  - `deploy/Caddyfile`: the `@public` matcher lists the four new paths instead of `/api/v1/setup` and `/api/v1/join`, and the `@public` block gets `request_body { max_size 64KB }`;
  - `.devcontainer/Caddyfile.dev`: the same changes.
- Tests:
  - `tests/FamilyHome.Server.Tests/SetupTests.cs`, `InvitationTests.cs`, `JoinTests.cs`, `ApprovalTests.cs`, `EnrollmentCodesTests.cs`, `RateLimitPartitionTests.cs` (all new)
  - `tests/FamilyHome.Server.Tests/FamilyCertificateAuthorityTests.cs` (`notAfter` cases)
  - `tests/FamilyHome.Server.Tests/EndpointSecurityTests.cs`
  - `tests/FamilyHome.Server.Tests/TestServerFactory.cs`
  - `tests/FamilyHome.Shared.Tests/PermissionRulesTests.cs`

If anything else has to change → **stop** (see below).

## Preconditions
- [ ] All packages listed in `depends_on` are in `work/archive/`.
- [ ] Work happens in the DevContainer, `main` is up to date (`git switch main && git pull --ff-only`).
- [ ] `scripts/security-gate.sh` is green on `main` before you start.

## Claiming
1. `git fetch origin --prune`
2. Check whether the branch already exists: `git branch -a --list "*wp/674503b1*"`, and also `gh pr list --state all --head wp/674503b1-enrollment-server`.
   (Do not search for the work ID in PR texts: the PR that created the package mentions it too.)
   If either finds something, or `status` is not `open` → **do not start**, tell the owner.
3. `git switch -c wp/674503b1-enrollment-server`
4. In the front matter, set `status: in-progress` and fill in `branch` and `assignee`.
5. `git commit -s -am "WP 674503b1: claimed"` and `git push -u origin HEAD`. Only the pushed branch counts as a claim.

## Steps

### Step 1: Data model
- Do: in `FamilyHomeDbContext.cs`:
  - New `ServerState` (singleton, `Id = 1`): `byte[]? SetupCodeHash`, `DateTimeOffset? SetupCodeExpiresAt`, `DateTimeOffset? SetupCompletedAt`.
  - New `Enrollment`:
    - `Id` (GUID v7), `EnrollmentKind Kind` (`Setup = 0`, `Invitation = 1`), `Guid? InvitationId`;
    - `byte[] WebAuthnUserHandle`, `Guid? WebAuthnChallengeId`, `byte[] KeyAttestationChallenge`;
    - `string? FamilyName`, `string DisplayName` (setup only: the values from `begin`);
    - `DateTimeOffset CreatedAt`, `DateTimeOffset ExpiresAt`, `DateTimeOffset? UsedAt`.
  - `Invitation`:
    - add `string LookupId` (index), `byte[] QrSecretHash`, `byte[] TypedSecretHash`, `string DisplayName`, `bool PasskeyRequired`, `Guid? TargetAccountId`, `int FailedAttempts`, `DateTimeOffset CreatedAt`, `DateTimeOffset? RevokedAt`;
    - remove `CodeHash` and `ApprovedAt`.
  - `Device`: add `DateTimeOffset? ApprovedAt`.
  - New `PendingSecurityAction` exactly as in `docs/SPEZIFIKATION.md` Kap. 6, plus `Guid? DeviceId`, `byte[]? ComparisonCodeHash`, `int FailedCodeAttempts`, `DateTimeOffset ExpiresAt` and `bool CreatedAccount` (true if the join created the account). Create the full `Kind` and `Status` enums as in the specification.
  - Index on `PendingSecurityAction (Status, ExpiresAt)`.
- Do: in `People.cs`, add `byte[]? RecoveryCodeHash` to `Account` with `[JsonIgnore]` and the summary "SHA-256 of the recovery code. Server only, never sent to clients."
- Check: build succeeds; `git diff -- src | grep -n "Migrations"` → no output.

### Step 2: Codes
- Do: `EnrollmentCodes` (pure, static, no I/O except `RandomNumberGenerator`):
  - `NewSetupCode()`, `NewRecoveryCode()` (128 bits each);
  - `NewInvitationCodes(string lookupId)` → QR and typed code;
  - `NewLookupId()`, `NewComparisonCode()` (`RandomNumberGenerator.GetInt32(0, 1_000_000)`, formatted `D6`);
  - `Normalise(string)`, `TryParseInvitationCode(string, out lookupId, out secret, out kind)`;
  - `Hash(string normalised)` (SHA-256), `FixedTimeEquals`.
- Do: `EnrollmentCodesTests.cs`:
  - lengths and entropy (bits);
  - normalisation (`I`/`L`/`O`, spaces, hyphens, lower case);
  - parsing with good, short, long and garbage input;
  - 10,000 comparison codes all have 6 digits and include leading zeros.
- Check: tests green.

### Step 3: Authentication and policies
- Do: in `DeviceAuthentication`:
  - add the claim `fh_device_approved` from `Device.ApprovedAt`;
  - replace `AddAuthorization()` by a configuration whose `DefaultPolicy` requires an authenticated user and `fh_device_approved = true`, and add a named policy `AnyDeviceState` (authenticated user only). Leave `FallbackPolicy` unset; the endpoint inventory test already enforces explicit authorization.
  - Do not change the middleware order.
- Do: `EndpointSecurityTests`:
  - a waiting device gets `403` on a sync endpoint, on the hub negotiate endpoint and on `/device/renew`, and `200` on `/info` and `/enrollment/status`;
  - inventory test: exactly `/api/v1/info` and `/api/v1/enrollment/status` carry the policy `AnyDeviceState`.
- Do: `RateLimitPartition.KeyFor` and its use in `SecurityExtensions`.
  - `RateLimitPartitionTests`:
    - two IPv6 addresses in the same /64 → same key; different /64 → different keys;
    - IPv4 → full address; IPv4-mapped IPv6 → the IPv4 key;
    - `null` → a fixed key.
- Do: `IssueDeviceCertificate(csrPem, deviceId, notAfter = null)`.
  - `FamilyCertificateAuthorityTests`: `notAfter` shortens the lifetime; a `notAfter` beyond 7 days is capped at 7 days; a `notAfter` in the past throws.
- Check: all existing server tests green.

### Step 4: Setup
- Do: `SetupCodeCommand` and the command mode in `Program.cs`:
  - `if (args is ["setup-code"])` after building the app and before mapping endpoints;
  - run the command, then `return` its exit code; no web server starts.
  - Add the startup hint described above.
- Do: `EnrollmentService.BeginSetupAsync` / `CompleteSetupAsync`, and in `EnrollmentEndpoints` the routes `/setup/begin` and `/setup/complete`, as described.
- Do: `SyncService.AppendServerChangeAsync` (see "Server-side changes").
- Check: `SetupTests.cs`:
  - happy path: account is parent + admin, the person has a `Seq` and a change log entry, the device is approved, and the certificate works on `/info`;
  - wrong code, expired code, no code generated yet → `400`, uniform;
  - a second `setup-code` call invalidates the first code;
  - after setup, all `/setup/*` routes → `404`, and the command exits with `1`;
  - the recovery code is returned once and only its hash is stored;
  - an enrollment ID that is reused, expired or belongs to another enrollment kind → `400`;
  - every input-limit violation → `400`;
  - the setup code never appears in captured log output (use a test logger provider).

### Step 5: Invitations
- Do: `InvitationEndpoints` and `PermissionRules.CanCreateInvitation(Actor actor, CreateInvitationRequest-like parameters)` as described.
- Check: `InvitationTests.cs` and `PermissionRulesTests.cs`:
  - all permission combinations (admin parent, parent without admin, child, admin-only account);
  - `GET /invitations/people`:
    - admin and admin-only account → `200`; the JSON of each entry has **exactly** the properties `id`, `displayName`, `createdAt`, `role`, `status` (compare the property names, not just their presence);
    - persons that are not family members and deleted persons are missing;
    - every `Status` value occurs in one test case;
    - parent without admin and child → `403`;
  - invariants (`None` without admin, `Child` with admin, `Parent` with `PasskeyRequired = false`, both `PersonId` and `NewPersonName`, a person who already has an account);
  - `TargetAccountId` pointing to a parent, to a child with a passkey, or to an inactive account;
  - step-up missing → `428`;
  - the list never contains hashes or codes;
  - revoke by another parent → `403`.

### Step 6: Join
- Do: `EnrollmentService.BeginJoinAsync` / `CompleteJoinAsync` and the routes `/join/begin`, `/join/complete`, `/enrollment/status`.
- Check: `JoinTests.cs`, using the `SoftwareAuthenticator` from work package `2cf5ed3c`:
  - QR code and typed code both work;
  - the child without a passkey has no creation options, and its complete without an attestation succeeds;
  - a child with a passkey that sends no attestation → `400`;
  - after complete the device is waiting, the invitation is used up, and a second redeem → `400`;
  - the certificate of the waiting device ends at the action's `ExpiresAt`;
  - a body larger than 64 KB to any public route → `413`;
  - 5 wrong secrets lock the invitation, including the 5th try with the right secret afterwards;
  - an unknown lookup ID and a wrong secret answer identically;
  - with no open invitation, all `/join/*` routes → `404`;
  - revoked and expired invitations → `400`;
  - the display name in the account comes from the invitation;
  - the WebAuthn options contain the person's display name and never the family name.

### Step 7: Approval, rejection, expiry, notification
- Do: `SecurityActionEndpoints`, `PermissionRules.CanApproveNewDevice`, `EnrollmentCleanup`, and the hub groups and message.
- Check: `ApprovalTests.cs`:
  - an admin approves with the right code → the device works on sync, and `Person.AccountId` is set with a change log entry;
  - after approval, `/device/renew` issues a 7-day certificate;
  - a parent approves a child → ok; a parent approves a parent or an admin → `403`; a child approves → `403`;
  - wrong code twice, then right → ok; three wrong → rejected, device and new account deleted, and the waiting device then gets `401` on `/enrollment/status`;
  - reject without step-up → ok; reject of a child device bound to an existing account keeps the account;
  - expiry after 48 hours (`FakeTimeProvider`) behaves like reject, with status `Cancelled`;
  - approve without step-up → `428`; a step-up for another action ID → `403`;
  - the list shows only what the caller may decide;
  - a connected admin receives `SecurityActionsChanged`, and a connected child does not.
- Check: all test projects green.

## Checks (before the PR, all must pass)
- [ ] `scripts/security-gate.sh` is green.
- [ ] `DeviceEndpoints.PublicRoutes` contains exactly `/.well-known/assetlinks.json`, the four new enrollment paths and `/health`; the endpoint inventory test is green.
- [ ] `deploy/Caddyfile` and `.devcontainer/Caddyfile.dev` list the same public paths as `PublicRoutes` (without `/health`) and limit the body to 64 KB: `grep -n "@public\|max_size" deploy/Caddyfile .devcontainer/Caddyfile.dev`.
- [ ] `grep -rn "SetupCode\|setupCode" src/FamilyHome.Server | grep -i "log"` shows no place where the code is logged.
- [ ] `git diff --name-only origin/main...HEAD` lists only allowed files.
- [ ] `git diff origin/main...HEAD -- src | grep -n "Migrations"` → no output.
- [ ] Every commit is signed: `for c in $(git rev-list origin/main..HEAD); do git cat-file -p "$c" | grep -q 'BEGIN SSH SIGNATURE' || echo "UNSIGNED $c"; done` → no output. After pushing, the PR shows every commit as "Verified".

## Acceptance criteria ("done")
- [ ] All checks passed.
- [ ] All required checks on the PR are green.
- [ ] The PR is marked security-relevant and mentions:
  - the new public routes and the Caddyfile change, which self-hosters get with the next release;
  - the new default authorization policy and the short-lived certificate of a waiting device;
  - the IPv6 /64 rate limit partition and the 64 KB limit on public routes;
  - that development databases must be recreated.
- [ ] `/security-review` was run; the result is in the PR.

## Stop conditions
If any of the following happens, **stop immediately**: set `status: blocked`, write what you found into the log and ask the owner. Do not improvise, weaken or suppress anything:
- A commit cannot be signed. Never disable signing (`--no-gpg-sign`, `-c commit.gpgsign=false`).
- A check cannot really run in your environment. Report it as "not run" with the reason; never report it as green.
- A change outside the allowed files would be needed.
- `Fido2` 4.3.3 cannot start a registration without an existing account, or cannot verify it without storing it.
- The default authorization policy cannot be set so that the SignalR hub and all existing endpoints require an approved device.
- The sequence counter cannot be locked inside the caller's transaction.
- A command gives a different result than expected.
- The Security Gate or a CI check is red and the cause is not obviously a typo of your own.
- The task would deviate from the specification or the security concept in `docs/`.

## Completion by the worker
1. Fill in the log, set `status: in-review`.
2. Commit with `git commit -s`, push, open a PR against `main` that references this file. Mark the PR as security-relevant.
   Fill in the PR template (`.github/pull_request_template.md`) completely; a list of commits is not a description.
3. Do not merge it yourself.

## Acceptance by the owner
On the PR branch: set `status: done`, `git mv work/wp-674503b1-enrollment-server.md work/archive/`, then squash-merge.

## Log (filled in by the worker)
- Date/assignee:
- PR:
- Output of the checks (shortened):
- Result of `/security-review`:
- Deviations/observations:
