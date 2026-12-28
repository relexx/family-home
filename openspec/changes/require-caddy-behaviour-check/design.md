# Design

## Context

- The job "Caddy mTLS behaviour" (`ci.yml`, job `caddy`, added by #160) runs on every pull request and every push to `main`, in parallel with the other jobs. It takes about one to two minutes, less than the Android build, so the time until a PR can be merged does not grow.
- The ruleset that protects `main` lists its required status checks by name, each bound to the GitHub Actions app (`integration_id` 15368). It is changed through the GitHub API; the owner's token has the scope for it, and it was changed the same way when the checks were renamed to English.
- `.github/workflows/dependabot-automerge.yml` merges Dependabot patch updates once the required checks are green. Since #160, Dependabot updates the Caddy image in `deploy/` and `.devcontainer/` in one PR.
- The DevContainer has no Docker; `scripts/test-caddy.sh` refuses to run there (exit 2).

## Goals / Non-Goals

**Goals:**
- No merge, manual or automatic, while either Caddyfile breaks the request matrix.
- Spec, README and ruleset name the same required checks.

**Non-Goals:**
- Running the Caddy test locally before a PR (Security Gate).
- Changing anything else in the ruleset.

## Decisions

1. **Required on every pull request, no path filter** (owner's decision). The behaviour can change without a Caddyfile being touched: through the image (Dependabot), `deploy/docker-compose.yml` or the script itself.
   - Rejected: a `paths` filter on the job. A required check whose job is skipped by a path filter stays "pending" and blocks the PR.
   - Rejected: a separate path-detection action that reports success when nothing relevant changed. It adds a third-party action to the pipeline to save one to two minutes of runner time.
2. **CI only, not in the Security Gate.** The test needs Docker to run the pinned image.
   - Rejected: a Docker socket in the DevContainer. It would give the container user root-equivalent access to the host and weaken the container isolation that the egress firewall relies on.
   - Rejected: a Caddy binary downloaded into the DevContainer. It would not be the pinned image, so it would not test what runs in production.
   The Security Gate requirement ("the CI runs the same checks as required checks") is not affected: the gate stays a subset of the CI, like the Android build, which also runs only in CI.
3. **The check is bound to GitHub Actions** (`integration_id` 15368), like every other required check. A commit status of the same name set by another app or by a token does not satisfy it.
4. **Ruleset change by read-modify-write.** Read the ruleset, add the one check to `required_status_checks`, show the resulting list, and write it back only after confirmation. Every other field is kept as read.
   - Rejected: editing the ruleset by hand in the GitHub UI. That is possible, but it is not reproducible and the result is not shown before it is saved.
5. **Order:** first #160 is merged. Then the apply PR is opened, and once its own "Caddy mTLS behaviour" run is green, the ruleset is changed. The apply PR is then the first PR that has to pass the new required check, and it shows that the check is reported under exactly the name the ruleset expects.
   - Rejected: changing the ruleset before #160 is merged. Every open PR would wait for a check that its branch does not run.
6. **No ADR and no update of `docs/THREAT-MODEL.md`.** It is not an architecture or interface change. The threat model already names the test (row 3, since #160), and the list of required checks is kept in the spec.

## Risks / Trade-offs

- [Docker Hub or the runner fails to pull the image, or harden-runner times out (as in the first run of #160)] → The PR is blocked until the job is re-run; a re-run is enough. In an emergency an admin can still bypass the ruleset, but only through a PR.
- [A flaky row blocks merges] → The script already retries only the known TLS race (curl 55 on a refused certificate) and fails on anything else. A row that stays flaky is fixed in the script, not by making the check optional again.
- [A check name changes in `ci.yml` without the ruleset] → Every PR would then wait for the old name. The job name is part of the spec, so renaming it is a change to the spec and to the ruleset in the same PR.

## Migration Plan

1. #160 merged.
2. Apply PR opened (README, two comments, archive). Its "Caddy mTLS behaviour" run is green.
3. Ruleset updated; the new list is shown and checked against the spec.
4. The owner merges the apply PR.

Rollback: remove "Caddy mTLS behaviour" from the ruleset in the same read-modify-write way and revert the spec line in a PR.
