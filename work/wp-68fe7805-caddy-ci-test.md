---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/68fe7805-caddy-ci-test, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: []
requires:
  - "PR #80 merged (Caddy @device matcher fix)"
touches:
  - .github/workflows/ci.yml
  - docs/SICHERHEIT.md
base: 566e3ae
size: S
security_relevant: true  # pipeline, reverse proxy / mTLS
---

# Behaviour test of both Caddyfiles in CI

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
A CI job starts the pinned Caddy image with `deploy/Caddyfile` and with `.devcontainer/Caddyfile.dev` and checks with
real requests what Caddy lets through: without a client certificate only the public paths, with a device certificate
everything, a forged `X-Client-Cert` never. A Caddy update or a Caddyfile change that breaks the mTLS layer then fails
CI instead of going unnoticed. Reason: the `@device` matcher matched every request for months (fixed in PR #80); no
test could see it.

## Read first
- `deploy/Caddyfile` and `.devcontainer/Caddyfile.dev` (after PR #80): `client_auth`, `@public`, `@device`, `abort`.
- `deploy/docker-compose.yml` and `.devcontainer/docker-compose.yml`: the `caddy` service (image line, mounts).
- `.github/workflows/ci.yml`: job structure, harden-runner, checkout with `persist-credentials: false`, `permissions`.
- `scripts/test-update-backup.sh`: the style of an existing test script (header comment, `set -euo pipefail`,
  temporary directory with `trap`, exits non-zero on the first failed assertion).
- PR #80 and its comment https://github.com/relexx/family-home/pull/80#issuecomment-7501951029: the request matrix.

## Background and decisions
- **New script `scripts/test-caddy.sh`**, run by a new job in `ci.yml`. It needs Docker, so it runs on the CI runner
  (and on the owner's host), **not** in the DevContainer (there is no Docker there by design, SICHERHEIT.md Kap. 8).
  The script fails with a clear message if `docker` is missing.
- **Image:** the script reads the Caddy image line (`caddy:<tag>@sha256:<digest>`) from `deploy/docker-compose.yml`
  and fails if `.devcontainer/docker-compose.yml` names a different one. No second place pins the image, so Dependabot
  updates stay the single source. No other image is used: the upstream stub is the same Caddy image.
- **Test certificates** are made at runtime with `openssl` in the temporary directory and deleted afterwards; nothing
  is committed. Three of them: a test family CA (P-256, `basicConstraints=critical,CA:TRUE`), a device certificate
  from it (`extendedKeyUsage=clientAuth`), and a certificate with clientAuth from a second, foreign CA.
- **Upstream stub:** a second container of the Caddy image whose only site answers every request with status 200 and
  the body `cert=[<value of X-Client-Cert>]` (placeholder `{http.request.header.X-Client-Cert}`). With it the script
  sees exactly which header reached the "server".
- **Production file, unchanged:** `deploy/Caddyfile` is mounted read-only as `/etc/caddy/Caddyfile`, the test CA as
  `/ca/family-ca.crt`; environment `FAMILYHOME_DOMAIN=localhost` and `ACME_EMAIL=ci@example.invalid`. For `localhost`
  Caddy issues an internal certificate and makes no ACME connection (verified with v2.11.9). The stub runs under the
  network alias `server` on port 8080 in a dedicated Docker network, so `reverse_proxy server:8080` reaches it. Caddy's
  443 is published only on `127.0.0.1` (any free high port).
- **Dev file, unchanged:** `.devcontainer/Caddyfile.dev` is mounted the same way. Like in the DevContainer, Caddy shares
  the network namespace of the stub (`--network container:<stub>`); the stub listens on port 5080 there. Publish
  `127.0.0.1:<port>:8443` on the stub container.
- **Request matrix** (each for both files; `curl -sk`, `000` means Caddy aborted or the handshake failed). Expected:

| Request | Expected |
|---|---|
| `/api/v1/info`, no client certificate | `000` |
| `/health`, no client certificate | `000` |
| `/api/v1/info` with header `X-Client-Cert: FORGED`, no client certificate | `000` |
| `/.well-known/assetlinks.json` with header `X-Client-Cert: FORGED` | `200`, body `cert=[]` |
| `/api/v1/join` with the device certificate | `200`, body `cert=[]` |
| `/api/v1/info` with the device certificate | `200`, body `cert=[<DER of the device certificate, base64>]` |
| `/api/v1/info` with the device certificate and header `X-Client-Cert: FORGED` | `200`, same body as the line above |
| `/api/v1/info` with the foreign certificate | `000` |

- The author ran this matrix locally with the release binary of Caddy v2.11.9 against `deploy/Caddyfile` of PR #80
  (all rows as expected) and of `main` before PR #80 (rows 1–3 gave `200`): the test tells the two apart.
- **Readiness:** before the matrix, wait (bounded, e.g. 30 s) until `/.well-known/assetlinks.json` answers; on timeout
  print `docker logs` of both containers and fail.
- **Cleanup:** a `trap` removes the containers, the network and the temporary directory, also on failure. Container
  and network names carry a random suffix so parallel runs do not collide.
- **CI job:** name `caddy`, display name `Caddy mTLS behaviour`, `runs-on: ubuntu-24.04`, `permissions: contents: read`,
  harden-runner first (same pinned SHA and `egress-policy: audit` as the other jobs), checkout with
  `persist-credentials: false`, then `bash scripts/test-caddy.sh`. No new action.
- **Required check:** the owner adds the new check to the ruleset "main schützen" (Owner verification); the worker
  cannot change repository settings.

## Out of scope
- Changing either Caddyfile (if a row fails against the current files: stop condition).
- Allow-list egress policy for harden-runner (Phase 2, SICHERHEIT.md Kap. 6.1).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- `scripts/test-caddy.sh` (new)
- `.github/workflows/ci.yml` (only: the new job)
- `docs/SICHERHEIT.md` (only: Kap. 6.2, the `ci.yml` row)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (status, `depends_on`, nobody else, `touches`).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] PR #80 is merged: `grep -c 'vars_regexp {http.request.tls.client.certificate_der_base64}' deploy/Caddyfile .devcontainer/Caddyfile.dev` → `1` per file.
- [ ] Anchor checks: `grep -c '^  android:$' .github/workflows/ci.yml` → `1`;
      `grep -c '^| `ci.yml` | PR, Push |' docs/SICHERHEIT.md` → `1`;
      `grep -c 'image: caddy:' deploy/docker-compose.yml .devcontainer/docker-compose.yml` → `1` per file.

## Steps

### Step 1: Test script
- Do: write `scripts/test-caddy.sh` as decided: header comment (what it tests, that it needs Docker, how to run it),
  image from `deploy/docker-compose.yml` with the equality check against the DevContainer compose file, certificates,
  stub, both Caddy setups, the request matrix, readiness wait, cleanup. Print one line per row (`ok`/`FAIL`, file,
  request, expected, got) and exit non-zero if any row failed (run all rows first, so one run shows everything).
- Check: `shellcheck scripts/test-caddy.sh` → no output. `bash scripts/test-caddy.sh` in the DevContainer → exits
  non-zero with the message that Docker is missing (it cannot run there). The real run is the CI job of step 2.

### Step 2: CI job
- Do: add the job `caddy` to `ci.yml` as decided.
- Check: `scripts/security-gate.sh` green (it runs actionlint and zizmor on the workflow). After pushing: the job
  `Caddy mTLS behaviour` on the PR is green and its log shows all 16 rows `ok`.
- Negative check (mandatory): in one commit, temporarily make the script expect `200` for row 1; push; the job must
  fail with `FAIL` for row 1 on both files. Then undo it with `git revert` (a new commit, no force push) and push again.
  Do not touch the Caddyfiles for this. Record the links of the failing and the green run in the log.

### Step 3: Documentation
- Do: in `docs/SICHERHEIT.md` Kap. 6.2, extend the `ci.yml` row with: behaviour test of both Caddyfiles with the pinned
  Caddy image (`scripts/test-caddy.sh`: only public paths without a device certificate, forged `X-Client-Cert` never
  reaches the server).
- Check: `grep -c 'test-caddy.sh' docs/SICHERHEIT.md` → `1`.

## Tests
The script is the test. Positive rows (device certificate reaches the server with its own DER) and negative rows
(no certificate, forged header, foreign CA) are in the matrix. The deliberate failure in step 2 proves that the job
can fail.

## Documentation to update
- `docs/SICHERHEIT.md` Kap. 6.2: the `ci.yml` row (step 3).

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] The job `Caddy mTLS behaviour` is green on the last commit, with 16 `ok` rows.
- [ ] The failing run of the negative check is linked in the log.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant (pipeline) and asks the owner to add `Caddy mTLS behaviour` as a required check.

### Owner verification
- After merging: GitHub → Settings → Rules → Rulesets → "main schützen" → Required status checks → add
  `Caddy mTLS behaviour`. Check: open any new PR; the check is listed as required.
- Optional on the host (Docker available): `bash scripts/test-caddy.sh` → 16 rows `ok`, exit code 0.

## Stop conditions (in addition to `work/README.md`)
- A row fails against the unchanged Caddyfiles of `main` (that is a finding in the proxy configuration, not in the test).
- Caddy tries to reach the internet (ACME) for `localhost`, or the job would need a second image or a new action.

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
