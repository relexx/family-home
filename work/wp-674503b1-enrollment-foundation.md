---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/674503b1-enrollment-foundation, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [20729c23, 04bffcf2]   # account model and TestServerFactory helpers; /device/renew (waiting devices must not renew)
requires: []
touches:
  - src/FamilyHome.Server/Data/FamilyHomeDbContext.cs
  - src/FamilyHome.Shared/Model/People.cs
  - src/FamilyHome.Server/Auth/DeviceAuthentication.cs
  - src/FamilyHome.Server/Api/DeviceEndpoints.cs
  - src/FamilyHome.Server/Security/SecurityExtensions.cs
  - src/FamilyHome.Server/Sync/SyncService.cs
  - tests/FamilyHome.Server.Tests/EndpointSecurityTests.cs
  - tests/FamilyHome.Server.Tests/TestServerFactory.cs
base: c4aac23
size: L
security_relevant: true  # authorization (default policy), rate limiting
---

# Enrollment foundation: data model, codes, approval policy, rate limit key

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Everything the enrollment flows (setup 14aab0cb, invitations and join 861ffbbc, approval fd8c42ce) build on, without
any new endpoint: the data model, code generation, the rule that only approved devices get access, an IPv6-aware
rate limit key, and server-side changes that get a `Seq`.

Specification: `docs/SPEZIFIKATION.md` Kap. 5.1 (setup, invitation, sign-in), 6 and 9; security concept
`docs/SICHERHEIT.md` Kap. 2.1 and 3.1; threat model row 20.

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.1 and Kap. 6 (`PendingSecurityAction`, `Invitation`, `Device`).
- `src/FamilyHome.Server/Auth/DeviceAuthentication.cs` (claims, `AddAuthorization`), `src/FamilyHome.Server/Api/DeviceEndpoints.cs` (`/info`).
- `src/FamilyHome.Server/Security/SecurityExtensions.cs`: both rate limiters and how they partition today.
- `src/FamilyHome.Server/Sync/SyncService.cs`: the planned push steps in the comments (sequence counter, change log).
- `CLAUDE.md`: changes always go through the change log, never past it.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Data model** (`FamilyHomeDbContext.cs`):
  - `ServerState` (singleton, `Id = 1`): `byte[]? SetupCodeHash`, `DateTimeOffset? SetupCodeExpiresAt`, `DateTimeOffset? SetupCompletedAt`.
  - `Enrollment`: `Guid Id` (v7), `EnrollmentKind Kind` (`Setup = 0`, `Invitation = 1`), `Guid? InvitationId`,
    `byte[] WebAuthnUserHandle`, `Guid? WebAuthnChallengeId`, `byte[] KeyAttestationChallenge`, `string? FamilyName`,
    `string DisplayName`, `DateTimeOffset CreatedAt`, `ExpiresAt`, `UsedAt?`.
  - `Invitation`: add `string LookupId` (index), `byte[] QrSecretHash`, `byte[] TypedSecretHash`, `string DisplayName`,
    `bool PasskeyRequired`, `Guid? TargetAccountId`, `int FailedAttempts`, `DateTimeOffset CreatedAt`,
    `DateTimeOffset? RevokedAt`; remove `CodeHash` and `ApprovedAt`.
  - `Device`: add `DateTimeOffset? ApprovedAt`.
  - `PendingSecurityAction` exactly as in Kap. 6 (full `Kind` and `Status` enums), plus `Guid? DeviceId`,
    `byte[]? ComparisonCodeHash`, `int FailedCodeAttempts`, `DateTimeOffset ExpiresAt`, `bool CreatedAccount`; index on
    `(Status, ExpiresAt)`.
  - `Account.RecoveryCodeHash` (`byte[]?`, `[JsonIgnore]`, summary "SHA-256 of the recovery code. Server only, never sent
    to clients.") in `People.cs`.
- **Codes** (`src/FamilyHome.Server/Enrollment/EnrollmentCodes.cs`, pure and static, no I/O except `RandomNumberGenerator`):
  - setup code and recovery code: 128 bits each, Crockford base32, shown in groups of 4;
  - invitation: a `LookupId` of 4 Crockford base32 characters and two independent secrets: a QR code
    `<LookupId>-<26 characters>` (128-bit secret) and a typed code `<LookupId>-<8 characters>` (40-bit secret, shown as
    `XXXX-XXXX-XXXX`);
  - comparison code: `RandomNumberGenerator.GetInt32(0, 1_000_000)` formatted `D6`;
  - normalisation of input: upper case, drop spaces and hyphens, `I`/`L` → `1`, `O` → `0`;
  - parsing an invitation code into lookup ID, secret and kind; the length of the secret part decides the kind;
  - `Hash(string normalised)` (SHA-256) and a constant-time comparison.
- **Approval claim and policies:**
  - Authentication adds the claim `fh_device_approved` (`true`/`false`) from `Device.ApprovedAt`.
  - `AddAuthorization()` is replaced by a configuration whose `DefaultPolicy` requires an authenticated user **and**
    `fh_device_approved = true`, plus a named policy `AnyDeviceState` (authenticated user only). `FallbackPolicy` stays
    unset; the endpoint inventory test already enforces explicit authorization. The middleware order does not change.
  - `/api/v1/info` uses `AnyDeviceState`. `/api/v1/enrollment/status` follows in 861ffbbc. Everything else, including
    the SignalR hub and `/device/renew`, is closed to waiting devices.
  - **Inventory of the exception:** a test asserts which routes carry `AnyDeviceState` (in this package exactly
    `/api/v1/info`), the same way the existing test does for `PublicRoutes`. Any further use is a security change that
    needs the owner's decision.
- **Rate limit key:** a small static helper `RateLimitPartitionKey.For(IPAddress?)` in
  `src/FamilyHome.Server/Security/RateLimitPartitionKey.cs` (not named `RateLimitPartition`, which already exists in
  `System.Threading.RateLimiting` and is used in `SecurityExtensions`). IPv6 → the /64 prefix; IPv4 → the full address;
  IPv4-mapped IPv6 → the IPv4 key; `null` → a fixed key. Both limiters (global and `auth`) use it.
- **Server-side changes:** `SyncService.AppendServerChangeAsync(EntityBase entity, Guid? accountId, CancellationToken ct)`
  runs inside the caller's transaction, locks the sequence counter (`SELECT … FOR UPDATE` on PostgreSQL; plain read and
  update on SQLite), assigns the next `Seq` to the entity and writes the `ChangeLogEntry`. The allocation is a private
  method that `PushAsync` will use later; do not implement push.
- **Database:** `EnsureCreated`, no migrations; development databases must be recreated.

## Out of scope
- Any enrollment endpoint (setup, invitations, join, approval); stage 0 and key attestation verification; app screens;
  recovery; the security policy; notifications; shared devices.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`DeviceEndpoints.cs`: only the policy of `/info`; `SyncService.cs`: only
  `AppendServerChangeAsync` and the shared allocation; `SecurityExtensions.cs`: only the partition key)
- `src/FamilyHome.Server/Enrollment/EnrollmentCodes.cs` (new)
- `src/FamilyHome.Server/Security/RateLimitPartitionKey.cs` (new)
- `tests/FamilyHome.Server.Tests/EnrollmentCodesTests.cs` (new), `RateLimitPartitionKeyTests.cs` (new),
  `ServerChangeTests.cs` (new), `DeviceApprovalPolicyTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (20729c23 and 04bffcf2 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'public string CodeHash' src/FamilyHome.Server/Data/FamilyHomeDbContext.cs` → `1`;
      `grep -c 'AddAuthorization()' src/FamilyHome.Server/Auth/DeviceAuthentication.cs src/FamilyHome.Server/Program.cs src/FamilyHome.Server/Security/SecurityExtensions.cs`
      → `1` in total.
- [ ] Code outside the allowed files does not use the removed `Invitation` fields:
      `grep -rnE 'CodeHash|ApprovedAt' src --include=*.cs | grep -v FamilyHomeDbContext.cs` → no output.

## Steps

### Step 1: Data model
- Do: as decided.
- Check: `dotnet build FamilyHome.slnx -warnaserror` succeeds; `git diff -- src | grep -n Migrations` → no output.

### Step 2: Codes
- Do: `EnrollmentCodes` and its tests.
- Check: tests green.

### Step 3: Approval claim and policies
- Do: as decided; `/info` gets `AnyDeviceState`; `TestServerFactory` can create waiting (not approved) devices, existing
  helpers create approved devices so that existing tests keep passing.
- Check: all existing server tests green.

### Step 4: Rate limit key
- Do: `RateLimitPartitionKey` as decided.
- Check: tests green.

### Step 5: Server-side changes
- Do: `AppendServerChangeAsync`.
- Check: tests green.

## Tests
- `EnrollmentCodesTests.cs`: positive: lengths and entropy in bits of every code; normalisation (`I`/`L`/`O`, spaces,
  hyphens, lower case); parsing good QR and typed codes; 10,000 comparison codes all have 6 digits and include leading
  zeros. negative: short, long and garbage input does not parse; a typed secret never matches the QR hash.
- `DeviceApprovalPolicyTests.cs`: negative: a waiting device gets `403` on a sync endpoint, on the hub negotiate
  endpoint and on `/device/renew`. positive: it gets `200` on `/info`; an approved device keeps working everywhere;
  inventory: exactly `/api/v1/info` carries `AnyDeviceState`.
- `RateLimitPartitionKeyTests.cs`: two IPv6 addresses in the same /64 → same key; different /64 → different keys; IPv4
  → full address; IPv4-mapped IPv6 → the IPv4 key; `null` → the fixed key.
- `ServerChangeTests.cs`: positive: two server changes get consecutive `Seq` values and change log entries, and pull
  returns them; negative: if the caller's transaction is rolled back, neither the `Seq` nor the change log entry remains.

## Documentation to update
- none: the specification describes the model; the enrollment packages add the routes.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `git diff origin/main...HEAD -- src | grep -n "Migrations"` → no output.
- [ ] `DeviceEndpoints.PublicRoutes` unchanged; endpoint inventory test green.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and mentions the new default authorization policy, the IPv6 /64 rate limit
      key and that development databases must be recreated.

### Owner verification
None.

## Stop conditions (in addition to `work/README.md`)
- The default policy cannot be set so that the SignalR hub and all existing endpoints require an approved device.
- The sequence counter cannot be locked inside the caller's transaction.

## Log (filled in by the worker)
- Status history:
- Assignee and model:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
