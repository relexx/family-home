---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/14aab0cb-enrollment-setup, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [674503b1, 2cf5ed3c, c3d5d6cb, d9c32f8d]   # foundation; PasskeyService; AuditTrail; Caddyfile.dev
requires: []
touches:
  - src/FamilyHome.Server/Program.cs
  - src/FamilyHome.Server/Api/DeviceEndpoints.cs
  - src/FamilyHome.Server/Auth/PasskeyService.cs
  - deploy/Caddyfile
  - .devcontainer/Caddyfile.dev
  - tests/FamilyHome.Server.Tests/TestServerFactory.cs
base: c4aac23
size: L
security_relevant: true  # public endpoints, authentication, certificates, deployment
---

# Enrollment: first setup with a one-time setup code

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
A new FamilyHome server can be set up: the owner gets a one-time setup code from the console and uses it in the app to
create the first account (parent and admin) with a passkey and an approved device. Server only; the app screens come later.

Specification: `docs/SPEZIFIKATION.md` Kap. 5.1 ("Ersteinrichtung"), 6, 9; `docs/SICHERHEIT.md` Kap. 2.1, 3.1.

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.1, section "Ersteinrichtung".
- `src/FamilyHome.Server/Api/DeviceEndpoints.cs`: `PublicRoutes`, the `open` group and the `/setup` stub.
- `src/FamilyHome.Server/Program.cs`: the command modes (`--healthcheck`, `migrate`, `verify-audit`).
- From the foundation (674503b1): `ServerState`, `Enrollment`, `EnrollmentCodes`, `SyncService.AppendServerChangeAsync`.
- `src/FamilyHome.Server/Auth/PasskeyService.cs` (2cf5ed3c) and `tests/FamilyHome.Server.Tests/SoftwareAuthenticator.cs`.
- `deploy/Caddyfile` and `.devcontainer/Caddyfile.dev`: the `@public` matcher.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Two rounds:** WebAuthn registration needs a server challenge first, so setup has `begin` and `complete`; the two
  routes replace the `/setup` stub:

  | Route | Request → Response |
  |---|---|
  | `POST /api/v1/setup/begin` | `SetupBeginRequest(SetupCode, FamilyName, DisplayName)` → `EnrollmentBeginResponse` |
  | `POST /api/v1/setup/complete` | `SetupCompleteRequest(EnrollmentId, AttestationResponseJson, CsrPem, KeyAttestationChainPem, DeviceName)` → `SetupCompleteResponse(CertificateChainPem, RecoveryCode)` |

  `EnrollmentBeginResponse(EnrollmentId, FamilyName, DisplayName, Role, IsAdmin, CreationOptionsJson?, KeyAttestationChallenge)`
  is shared with the join flow; `CreationOptionsJson` is `null` only for a child without a passkey (join).
  `KeyAttestationChallenge` is 32 random bytes, base64url, stored with the enrollment. The key attestation chain is
  accepted and checked for size only; it is **not verified** here (`Device.AttestationLevel = "Unverified"`); verification
  follows with stage 0. All records go into `src/FamilyHome.Shared/Api/EnrollmentContracts.cs`; `SetupRequest` is
  removed from `DeviceEndpoints.cs`.
- **Enrollment ID:** a handle for one enrollment, valid for 5 minutes, usable once; it grants nothing without the
  WebAuthn response.
- **Setup code:**
  - console command `dotnet FamilyHome.Server.dll setup-code` (`SetupCodeCommand` in `src/FamilyHome.Server/Enrollment/`,
    command mode `args is ["setup-code"]` after building the app and before mapping endpoints; no web server starts):
    creates a new code, stores its SHA-256 hash with an expiry of 24 hours, prints the code to stdout only. Each call
    replaces the previous code. If setup is already done, it prints a message and exits with code 1.
  - While setup is open, the server logs once at start:
    `Setup pending. Get the setup code with: docker compose exec server dotnet FamilyHome.Server.dll setup-code`
  - The code never appears in a log. It is checked in constant time on the hashes.
  - After setup, all `/setup/*` routes answer `404`.
- **Setup result**, one transaction: `FamilySettings.Name`; a `Person` (family member) recorded via
  `AppendServerChangeAsync`; an `Account` (`Parent`, `IsAdmin = true`, `PasskeyRequired = true`) linked to the person,
  with the enrollment's `WebAuthnUserHandle`; the `Passkey`; an **approved** `Device` with a normal 7-day certificate;
  the recovery code hash; `ServerState.SetupCompletedAt`; audit `setup.completed`. The recovery code is returned exactly
  once and stored only as a SHA-256 hash.
- **Passkey service additions** (an account does not exist yet during registration):
  - `BeginRegistration(byte[] userHandle, string displayName)`: user name and display name are the person's display name,
    never the family name; `excludeCredentials` empty; the challenge has no `AccountId`.
  - `VerifyRegistration(Guid challengeId, string responseJson)`: returns the verified credential **without** storing it.
  - The existing `CompleteRegistration` is refactored to use `VerifyRegistration`; its behaviour and tests stay.
- **Public routes:** `PublicRoutes` lists `/api/v1/setup/begin` and `/api/v1/setup/complete` instead of `/api/v1/setup`.
  Both Caddyfiles list the same paths in `@public` instead of `/api/v1/setup`.
- **Request size:** the public group accepts at most **64 KB** request bodies (endpoint metadata such as
  `RequestSizeLimitAttribute(65536)`), otherwise `413`; both Caddyfiles get `request_body { max_size 64KB }` in the
  `@public` block. The 10 MB global limit stays for authenticated routes.
- **Input limits**, otherwise `400`: `FamilyName` 1–100 characters; `DisplayName` and `DeviceName` 1–64; `CsrPem` at most
  4096 characters, loaded with signature validation, EC P-256; key attestation chain at most 10 PEM certificates and
  64 KB in total; WebAuthn response at most 16 KB; codes at most 64 characters. Wrong, expired or missing setup codes
  all answer the same `400`. Public routes keep the `auth` rate limit.
- **Audit** only through `AuditTrail`; never codes or secrets in details.

## Out of scope
- Invitations and join (861ffbbc), approval (fd8c42ce), stage 0, key attestation verification, app screens, recovery.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`Program.cs`: command mode, start-up hint, registrations, mapping, never the
  middleware order; `DeviceEndpoints.cs`: `PublicRoutes`, the setup stub and `SetupRequest`; `PasskeyService.cs`: only
  the two additions and the refactoring; Caddyfiles: only `@public` and `request_body`)
- `src/FamilyHome.Shared/Api/EnrollmentContracts.cs` (new)
- `src/FamilyHome.Server/Api/EnrollmentEndpoints.cs` (new), `src/FamilyHome.Server/Enrollment/EnrollmentService.cs` (new),
  `src/FamilyHome.Server/Enrollment/SetupCodeCommand.cs` (new)
- `tests/FamilyHome.Server.Tests/SetupTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (674503b1, 2cf5ed3c, c3d5d6cb, d9c32f8d archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'ApiVersions.Prefix + "/setup"' src/FamilyHome.Server/Api/DeviceEndpoints.cs` → `1`;
      `grep -c '@public path' deploy/Caddyfile .devcontainer/Caddyfile.dev` → `1` per file;
      `grep -c 'class EnrollmentCodes' src/FamilyHome.Server/Enrollment/EnrollmentCodes.cs` → `1`.

## Steps

### Step 1: Contracts and passkey additions
- Do: `EnrollmentContracts.cs` (setup records and `EnrollmentBeginResponse`); the `PasskeyService` additions.
- Check: build succeeds; the existing passkey tests stay green.

### Step 2: Setup code command
- Do: `SetupCodeCommand`, the command mode and the start-up hint.
- Check: `dotnet run --project src/FamilyHome.Server -- setup-code` against the DevContainer database prints a code in
  groups of 4 and exits 0; a second call prints a different code.

### Step 3: Setup flow and routes
- Do: `EnrollmentService` (setup part), `EnrollmentEndpoints` (setup routes), `PublicRoutes`, request size limit.
- Check: endpoint inventory test green with the new public routes.

### Step 4: Caddyfiles
- Do: as decided.
- Check: `grep -n '@public\|max_size' deploy/Caddyfile .devcontainer/Caddyfile.dev` shows the same paths as
  `PublicRoutes` (without `/health`) and `64KB` in both files.

### Step 5: Tests
- Do: `SetupTests.cs` as below (use `SoftwareAuthenticator` and a test logger provider).
- Check: all test projects green.

## Tests
`tests/FamilyHome.Server.Tests/SetupTests.cs`:
- positive: happy path: the account is parent + admin, the person has a `Seq` and a change log entry, the device is
  approved, the certificate works on `/info`, audit `setup.completed`; the recovery code is returned once and only its
  hash is stored; the WebAuthn options contain the display name and never the family name.
- negative: wrong code, expired code, no code generated yet → the same `400`; a second `setup-code` call invalidates the
  first code; after setup, all `/setup/*` routes → `404` and the command exits with `1`; an enrollment ID that is reused,
  expired or of another kind → `400`; every input-limit violation → `400`; a body larger than 64 KB → `413`; the setup
  code never appears in captured log output.

## Documentation to update
- `deploy/docker-compose.yml`: none. README: none yet (the setup guide comes with the app screens).
- `docs/SICHERHEIT.md`: none; Kap. 3.1 already lists setup as a public route.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `DeviceEndpoints.PublicRoutes` contains exactly `/.well-known/assetlinks.json`, the two setup paths,
      `/api/v1/join` (unchanged until 861ffbbc) and `/health`.
- [ ] `grep -rn 'SetupCode\|setupCode' src/FamilyHome.Server | grep -i 'log'` shows no place where the code is logged.
- [ ] `git diff origin/main...HEAD -- src | grep -n "Migrations"` → no output.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] `/security-review` was run; the result is in the PR.
- [ ] The PR is marked security-relevant and mentions the new public routes, the Caddyfile change (self-hosters get it
      with the next release) and the 64 KB limit.

### Owner verification
- After deploying to a test server: `docker compose exec server dotnet FamilyHome.Server.dll setup-code` prints a code,
  and the server log contains the setup hint but never the code.

## Stop conditions (in addition to `work/README.md`)
- `Fido2` 4.3.3 cannot start a registration without an existing account, or cannot verify it without storing it.
- A public route would need anything other than the `auth` rate limit and the 64 KB limit.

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
