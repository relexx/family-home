---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/2cf5ed3c-passkey-service, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [20729c23, c3d5d6cb]   # Account model and test helpers; AuditTrail
requires: []
touches:
  - Directory.Packages.props
  - src/FamilyHome.Server/FamilyHome.Server.csproj
  - src/FamilyHome.Server/packages.lock.json
  - tests/FamilyHome.Server.Tests/packages.lock.json
  - src/FamilyHome.Shared/Model/People.cs
  - src/FamilyHome.Server/Data/FamilyHomeDbContext.cs
  - src/FamilyHome.Server/Security/CertificateAuthorityProvider.cs
  - src/FamilyHome.Server/Security/SecurityExtensions.cs
  - src/FamilyHome.Server/Program.cs
  - src/FamilyHome.Server/appsettings.Development.json
  - deploy/docker-compose.yml
  - tests/FamilyHome.Server.Tests/TestServerFactory.cs
base: c4aac23
size: L
security_relevant: true  # authentication, cryptography, new dependency, deployment configuration
---

# Passkey service: WebAuthn registration and assertion on the server

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The server can register passkeys and verify assertions (WebAuthn) through one service, `PasskeyService`. Step-up
(work package 749e9d04), setup, join and recovery build on it. This package has no endpoints.

Specification: `docs/SPEZIFIKATION.md` Kap. 5.1, 6, 9; security concept: `docs/SICHERHEIT.md` Kap. 2.2.

## Read first
- `docs/SICHERHEIT.md` Kap. 2.2 (passkeys, step-up) and `docs/SPEZIFIKATION.md` Kap. 6 (data model).
- `src/FamilyHome.Server/Data/FamilyHomeDbContext.cs` (`Passkey`, `Account` configuration).
- `src/FamilyHome.Server/Security/CertificateAuthorityProvider.cs` (`SecurityOptions`) and
  `SecurityExtensions.ValidateSecrets` (start-up checks).
- `src/FamilyHome.Server/Data/AuditTrail.cs` (from c3d5d6cb): the only way to write audit entries.
- The fido2-net-lib 4.x documentation and samples (registration, assertion, `Fido2Configuration`, origins).
- `BannedSymbols.txt`: time only through `TimeProvider`, HTTP only through `IHttpClientFactory`.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Library:** `Fido2` (fido2-net-lib) **4.3.3**, MIT; not the 5.0 previews. No other new runtime package. Version only in
  `Directory.Packages.props` (item group `Server`).
- **WebAuthn parameters (fixed):** user verification `required` for registration and assertion; attestation conveyance
  `none`; resident key `required` (discoverable credentials, needed later for the new-device login); algorithms ES256
  (-7) and RS256 (-257).
- **Relying party:** new option `SecurityOptions.RelyingPartyId` (the server's host name, English summary). The server
  refuses to start without it outside `Development` and `Testing`, with a clear message. Values: `"localhost"` in
  `appsettings.Development.json`; not set in `appsettings.json`; in `deploy/docker-compose.yml` the server gets
  `Security__RelyingPartyId: "${FAMILYHOME_DOMAIN:?FAMILYHOME_DOMAIN fehlt}"`. Server name in the Fido2 configuration: `"FamilyHome"`.
- **Allowed origins:** only `android:apk-key-hash:<base64url of the SHA-256 bytes>`, one per entry in the existing
  option `Security:AppSigningCertFingerprints` (stored there as colon-separated hex). Desktop builds cannot do passkeys;
  that is intended.
- **User handle:** each account gets `byte[] WebAuthnUserHandle`, 32 random bytes, unique index, generated when the
  account is created, server only. It is the WebAuthn `user.id` instead of the account ID, because a GUID v7 contains the
  creation time. `user.name` and `user.displayName` are the account's display name only, never a family name.
  `PasskeyService.RotateUserHandle(accountId)` regenerates it (used by recovery later).
- **Data model:**
  - `Passkey` gets `Guid AaGuid`, `bool BackupEligible`, `bool BackupState`, `string? Transports` (comma-separated),
    `string Name` (default `""`, max 64), `DateTimeOffset? LastUsedAt`, `DateTimeOffset? NotForStepUpBefore`,
    `DateTimeOffset? RevokedAt`.
  - `enum WebAuthnPurpose { Registration = 0, StepUp = 1, DeviceLogin = 2 }`.
  - New entity `WebAuthnChallenge` (summary: valid for 2 minutes, usable once): `Guid Id` (v7), `WebAuthnPurpose Purpose`,
    `byte[] Challenge`, `Guid? AccountId`, `Guid? DeviceId`, `string? Action`, `string? ResourceId`, `byte[]? BodyHash`,
    `DateTimeOffset CreatedAt`, `ExpiresAt`, `UsedAt?`; `DbSet` `WebAuthnChallenges`; indexes on `ExpiresAt` and `DeviceId`.
- **`PasskeyService`** (scoped, `TimeProvider` for time, no `HttpClient`):
  - `BeginRegistration(Account account)`: options with the parameters above; `excludeCredentials` = all non-revoked
    passkeys of the account; stores a `Registration` challenge.
  - `CompleteRegistration(Guid challengeId, AuthenticatorAttestationRawResponse response, string name)`: verifies, stores
    the `Passkey` incl. `AaGuid`, `BackupEligible`, `BackupState`, `Transports`, marks the challenge used, audit entry
    `passkey.registered`.
  - `BeginStepUp(Guid accountId, Guid deviceId, string action, string? resourceId, byte[] bodyHash)`: at most 5 unused,
    unexpired challenges per device (otherwise a distinct result the endpoint maps to `429`); stores a `StepUp`
    challenge; `allowCredentials` = all usable passkeys of the account; returns the challenge ID and the assertion
    options as JSON.
  - `VerifyStepUp(Guid challengeId, Guid accountId, Guid deviceId, string action, string? resourceId, byte[] bodyHash, string assertionJson)`:
    returns a result with one reason code: `ok`, `unknown-challenge`, `expired`, `used`, `wrong-device`,
    `wrong-account`, `wrong-action`, `wrong-resource`, `wrong-body`, `unknown-credential`, `revoked`, `not-yet-usable`,
    `counter-regression`, `invalid-assertion`. Body hashes are compared with `CryptographicOperations.FixedTimeEquals`.
    On `ok` it updates `SignCount` and `LastUsedAt` and marks the challenge used.
  - User presence **and** user verification flags must both be set: the library check plus an explicit check of the flags.
- **Signature counter:** a counter that goes backwards (new ≤ stored while stored > 0) → `counter-regression` and the
  audit entry `passkey.counter-regression` (suspected cloned key). Counter 0 is accepted, because synced passkeys always
  report 0. Notifying admins comes later.
- **Not usable for step-up:** a passkey with `RevokedAt` set, or with `NotForStepUpBefore` in the future.
- **Cleanup:** a hosted service `WebAuthnChallengeCleanup` (`BackgroundService`) deletes challenges whose `ExpiresAt` is
  more than one hour ago, once per hour, using `TimeProvider`.
- **Audit:** only through `AuditTrail.AppendAsync`; action names `[a-z0-9.-]{1,64}`; details at most 1024 characters
  and never assertion content or secrets.
- **Database:** `EnsureCreated`, no migrations. Development databases must be recreated (mention it in the PR).

## Out of scope
- The step-up endpoint and filter (749e9d04); registration endpoints (setup, join, recovery packages); Android client;
  new-device login; the policy "device-bound passkeys only"; notifications; UI.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`Directory.Packages.props`: only `Fido2`, and `System.Formats.Cbor` in exactly the
  version `Fido2` pulls in, only if the tests need it explicitly; `CertificateAuthorityProvider.cs`: only
  `RelyingPartyId`; `SecurityExtensions.cs`: only its start-up check; `Program.cs`: only registrations;
  `docker-compose.yml`: only the one line; `TestServerFactory.cs`: options and time provider)
- `tests/FamilyHome.Server.Tests/FamilyHome.Server.Tests.csproj` (only if a package reference is needed)
- `src/FamilyHome.Server/Auth/PasskeyService.cs` (new), `src/FamilyHome.Server/Auth/WebAuthnChallengeCleanup.cs` (new)
- `tests/FamilyHome.Server.Tests/SoftwareAuthenticator.cs` (new), `tests/FamilyHome.Server.Tests/PasskeyServiceTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (20729c23 and c3d5d6cb archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh --quick` is green on `main`.
- [ ] Anchor checks: `grep -c 'public uint SignCount' src/FamilyHome.Server/Data/FamilyHomeDbContext.cs` → `1`;
      `grep -c 'public sealed class SecurityOptions' src/FamilyHome.Server/Security/CertificateAuthorityProvider.cs` → `1`;
      `grep -c 'AppSigningCertFingerprints' src/FamilyHome.Server/Security/CertificateAuthorityProvider.cs` → at least `1`;
      `grep -c 'class AuditTrail' src/FamilyHome.Server/Data/AuditTrail.cs` → `1`.

## Steps

### Step 1: Dependency
- Do: add `Fido2` 4.3.3 and reference it from the server project; `dotnet restore src/FamilyHome.Server` and
  `dotnet restore tests/FamilyHome.Server.Tests`.
- Check: the server lock file resolves `Fido2` to `4.3.3`; the licenses of all newly added transitive packages are
  listed in the log, none GPL/AGPL.

### Step 2: Data model and configuration
- Do: the model changes and `RelyingPartyId` with its start-up check and values, as decided.
- Check: build succeeds; `dotnet run --project src/FamilyHome.Server --environment Production` without the option stops
  with the message (then end the process).

### Step 3: `PasskeyService` and cleanup
- Do: as decided; register both in `Program.cs` (the Fido2 configuration with RP ID, server name and origins too).
  Do not change the middleware order.
- Check: build succeeds; `grep -rnE 'DateTime(Offset)?\.(Utc)?Now|new HttpClient' src/FamilyHome.Server/Auth` → no output.

### Step 4: Test helper and tests
- Do: `SoftwareAuthenticator` and the tests below; `TestServerFactory` sets `Security:RelyingPartyId`, one test
  fingerprint and a `FakeTimeProvider` (package already referenced).
- Check: `dotnet test --project tests/FamilyHome.Server.Tests` → all green.

## Tests
- `tests/FamilyHome.Server.Tests/SoftwareAuthenticator.cs` (helper, no tests itself): creates an ES256 key; builds a
  registration response with attestation `none` (authenticator data with attested credential data, COSE key,
  `clientDataJSON` of type `webauthn.create`) and assertions (authenticator data with RP ID hash, UP/UV flags and a
  counter; `clientDataJSON` of type `webauthn.get`; signature over authenticator data ‖ SHA-256(clientDataJSON)). Origin,
  RP ID, flags and counter are settable, so that each negative test introduces exactly one fault.
- `tests/FamilyHome.Server.Tests/PasskeyServiceTests.cs`:
  - positive: registration works and stores `BackupEligible`, `BackupState`, `Transports` and writes
    `passkey.registered`; a valid step-up assertion gives `ok`; counter 0 is accepted repeatedly; `RotateUserHandle`
    changes the value; the cleanup deletes only challenges expired more than one hour ago.
  - negative, registration: wrong origin; wrong RP ID; missing UV; an already registered credential; expired challenge;
    used challenge.
  - negative, step-up, one test per reason code: every code from `unknown-challenge` to `invalid-assertion` (wrong
    origin, wrong RP ID, missing UV, missing UP and an invalid signature all give `invalid-assertion` or the more specific
    code the library reports; assert the exact code you implement), plus: counter regression writes
    `passkey.counter-regression`; a 6th open challenge is refused; the old user handle no longer resolves the account.

## Documentation to update
- none: the specification and the security concept already describe the passkey model; the threat model lists the
  risks (rows 18, 44, 45).

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `git diff origin/main...HEAD -- src | grep -n "Migrations"` → no output.
- [ ] `git diff origin/main...HEAD -- src/FamilyHome.Server/Api/DeviceEndpoints.cs` → no output (no route added).

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and lists the new dependency with its license and its transitive packages; it
      says that `FAMILYHOME_DOMAIN` is now the relying party ID and that development databases must be recreated.

### Owner verification
None (the device test comes with 225cf580/628dba23).

## Stop conditions (in addition to `work/README.md`)
- `Fido2` 4.3.3 cannot check `android:apk-key-hash:` origins, cannot enforce the parameters above, pulls in a package
  with an incompatible license, or makes outgoing HTTP calls in this configuration.
- An analyzer, BannedSymbols or Semgrep rule fires inside the library usage and could only be silenced by a suppression.

## Log (filled in by the worker)
- Status history:
- Assignee and model:
- PR:
- Time spent:
- Output of the checks (shortened):
- New transitive packages and licenses:
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
