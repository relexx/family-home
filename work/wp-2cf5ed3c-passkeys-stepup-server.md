---
status: open             # open | in-progress | blocked | in-review | done (only the owner sets done)
branch:                  # wp/2cf5ed3c-passkeys-stepup-server, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [20729c23, 0953631b]   # roles and admin privilege (Actor, claims, TestServerFactory helpers); AuditTrail
security_relevant: true  # authentication, cryptography, new dependency, deployment configuration
---

# Passkeys and step-up (server)

## Language
Everything written into the repo is English: code, string literals, comments, documentation, commit messages, PR texts
and the log below. This also applies where surrounding files are still German. This package adds no UI texts.

## Goal
The server can register passkeys and verify assertions (WebAuthn) through one service. Every critical endpoint can be protected with one line, `.RequireStepUp("<action>")`: the request only runs if it carries a fresh passkey assertion bound to exactly this device, account, action, resource and request body. Setup, join and recovery (later packages) build on this service. Specification: `docs/SPEZIFIKATION.md` Kap. 5.1, 6, 9; security concept: `docs/SICHERHEIT.md` Kap. 2.2.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Audit entries:** write every audit entry through `AuditTrail.AppendAsync` (work package 0953631b), never with `db.AuditLog.Add`; a test enforces this. Action names follow `[a-z0-9.-]{1,64}`, details stay at most 1024 characters and never contain content or secrets.
- **Library:** `Fido2` (fido2-net-lib) **4.3.3**, MIT. Not the 5.0 previews. No other new runtime package.
- **Step-up without tokens or sessions:**
  1. The client calls `POST /api/v1/stepup/begin` with `{ action, resourceId?, bodyHash }`.
     - `bodyHash` is the base64url SHA-256 of the exact bytes of the body the client will send. For an empty body it is the hash of zero bytes.
     - The server stores a challenge bound to device, account, action, resource and body hash and returns the WebAuthn assertion options.
  2. The client sends the critical request with header `X-FamilyHome-StepUp`. The value is base64url of a JSON object `{ "challengeId": "<guid>", "assertion": <AuthenticatorAssertionRawResponse> }` and is at most 8 KB.
  3. The endpoint filter checks everything, marks the challenge as used, and only then runs the handler.
  - There is **no** `/stepup/finish` and no token. A challenge is valid for 2 minutes and can be used once.
- **Responses of the filter:**
  - Header missing → `428 Precondition Required` with a problem details body: `type` = `"step-up-required"`, extension `action` = the required action.
  - Header present but invalid in any way → `403` with `type` = `"step-up-invalid"`, plus an audit entry with the reason (no assertion content in the audit log).
  - Never `401`: the device itself is authenticated.
- **WebAuthn parameters (fixed):**
  - User verification `required` for registration and assertion.
  - Attestation conveyance `none`.
  - Resident key `required` (discoverable credentials, needed later for the new-device login).
  - Algorithms ES256 (-7) and RS256 (-257).
  - Relying party ID = new required option `Security:RelyingPartyId` (the server's host name). The server refuses to start without it outside `Development` and `Testing`.
  - Allowed origins: only `android:apk-key-hash:<base64url of the SHA-256 bytes>`, one per entry in `Security:AppSigningCertFingerprints` (stored there as colon-separated hex).
  - Desktop builds cannot do step-up. That is intended.
- **Signature counter:**
  - If a counter goes backwards (new value ≤ stored value while the stored value is > 0) → reject with `403` and write the audit entry `passkey.counter-regression` (suspected cloned key).
  - Counter 0 is accepted, because synced passkeys always report 0.
  - Notifying the admins about this comes with the notification work; here, write only the audit entry.
- **A passkey is not usable for step-up** if `RevokedAt` is set or `NotForStepUpBefore` is in the future (recovery stage 1 sets it later).
- **User handle:** each account has `WebAuthnUserHandle`, 32 random bytes, unique, generated when the account is created.
  - It is used as WebAuthn `user.id` instead of the account ID, because the GUID v7 contains the creation time.
  - Regenerating it on reset belongs to the recovery package. Here, only add `PasskeyService.RotateUserHandle(accountId)` and test it.
  - `user.name` and `user.displayName` are the account's display name only, never a family name.
- **Limits:**
  - `stepup/begin` uses the existing `auth` rate limit policy.
  - At most 5 unused, unexpired challenges per device; beyond that `429`.
  - Expired challenges are deleted hourly by a hosted service, using `TimeProvider`.
- **Body hash:** the filter buffers the request body (`EnableBuffering`), computes SHA-256 over the raw bytes, compares in constant time (`CryptographicOperations.FixedTimeEquals`) and rewinds the stream for the handler.
- **Resource ID:** by default the route value `id`; endpoints may pass another selector. No resource on both sides is valid; a mismatch is `403`.
- **Database:** `EnsureCreated`, no migrations, no production data. Do not add migrations.
- **Registration endpoints are out of scope.** Only the service methods `BeginRegistration` and `CompleteRegistration` exist and are tested; setup, join and recovery add endpoints later.

## Out of scope
- Android client (work package 3b), setup, join, new-device login (stage 0), `POST /passkeys` (stage 1), recovery, policy "device-bound passkeys only", notifications, app lock, any UI.

## Allowed files
Only these files may be changed or created in the PR (plus this work package file itself):
- `Directory.Packages.props` (add `Fido2` 4.3.3; and only if the tests need it explicitly, `System.Formats.Cbor` in exactly the version `Fido2` already pulls in)
- `src/FamilyHome.Server/FamilyHome.Server.csproj`, `src/FamilyHome.Server/packages.lock.json`
- `tests/FamilyHome.Server.Tests/FamilyHome.Server.Tests.csproj`, `tests/FamilyHome.Server.Tests/packages.lock.json`
- `src/FamilyHome.Shared/Model/People.cs` (`Account.WebAuthnUserHandle`)
- `src/FamilyHome.Shared/Api/StepUpContracts.cs` (new: request/response DTOs, header name, header encoding, body hash; shared with the client)
- `tests/FamilyHome.Shared.Tests/StepUpContractsTests.cs` (new)
- `src/FamilyHome.Server/Data/FamilyHomeDbContext.cs`
- `src/FamilyHome.Server/Security/CertificateAuthorityProvider.cs` (only `SecurityOptions.RelyingPartyId`)
- `src/FamilyHome.Server/Security/SecurityExtensions.cs` (only the start-up check for `RelyingPartyId`)
- `src/FamilyHome.Server/Auth/PasskeyService.cs` (new)
- `src/FamilyHome.Server/Auth/StepUp.cs` (new: endpoint, filter, `RequireStepUp` extension)
- `src/FamilyHome.Server/Auth/WebAuthnChallengeCleanup.cs` (new hosted service)
- `src/FamilyHome.Server/Program.cs` (registrations and `MapStepUpEndpoints()` only; do not change the middleware order)
- `src/FamilyHome.Server/appsettings.json`, `src/FamilyHome.Server/appsettings.Development.json` (`RelyingPartyId`)
- `deploy/docker-compose.yml` (only `Security__RelyingPartyId: "${FAMILYHOME_DOMAIN:?FAMILYHOME_DOMAIN fehlt}"` in the server service)
- `tests/FamilyHome.Server.Tests/TestServerFactory.cs`
- `tests/FamilyHome.Server.Tests/SoftwareAuthenticator.cs` (new, test helper)
- `tests/FamilyHome.Server.Tests/PasskeyServiceTests.cs` (new)
- `tests/FamilyHome.Server.Tests/StepUpTests.cs` (new)

If anything else has to change → **stop** (see below).

## Preconditions
- [ ] All packages listed in `depends_on` are in `work/archive/`.
- [ ] Work happens in the DevContainer, `main` is up to date (`git switch main && git pull --ff-only`).
- [ ] `scripts/security-gate.sh --quick` is green on `main` before you start.

## Claiming
1. `git fetch origin --prune`
2. Check whether the branch already exists: `git branch -a --list "*wp/2cf5ed3c*"`, and also `gh pr list --state all --head wp/2cf5ed3c-passkeys-stepup-server`.
   (Do not search for the work ID in PR texts: the PR that created the package mentions it too.)
   If either finds something, or `status` is not `open` → **do not start**, tell the owner.
3. `git switch -c wp/2cf5ed3c-passkeys-stepup-server`
4. In the front matter, set `status: in-progress` and fill in `branch` and `assignee`.
5. `git commit -s -am "WP 2cf5ed3c: claimed"` and `git push -u origin HEAD`. Only the pushed branch counts as a claim.

## Steps
Code blocks are written exactly as they go into the file, including leading spaces; copy the raw text unchanged.

### Step 1: Dependency
- Do: add `<PackageVersion Include="Fido2" Version="4.3.3" />` to the `Server` item group in `Directory.Packages.props` and `<PackageReference Include="Fido2" />` to the server project. Run `dotnet restore src/FamilyHome.Server` and `dotnet restore tests/FamilyHome.Server.Tests` so that the lock files are updated.
- Check: `grep -n '"Fido2"' src/FamilyHome.Server/packages.lock.json` → version `4.3.3`. Check the licenses of all newly added transitive packages in the lock file diff: no GPL/AGPL. If one is → **stop**.

### Step 2: Data model
- Do: in `src/FamilyHome.Shared/Model/People.cs`, add to `Account`:

```csharp
    /// <summary>WebAuthn user.id: 32 random bytes, not the account ID (a GUID v7 contains the creation time). Regenerated on reset. Server only.</summary>
    public byte[] WebAuthnUserHandle { get; set; } = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
```

- Do: in `src/FamilyHome.Server/Data/FamilyHomeDbContext.cs`:
  - Extend `Passkey` with `Guid AaGuid`, `bool BackupEligible`, `bool BackupState`, `string? Transports` (comma-separated), `string Name` (default `""`, max 64 characters), `DateTimeOffset? LastUsedAt`, `DateTimeOffset? NotForStepUpBefore`, `DateTimeOffset? RevokedAt`.
  - Add `public enum WebAuthnPurpose { Registration = 0, StepUp = 1, DeviceLogin = 2 }` and the entity:

```csharp
/// <summary>A WebAuthn challenge (docs/SPEZIFIKATION.md Kap. 6). Valid for 2 minutes, usable once.</summary>
public class WebAuthnChallenge
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public WebAuthnPurpose Purpose { get; set; }
    public byte[] Challenge { get; set; } = [];
    public Guid? AccountId { get; set; }
    public Guid? DeviceId { get; set; }
    public string? Action { get; set; }
    public string? ResourceId { get; set; }
    /// <summary>SHA-256 of the request body the step-up confirms.</summary>
    public byte[]? BodyHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
}
```

  - Add `public DbSet<WebAuthnChallenge> WebAuthnChallenges => Set<WebAuthnChallenge>();`, a unique index on `Account.WebAuthnUserHandle`, and indexes on `WebAuthnChallenge.ExpiresAt` and `WebAuthnChallenge.DeviceId`.
- Check: build succeeds.

### Step 3: Configuration
- Do: add `public string? RelyingPartyId { get; set; }` to `SecurityOptions` with an English summary. In `SecurityExtensions.ValidateSecrets` (or right next to it), fail start-up with a clear message if it is empty, except in `Development` and `Testing`. Set it to `"localhost"` in `appsettings.Development.json`, leave it `null` in `appsettings.json`, and add the line to `deploy/docker-compose.yml` as given under "Allowed files".
- Check: `dotnet run --project src/FamilyHome.Server --environment Production` without the option ends with that message (then stop the process).

### Step 4: PasskeyService
- Do: create `src/FamilyHome.Server/Auth/PasskeyService.cs`, a scoped service around `Fido2` 4.3.3, using only `TimeProvider` for time and no `HttpClient`. Methods:
  - `BeginRegistration(Account account)`: creates options with the parameters above. `excludeCredentials` holds all non-revoked passkeys of the account. Stores a `Registration` challenge.
  - `CompleteRegistration(Guid challengeId, AuthenticatorAttestationRawResponse response, string name)`: verifies the response, stores the `Passkey` including `AaGuid`, `BackupEligible`, `BackupState` and `Transports`, marks the challenge as used, and writes the audit entry `passkey.registered`.
  - `BeginStepUp(Guid accountId, Guid deviceId, string action, string? resourceId, byte[] bodyHash)`: enforces the 5-challenges limit and stores a `StepUp` challenge. `allowCredentials` holds all usable passkeys of the account.
  - `VerifyStepUp(...)`: returns a result with a reason code (`ok`, `unknown-challenge`, `expired`, `used`, `wrong-device`, `wrong-account`, `wrong-action`, `wrong-resource`, `wrong-body`, `unknown-credential`, `revoked`, `not-yet-usable`, `counter-regression`, `invalid-assertion`). On `ok` it updates `SignCount` and `LastUsedAt` and marks the challenge used.
  - `RotateUserHandle(Guid accountId)`.
  - User verification and user presence flags must both be set; the library check plus an explicit check of the flags.
- Check: build succeeds. `grep -rn "DateTime.*Now\|new HttpClient" src/FamilyHome.Server/Auth` → no output.

### Step 5: Step-up endpoint and filter
- Do: create `src/FamilyHome.Shared/Api/StepUpContracts.cs`, used by server and client (work package `225cf580` builds the client on it):
  - `StepUpBeginRequest(string Action, string? ResourceId, string BodyHash)` and `StepUpBeginResponse(Guid ChallengeId, string AssertionOptionsJson)`.
  - `StepUpHeader.Name = "X-FamilyHome-StepUp"`, `StepUpHeader.MaxLength = 8192`.
  - `StepUpHeader.Encode(Guid challengeId, string assertionJson)` and `StepUpHeader.TryDecode(string value, out Guid challengeId, out string assertionJson)`: base64url without padding of `{ "challengeId": …, "assertion": … }`.
  - `StepUpBodyHash.Compute(ReadOnlySpan<byte> body)` → base64url SHA-256.
  - No dependency on `Fido2` (the assertion stays a JSON string in `Shared`).
  - `tests/FamilyHome.Shared.Tests/StepUpContractsTests.cs`: round trip, invalid base64url, invalid JSON, too long, empty body hash = hash of zero bytes, fixed test vectors (also used by the server tests).
- Do: create `src/FamilyHome.Server/Auth/StepUp.cs` with:
  - `MapStepUpEndpoints()`: `POST /api/v1/stepup/begin` in a group with `RequireAuthorization()` and `RequireRateLimiting(SecurityExtensions.AuthRateLimitPolicy)`.
    - Request: `StepUpBeginRequest` from `Shared`.
    - Validation: `Action` matches `^[a-z][a-z0-9.-]{1,63}$`, `ResourceId` has at most 64 characters, `BodyHash` is exactly 32 bytes after base64url decoding; otherwise `400`.
    - Response: `StepUpBeginResponse` (challenge ID and the assertion options as JSON).
  - The extension `RouteHandlerBuilder RequireStepUp(this RouteHandlerBuilder builder, string action, Func<HttpContext, string?>? resourceId = null)`, which adds an endpoint filter with the behaviour from "Background and decisions".
    - The header is limited to 8 KB.
    - The body hash is computed as described there.
    - Every rejection writes the audit entry `stepup.failed` with the reason code; success writes `stepup.succeeded` with the action.
- Do: register `PasskeyService`, the Fido2 configuration (RP ID, server name `"FamilyHome"`, origins as above) and the cleanup service in `Program.cs`, and call `app.MapStepUpEndpoints()` next to `MapDeviceEndpoints()`. Do not touch the middleware order.
- Check: the endpoint inventory test stays green; `DeviceEndpoints.PublicRoutes` is unchanged.

### Step 6: Cleanup
- Do: `WebAuthnChallengeCleanup` (`BackgroundService`) deletes challenges with `ExpiresAt` older than one hour, once per hour, using `TimeProvider`.
- Check: covered by a test in step 7.

### Step 7: Tests
- Do: `tests/FamilyHome.Server.Tests/SoftwareAuthenticator.cs` is a test helper that:
  - creates an ES256 key;
  - builds a registration response with attestation `none` (authenticator data with the attested credential data, COSE key, `clientDataJSON` of type `webauthn.create`);
  - builds assertions (authenticator data with the RP ID hash, UP and UV flags and a counter; `clientDataJSON` of type `webauthn.get`; signature over authenticator data ‖ SHA-256(clientDataJSON)).
  - Origin, RP ID, flags and counter must be settable, so that the negative tests can produce exactly one fault each.
- Do: `TestServerFactory` sets `Security:RelyingPartyId` and one test fingerprint, uses a `FakeTimeProvider` (package already present), and maps one test-only endpoint `POST /api/v1/test/stepup/{id}` with `.RequireAuthorization().RequireStepUp("test.action")` that returns `204`. Map it only in the test factory, never in `Program.cs`.
- Do: `PasskeyServiceTests.cs`:
  - Registration works and stores `BackupEligible`, `BackupState` and `Transports`.
  - Registration is rejected for: wrong origin, wrong RP ID, missing UV, an already registered credential, an expired challenge, a used challenge.
  - `RotateUserHandle` changes the value, and the old value no longer resolves the account.
  - The cleanup deletes only challenges older than one hour.
- Do: `StepUpTests.cs`. Positive:
  - A valid step-up gives `204`.
  - A counter of 0 is accepted repeatedly.
  
  Negative, one test per case:
  - no header → `428` with `type` `step-up-required` and the action;
  - challenge of another action, another resource, another device of the same account, another account;
  - body changed after `begin` (`wrong-body`);
  - challenge expired (`FakeTimeProvider` + 2 min 1 s);
  - challenge used twice;
  - wrong origin; wrong RP ID; UV flag missing; UP flag missing; invalid signature;
  - counter regression (also checks the audit entry `passkey.counter-regression`);
  - revoked passkey;
  - `NotForStepUpBefore` in the future;
  - header larger than 8 KB;
  - malformed base64url or JSON;
  - a 6th open challenge gives `429`.
  
  Every rejection is `403` (except `428`/`429`) and writes `stepup.failed` with the expected reason code.
- Check: `dotnet test --project tests/FamilyHome.Server.Tests` → all green.

## Checks (before the PR, all must pass)
- [ ] `scripts/security-gate.sh` is green.
- [ ] `git diff --name-only origin/main...HEAD` lists only allowed files.
- [ ] `git diff origin/main...HEAD -- src | grep -n "Migrations"` → no output.
- [ ] `grep -rn "stepup/finish" src tests` → no output.
- [ ] `DeviceEndpoints.PublicRoutes` unchanged (`git diff origin/main...HEAD -- src/FamilyHome.Server/Api/DeviceEndpoints.cs` → no output).
- [ ] Every commit is signed: `for c in $(git rev-list origin/main..HEAD); do git cat-file -p "$c" | grep -q 'BEGIN SSH SIGNATURE' || echo "UNSIGNED $c"; done` → no output. After pushing, the PR shows every commit as "Verified".

## Acceptance criteria ("done")
- [ ] All checks passed.
- [ ] All required checks on the PR are green.
- [ ] The PR is marked security-relevant and lists the new dependency with its license and the transitive packages it adds. It also says that `FAMILYHOME_DOMAIN` is now used as the relying party ID and that development databases must be recreated.

## Stop conditions
If any of the following happens, **stop immediately**: set `status: blocked`, write what you found into the log and ask the owner. Do not improvise, weaken or suppress anything:
- A commit cannot be signed. Never disable signing (`--no-gpg-sign`, `-c commit.gpgsign=false`).
- A check cannot really run in your environment. Report it as "not run" with the reason; never report it as green.
- A change outside the allowed files would be needed.
- `Fido2` 4.3.3 cannot check `android:apk-key-hash:` origins, cannot enforce the parameters above, or pulls in a package with an incompatible license or makes outgoing HTTP calls in this configuration.
- A Security Gate rule (analyzer, BannedSymbols, Semgrep) fires inside the library usage and could only be silenced by a suppression.
- A command gives a different result than expected.
- The Security Gate or a CI check is red and the cause is not obviously a typo of your own.
- The task would deviate from the specification or the security concept in `docs/`.

## Completion by the worker
1. Fill in the log, set `status: in-review`.
2. Commit with `git commit -s`, push, open a PR against `main` that references this file. Mark the PR as security-relevant.
   Fill in the PR template (`.github/pull_request_template.md`) completely; a list of commits is not a description. Update `docs/THREAT-MODEL.md` only if the owner asks; the risks are already listed there (#18, #44, #45).
3. Do not merge it yourself.

## Acceptance by the owner
On the PR branch: set `status: done`, `git mv work/wp-2cf5ed3c-passkeys-stepup-server.md work/archive/`, then squash-merge.

## Log (filled in by the worker)
- Date/assignee:
- PR:
- Output of the checks (shortened):
- Deviations/observations:
