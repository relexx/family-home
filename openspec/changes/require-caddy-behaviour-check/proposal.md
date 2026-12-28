# Proposal

## Why

PR #160 adds the CI job "Caddy mTLS behaviour" (`scripts/test-caddy.sh`). It runs both Caddyfiles with the pinned Caddy image against a request matrix: without a device certificate only the public path answers, a forged `X-Client-Cert` never reaches the server, and a certificate of another CA is refused. As long as the job is not a required check, a red run does not block a merge. Dependabot patch updates merge automatically once the *required* checks are green, so a Caddy patch that changes the mTLS boundary would reach `main` unnoticed. The Caddy update is exactly the case the test exists for.

## What Changes

- "Caddy mTLS behaviour" becomes a required check before merging: it is added to the list in `contribution-workflow` and to the ruleset that protects `main`. It runs on every pull request, with no path filter.
- The list of required checks in `README.md` (section "GitHub-Repository und Regeln") gets the new check. The list is translated to English on the way, because it is touched.
- Two comments still point at the old German README heading "Auf dem Handy testen", which is now "Testing on the phone": `.devcontainer/Caddyfile.dev` (line 1) and `.devcontainer/init-firewall.sh` (line 20). Both are corrected.

## Capabilities

### New Capabilities
None.

### Modified Capabilities
- `contribution-workflow`: the requirement "Required checks before merging" lists "Caddy mTLS behaviour", with a scenario for a Caddy update that changes the behaviour.

## Out of scope

- Running `scripts/test-caddy.sh` in the Security Gate. The DevContainer has no Docker, so the test runs only in CI (and on a host by hand); see design.md.
- Changes to `scripts/test-caddy.sh`, the CI job or the request matrix. They come with #160.
- The rest of the README section "GitHub-Repository und Regeln", other than the list of required checks, and the ruleset's name. The ruleset is currently named "Protect main branch" on GitHub while the README says "Protect main"; that stays as it is unless the owner decides otherwise.
- Other rulesets (the tag rulesets for `v*`).

## Impact

- Preconditions: #160 is merged, so that `main` and every new pull request produce the check "Caddy mTLS behaviour". Until then the ruleset is not changed; otherwise every pull request would wait for a check that never runs.
- Allowed files:
  - `openspec/changes/require-caddy-behaviour-check/`
  - `openspec/specs/contribution-workflow/spec.md` (by archiving)
  - `README.md` (list of required checks in "GitHub-Repository und Regeln")
  - `.devcontainer/Caddyfile.dev`, `.devcontainer/init-firewall.sh` (comment line only)
- Outside the repository: the required status checks of the ruleset that protects `main` (GitHub API, `repos/relexx/family-home/rulesets`). Nothing else of the ruleset changes.
- Touches the shared zone (`.devcontainer/`, `openspec/specs/` by archiving), so it runs alone.
- Security-relevant: yes (pipeline: the protection of `main`; the mTLS boundary is guarded on every merge).
