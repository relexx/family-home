---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/1d87ccc8-hetzner-test-server, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: []
requires: []
touches:
  - deploy/.env.example
  - docs/SICHERHEIT.md
base: e3c69a4
size: M
security_relevant: true  # host hardening, deployment
---

# Test server on Hetzner: cloud-init and installation guide

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The owner can create the test server `familyho.me` on Hetzner Cloud (CAX11, Arm64; fallback CPX02) with Ubuntu 26.04 by
pasting one cloud-init file, then follows a short guide to DNS, the first start and the setup code. The same guide is
the general self-hosting guide (`docs/INSTALL.md`). Nothing runs remotely from this package: the worker writes files and
tests them locally; the owner runs them (owner decision).

## Read first
- `deploy/docker-compose.yml`, `deploy/update.sh`, `deploy/.env.example`, `deploy/Caddyfile`, `deploy/db-init/`.
- `docs/SICHERHEIT.md` Kap. 3 (network), 5.2 (server updates, host: `.env` root 600, `unattended-upgrades`, docker group).
- Hetzner Cloud documentation on cloud-init ("user data") and firewalls.

## Background and decisions
- **Files:** `deploy/cloud-init.yaml` (new) and `docs/INSTALL.md` (new, English). No secrets in either: passwords are
  generated **on the host** at first boot.
- **cloud-init does:**
  - packages from the Ubuntu archive only: `docker.io`, `docker-compose-v2`, `unattended-upgrades`, `ufw`, `git`, `curl`,
    `jq` — no third-party apt repositories (fewer trust roots; security updates through `unattended-upgrades`).
  - `cosign`: the release binary for the host's architecture, version and SHA-256 **pinned in the file** (the worker
    looks up the newest stable release and both checksums on the day of work); the checksum is verified with
    `sha256sum -c` before installing to `/usr/local/bin`; boot fails loudly on mismatch.
  - SSH: key only (`PasswordAuthentication no`, `PermitRootLogin prohibit-password`, `KbdInteractiveAuthentication no`)
    in a drop-in under `/etc/ssh/sshd_config.d/`; the owner's key comes from the Hetzner project (not in the file).
  - `ufw`: deny incoming by default; allow 22/tcp, 80/tcp, 443/tcp; the guide additionally recommends a Hetzner Cloud
    Firewall with the same rules and SSH limited to the owner's IP if possible.
  - Checks out the repository into `/opt/familyhome` (sparse: `deploy/` only) at the **latest release tag**; the repo has
    no release yet (checked 2026-12-08), so until the first release it uses `main` and the guide says so,
    copies `.env.example` to `.env` (root, mode 600), fills the three PostgreSQL passwords with `openssl rand -base64 48`
    (URL-safe characters only, as the connection string requires), leaves `FAMILYHOME_DOMAIN` and `ACME_EMAIL` as
    placeholders for the owner.
  - Installs a systemd service + timer `familyhome-update` (daily at a random time between 03:00 and 05:00,
    `RandomizedDelaySec`) running `deploy/update.sh`; **disabled** until the owner has set the domain (the guide enables
    it).
  - `unattended-upgrades` with automatic reboot at 04:30 if required.
- **Guide `docs/INSTALL.md`:** prerequisites (domain, Hetzner account), create the server (type, image, IPv4+IPv6,
  SSH key, paste cloud-init, firewall), DNS A/AAAA records for the domain, SSH in, edit `.env` (domain, e-mail), run
  `sudo ./update.sh` once, enable the timer, get the setup code
  (`docker compose exec server dotnet FamilyHome.Server.dll setup-code`), then the app. A section "What runs where and
  why" (Caddy only public entry, the server and DB on internal networks), "Updating" (automatic, signed), "If something
  goes wrong" (logs, rollback), and the warning that members of the `docker` group are effectively root.
  Every command in the guide is copy-paste ready (owner hand-off format).
- **Ubuntu 26.04 specifics:** if a package name differs in 26.04 (e.g. the compose plugin), the worker checks the
  Ubuntu package index and notes it.

## Out of scope
- Backups (1dea44df), staged rollout (26e5d124), landing page and demo (later, owner decision).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`.env.example`: only comments pointing to the guide; `docs/SICHERHEIT.md`: only
  Kap. 5.2 "Host" one sentence pointing to the guide)
- `deploy/cloud-init.yaml`, `deploy/systemd/familyhome-update.service`, `deploy/systemd/familyhome-update.timer`,
  `docs/INSTALL.md` (new)
- `README.md` (only a link to the guide)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met.
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: cloud-init and systemd units
- Do: as decided.
- Check: `cloud-init schema --config-file deploy/cloud-init.yaml` (install `cloud-init` in a throwaway container if the
  DevContainer lacks it) → valid; `systemd-analyze verify` on the units (in a container with systemd, or note "not
  available"); shellcheck on any inline scripts copied to a file.

### Step 2: Local dry run
- Do: run the cloud-init `runcmd` parts in an `ubuntu:26.04` container (without systemd and Docker-in-Docker parts) to
  check the password generation, file modes and the checkout.
- Check: `.env` has mode 600, three non-empty, distinct passwords, placeholders for domain and e-mail.

### Step 3: Guide
- Do: `docs/INSTALL.md`, link in `README.md`.
- Check: every command in the guide was run once in the dry run or is marked "on the server only".

## Tests
No .NET tests. The checks above; `scripts/security-gate.sh` (yaml and shell linters) must be green.

## Documentation to update
- `docs/INSTALL.md` (new), `docs/SICHERHEIT.md` Kap. 5.2.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `grep -nE 'password|secret|token' deploy/cloud-init.yaml` → only generated values and comments, no literal secrets.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant (deployment) and contains the owner's step-by-step script.

### Owner verification
Follow `docs/INSTALL.md` for `familyho.me`: create the CAX11 with the cloud-init file, set DNS, SSH in, edit `.env`,
`sudo ./update.sh`. Expected: `https://familyho.me/api/v1/info` answers `401` or a TLS client-certificate request
(not a Caddy error page), and the setup code command prints a code.

## Stop conditions (in addition to `work/README.md`)
- No signed release image exists on GHCR yet (`docker pull` in the dry run fails): finish the files, note it, and the
  owner must publish a release first (say so in the PR).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
