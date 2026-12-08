---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/1dea44df-encrypted-backups, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [1d87ccc8]
requires: []
touches:
  - deploy/update.sh
  - deploy/.env.example
  - deploy/cloud-init.yaml
  - docs/INSTALL.md
  - docs/SICHERHEIT.md
base: e3c69a4
size: M
security_relevant: true  # backups contain all family data and the keys to the CA
---

# Encrypted off-site backups with restic, and a tested restore

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Every night the host makes a consistent backup of the database **and** the data-protection keys, encrypts it with
restic and stores it off-site (e.g. a Hetzner Storage Box over SFTP); old snapshots are pruned; a documented restore
works and is tested (`deploy/update.sh` "TODO Phase 1: encrypt backups with restic and copy them off-site";
`docs/SICHERHEIT.md` Kap. 4).

## Read first
- `deploy/update.sh` (local `pg_dump` before updates), `deploy/docker-compose.yml` (volumes `dataprotection`, `caddy-data`),
  `deploy/cloud-init.yaml` and `docs/INSTALL.md` (1d87ccc8).
- restic documentation: repositories (SFTP, S3), `backup --stdin`, `forget --prune`, `check`.

## Background and decisions
- **Tool:** restic (BSD-2-Clause) from the Ubuntu archive (`restic` package; `restic self-update` is **not** used —
  updates come through `unattended-upgrades`). If the archive version is older than 12 months, note it in the PR.
- **What:** `pg_dump -Fc` streamed into `restic backup --stdin --stdin-filename familyhome.dump`, plus the
  `dataprotection` volume (keys that decrypt the CA key and DAV passwords; without them the database backup cannot
  restore the CA) and `.env`. Not Caddy's data (certificates are re-issued).
- **Where and secrets:** `.env` gets `RESTIC_REPOSITORY` and `RESTIC_PASSWORD_FILE=/root/.familyhome-restic-password`
  (mode 600, generated at first run with `openssl rand -base64 48`). The guide tells the owner to store the password
  **off the host** (password manager): without it the backups are useless, with it they are everything.
- **When:** new script `deploy/backup.sh`, systemd timer daily 02:30 (`RandomizedDelaySec=30m`); `update.sh` calls it
  before an update instead of its local dump (the local 7-dump rotation stays as a fast rollback path, still mode 600).
- **Retention:** `forget --keep-daily 7 --keep-weekly 5 --keep-monthly 12 --prune`; `restic check --read-data-subset 5%`
  weekly.
- **Failure visibility:** the script exits non-zero and writes to the journal; the systemd unit has `OnFailure=` a tiny
  unit that writes a marker file `/var/lib/familyhome/backup-failed`; the server can later show admins a hint (listed in
  the notes, not here).
- **Restore:** `deploy/restore.sh <snapshot>` (stops the server, restores the dump into a fresh database with the owner
  role, restores the data-protection volume, starts) and a "Restore" section in the guide. Tested in step 3.

## Out of scope
- Hints in the app about failed backups; point-in-time recovery.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches`
- `deploy/backup.sh`, `deploy/restore.sh`, `deploy/systemd/familyhome-backup.service`, `.timer`,
  `deploy/systemd/familyhome-backup-failed.service` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (1d87ccc8 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: Scripts and units
- Do: `backup.sh`, `restore.sh`, units, `.env.example` entries, cloud-init installs `restic` and the timer (disabled
  until configured).
- Check: shellcheck via the security gate; `systemd-analyze verify` where available.

### Step 2: Local round trip
- Do: in the DevContainer, a local restic repository in a temp directory and the dev database: backup, change data,
  restore.
- Check: the restored database has the old data; the server starts and the CA loads (proves the data-protection keys).

### Step 3: Guide
- Do: `docs/INSTALL.md` "Backups" and "Restore" with copy-paste commands for a Hetzner Storage Box (SFTP with an SSH
  key) and for any S3; `docs/SICHERHEIT.md` Kap. 4 (what the backup contains, who must hold the password).
- Check: every command was run in step 2 or is marked "on the server only".

## Tests
Shell only; the round trip in step 2 is the test. Record its output in the log.

## Documentation to update
- `docs/INSTALL.md`, `docs/SICHERHEIT.md`: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `grep -c 'TODO Phase 1: encrypt backups' deploy/update.sh` → `0`.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and contains the round-trip log.

### Owner verification
On the test server after merging: create a Storage Box sub-account, follow "Backups" in the guide, run
`sudo systemctl start familyhome-backup` once, then `sudo restic snapshots` lists one snapshot. Store the restic
password in your password manager.

## Stop conditions (in addition to `work/README.md`)
- Restoring requires the server image to run an extra command that does not exist (ask before adding a server command).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
