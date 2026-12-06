---
status: open             # open | in-progress | blocked | in-review | done (only the owner sets done)
branch:                  # wp/d8d53bfc-small-hardening, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: []
requires: []
touches:
  - src/FamilyHome.Server/Security/FamilyCertificateAuthority.cs
  - src/FamilyHome.Server/Security/CertificateAuthorityProvider.cs
  - tests/FamilyHome.Server.Tests/FamilyCertificateAuthorityTests.cs
  - tests/FamilyHome.Server.Tests/EndpointSecurityTests.cs
  - tests/FamilyHome.Server.Tests/TestServerFactory.cs
  - src/FamilyHome.Client.Android/Platform/Receivers.cs
  - .github/workflows/security-lint.yml
  - deploy/docker-compose.yml
base: c4aac23
size: M
security_relevant: true  # certificate authority, Android component, pipeline, deployment
---

# Small hardening from the security audit: neutral CA name, receiver check, scanner digests, host filtering

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Four small, independent fixes from the security audit of 2026-12-03:
1. **N2:** Caddy sends the subject of the family CA to every TLS client. The subject gets a neutral, random name
   without the family name.
2. **N7:** the exported `RescheduleReceiver` ignores broadcasts other than the three expected ones.
3. **N8:** the scanner images in `security-lint.yml` are pinned by digest, and Semgrep gets a read-only mount.
4. **I6:** the server only answers for its own host name (host filtering).

Threat model rows 27 and 52; `docs/SICHERHEIT.md` Kap. 4 ("Familien-CA") and 6.3.

## Read first
- `src/FamilyHome.Server/Security/FamilyCertificateAuthority.cs` (`CreateNew`, `Sanitize`) and its callers.
- `tests/FamilyHome.Server.Tests/FamilyCertificateAuthorityTests.cs`: the existing test style.
- `src/FamilyHome.Client.Android/Platform/Receivers.cs`: both receivers.
- `.github/workflows/security-lint.yml` and the `FROM` lines at the top of `.devcontainer/Dockerfile`.
- `deploy/docker-compose.yml`: the `server` service and how the Caddy service requires `FAMILYHOME_DOMAIN`.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **CA name (N2):**
  - `FamilyCertificateAuthority.CreateNew(TimeProvider time)` loses its `familyName` parameter.
  - The subject is `CN=Device CA <8 lower-case hex characters from RandomNumberGenerator>`, without "FamilyHome" and
    without the family name.
  - `CertificateAuthorityProvider` no longer reads `FamilySettings` for this.
  - An existing CA is not replaced; this only affects new servers. Development databases must be recreated (mention it
    in the PR). There is no production installation yet.
  - Tests that need a foreign CA simply call `CreateNew(time)` twice.
- **Receiver (N7):** `RescheduleReceiver.OnReceive` returns immediately unless `intent?.Action` is one of
  `Intent.ActionBootCompleted`, `Intent.ActionTimezoneChanged`, `Intent.ActionMyPackageReplaced`. The existing TODO stays.
  The other receiver in the file is not changed.
- **Scanner digests (N8):** in `.github/workflows/security-lint.yml`, every `docker run` image gets its digest after the
  tag (`image:tag@sha256:…`; the tag stays for humans). The digests, read from Docker Hub on 2026-12-03, are:
  - `zricethezav/gitleaks:v8.30.1@sha256:c00b6bd0aeb3071cbcb79009cb16a60dd9e0a7c60e2be9ab65d25e6bc8abbb7f`
  - `semgrep/semgrep:1.182.1@sha256:451b3d875c00dac7ed5db5293e584a07de11449a409c10b3c2d2652f429630b6`
  - `rhysd/actionlint:1.7.12@sha256:b1934ee5f1c509618f2508e6eb47ee0d3520686341fec936f3b79331f9315667`
  - `hadolint/hadolint:v2.15.1@sha256:32dac94127fd60b7b7e3fbfc65e1383b9b5e25c9bfd7b8536de7a539fe68a12d`
  - `koalaman/shellcheck:v0.11.0@sha256:61862eba1fcf09a484ebcc6feea46f1782532571a34ed51fedf90dd25f925a8d`

  The four non-Semgrep digests are identical to the `FROM` lines in `.devcontainer/Dockerfile` (checked by the author on
  `base`). Above the first `docker run`, add the comment
  `# Keep tags and digests in sync with the FROM lines in .devcontainer/Dockerfile`.
  - Semgrep mounts the checkout read-only (`-v "$PWD:/src:ro"`) and writes its SARIF to a second mount
    `-v "$RUNNER_TEMP:/out"` (`--output /out/semgrep.sarif`); the upload step reads `${{ runner.temp }}/semgrep.sarif`.
  - `scripts/security-gate.sh` is **not** changed: it uses the binaries in the DevContainer image.
  - `.github/workflows/devcontainer.yml` compares only the tags and tolerates the digests; it runs on changes to
    `security-lint.yml` and must be green on the PR.
- **Host filtering (I6):** the `server` service in `deploy/docker-compose.yml` gets
  `AllowedHosts: "${FAMILYHOME_DOMAIN:?FAMILYHOME_DOMAIN fehlt};localhost"`, the same required-variable pattern as
  elsewhere in the file. `localhost` is needed because the container health check calls `http://localhost:8080/health`.
  `appsettings.json` keeps `"*"` for development.

## Out of scope
- CA rotation (open point before Phase 1), anything in `scripts/security-gate.sh`, other receivers.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- `src/FamilyHome.Server/Security/FamilyCertificateAuthority.cs` (only `CreateNew`)
- `src/FamilyHome.Server/Security/CertificateAuthorityProvider.cs` (only the call of `CreateNew`)
- `tests/FamilyHome.Server.Tests/FamilyCertificateAuthorityTests.cs`
- `tests/FamilyHome.Server.Tests/EndpointSecurityTests.cs` (only the `CreateNew` call)
- `tests/FamilyHome.Server.Tests/TestServerFactory.cs` (only the `CreateNew` call)
- `src/FamilyHome.Client.Android/Platform/Receivers.cs` (only `RescheduleReceiver.OnReceive`)
- `.github/workflows/security-lint.yml`
- `deploy/docker-compose.yml` (only `AllowedHosts`)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met.
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'CreateNew(string familyName' src/FamilyHome.Server/Security/FamilyCertificateAuthority.cs` → `1`;
      `grep -c 'Compares tags only' .github/workflows/devcontainer.yml` → `1`;
      `grep -c 'semgrep/semgrep:1.182.1 ' .github/workflows/security-lint.yml` → `1`.
- [ ] The four non-Semgrep digests above still equal the `FROM` lines: `grep -c '<digest>' .devcontainer/Dockerfile` → `1` for each.

## Steps

### Step 1: Neutral CA name
- Do: change `CreateNew` and its callers as decided.
- Check: `grep -rn 'CreateNew("' src tests` → no output; all server tests green.

### Step 2: Receiver
- Do: the action check in `RescheduleReceiver.OnReceive`.
- Check: `dotnet build src/FamilyHome.Client.Android` succeeds without new warnings.

### Step 3: Scanner digests and Semgrep mount
- Do: as decided under "Scanner digests (N8)".
- Check: `actionlint` and `zizmor` green. After pushing, the workflows "Security Lint" and "DevContainer" on the PR are
  green, and the Semgrep SARIF upload succeeds.

### Step 4: Host filtering
- Do: as decided under "Host filtering (I6)".
- Check: `grep -n 'AllowedHosts' deploy/docker-compose.yml` shows exactly the decided value in the `server` service.
  There is no Docker in the DevContainer, so `docker compose config` is not run; the owner checks it (see below).

## Tests
- `tests/FamilyHome.Server.Tests/FamilyCertificateAuthorityTests.cs`:
  - positive: the subject matches `^CN=Device CA [0-9a-f]{8}$`.
  - negative: two CAs get different subjects; the subject contains neither `FamilyHome` nor a family name.
- Receiver, workflow and compose changes: no automated test possible in this repo; the build, the CI runs and the
  owner verification cover them.

## Documentation to update
- none: `docs/SICHERHEIT.md` already describes the target state; the threat model rows stay as they are.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `grep -rn 'CreateNew("' src tests` → no output.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green, including "Security Lint" and "DevContainer".
- [ ] The PR is marked security-relevant and mentions that development databases must be recreated (new CA name) and
      that self-hosters get `AllowedHosts` with the next release.

### Owner verification
- On a machine with Docker: `docker compose -f deploy/docker-compose.yml config` with a dummy `.env`
  (`FAMILYHOME_DOMAIN=example.invalid`, `FAMILYHOME_IMAGE=x`, `ACME_EMAIL=a@example.invalid`) renders
  `AllowedHosts: example.invalid;localhost` for the server.

## Stop conditions (in addition to `work/README.md`)
- A digest above does not match its tag any more (the registry shows a different one), which means the tag was moved.
  Do not pick the new digest yourself.

## Log (filled in by the worker)
- Status history:
- Assignee and model:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
