# Design

## Context

- The job "Caddy mTLS behaviour" (`ci.yml`, job `caddy`, since #160) runs on every pull request and every push to `main`, in parallel with the other jobs. It takes about one to two minutes, less than the Android build, so the time until a PR can be merged does not grow. It is green on `main` (run 52339413990).
- The ruleset "Protect main" (id 25871884) lists 11 required status checks by name, each bound to the GitHub Actions app (`integration_id` 15368), with `strict_required_status_checks_policy` true. It is changed through the GitHub API; the owner's token has the scope for it.
- `.github/workflows/dependabot-automerge.yml` merges Dependabot patch updates (author `dependabot[bot]`, update type `semver-patch`) once the required checks are green.
- Dependabot has no security updates for the `docker` and `docker-compose` ecosystems, only version updates ([supported ecosystems](https://docs.github.com/en/code-security/dependabot/ecosystems-supported-by-dependabot/supported-ecosystems-and-repositories)). The `caddy` group with `group-by: dependency-name` puts a Caddy image update for `/deploy` and `/.devcontainer` into one PR when the version constraints of both directories are compatible, which they are with today's identical pins; with incompatible constraints Dependabot opens separate PRs (see "Risks"). `scripts/test-caddy.sh` fails when the two images differ.
- The DevContainer has no Docker; `scripts/test-caddy.sh` refuses to run there (exit 2).

## Goals / Non-Goals

**Goals:**
- No merge through the normal path, a manual merge without bypass or a Dependabot auto-merge, while either Caddyfile breaks the request matrix. An admin bypass and a pull request that changes the check itself are outside this goal (decision 3, "Risks").
- Spec and ruleset name the same required checks, with the exact check names.

**Non-Goals:**
- An end-to-end test of the mTLS boundary (see "Risks").
- Running the Caddy test locally before a PR (Security Gate).
- The README list of required checks (`restructure-documentation` replaces it with a link to the spec).

## Decisions

1. **Required on every pull request, no path filter** (owner's decision). The behaviour can change without a Caddyfile being touched: through the image (Dependabot), `deploy/docker-compose.yml` or the script itself.
   - Rejected: a `paths` filter on the workflow. When it does not trigger, the required check is never reported and the pull request waits for it.
   - Rejected: a job-level `if` fed by a path-detection step. A skipped job reports "Success" and does not block the merge even when it is required ([GitHub docs](https://raw.githubusercontent.com/github/docs/main/data/reusables/actions/workflows/skipped-job-status-checks-passing.md)). A wrong path list would then pass the check without running it, and the detection adds a third-party action to the pipeline, to save one to two minutes of runner time.
2. **CI only, not in the Security Gate.** The test needs Docker to run the pinned image.
   - Rejected: a Docker socket in the DevContainer. It would give the container user root-equivalent access to the host and weaken the container isolation that the egress firewall relies on.
   - Rejected: a Caddy binary downloaded into the DevContainer. It would not be the pinned image, so it would not test what runs in production.
   The Security Gate stays a subset of the CI, like the Android build, which also runs only in CI.
3. **Trust in the check: the owner's review, accepted as residual risk.** Like every required check, the job runs the code of the pull request: a pull request can change `scripts/test-caddy.sh` or `ci.yml` and keep the check name. The binding to GitHub Actions (`integration_id` 15368) only stops a status of the same name from another app or a token. The control for such a pull request is the owner's review before merging, the same as for every other check today. Under the current ruleset (`required_approving_review_count` 0) that review is a procedure, not an enforced guard. The case this change is for, the Dependabot `docker-compose` update of the Caddy image, changes only the image references in the two Compose files, not the Caddyfiles, the test or the workflow.
   Dependabot `github-actions` updates are different: they change action references in `.github/workflows/`, including `ci.yml` and the actions the Caddy job uses, and their patch updates merge automatically. That risk exists for every check today and is accepted unchanged here. Pinning every action to a commit SHA, zizmor and actionlint (required) and the dependency review make such an update visible and reviewable, but they do not prevent a compromised action update from merging. Excluding `github-actions` from auto-merge would prevent it; the owner decided on 2026-12-29 to keep auto-merge and to record the risk as known and accepted in `docs/THREAT-MODEL.md` (decision 6).
   - Rejected: a required code-owner review for `.github/`, `scripts/`, `deploy/` and `.devcontainer/`. The spec requires no approving review while there is a single maintainer, and the owner cannot approve the pull requests opened in their name, so every such PR would be blocked.
   - Rejected: a protected workflow that runs the test from `main` (for example `pull_request_target`). It would have to check out the pull request's Caddyfiles and Compose files anyway, and running pull-request content in a privileged trigger is the pattern zizmor warns about.
4. **Ruleset change with an explicit payload.** The GET response carries read-only fields (`id`, `source`, `source_type`, `current_user_can_bypass`, `_links`, timestamps), so it is not written back as it is. The payload contains only `name`, `target`, `enforcement`, `bypass_actors`, `conditions` and `rules`, taken from the GET response, with exactly `{"context": "Caddy mTLS behaviour", "integration_id": 15368}` added to `required_status_checks`. Before the PUT, the complete `rules` before and after are shown as a diff, and the owner confirms. After it, `GET repos/relexx/family-home/rules/branches/main` must list the twelve checks.
   - Rejected: editing the ruleset by hand in the GitHub UI. That is possible, but the result is not shown before it is saved and the step is not reproducible.
5. **Order:** the repository edits come first and the apply PR is opened. Once its "Caddy mTLS behaviour" run is green, the ruleset is changed (decision 4). The archive commit comes last, as the project requires, and changes the head after the PUT. Because `strict_required_status_checks_policy` is true, the ruleset then requires every required check, the new one included, to be green on that final head before the merge; the closing line of "Finish" also asserts it for the final head SHA. No commit follows the archive commit. If review asks for a change after it, the archive commit is reverted with `git revert` (a new commit, no force push), the fix is committed, and the change is archived again as the last commit; the final-head assertion is then repeated for the new head. The assertion takes the latest check run per required check, so an older success cannot hide a newer failure. The apply PR is the first PR that has to pass the new check, and it shows that the check is reported under exactly the name the ruleset expects.
   - Rejected: archiving before the ruleset is changed. The change would be archived with open tasks, and the archived `tasks.md` would not record the ruleset step.
6. **Documentation.** The spec is the source of truth for the required checks. `docs/THREAT-MODEL.md` row 3 says the Caddyfile test is a required check, and a new row records the accepted Actions auto-merge risk (decision 3), so it stays visible after this change is archived. Row 9 (compromised dependency or action, "implemented") stays; the new row is specific to auto-merge, refers to row 9 and carries the status "accepted". The wrong comment in `.github/dependabot.yml` is corrected. No ADR: the merge rule is recorded in the spec, and the change adds no architecture or interface.

## Risks / Trade-offs

- [The test is not end-to-end: it runs both Caddyfiles with a stub upstream, not Compose and the ASP.NET server. It does not see a change of the trusted proxy address or the network in `deploy/docker-compose.yml`, of the server's header filter and forwarded-header handling, or of the server's certificate checks, and it has no rows for expired or revoked certificates, port 80, new routes or forged `X-Forwarded-*`] → The server side is covered by the required security tests (`EndpointSecurityTests`: a forged or valid certificate header from an untrusted address is ignored or rejected, a forwarded client IP does not break the proxy check, a revoked device and a certificate of a foreign CA are rejected; an expired certificate is rejected at the CA level, `FamilyCertificateAuthorityTests`, not through an endpoint). The Compose network is not tested automatically; that residual risk stays, and an end-to-end test would be a backlog line of its own.
- [A pull request changes the test or the job] → It is not guarded by the check itself; the owner reviews it (decision 3).
- [Dependabot opens one Caddy PR per directory, for example because the pins have become incompatible or the grouping changes] → Each PR fails the "same image" step, so a normal merge of either is blocked. There is no tested path for this case: the owner decides at the time how both files are updated in one PR (for example by updating the second file in one of the PRs and closing the other). An admin bypass could still merge one half and leave `main` with two images and a red push run; that stays a residual risk, as for every bypass.
- [Docker Hub or the runner fails to pull the image, or harden-runner times out (as in the first run of #160)] → The PR is blocked until the job is re-run; a re-run is enough. In an emergency an admin can still bypass the ruleset, but only through a PR.
- [A flaky row blocks merges] → The script already retries only the known TLS race (curl 55 on a refused certificate) and fails on anything else. A row that stays flaky is fixed in the script, not by making the check optional again.
- [A check name changes in `ci.yml` without the ruleset] → Every PR would wait for the old name. The job name is part of the spec, so renaming it is a change to the spec and to the ruleset in the same PR.

## Migration Plan

1. Apply PR opened (comments, Dependabot comment, threat model). Its "Caddy mTLS behaviour" run is green.
2. Ruleset updated (decision 4) after the owner confirms the diff; the result is asserted, not only printed.
3. Archive commit pushed; every required check, "Caddy mTLS behaviour" included, is green on the final head.
4. The owner merges the apply PR.

Rollback: remove "Caddy mTLS behaviour" from the ruleset the same way (explicit payload, diff, confirmation) and revert the spec line in a PR.
