# Proposal

## Why

PR #160 added the CI job "Caddy mTLS behaviour" (`scripts/test-caddy.sh`). It runs both Caddyfiles with the pinned Caddy image against a request matrix: without a device certificate only the public path answers, a forged `X-Client-Cert` never reaches the upstream, and a certificate of another CA is refused. As long as the job is not a required check, a red run does not block a merge. Dependabot patch updates merge automatically once the *required* checks are green, so a Caddy patch that changes how the Caddyfiles behave would reach `main` unnoticed. The Caddy update is exactly the case the test exists for.

## What Changes

- "Caddy mTLS behaviour" becomes a required check before merging: it is added to the list in `contribution-workflow` and to the ruleset "Protect main". It runs on every pull request, with no path filter.
- The claim is narrow on purpose: the check guards the behaviour of the two Caddyfiles with the pinned image against the request matrix. It is not an end-to-end test of the mTLS boundary (Compose network, trusted proxy address, server-side checks); the server-side checks stay covered by the server's security tests, while the Compose network and the trusted proxy address are not tested automatically and stay a residual risk (design.md).
- `.github/dependabot.yml`: the comment of the `caddy` group wrongly says that a security update would still come per directory. Dependabot has no security updates for `docker-compose`; Caddy image updates come only as version updates, which the group puts into one PR for both directories as long as the two pins are compatible (today they are identical). The comment is corrected and keeps the fallback: separate PRs are still possible.
- `docs/THREAT-MODEL.md` row 3 says that the Caddyfile test is a required check. A new row, added during implementation, records a known residual risk that the owner accepted on 2026-12-29; it is specific to auto-merge and refers to row 9 (compromised dependency or action), which stays: a compromised GitHub Action can arrive as a Dependabot patch update and merge automatically, because pinning, zizmor/actionlint and the dependency review make it visible but do not prevent it. Auto-merge for `github-actions` stays as it is.
- Two comments still point at the old German README heading "Auf dem Handy testen", which is now "Testing on the phone": `.devcontainer/Caddyfile.dev` (line 1) and `.devcontainer/init-firewall.sh` (line 20). They are corrected in this change, as the owner asked, unless `restructure-documentation` lands first and repoints them to its new guide; then this change leaves them.

## Capabilities

### New Capabilities
None.

### Modified Capabilities
- `contribution-workflow`: the requirement "Required checks before merging" lists "Caddy mTLS behaviour", with scenarios for a Caddy update that breaks the request matrix and for one that keeps it.

## Out of scope

- The README list of required checks. It already differs from the spec and the ruleset (it lacks "Conventional Commits" and uses descriptive labels instead of the exact check names). `restructure-documentation` replaces it with a link to the spec, which is the single source of truth; adding one line to a list that is about to go would not fix the drift.
- An end-to-end test with Compose and the ASP.NET server (trusted proxy network, forwarded headers, expired or revoked certificates, port 80). That would be a new test, not a change of the merge rule; if wanted, it becomes a line in `docs/BACKLOG.md`.
- Running `scripts/test-caddy.sh` in the Security Gate. The DevContainer has no Docker, so the test runs only in CI (and on a host by hand); see design.md.
- Changes to `scripts/test-caddy.sh` or the CI job.
- A required code-owner review for workflows and scripts. The spec requires no approving review while there is a single maintainer, and the owner cannot approve the PRs opened in their name.
- Other rulesets (the tag rulesets for `v*`) and the ruleset's other settings.

## Impact

- Preconditions: #160 is merged and "Caddy mTLS behaviour" is green on `main` (both done: run 52339413990).
- Allowed files:
  - `openspec/changes/require-caddy-behaviour-check/`
  - `openspec/specs/contribution-workflow/spec.md` (by archiving)
  - `.github/dependabot.yml` (comment of the `caddy` group only)
  - `docs/THREAT-MODEL.md` (row 3, one new row for the accepted Actions auto-merge risk)
  - `.devcontainer/Caddyfile.dev`, `.devcontainer/init-firewall.sh` (comment line only)
- Outside the repository: the required status checks of the ruleset "Protect main" (id 25871884), through the GitHub API. Nothing else of the ruleset changes.
- Touches the shared zone (`.github/`, `.devcontainer/`, `docs/`, `openspec/specs/` by archiving), so it runs alone. `restructure-documentation` and `devcontainer-firewall-address-grace` edit `.devcontainer/` too; they run before or after this change, never at the same time.
- Security-relevant: yes (pipeline: the protection of `main`).
