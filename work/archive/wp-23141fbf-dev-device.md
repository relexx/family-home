---
status: done
assignee: agent
depends_on: []
scope:
  - src/FamilyHome.Server/Dev/
  - src/FamilyHome.Server/Program.cs
  - tests/FamilyHome.Server.Tests/
  - .gitignore
  - README.md
  - CLAUDE.md
size: M
security_relevant: true  # issues device certificates of the family CA
---

# Development device by script

**Worker:** read `CLAUDE.md`, `docs/GUIDELINES.md` and `work/README.md` first.

## Goal
For the walking skeleton, a developer can create a device that the server accepts over mTLS, without enrollment:
one command creates the account, person and device and writes a certificate of the family CA as a PKCS#12 file. The
command works only in the Development environment.

## Context and decisions
- Invocation: `dotnet run --project src/FamilyHome.Server -- dev-device --name <device> --account <display name>
  [--role parent|child] [--out <dir>]`. Defaults: role `parent`, out `.dev-devices` (repository root, add it to
  `.gitignore`).
- New class `DevDeviceCommand` in `src/FamilyHome.Server/Dev/` with
  `static Task<int> RunAsync(IServiceProvider services, IHostEnvironment env, IReadOnlyList<string> args, TextWriter output, CancellationToken ct)`;
  0 = success, 2 = refused or invalid. `Program.cs` calls it after the family CA is initialized and before
  `app.RunAsync()`, only if `args` contains `dev-device`, and returns its exit code. Do not change the middleware
  order.
- **Refuse unless `env.IsDevelopment()`** (exit 2, message `dev-device: only available in the Development
  environment.`), before touching the database.
- `--name` is used as file name: 1–40 characters of `[A-Za-z0-9_-]`, otherwise exit 2. `--account` 1–60 characters.
- Account: reuse an active account with the same display name (so Android and Desktop can belong to one account),
  otherwise create it with a new `Person` (parent: `IsAdmin = true`, child: `IsAdmin = false`; respect
  `AccountInvariants`). The person is written directly, without a change log entry; people are not synced in the
  skeleton.
- Key and certificate: new ECDSA P-256 key, CSR, `FamilyCertificateAuthority.IssueDeviceCertificate`, like
  `TestServerFactory.CreateRegisteredDevice`. A device with the same name on that account gets the new certificate
  (thumbprint and `CertNotAfter` replaced), so the 7-day lifetime is renewed by running the command again.
- Output file `<out>/<name>.p12`: certificate with private key, no password, file mode `600` on Unix. Print the
  device ID, the expiry and the path; never print key material.

## Steps
### 1. Command
Build `DevDeviceCommand` and the call in `Program.cs`. Check: in the DevContainer, run the command twice with the
same name → two different thumbprints in the output, one file `.dev-devices/<name>.p12` with mode `600`.

### 2. Tests
Write the tests below. Check: `dotnet test --project tests/FamilyHome.Server.Tests` → all green.

### 3. Documentation
README (developer section, "testing on the phone"): one short English paragraph how to create a development device and
copy the file to a phone (`adb push`; the app side follows in S6). `CLAUDE.md`: add the command to "Commands".
Check: `scripts/security-gate.sh` → green.

## Tests
In `tests/FamilyHome.Server.Tests/DevDeviceCommandTests.cs`, with `TestServerFactory` and a test environment whose
name is `Development`:
- positive: the written certificate authenticates `GET /api/v1/info` via `SendViaProxyAsync` → 200;
- positive: a second device with the same `--account` gets the same account ID;
- negative: running again with the same name → the old certificate gets 401, the new one 200;
- negative: environment `Testing` → exit 2, no account, no file;
- negative: `--name ../x` and a missing `--name` → exit 2, no file.

## Done when
- [ ] All checks above passed; the PR is marked security-relevant.
- [ ] Owner testing: optional, run the command in the DevContainer and check the output (commands in the PR).

## Stop if
The family CA is not available in the command without changing `CertificateAuthorityProvider` or the middleware
order.

## Log
- Status history: 2026-12-09 claimed (agent) → done.
- Checks not run, with reason: the certificate was not tried through the development Caddy (real mTLS), because Caddy
  was not running in this container (port 8443 closed). The tests cover the same path via the certificate header.
- Questions and deviations:
  - Owner decision 2026-12-09: the default output directory is `~/.familyhome/dev-devices` (mode 700), not
    `.dev-devices` in the repository: `gitleaks dir` in the Security Gate scans the whole working copy, ignored files
    included, and reports every `.p12` (rule `pkcs12-file`). Nothing is suppressed; `.dev-devices/` stays in
    `.gitignore` for an explicit `--out .dev-devices`.
  - A relative `--out` is resolved against the repository root (the nearest folder with `FamilyHome.slnx`), because
    `dotnet run` starts in the project folder.
  - The replaced certificate is rejected with 403, not 401: the certificate handler answers a well-formed but unknown
    certificate with 403. The test accepts 401 or 403, like `EndpointSecurityTests`.
  - `TestServerFactory` got an `EnvironmentName` property (default `Testing`) for the Development tests.
  - When an active account with the display name exists, it is reused as is; `--role` only applies to a new account.
    Running the command again reactivates a deactivated device of that name.
  - Comments in `Program.cs` and the touched README section were translated to English.
