---
status: open             # open | in-progress | blocked | in-review | done (only the owner sets done)
branch:                  # wp/d8d53bfc-small-hardening, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: []
security_relevant: true  # certificate authority, Android component, pipeline, deployment
---

# Small hardening from the security audit: neutral CA name, receiver check, scanner digests, host filtering

## Language
Everything written into the repo is English: code, string literals, comments, documentation, commit messages, PR texts
and the log below. This also applies where surrounding files are still German. This package adds no UI texts.

## Goal
Four small, independent fixes from the security audit of 2026-12-03:
1. **N2:** Caddy sends the subject of the family CA to every TLS client. The subject gets a neutral, random name without the family name.
2. **N7:** the exported `RescheduleReceiver` ignores broadcasts other than the three expected ones.
3. **N8:** the scanner images in `security-lint.yml` are pinned by digest, and Semgrep gets a read-only mount.
4. **I6:** the server only answers for its own host name (host filtering).

Threat model rows 27 and 52; `docs/SICHERHEIT.md` Kap. 4 ("Familien-CA") and 6.3.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **CA name (N2):**
  - `FamilyCertificateAuthority.CreateNew(TimeProvider time)` loses its `familyName` parameter.
  - The subject is `CN=Device CA <8 lower-case hex characters from RandomNumberGenerator>`, without "FamilyHome" and without the family name.
  - `CertificateAuthorityProvider` no longer reads `FamilySettings`.
  - An existing CA is not replaced; this only affects new servers. Development databases must be recreated, which is why the PR mentions it. There is no production installation yet.
  - Tests that create foreign CAs simply call `CreateNew(time)` twice.
- **Receiver (N7):** `RescheduleReceiver.OnReceive` returns immediately unless `intent?.Action` is one of `Intent.ActionBootCompleted`, `Intent.ActionTimezoneChanged`, `Intent.ActionMyPackageReplaced`. The TODO stays.
- **Scanner digests (N8):** in `.github/workflows/security-lint.yml` every `docker run` image gets its digest in addition to the tag.
  - The digests were read from Docker Hub on 2026-12-03:
    - `zricethezav/gitleaks:v8.30.1@sha256:c00b6bd0aeb3071cbcb79009cb16a60dd9e0a7c60e2be9ab65d25e6bc8abbb7f`
    - `semgrep/semgrep:1.182.1@sha256:451b3d875c00dac7ed5db5293e584a07de11449a409c10b3c2d2652f429630b6`
    - `rhysd/actionlint:1.7.12@sha256:b1934ee5f1c509618f2508e6eb47ee0d3520686341fec936f3b79331f9315667`
    - `hadolint/hadolint:v2.15.1@sha256:32dac94127fd60b7b7e3fbfc65e1383b9b5e25c9bfd7b8536de7a539fe68a12d`
    - `koalaman/shellcheck:v0.11.0@sha256:61862eba1fcf09a484ebcc6feea46f1782532571a34ed51fedf90dd25f925a8d`
  - Semgrep mounts the checkout read-only (`-v "$PWD:/src:ro"`) and writes its SARIF to a second mount `-v "$RUNNER_TEMP:/out"` (`--output /out/semgrep.sarif`); the upload step reads `${{ runner.temp }}/semgrep.sarif`.
  - `scripts/security-gate.sh` is **not** changed here: PR #23 replaces its Docker calls with binaries in the image. The scanner images are pinned by tag and digest in the `FROM` lines of `.devcontainer/Dockerfile`; the digests above are the same (Semgrep is installed there with pipx, without an image).
  - `.github/workflows/devcontainer.yml` (from PR #23) compares only the tags of `security-lint.yml` and `.devcontainer/Dockerfile` and tolerates the appended digests. It runs on changes to `security-lint.yml` and must be green on the PR.
- **Host filtering (I6):** `deploy/docker-compose.yml` sets `AllowedHosts: "${FAMILYHOME_DOMAIN};localhost"` for the server.
  - `localhost` is needed because the container healthcheck calls `http://localhost:8080/health`.
  - `appsettings.json` keeps `"*"` for development.

## Out of scope
- CA rotation (open point before Phase 1), anything in `scripts/security-gate.sh`, other receivers.

## Allowed files
Only these files may be changed or created in the PR (plus this work package file itself):
- `src/FamilyHome.Server/Security/FamilyCertificateAuthority.cs` (only `CreateNew`)
- `src/FamilyHome.Server/Security/CertificateAuthorityProvider.cs` (only the call of `CreateNew`)
- `tests/FamilyHome.Server.Tests/FamilyCertificateAuthorityTests.cs`
- `tests/FamilyHome.Server.Tests/EndpointSecurityTests.cs` (only the `CreateNew` call)
- `tests/FamilyHome.Server.Tests/TestServerFactory.cs` (only the `CreateNew` call)
- `src/FamilyHome.Client.Android/Platform/Receivers.cs` (only `RescheduleReceiver.OnReceive`)
- `.github/workflows/security-lint.yml`
- `deploy/docker-compose.yml` (only `AllowedHosts`)

If anything else has to change → **stop** (see below).

## Preconditions
- [ ] All packages listed in `depends_on` are in `work/archive/`.
- [ ] Work happens in the DevContainer, `main` is up to date (`git switch main && git pull --ff-only`).
- [ ] `scripts/security-gate.sh` is green on `main` before you start.
- [ ] PR #23 (DevContainer hardening) is merged: `gh pr view 23 --json state -q .state` prints `MERGED`. Check: `grep -c 'Compares tags only' .github/workflows/devcontainer.yml` prints `1`.

## Claiming
1. `git fetch origin --prune`
2. Check whether the branch already exists: `git branch -a --list "*wp/d8d53bfc*"`, and also `gh pr list --state all --head wp/d8d53bfc-small-hardening`.
   (Do not search for the work ID in PR texts: the PR that created the package mentions it too.)
   If either finds something, or `status` is not `open` → **do not start**, tell the owner.
3. `git switch -c wp/d8d53bfc-small-hardening`
4. In the front matter, set `status: in-progress` and fill in `branch` and `assignee`.
5. `git commit -s -am "WP d8d53bfc: claimed"` and `git push -u origin HEAD`. Only the pushed branch counts as a claim.

## Steps

### Step 1: Neutral CA name
- Do: change `CreateNew` and its callers as decided.
- Do: in `FamilyCertificateAuthorityTests`, add:
  - the subject matches `^CN=Device CA [0-9a-f]{8}$`;
  - two CAs get different subjects;
  - the subject contains neither `FamilyHome` nor a family name.
- Check: all server tests green.

### Step 2: Receiver
- Do: the action check in `RescheduleReceiver.OnReceive`.
- Check: `dotnet build src/FamilyHome.Client.Android` succeeds.

### Step 3: Scanner digests and Semgrep mount
- Do: as decided. Keep the tag in front of the digest so that humans can read the version. Add the comment `# Keep tags and digests in sync with the FROM lines in .devcontainer/Dockerfile` above the first `docker run`.
- Check: `actionlint` and `zizmor` green. After pushing, the workflows "Security Lint" and "DevContainer" on the PR are green, and the Semgrep SARIF upload succeeds.

### Step 4: Host filtering
- Do: add `AllowedHosts: "${FAMILYHOME_DOMAIN:?FAMILYHOME_DOMAIN fehlt};localhost"` to the server's `environment` in `deploy/docker-compose.yml`, using the same required-variable pattern as the Caddy service.
- Check: `docker compose -f deploy/docker-compose.yml config` with a dummy `.env` (`FAMILYHOME_DOMAIN=example.invalid`, `FAMILYHOME_IMAGE=x`, `ACME_EMAIL=a@example.invalid`) renders the value. If Docker is not available in your environment, report this check as "not run".

## Checks (before the PR, all must pass)
- [ ] `scripts/security-gate.sh` is green.
- [ ] `grep -rn "CreateNew(\"" src tests` → no output.
- [ ] `git diff --name-only origin/main...HEAD` lists only allowed files.
- [ ] Every commit is signed: `for c in $(git rev-list origin/main..HEAD); do git cat-file -p "$c" | grep -q 'BEGIN SSH SIGNATURE' || echo "UNSIGNED $c"; done` → no output. After pushing, the PR shows every commit as "Verified".

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and mentions:
  - that development databases must be recreated (new CA name);
  - that self-hosters get `AllowedHosts` with the next release.

## Stop conditions
If any of the following happens, **stop immediately**: set `status: blocked`, write what you found into the log and ask the owner. Do not improvise, weaken or suppress anything:
- A commit cannot be signed. Never disable signing (`--no-gpg-sign`, `-c commit.gpgsign=false`).
- A check cannot really run in your environment. Report it as "not run" with the reason; never report it as green.
- A change outside the allowed files would be needed.
- A digest above does not match the tag any more (`docker buildx imagetools inspect` or the registry shows a different one), which means the tag was moved. Do not pick the new digest yourself.
- A command gives a different result than expected.

## Completion by the worker
1. Fill in the log, set `status: in-review`.
2. Commit with `git commit -s`, push, open a PR against `main` that references this file. Mark the PR as security-relevant.
   Fill in the PR template (`.github/pull_request_template.md`) completely; a list of commits is not a description.
3. Do not merge it yourself.

## Acceptance by the owner
On the PR branch: set `status: done`, `git mv work/wp-d8d53bfc-small-hardening.md work/archive/`, then squash-merge.

## Log (filled in by the worker)
- Date/assignee:
- PR:
- Output of the checks (shortened):
- Deviations/observations:
