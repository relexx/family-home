---
status: open             # open | in-progress | blocked | in-review | done (only the owner sets done)
branch:                  # wp/225cf580-passkeys-stepup-android, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [2cf5ed3c, 3399485c]   # server step-up and shared contracts; committed Android lock file + pinned SDK
security_relevant: true  # authentication, new dependency, pipeline (new test project in CI)
---

# Passkeys and step-up (Android client)

## Language
Everything written into the repo is English: code, string literals, comments, documentation, commit messages, PR texts
and the log below. This also applies where surrounding files are still German. The app UI supports English and German;
user-facing texts go only into `Resources/Strings*.resx`. This package adds **no** UI texts: it reports error kinds, and the screens that show them come later.

## Goal
The app can create passkeys and produce assertions through a platform interface. A `StepUpClient` runs the whole step-up flow (hash body → `stepup/begin` → passkey → header → request) and answers a `428` from the server with exactly one step-up and retry. The minimum Android version becomes 14 (API 34), so that passkeys work without any Google Play Services library. Specification: `docs/SPEZIFIKATION.md` Kap. 1, 8, 9; security concept: `docs/SICHERHEIT.md` Kap. 2.2.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Minimum Android 14 (API 34):** from API 34 on, AndroidX Credential Manager uses the system's credential manager. The user picks the passkey provider (Google Password Manager, Bitwarden, 1Password …) or a hardware security key.
  - **Never** add `Xamarin.AndroidX.Credentials.PlayServicesAuth` or any other Google Play Services package.
- **Library:** `Xamarin.AndroidX.Credentials` **1.6.0.1** (MIT AND Apache-2.0), Android head only.
- **Devices without a passkey provider:** report the error kind `NoProvider`. There is no fallback without a passkey for adults; the later UI explains the alternatives.
- **Interface** (in `FamilyHome.Client/Platform`, no Android types). The JSON strings are WebAuthn options/responses exactly as the server sends and expects them:

```csharp
public enum PasskeyErrorKind
{
    Cancelled = 0,
    NoProvider = 1,
    NoCredential = 2,
    Interrupted = 3,
    NotSupported = 4,
    Failed = 5,
}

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

- **Desktop** returns `NotSupported`; desktop builds are for UI development only.
- **Shared contracts:** use `StepUpBeginRequest`, `StepUpBeginResponse`, `StepUpHeader` and `StepUpBodyHash` from `FamilyHome.Shared/Api/StepUpContracts.cs` (work package `2cf5ed3c`). Do not duplicate them.
- **`StepUpClient` rules:**
  - It takes a request **factory** (`Func<HttpRequestMessage>`), because a request cannot be sent twice.
  - It hashes the exact body bytes that it sends.
  - **At most one** step-up per call: on `428` it reads the action (and resource) from the problem details, performs the step-up and retries once.
  - `403` is never retried.
  - A passkey error ends the call with `StepUpException` carrying the `PasskeyErrorKind`.
  - It never logs the body, the options or the assertion.
- **mTLS is not part of this package.** `StepUpClient` takes an `HttpClient`; the mTLS handler comes with work package "mTLS client" (planned next).
- **No device test yet:** there is no test server with a real domain and `assetlinks.json` yet. Android only allows passkeys for such a domain. The manual device test is therefore recorded as "not run (no test domain)" and done later. Automated tests cover the client logic.
- **New test project** `tests/FamilyHome.Client.Tests` (net10.0, xUnit v3 like the other test projects). It references `FamilyHome.Client` and becomes part of the Security Gate and CI.

## Out of scope
- mTLS handler, device key, CSR (next package)
- Setup, join and recovery screens and their texts
- App lock, `BIOMETRIC_STRONG`
- Policy "device-bound passkeys only"
- Device test (no test domain yet)

## Allowed files
Only these files may be changed or created in the PR (plus this work package file itself):
- `Directory.Packages.props` (add `Xamarin.AndroidX.Credentials` 1.6.0.1; nothing else except what NuGet requires to resolve it without downgrade warnings, each with a reason in the PR)
- `src/FamilyHome.Client.Android/FamilyHome.Client.Android.csproj` (`SupportedOSPlatformVersion` 34 with an English comment, package reference)
- `src/FamilyHome.Client.Android/packages.lock.json`
- `src/FamilyHome.Client.Android/Application.cs` (only tracking the current activity, see step 3)
- `src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs`
- `src/FamilyHome.Client.Android/Platform/AndroidPasskeyAuthenticator.cs` (new)
- `src/FamilyHome.Client/Platform/IPlatformServices.cs`
- `src/FamilyHome.Client/Platform/DesktopPlatformServices.cs`
- `src/FamilyHome.Client/Api/StepUpClient.cs` (new)
- `src/FamilyHome.Client/packages.lock.json` (only if restore changes it)
- `tests/FamilyHome.Client.Tests/FamilyHome.Client.Tests.csproj`, `tests/FamilyHome.Client.Tests/packages.lock.json`, `tests/FamilyHome.Client.Tests/StepUpClientTests.cs` (all new)
- `FamilyHome.slnx`, `scripts/security-gate.sh` (`PROJECTS` and `TESTS`), `.github/workflows/ci.yml` (only `PROJECTS` and the test step)

If anything else has to change → **stop** (see below).

## Preconditions
- [ ] All packages listed in `depends_on` are in `work/archive/`.
- [ ] Work happens in the DevContainer, `main` is up to date (`git switch main && git pull --ff-only`).
- [ ] `scripts/security-gate.sh` is green on `main` before you start, and `dotnet build src/FamilyHome.Client.Android` succeeds.

## Claiming
1. `git fetch origin --prune`
2. Check whether the branch already exists: `git branch -a --list "*wp/225cf580*"`, and also `gh pr list --state all --head wp/225cf580-passkeys-stepup-android`.
   (Do not search for the work ID in PR texts: the PR that created the package mentions it too.)
   If either finds something, or `status` is not `open` → **do not start**, tell the owner.
3. `git switch -c wp/225cf580-passkeys-stepup-android`
4. In the front matter, set `status: in-progress` and fill in `branch` and `assignee`.
5. `git commit -s -am "WP 225cf580: claimed"` and `git push -u origin HEAD`. Only the pushed branch counts as a claim.

## Steps
Code blocks are written exactly as they go into the file, including leading spaces; copy the raw text unchanged.

### Step 1: Minimum version and dependency
- Do: in the Android project, set `<SupportedOSPlatformVersion>34</SupportedOSPlatformVersion>` and replace the comment above it with `<!-- Android 14 = API 34: passkeys via the system credential manager, no Play Services library (docs/SPEZIFIKATION.md Kap. 1, 8) -->`.
- Do: add `Xamarin.AndroidX.Credentials` 1.6.0.1 to `Directory.Packages.props` (item group `Android`) and to the Android project. Run `dotnet restore src/FamilyHome.Client.Android`.
- Check:
  - `grep -in "playservices\|play-services\|gms" src/FamilyHome.Client.Android/packages.lock.json` → no output. Any hit → **stop**.
  - Check the licenses of all newly added transitive packages: no GPL/AGPL.
  - `dotnet build src/FamilyHome.Client.Android` succeeds without new warnings.

### Step 2: Platform interface
- Do: in `IPlatformServices.cs`, add the types from "Background and decisions" and the property `IPasskeyAuthenticator Passkeys { get; }` to `IPlatformServices`.
- Do: `DesktopPlatformServices` returns `new PasskeyResult(null, PasskeyErrorKind.NotSupported)` for both methods.
- Check: `dotnet build src/FamilyHome.Client.Desktop -warnaserror` succeeds.

### Step 3: Android implementation
- Do: `AndroidPasskeyAuthenticator` uses `CredentialManager` from `Xamarin.AndroidX.Credentials`:
  - `CreatePublicKeyCredentialRequest` → `RegistrationResponseJson`;
  - `GetCredentialRequest` with `GetPublicKeyCredentialOption` → `AuthenticationResponseJson`.
  - It needs the current activity as context. Track the resumed activity in `Application.cs` via `IActivityLifecycleCallbacks` (weak reference, cleared on pause or destroy). Without an activity, return `Interrupted`.
  - Map exceptions to error kinds:

    | Kind | Exceptions |
    |---|---|
    | `Cancelled` | cancellation exceptions (create and get) |
    | `NoProvider` | no create option / provider configuration exceptions |
    | `NoCredential` | no credential exception |
    | `Interrupted` | interrupted, or no activity |
    | `Failed` | everything else |

  - Pass the `CancellationToken` on as a `CancellationSignal`.
  - Never log options or responses. Log only the error kind.
- Do: `AndroidPlatformServices` exposes it as `Passkeys`.
- Check: `dotnet build src/FamilyHome.Client.Android` succeeds.

### Step 4: StepUpClient
- Do: create `src/FamilyHome.Client/Api/StepUpClient.cs` with:
  - `StepUpClient(HttpClient http, IPasskeyAuthenticator passkeys)`
  - `Task<HttpResponseMessage> SendWithStepUpAsync(Func<HttpRequestMessage> createRequest, string action, string? resourceId, CancellationToken ct)`: performs the step-up first, then sends.
  - `Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> createRequest, CancellationToken ct)`: sends; on `428` performs one step-up with the action and resource from the problem details and retries once.
  - `public sealed class StepUpException(PasskeyErrorKind kind) : Exception`, with the kind as a property.
  - Flow:
    1. Create the request.
    2. Read the body bytes (empty if no content) and compute `StepUpBodyHash`.
    3. `POST api/v1/stepup/begin` with `StepUpBeginRequest`.
    4. `GetAsync(response.AssertionOptionsJson)`.
    5. Create the request again, add the header via `StepUpHeader.Encode`, and send.
- Check: build succeeds.

### Step 5: Client test project
- Do: create `tests/FamilyHome.Client.Tests` like `FamilyHome.Shared.Tests` (net10.0, `Microsoft.NET.Test.Sdk`, `xunit.v3`, `xunit.runner.visualstudio`, `<Using Include="Xunit" />`), with a project reference to `src/FamilyHome.Client`. Run `dotnet restore` so that the lock file is created.
- Do: add the project to `FamilyHome.slnx`, to `PROJECTS` and `TESTS` in `scripts/security-gate.sh`, and in `.github/workflows/ci.yml` to `PROJECTS` and as a third line in the test step.
- Do: `StepUpClientTests.cs`, with a fake `IPasskeyAuthenticator` and a fake `HttpMessageHandler` that records requests:
  - Happy path:
    - `begin` receives the correct action, resource and body hash (including an empty body);
    - the final request carries the decodable header with the challenge ID and the assertion;
    - the body is unchanged.
  - `428` with problem details → exactly one step-up and one retry; a second `428` is returned to the caller, not retried again.
  - `403` is never retried.
  - Every `PasskeyErrorKind` from the fake → `StepUpException` with that kind, and no second request is sent.
  - Cancellation is passed through.
- Check: `dotnet test --project tests/FamilyHome.Client.Tests` → all green.

## Checks (before the PR, all must pass)
- [ ] `scripts/security-gate.sh` is green (now including `FamilyHome.Client.Tests`).
- [ ] `dotnet build src/FamilyHome.Client.Android` succeeds; the CI job "Android-APK (Debug)" is green.
- [ ] `grep -rin "playservices\|play-services\|com.google.android.gms" src` → no output.
- [ ] `git diff --name-only origin/main...HEAD` lists only allowed files.
- [ ] Every commit is signed: `for c in $(git rev-list origin/main..HEAD); do git cat-file -p "$c" | grep -q 'BEGIN SSH SIGNATURE' || echo "UNSIGNED $c"; done` → no output. After pushing, the PR shows every commit as "Verified".

## Acceptance criteria ("done")
- [ ] All checks passed.
- [ ] All required checks on the PR are green.
- [ ] The PR is marked security-relevant and lists the new dependency (license, transitive packages), the raised minimum Android version and the new test project.
- [ ] The log says "device test: not run (no test domain yet)".

## Stop conditions
If any of the following happens, **stop immediately**: set `status: blocked`, write what you found into the log and ask the owner. Do not improvise, weaken or suppress anything:
- A commit cannot be signed. Never disable signing (`--no-gpg-sign`, `-c commit.gpgsign=false`).
- A check cannot really run in your environment. Report it as "not run" with the reason; never report it as green.
- A change outside the allowed files would be needed.
- `Xamarin.AndroidX.Credentials` pulls in any Google Play Services package, or needs one to work on API 34+.
- The binding does not expose the APIs named in step 3 in a usable way.
- Restoring the Android project fails because of the lock file (NU1004) and the cause is not your own change.
- A command gives a different result than expected.
- The Security Gate or a CI check is red and the cause is not obviously a typo of your own.
- The task would deviate from the specification or the security concept in `docs/`.

## Completion by the worker
1. Fill in the log, set `status: in-review`.
2. Commit with `git commit -s`, push, open a PR against `main` that references this file. Mark the PR as security-relevant.
   Fill in the PR template (`.github/pull_request_template.md`) completely; a list of commits is not a description.
3. Do not merge it yourself.

## Acceptance by the owner
On the PR branch: set `status: done`, `git mv work/wp-225cf580-passkeys-stepup-android.md work/archive/`, then squash-merge.

## Log (filled in by the worker)
- Date/assignee:
- PR:
- Output of the checks (shortened):
- Device test:
- Deviations/observations:
