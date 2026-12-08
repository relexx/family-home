---
status: done             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch: wp/d9c32f8d-dev-mtls-proxy # wp/d9c32f8d-dev-mtls-proxy, filled in when claiming
assignee: Claude Opus 5.5 # name/model of the worker, filled in when claiming
depends_on: []
requires: []
touches:
  - .devcontainer/docker-compose.yml
  - .devcontainer/devcontainer.json
  - src/FamilyHome.Server/appsettings.Development.json
  - README.md
base: c4aac23
size: S
security_relevant: true  # development environment, TLS/mTLS
---

# Development mTLS proxy (Caddy) in the DevContainer

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The phone can talk to the development server the same way it talks to production: through Caddy with mTLS, via
`adb reverse tcp:8443 tcp:8443`. Port 5080 (plain HTTP, no client certificate) stays unreachable from the phone. This is
the local setup for the device test in 628dba23 and for later enrollment tests.

## Read first
- `deploy/Caddyfile` and the `caddy` service in `deploy/docker-compose.yml` (image, `client_auth`, header handling).
- `.devcontainer/docker-compose.yml` (service `workspace`, volumes) and `.devcontainer/devcontainer.json`
  (`forwardPorts`, `portsAttributes`).
- `src/FamilyHome.Server/Security/CertificateAuthorityProvider.cs` (`CaExportPath`, `TrustedProxyNetworks`).
- README, section "Auf dem Handy testen" (the paragraph that starts with "The phone reaches the development server only through adb").
- `docs/SICHERHEIT.md` Kap. 8 (DevContainer, egress firewall).

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Service `caddy`** in `.devcontainer/docker-compose.yml`: the same pinned image as `deploy/docker-compose.yml`
  (`caddy:2.11.9@sha256:4851e54a46b206517c574821bb5cc67f170d2156041e9fbc4c9193b45e84a75b`), `network_mode: service:workspace`
  (so it listens on `localhost:8443` of the workspace container), the dev Caddyfile mounted read-only, and one shared
  named volume through which the server's exported family CA reaches Caddy.
- **`.devcontainer/Caddyfile.dev`** (new): `tls internal`, listening on `:8443`, the same `client_auth` and header handling
  as `deploy/Caddyfile` (trusted CA from the shared volume, client certificate header to the server, removal of incoming
  copies of that header), the same `@public` matcher, and `reverse_proxy localhost:5080`. A header comment says it
  mirrors `deploy/Caddyfile` and must be kept in sync.
- **Server, Development only** (`appsettings.Development.json`): `Security:CaExportPath` points into the shared volume;
  `Security:TrustedProxyNetworks` is `["127.0.0.1/32"]`.
- **Port forwarding:** `devcontainer.json` gets `8443` in `forwardPorts` and `"8443": { "label": "Caddy (mTLS, dev)" }` in
  `portsAttributes`. Since PR #23 the container uses the adb server on the host, so `adb reverse` points to
  `localhost:8443` of the host; VS Code forwards it there, only to `localhost`.
- **Firewall:** Caddy needs no outbound connection (`tls internal`), so the egress firewall stays unchanged.
- **README** (developer section): replace the paragraph that starts with "The phone reaches the development server only
  through adb" with the rule from the security audit (2026-12-03, finding N11): VS Code forwards ports only to
  `localhost`, never to the LAN; the phone reaches the server only through the dev Caddy (mTLS) via
  `adb reverse tcp:8443 tcp:8443`; port 5080 is never reachable from the phone or the network. Then the steps: start the
  server, start Caddy (it starts with the container), install Caddy's local root CA on the phone (how to get it out of
  the Caddy data directory), run `adb reverse`.

## Out of scope
- The app side (628dba23); the Android network security config; production Caddy.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`docker-compose.yml`: only the `caddy` service and one volume; `devcontainer.json`:
  only port 8443; `README.md`: only the developer section "Auf dem Handy testen")
- `.devcontainer/Caddyfile.dev` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met.
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'The phone reaches the development server only through adb' README.md` → `1`;
      `grep -c 'caddy:2.11.9@sha256:4851e54a46b206517c574821bb5cc67f170d2156041e9fbc4c9193b45e84a75b' deploy/docker-compose.yml` → `1`;
      `grep -c '"forwardPorts"' .devcontainer/devcontainer.json` → `1`.

## Steps

### Step 1: Caddy service and dev Caddyfile
- Do: as decided.
- Check: the `@public` paths and the `client_auth` block in `Caddyfile.dev` equal those in `deploy/Caddyfile`
  (`diff <(grep -A6 'client_auth' deploy/Caddyfile) <(grep -A6 'client_auth' .devcontainer/Caddyfile.dev)` shows only
  path differences of the CA file); the image line equals the one in `deploy/docker-compose.yml`.

### Step 2: Server configuration and port forwarding
- Do: as decided.
- Check: `jq . src/FamilyHome.Server/appsettings.Development.json` parses; `grep -n 8443 .devcontainer/devcontainer.json`
  shows both entries.

### Step 3: README
- Do: as decided.
- Check: `grep -c 'adb reverse tcp:8443 tcp:8443' README.md` → at least `1`; `grep -c 'adb reverse tcp:5080' README.md` → `0`.

## Tests
None automated: this is development configuration. The owner verification below is the test, including the negative case.

## Documentation to update
- `README.md`: as decided.
- `docs/SICHERHEIT.md` Kap. 8: none; the egress firewall does not change.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green, including the DevContainer workflow.
- [ ] The PR is marked security-relevant (development environment) and says that the container must be rebuilt.

### Owner verification
After rebuilding the DevContainer and starting the server:
- `curl -sk https://localhost:8443/api/v1/info` → rejected (no client certificate); `curl -sk https://localhost:8443/health`
  is not public either (only the `@public` paths are).
- `curl -sk https://localhost:8443/.well-known/assetlinks.json` reaches the server.
- On the host: port 8443 is bound only to `localhost` (`ss -ltn | grep 8443`).

## Stop conditions (in addition to `work/README.md`)
- Caddy needs an outbound connection or the firewall would have to be changed.
- The dev Caddyfile cannot mirror the production `client_auth` handling.

## Log (filled in by the worker)
- Status history:
  - 2026-12-07 in-progress Claude Opus 5.5
  - 2026-12-07 in-review Claude Opus 5.5
  - 2026-12-08 done owner (PR #73 merged; archived afterwards on work-package-management)
- Assignee and model: Claude Opus 5.5 (claude-opus-5-5), Claude Code in the DevContainer
- PR: https://github.com/relexx/family-home/pull/73
- Time spent: about 30 minutes
- Output of the checks (shortened):
  - Claiming: status open, no deps, no branch, no PR, nothing in progress with overlapping `touches`; anchors → `1`, `1`, `1`.
  - Step 1: `diff <(grep -A6 'client_auth' deploy/Caddyfile) <(grep -A6 'client_auth' .devcontainer/Caddyfile.dev)` →
    no difference at all (Caddy mounts the CA at the same path `/ca/family-ca.crt`); `@public` lines identical; image
    lines identical.
  - Step 2: `jq .` parses; `grep -n 8443 .devcontainer/devcontainer.json` → `forwardPorts` and `portsAttributes`.
  - Step 3: `adb reverse tcp:8443 tcp:8443` → `2`; `adb reverse tcp:5080` → `0`.
  - Completion: `scripts/security-gate.sh` → "Security Gate bestanden."; diff lists only allowed files; all commits
    signed and signed off.
- Checks not run, with reason: there is no Docker and no Caddy binary in the DevContainer, so neither
  `docker compose config` nor `caddy validate` could run; everything under "Owner verification" is untested.
- Questions to the owner: none
- Deviations/observations:
  - **Shared volume as tmpfs owned by uid 1000:** a new named volume belongs to root, but the dev server runs as
    `vscode` and must write the CA into it (the Dockerfile, which creates the other user-owned volume directories, is
    not an allowed file). The volume `dev-ca-export` therefore uses the local driver with
    `type: tmpfs, o: uid=1000,gid=1000,mode=0755`. The server re-exports the CA on every start, so losing it on a
    container restart is harmless. Mounted at `/familyhome-ca` in the workspace and read-only at `/ca` in Caddy.
  - The workspace service got one volume line for that mount (needed for "one shared named volume").
  - **Caddy restarts until the CA exists** (`restart: unless-stopped`): it starts with the container, before the dev
    server has exported the CA, and cannot load its trust pool until then.
  - `admin off` is essential here: Caddy shares the workspace's network namespace, so its admin API on
    `localhost:2019` would otherwise be reachable by the container user. `skip_install_trust` avoids a pointless
    attempt to install the local root CA in the container.
  - Site address `localhost:8443` instead of a bare `:8443`: `tls internal` needs a name to issue a certificate for;
    with `adb reverse` the phone connects to `localhost`.
  - The production HSTS header is left out in dev (HSTS for `localhost` would stick in browsers); `-Server` is kept.
  - **The DevContainer must be rebuilt:** before that, `/familyhome-ca` does not exist and the dev server cannot export
    the CA (`Security:CaExportPath` is set for Development now).
  - Caddy's local CA lives in the image's anonymous `/data` volume; it survives restarts but not a recreated container,
    so the phone needs the new root CA after a rebuild (README step 3).
