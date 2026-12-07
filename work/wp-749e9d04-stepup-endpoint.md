---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/749e9d04-stepup-endpoint, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [2cf5ed3c]   # PasskeyService (BeginStepUp, VerifyStepUp), SoftwareAuthenticator
requires: []
touches:
  - src/FamilyHome.Server/Program.cs
  - tests/FamilyHome.Server.Tests/TestServerFactory.cs
base: c4aac23
size: M
security_relevant: true  # authentication, authorization of critical actions
---

# Step-up endpoint and filter

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Every critical endpoint can be protected with one line, `.RequireStepUp("<action>")`: the request only runs if it
carries a fresh passkey assertion bound to exactly this device, account, action, resource and request body. The shared
contracts let the Android client (225cf580) use the same encoding.

Specification: `docs/SPEZIFIKATION.md` Kap. 5.1, 9; security concept: `docs/SICHERHEIT.md` Kap. 2.2.

## Read first
- `docs/SICHERHEIT.md` Kap. 2.2 (step-up).
- `src/FamilyHome.Server/Auth/PasskeyService.cs` (from 2cf5ed3c): `BeginStepUp`, `VerifyStepUp` and its reason codes.
- `src/FamilyHome.Server/Api/DeviceEndpoints.cs`: how a protected route group is built (`RequireAuthorization`,
  rate limiting) and `PublicRoutes`.
- `tests/FamilyHome.Server.Tests/EndpointSecurityTests.cs`: the endpoint inventory test.
- `tests/FamilyHome.Server.Tests/SoftwareAuthenticator.cs` (from 2cf5ed3c).

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Flow without tokens or sessions:**
  1. The client calls `POST /api/v1/stepup/begin` with `{ action, resourceId?, bodyHash }`. `bodyHash` is the base64url
     SHA-256 of the exact bytes of the body it will send (hash of zero bytes for an empty body). The server stores a
     challenge bound to device, account, action, resource and body hash, and returns the assertion options.
  2. The client sends the critical request with header `X-FamilyHome-StepUp`: base64url (no padding) of the JSON
     object `{ "challengeId": "<guid>", "assertion": <assertion response JSON> }`, at most 8 KB.
  3. The endpoint filter checks everything, marks the challenge used, and only then runs the handler.
  There is **no** `/stepup/finish` and no token. A challenge is valid for 2 minutes and can be used once.
- **Shared contracts** in `src/FamilyHome.Shared/Api/StepUpContracts.cs`, no dependency on `Fido2` (the assertion stays a
  JSON string):
  - `record StepUpBeginRequest(string Action, string? ResourceId, string BodyHash)`
  - `record StepUpBeginResponse(Guid ChallengeId, string AssertionOptionsJson)`
  - `StepUpHeader.Name = "X-FamilyHome-StepUp"`, `StepUpHeader.MaxLength = 8192`,
    `StepUpHeader.Encode(Guid challengeId, string assertionJson)`,
    `StepUpHeader.TryDecode(string value, out Guid challengeId, out string assertionJson)`
  - `StepUpBodyHash.Compute(ReadOnlySpan<byte> body)` → base64url SHA-256
- **`POST /api/v1/stepup/begin`** in a group with `RequireAuthorization()` and the existing `auth` rate limit policy
  (`SecurityExtensions.AuthRateLimitPolicy`). Validation, otherwise `400`: `Action` matches `^[a-z][a-z0-9.-]{1,63}$`;
  `ResourceId` at most 64 characters; `BodyHash` decodes to exactly 32 bytes. The 6th open challenge of a device → `429`.
- **Filter:** extension `RouteHandlerBuilder RequireStepUp(this RouteHandlerBuilder builder, string action, Func<HttpContext, string?>? resourceId = null)`
  in `src/FamilyHome.Server/Auth/StepUp.cs`, together with `MapStepUpEndpoints()`.
  - Resource ID: by default the route value `id`; endpoints may pass another selector. No resource on both sides is
    valid; a mismatch is rejected.
  - Body: the filter enables buffering, hashes the raw bytes, compares in constant time (via `VerifyStepUp`) and rewinds
    the stream for the handler.
  - Header missing → `428 Precondition Required` with problem details `type` = `"step-up-required"` and the extension
    `action` = the required action.
  - Header present but invalid in any way (too long, malformed, any reason code other than `ok`) → `403` with `type` =
    `"step-up-invalid"`. Never `401`: the device itself is authenticated.
  - Every rejection writes the audit entry `stepup.failed` with the reason code (no assertion content); success writes
    `stepup.succeeded` with the action. Audit only through `AuditTrail`.
- **Registration:** `app.MapStepUpEndpoints()` next to `MapDeviceEndpoints()`; middleware order unchanged.
- **Test-only endpoint:** `TestServerFactory` maps `POST /api/v1/test/stepup/{id}` with
  `.RequireAuthorization().RequireStepUp("test.action")`, returning `204`. Only in the test factory, never in `Program.cs`.

## Out of scope
- Using `RequireStepUp` on real endpoints (enrollment packages); the Android client (225cf580); UI.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`Program.cs`: only `MapStepUpEndpoints()`; `TestServerFactory.cs`: only the test endpoint)
- `src/FamilyHome.Shared/Api/StepUpContracts.cs` (new)
- `src/FamilyHome.Server/Auth/StepUp.cs` (new)
- `tests/FamilyHome.Shared.Tests/StepUpContractsTests.cs` (new)
- `tests/FamilyHome.Server.Tests/StepUpTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (2cf5ed3c archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh --quick` is green on `main`.
- [ ] Anchor checks: `grep -c 'VerifyStepUp' src/FamilyHome.Server/Auth/PasskeyService.cs` → at least `1`;
      `grep -c 'app.MapDeviceEndpoints();' src/FamilyHome.Server/Program.cs` → `1`.

## Steps

### Step 1: Shared contracts
- Do: `StepUpContracts.cs` as decided, with its tests.
- Check: `dotnet test --project tests/FamilyHome.Shared.Tests` → green.

### Step 2: Endpoint and filter
- Do: `StepUp.cs` and the registration as decided.
- Check: `dotnet build src/FamilyHome.Server -warnaserror` succeeds; the endpoint inventory test stays green.

### Step 3: Server tests
- Do: the test endpoint in `TestServerFactory` and `StepUpTests.cs`.
- Check: `dotnet test --project tests/FamilyHome.Server.Tests` → all green.

## Tests
- `tests/FamilyHome.Shared.Tests/StepUpContractsTests.cs`: positive: encode/decode round trip; the body hash of an empty
  body equals the SHA-256 of zero bytes; fixed test vectors (also used by the server tests). negative: invalid base64url,
  invalid JSON, longer than 8192 characters → `TryDecode` returns false.
- `tests/FamilyHome.Server.Tests/StepUpTests.cs` (with `SoftwareAuthenticator`):
  - positive: a valid step-up gives `204`; the handler receives the unchanged body.
  - negative, one test each: no header → `428` with `type` and `action`; challenge for another action, another resource,
    another device of the same account, another account; body changed after `begin`; challenge expired
    (`FakeTimeProvider` + 2 min 1 s); challenge used twice; header longer than 8 KB; malformed base64url or JSON;
    invalid `begin` input (bad action, long resource ID, wrong hash length) → `400`; a 6th open challenge → `429`.
    Every rejection other than `428`/`429`/`400` is `403` and writes `stepup.failed` with the expected reason code.

## Documentation to update
- none: `docs/SICHERHEIT.md` Kap. 2.2 describes this flow.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `grep -rn 'stepup/finish' src tests` → no output.
- [ ] `git diff origin/main...HEAD -- src/FamilyHome.Server/Api/DeviceEndpoints.cs` → no output (`PublicRoutes` unchanged).
- [ ] `grep -n 'test/stepup' src` → no output (test endpoint only in tests).

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant.

### Owner verification
None.

## Stop conditions (in addition to `work/README.md`)
- The body cannot be hashed and rewound for the handler without reading it twice from the network.
- The filter would need a token, a session or a cookie.

## Log (filled in by the worker)
- Status history:
- Assignee and model:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
