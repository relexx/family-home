---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/225cf580-passkeys-stepup-android, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [749e9d04, 3399485c]   # shared step-up contracts; committed Android lock file + pinned SDK
requires: []
touches:
  - Directory.Packages.props
  - src/FamilyHome.Client.Android/FamilyHome.Client.Android.csproj
  - src/FamilyHome.Client.Android/packages.lock.json
  - src/FamilyHome.Client.Android/Application.cs
  - src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs
  - src/FamilyHome.Client/Platform/IPlatformServices.cs
  - src/FamilyHome.Client/Platform/DesktopPlatformServices.cs
  - src/FamilyHome.Client/packages.lock.json
  - FamilyHome.slnx
  - scripts/security-gate.sh
  - .github/workflows/ci.yml
base: c4aac23
size: L
security_relevant: true  # authentication, new dependency, pipeline (new test project in CI)
---

# Passkeys and step-up (Android client)

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The app can create passkeys and produce assertions through a platform interface. A `StepUpClient` runs the whole step-up
flow (hash body → `stepup/begin` → passkey → header → request) and answers a `428` from the server with exactly one
step-up and retry. The minimum Android version becomes 14 (API 34), so that passkeys work without any Google Play
Services library. This package adds **no** UI texts: it reports error kinds; the screens that show them come later.

Specification: `docs/SPEZIFIKATION.md` Kap. 1, 8, 9; security concept: `docs/SICHERHEIT.md` Kap. 2.2.

## Read first
- `docs/SPEZIFIKATION.md` Kap. 1 (platform: Android 14, no Play Services library) and Kap. 8.
- `src/FamilyHome.Client/Platform/IPlatformServices.cs` and both implementations: how platform features are exposed.
- `src/FamilyHome.Shared/Api/StepUpContracts.cs` (from 749e9d04): request/response, header encoding, body hash.
- `src/FamilyHome.Client.Android/Application.cs`.
- `tests/FamilyHome.Shared.Tests/FamilyHome.Shared.Tests.csproj`: the pattern for the new test project.
- The AndroidX Credential Manager documentation (create and get public key credentials, exception types).

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Minimum Android 14 (API 34):** from API 34 on, AndroidX Credential Manager uses the system's credential manager;
  the user picks the passkey provider (Google Password Manager, Bitwarden, 1Password …) or a hardware key.
  `SupportedOSPlatformVersion` becomes `34`, with the comment
  `<!-- Android 14 = API 34: passkeys via the system credential manager, no Play Services library (docs/SPEZIFIKATION.md Kap. 1, 8) -->`.
  **Never** add `Xamarin.AndroidX.Credentials.PlayServicesAuth` or any other Google Play Services package.
- **Library:** `Xamarin.AndroidX.Credentials` **1.6.0.1** (MIT AND Apache-2.0), Android head only, item group `Android`
  in `Directory.Packages.props`.
- **Platform interface** in `FamilyHome.Client/Platform` (no Android types). The JSON strings are WebAuthn
  options/responses exactly as the server sends and expects them:

```csharp
public enum PasskeyErrorKind { Cancelled = 0, NoProvider = 1, NoCredential = 2, Interrupted = 3, NotSupported = 4, Failed = 5 }

public sealed record PasskeyResult(string? ResponseJson, PasskeyErrorKind? Error)
{
    public bool IsSuccess => ResponseJson is not null && Error is null;
}

public interface IPasskeyAuthenticator
{
    Task<PasskeyResult> CreateAsync(string creationOptionsJson, CancellationToken ct);
    Task<PasskeyResult> GetAsync(string requestOptionsJson, CancellationToken ct);
}
```

  `IPlatformServices` gets `IPasskeyAuthenticator Passkeys { get; }`. Desktop returns `NotSupported` for both methods
  (desktop builds are for UI development only).
- **Android implementation** `AndroidPasskeyAuthenticator` (`CredentialManager`): create → registration response JSON;
  get with a public key credential option → authentication response JSON. It needs the current activity: `Application.cs`
  tracks the resumed activity via `IActivityLifecycleCallbacks` (weak reference, cleared on pause or destroy); without an
  activity the result is `Interrupted`. The `CancellationToken` is passed on as a `CancellationSignal`. Exception mapping:

  | Kind | Exceptions |
  |---|---|
  | `Cancelled` | cancellation (create and get) |
  | `NoProvider` | no create option / provider configuration |
  | `NoCredential` | no credential |
  | `Interrupted` | interrupted, or no activity |
  | `Failed` | everything else |

  Never log options or responses; log only the error kind. Devices without a passkey provider get `NoProvider`; there
  is no fallback without a passkey for adults.
- **`StepUpClient`** in `src/FamilyHome.Client/Api/StepUpClient.cs`, constructor `(HttpClient http, IPasskeyAuthenticator passkeys)`:
  - `Task<HttpResponseMessage> SendWithStepUpAsync(Func<HttpRequestMessage> createRequest, string action, string? resourceId, CancellationToken ct)`:
    step-up first, then send.
  - `Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> createRequest, CancellationToken ct)`: send; on `428`
    one step-up with action and resource from the problem details, then one retry.
  - It takes a request **factory**, because a request cannot be sent twice; it hashes the exact body bytes it sends
    (`StepUpBodyHash`), calls `POST api/v1/stepup/begin`, gets the assertion, recreates the request and adds the header
    via `StepUpHeader.Encode`.
  - At most one step-up per call; a second `428` is returned to the caller. `403` is never retried.
  - A passkey error ends the call with `StepUpException(PasskeyErrorKind kind)` (kind as a property).
  - It never logs the body, the options or the assertion.
- **mTLS is not part of this package**: `StepUpClient` takes an `HttpClient`; the mTLS handler comes with 628dba23.
- **No device test yet:** there is no test server with a real domain and `assetlinks.json`, and Android only allows
  passkeys for such a domain. The device test is recorded as "not run (no test domain)".
- **New test project** `tests/FamilyHome.Client.Tests` (net10.0, xUnit v3, like `FamilyHome.Shared.Tests`), referencing
  `FamilyHome.Client`. It is added to `FamilyHome.slnx`, to `PROJECTS` and `TESTS` in `scripts/security-gate.sh`, and in
  `ci.yml` to `PROJECTS` and the test step.

## Out of scope
- mTLS handler, device key, CSR (628dba23); setup, join and recovery screens and their texts; app lock; the policy
  "device-bound passkeys only"; the device test.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`Directory.Packages.props`: only `Xamarin.AndroidX.Credentials` and what NuGet needs
  to resolve it without downgrade warnings, each with a reason in the PR; `Application.cs`: only the activity tracking;
  `ci.yml`: only `PROJECTS` and the test step; the Client lock file only if restore changes it)
- `src/FamilyHome.Client.Android/Platform/AndroidPasskeyAuthenticator.cs` (new)
- `src/FamilyHome.Client/Api/StepUpClient.cs` (new)
- `tests/FamilyHome.Client.Tests/FamilyHome.Client.Tests.csproj`, `packages.lock.json`, `StepUpClientTests.cs` (all new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (749e9d04 and 3399485c archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`; `dotnet build src/FamilyHome.Client.Android` succeeds.
- [ ] Anchor checks: `grep -c '<SupportedOSPlatformVersion>33</SupportedOSPlatformVersion>' src/FamilyHome.Client.Android/FamilyHome.Client.Android.csproj` → `1`;
      `grep -c 'class StepUpHeader' src/FamilyHome.Shared/Api/StepUpContracts.cs` → `1`;
      `git ls-files src/FamilyHome.Client.Android/packages.lock.json` → the path (committed by 3399485c).

## Steps

### Step 1: Minimum version and dependency
- Do: as decided; `dotnet restore src/FamilyHome.Client.Android`.
- Check: `grep -inE 'playservices|play-services|gms' src/FamilyHome.Client.Android/packages.lock.json` → no output;
  licenses of all new transitive packages listed in the log, none GPL/AGPL;
  `dotnet build src/FamilyHome.Client.Android` succeeds without new warnings.

### Step 2: Platform interface and desktop
- Do: as decided.
- Check: `dotnet build src/FamilyHome.Client.Desktop -warnaserror` succeeds.

### Step 3: Android implementation
- Do: `AndroidPasskeyAuthenticator`, the activity tracking, `AndroidPlatformServices.Passkeys`.
- Check: `dotnet build src/FamilyHome.Client.Android` succeeds.

### Step 4: `StepUpClient`
- Do: as decided.
- Check: build succeeds.

### Step 5: Client test project and tests
- Do: the project, its registration in solution, gate and CI, and the tests below; `dotnet restore` creates its lock file.
- Check: `dotnet test --project tests/FamilyHome.Client.Tests` → all green.

## Tests
`tests/FamilyHome.Client.Tests/StepUpClientTests.cs`, with a fake `IPasskeyAuthenticator` and a fake
`HttpMessageHandler` that records requests:
- positive: `begin` receives the right action, resource and body hash (also for an empty body); the final request
  carries a decodable header with the challenge ID and the assertion; the body is unchanged; `428` with problem details
  → exactly one step-up and one retry.
- negative: a second `428` is returned to the caller and not retried again; `403` is never retried; every
  `PasskeyErrorKind` from the fake → `StepUpException` with that kind and no second request; cancellation is passed through.

## Documentation to update
- none: `docs/SPEZIFIKATION.md` Kap. 1 already requires Android 14; README already says Android 14+.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply (the gate now includes `FamilyHome.Client.Tests`). In addition:
- [ ] `grep -rinE 'playservices|play-services|com\.google\.android\.gms' src` → no output.
- [ ] The CI job "Android-APK (Debug)" is green.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and lists the new dependency (license, transitive packages), the raised minimum
      Android version and the new test project.
- [ ] The log says "device test: not run (no test domain yet)".

### Owner verification
- None now; the device test follows once a test domain with `assetlinks.json` exists.

## Stop conditions (in addition to `work/README.md`)
- `Xamarin.AndroidX.Credentials` pulls in any Google Play Services package, or needs one to work on API 34+.
- The binding does not expose the create/get APIs in a usable way.
- Restoring the Android project fails with NU1004 and the cause is not your own change.

## Log (filled in by the worker)
- Status history:
- Assignee and model:
- PR:
- Time spent:
- Output of the checks (shortened):
- New transitive packages and licenses:
- Device test:
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
