---
status: open             # open | in-progress | blocked | in-review | done (only the owner sets done)
branch:                  # wp/8ef2c891-backup-permissions, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: []
security_relevant: true  # deployment, plaintext backups of family data
---

# Backups of `update.sh`: readable only by root, rotated

## Language
Everything written into the repo is English: code, string literals, comments, documentation, commit messages, PR texts
and the log below. This also applies where surrounding files are still German. This package adds no UI texts.

## Goal
- `deploy/update.sh` writes an unencrypted `pg_dump` of all family data before every update.
- Today the directory and the dumps get the default `umask` (usually readable by every user on the host), and old dumps are never deleted.
- After this package:
  - the backup directory is `700` and every dump `600`;
  - only the newest 7 dumps are kept.

Background: security audit of 2026-12-03 (finding M5), threat model row 28, `docs/SICHERHEIT.md` Kap. 4 ("Backups").

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- `umask 077` directly after `set -euo pipefail`. That covers the dump and any other file the script creates.
- The directory is created with `install -d -m 700 backups`, and its mode is enforced again with `chmod 700 backups`, because an existing directory from older versions keeps its mode.
- Existing dumps from older versions are tightened once: `chmod 600 backups/*.dump` (no error if there is none).
- **Rotation:** after a successful dump, keep the 7 newest `backups/familyhome-*.dump` by name and delete the rest.
  - The file names contain the timestamp `YYYYmmdd-HHMMSS`, so sorting by name is sorting by time; do not parse `ls` output.
  - Use a bash glob into an array, sort it, and `rm --` the older entries.
- Encrypted off-site backups (restic) stay Phase 1 and are out of scope.

## Out of scope
- restic, backup of the Data Protection keys, restore tests, the staged rollout (Phase 1).
- Any other change to the update logic.

## Allowed files
Only these files may be changed or created in the PR (plus this work package file itself):
- `deploy/update.sh`
- `scripts/test-update-backup.sh` (new: test with a stubbed `docker`, see step 2)

If anything else has to change → **stop** (see below).

## Preconditions
- [ ] All packages listed in `depends_on` are in `work/archive/`.
- [ ] Work happens in the DevContainer, `main` is up to date (`git switch main && git pull --ff-only`).
- [ ] `scripts/security-gate.sh` is green on `main` before you start.

## Claiming
1. `git fetch origin --prune`
2. Check whether the branch already exists: `git branch -a --list "*wp/8ef2c891*"`, and also `gh pr list --state all --head wp/8ef2c891-backup-permissions`.
   (Do not search for the work ID in PR texts: the PR that created the package mentions it too.)
   If either finds something, or `status` is not `open` → **do not start**, tell the owner.
3. `git switch -c wp/8ef2c891-backup-permissions`
4. In the front matter, set `status: in-progress` and fill in `branch` and `assignee`.
5. `git commit -s -am "WP 8ef2c891: claimed"` and `git push -u origin HEAD`. Only the pushed branch counts as a claim.

## Steps

### Step 1: `update.sh`
- Do: implement the decisions above. Replace the comment `# TODO Phase 1: … alte lokale Dumps rotieren` by `# TODO Phase 1: encrypt backups with restic and copy them off-site`.
- Check: ShellCheck green.

### Step 2: Test with a stubbed `docker`
- Do: `scripts/test-update-backup.sh`:
  1. Creates a temporary directory with a copy of `update.sh`, a minimal `.env`, and a fake `docker` script first in `PATH`.
     - The fake `docker` prints a fake digest for `image inspect`, writes `dump` to stdout for `compose exec`, and reports `healthy` for `inspect`.
  2. Runs `update.sh` 9 times. Each run uses a different fake digest and a different timestamp in the dump name. For the timestamp, put a fake `date` first in `PATH` as well; it prints the value of the environment variable `FAKE_TS` (e.g. `20260101-000001` … `20260101-000009`) when called with `+%Y%m%d-%H%M%S`.
  3. Then asserts:
     - `backups` has mode `700`;
     - every dump has mode `600`;
     - exactly 7 dumps remain, and they are the newest 7.
  4. Exits non-zero on any failed assertion and cleans up its temporary directory.
- Check: `bash scripts/test-update-backup.sh` passes; ShellCheck green for both scripts.

## Checks (before the PR, all must pass)
- [ ] `scripts/security-gate.sh` is green.
- [ ] `bash scripts/test-update-backup.sh` passes.
- [ ] `git diff --name-only origin/main...HEAD` lists only allowed files.
- [ ] Every commit is signed: `for c in $(git rev-list origin/main..HEAD); do git cat-file -p "$c" | grep -q 'BEGIN SSH SIGNATURE' || echo "UNSIGNED $c"; done` → no output. After pushing, the PR shows every commit as "Verified".

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and tells self-hosters that existing dumps are tightened on the next run.

## Stop conditions
If any of the following happens, **stop immediately**: set `status: blocked`, write what you found into the log and ask the owner. Do not improvise, weaken or suppress anything:
- A commit cannot be signed. Never disable signing (`--no-gpg-sign`, `-c commit.gpgsign=false`).
- A check cannot really run in your environment. Report it as "not run" with the reason; never report it as green.
- A change outside the allowed files would be needed.
- The test cannot be written without changing the behaviour of `update.sh` beyond the decisions above.
- A command gives a different result than expected.

## Completion by the worker
1. Fill in the log, set `status: in-review`.
2. Commit with `git commit -s`, push, open a PR against `main` that references this file. Mark the PR as security-relevant.
   Fill in the PR template (`.github/pull_request_template.md`) completely; a list of commits is not a description.
3. Do not merge it yourself.

## Acceptance by the owner
On the PR branch: set `status: done`, `git mv work/wp-8ef2c891-backup-permissions.md work/archive/`, then squash-merge.

## Log (filled in by the worker)
- Date/assignee:
- PR:
- Output of the checks (shortened):
- Deviations/observations:
