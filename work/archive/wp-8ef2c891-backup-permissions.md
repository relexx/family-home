---
status: done             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch: wp/8ef2c891-backup-permissions # wp/8ef2c891-backup-permissions, filled in when claiming
assignee: Claude Opus 5.5 # name/model of the worker, filled in when claiming
depends_on: []
requires: []
touches:
  - deploy/update.sh
base: c4aac23
size: S
security_relevant: true  # deployment, plaintext backups of family data
---

# Backups of `update.sh`: readable only by root, rotated

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
`deploy/update.sh` writes an unencrypted `pg_dump` of all family data before every update. Today the directory and the
dumps get the default `umask` (usually readable by every user on the host), and old dumps are never deleted. After this
package the backup directory is `700`, every dump is `600`, and only the newest 7 dumps are kept.

Background: security audit of 2026-12-03 (finding M5), threat model row 28, `docs/SICHERHEIT.md` Kap. 4 ("Backups").

## Read first
- `deploy/update.sh`: the whole script; note where the dump is written and how the file name is built.
- `docs/SICHERHEIT.md` Kap. 4, section "Backups".
- `scripts/security-gate.sh`: how ShellCheck is run over `*.sh` (your new test script is checked too).

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- `umask 077` directly after `set -euo pipefail`. That covers the dump and any other file the script creates.
- The directory is created with mode `700` (`install -d -m 700`), and the mode is enforced again with `chmod 700`,
  because an existing directory from older versions keeps its mode.
- Existing dumps from older versions are tightened once on every run to `600`; no error if there is none.
- **Rotation:** after a successful dump, keep the 7 newest `backups/familyhome-*.dump` and delete the rest.
  - The file names contain the timestamp `YYYYmmdd-HHMMSS`, so sorting by name is sorting by time. Do not parse `ls`
    output; collect the files with a bash glob into an array, sort it, and remove the older entries with `rm --`.
  - Rotation runs only after the new dump was written successfully, never before.
- Encrypted off-site backups (restic) stay Phase 1 and are out of scope.

## Out of scope
- restic, backup of the Data Protection keys, restore tests, the staged rollout (Phase 1).
- Any other change to the update logic.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- `deploy/update.sh`
- `scripts/test-update-backup.sh` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met.
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor check: `grep -c 'alte lokale Dumps rotieren' deploy/update.sh` → `1`.

## Steps

### Step 1: Permissions and rotation in `update.sh`
- Do: implement the decisions above. Replace the TODO comment that ends with `alte lokale Dumps rotieren` by exactly
  `# TODO Phase 1: encrypt backups with restic and copy them off-site`.
- Check: `shellcheck deploy/update.sh` → no output.

### Step 2: Test with stubbed commands
- Do: write `scripts/test-update-backup.sh`. It runs `update.sh` without Docker and without touching the real
  `deploy/` directory:
  - It works in a temporary directory (removed on exit, also on failure) with a copy of `update.sh` and a minimal `.env`.
  - It puts stub commands first in `PATH`: a fake `docker` (prints a fake image digest for `image inspect`, writes some
    bytes to stdout for `compose exec`, reports `healthy` for `inspect`) and a fake `date` that prints the value of the
    environment variable `FAKE_TS` when called with `+%Y%m%d-%H%M%S` and otherwise calls the real `date`.
  - It runs `update.sh` 9 times with a different fake digest and `FAKE_TS` values `20260101-000001` … `20260101-000009`.
  - It exits non-zero with a clear message on the first failed assertion (see "Tests").
- Check: `bash scripts/test-update-backup.sh` → exit code 0; `shellcheck scripts/test-update-backup.sh` → no output.

## Tests
In `scripts/test-update-backup.sh`, after the 9 runs:
- positive: `backups` has mode `700`; every dump has mode `600`; exactly 7 dumps remain, and they are the ones for
  `…000003` to `…000009`.
- negative (prove the test can fail): before the runs, create `backups/` with mode `755` and one old dump with mode `644`;
  after the first run both must be tightened. Then, as a manual check only (not committed), comment out the rotation in
  your copy of `update.sh` and confirm the test fails; record the result in the log.

## Documentation to update
- none: `docs/SICHERHEIT.md` Kap. 4 already describes root-only, rotated backups as the target; the PR text tells
  self-hosters what changes.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `bash scripts/test-update-backup.sh` passes.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and tells self-hosters that existing dumps are tightened and old ones deleted
      on the next update.

### Owner verification
None.

## Stop conditions (in addition to `work/README.md`)
- The test cannot be written without changing the behaviour of `update.sh` beyond the decisions above.

## Log (filled in by the worker)
- Status history:
  - 2026-12-07 in-progress Claude Opus 5.5
  - 2026-12-07 in-review Claude Opus 5.5
  - 2026-12-07 done owner (PR merged; archived afterwards by Claude Opus 5.5 on work-package-management)
- Assignee and model: Claude Opus 5.5 (claude-opus-5-5), Claude Code in the DevContainer
- PR: https://github.com/relexx/family-home/pull/68
- Time spent: about 20 minutes
- Output of the checks (shortened):
  - Claiming: status open, no branch, no PR, nothing in progress with overlapping `touches`; `main` 2 commits ahead of
    `base` (#64, #65); anchor → `1`.
  - Step 1: `shellcheck deploy/update.sh` → no output.
  - Step 2: `bash scripts/test-update-backup.sh` → exit 0 ("existing directory and dump tightened on the first run",
    "backups/ is 700, every dump is 600", "exactly the 7 newest dumps remain"); `shellcheck` → no output.
  - Completion: `scripts/security-gate.sh` → "Security Gate bestanden."; diff lists only allowed files and this package;
    all commits signed and signed off.
- Checks not run, with reason: none. Not tested for real: a run against real Docker/PostgreSQL (the test stubs `docker`).
- Negative check (rotation disabled → test fails): rotation line commented out in the copy → test fails with
  "expected the dumps …000003 to …000009, found: …" listing all 10 dumps, exit 1. Additionally, `umask 077` and
  `chmod 700` disabled → fails with "familyhome-20260101-000009.dump has mode 644, expected 600". File restored, test
  green again.
- Questions to the owner: none
- Deviations/observations:
  - The test also stubs `cosign` (update.sh calls `cosign verify`); the package only names `docker` and `date`. The
    fake `docker` additionally answers `compose ps` with a fake container ID.
  - GNU `install -d -m 700` also sets the mode of an existing directory, so the extra `chmod 700` is redundant on GNU
    systems; kept as decided (portable, and explicit).
  - `umask 077` also applies to `sed -i` on `.env`; GNU sed keeps the original file mode, so `.env` is unchanged.
