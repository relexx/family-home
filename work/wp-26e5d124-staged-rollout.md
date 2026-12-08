---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/26e5d124-staged-rollout, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [1dea44df]
requires: []
touches:
  - deploy/update.sh
  - .github/workflows/container.yml
  - docs/SICHERHEIT.md
  - docs/INSTALL.md
base: e3c69a4
size: M
security_relevant: true  # supply chain: when hosts take new images
---

# Staged rollout: new images only after 48 hours, security releases at once

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
`update.sh` takes a new signed image only when it is at least 48 hours old (policy "Balanced"), unless the image is
marked as a security release, which it takes at once. If `main` or the maintainer's account is compromised, there is
time to withdraw an image before families pull it (`docs/SICHERHEIT.md` Kap. 5.2 "Gestaffelter Rollout").

## Read first
- `docs/SICHERHEIT.md` Kap. 5.2, 5.5 row "Server-Updates übernehmen".
- `deploy/update.sh`, `.github/workflows/container.yml` (labels, cosign signing, attestations).

## Background and decisions
- **Age:** from the image's OCI label `org.opencontainers.image.created` (set by the build; verify it is set — add it in
  `container.yml` from the commit time if missing). Read it **after** the cosign verification (only trusted metadata is
  read). `now − created ≥ 48 h` → proceed; otherwise log "waiting until …" and exit 0.
- **Security releases:** an additional signed attestation is not needed: the workflow adds the label
  `app.familyhome.security-release=true` when the build is triggered from a tag whose annotation or name contains
  `-security` (e.g. `v1.4.2-security`). Because labels are part of the signed image, they cannot be faked without the
  signing identity. Such images are taken at once.
- **Policy value:** `UPDATE_DELAY_HOURS` in `.env` (default 48; allowed 0, 48, 168 like the policy options). The server's
  policy cannot drive the host script (separation); the guide says to keep them consistent.
- **Withdrawal:** documented maintainer procedure in `docs/SICHERHEIT.md`: delete the tag `latest` from the bad digest /
  push a fixed image; hosts within the 48 h never pulled the bad one.
- **Migration step** (`update.sh` 4. "Ist: noch nicht"): run the one-shot `migrate` service of the new image **before**
  starting the new server (`docker compose run --rm migrate`), after the backup. A failed migration does not restore the
  backup: migrations are expand-only (Kap. 5.2), so the previous image still runs on the schema. The script stops, keeps
  the old server running, and exits non-zero.

## Out of scope
- The app hint about stale servers (eb633273 covers `BuiltAt`).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`container.yml`: only labels; docs: only Kap. 5.2 and the guide's "Updating")
- `deploy/.env.example` (only `UPDATE_DELAY_HOURS`)
- `tests/deploy/update-age.bats` or a shell test script `scripts/test-update-age.sh` (new; pure function tested with
  fixed dates)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (1dea44df archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: Age gate and security label
- Do: a function `should_update created_iso now_epoch delay_hours security_flag` in `update.sh`, labels in the workflow.
- Check: `scripts/test-update-age.sh` passes (cases: 47 h → wait, 49 h → go, 1 h with security → go, delay 0 → go,
  missing label → wait and log).

### Step 2: Migration step
- Do: `docker compose run --rm migrate` before `up -d server`, error handling as decided.
- Check: shellcheck; a dry run against the dev compose file in the DevContainer if Docker is available, otherwise noted.

### Step 3: Documentation
- Do: `docs/SICHERHEIT.md` Kap. 5.2 (gate, labels, withdrawal procedure, migration step now implemented — remove "Ist:
  noch nicht"); guide "Updating". English text.
- Check: `grep -c 'noch nicht in' docs/SICHERHEIT.md` → `0`.

## Tests
`scripts/test-update-age.sh` as described.

## Documentation to update
- `docs/SICHERHEIT.md`, `docs/INSTALL.md`: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant (supply chain).

### Owner verification
On the test server: `sudo ./update.sh` right after a new image was built → "waiting until …"; two days later it updates.

## Stop conditions (in addition to `work/README.md`)
- The image has no reliable creation time that cosign covers (ask).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
