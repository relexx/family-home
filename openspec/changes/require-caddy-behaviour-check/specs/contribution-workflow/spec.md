# Spec Delta

## MODIFIED Requirements

### Requirement: Required checks before merging
A pull request SHALL be mergeable only when its branch is up to date with `main` and these checks are green: "Build (analyzers as errors), format, audit, test", "Android APK (debug)", "Caddy mTLS behaviour", "Secrets (gitleaks)", "Semgrep", "Workflows (zizmor, actionlint)", "Dockerfiles and scripts (hadolint, ShellCheck)", "Analyze (csharp)", "Analyze (actions)", "review" (dependency review), "DCO" and "Conventional Commits". Review threads SHALL be resolved.

#### Scenario: All checks green
- **WHEN** every required check is green and the branch is up to date
- **THEN** the pull request can be merged

#### Scenario: A required check is red
- **WHEN** one required check fails
- **THEN** the pull request cannot be merged without an admin bypass

#### Scenario: Branch behind main
- **WHEN** `main` has moved since the last check run
- **THEN** the branch must be updated before merging

#### Scenario: Caddy update breaks the request matrix
- **WHEN** a pull request, including a Dependabot patch update of the Caddy image, makes either Caddyfile let a request without a device certificate reach a non-public path, pass a forged `X-Client-Cert` upstream, or accept a certificate of another CA
- **THEN** "Caddy mTLS behaviour" fails and the pull request is neither merged automatically nor mergeable without an admin bypass

#### Scenario: Caddy keeps its behaviour
- **WHEN** a pull request leaves the behaviour of both Caddyfiles against the request matrix unchanged
- **THEN** "Caddy mTLS behaviour" passes and does not stand in the way of the merge

#### Scenario: Pull request changes the check itself
- **WHEN** a pull request changes a workflow or a script that a required check runs
- **THEN** the check runs the changed code, so its result alone does not guard that pull request; the owner reviews it before merging, and this review is a procedure, not enforced by the ruleset

#### Scenario: Dependabot updates the Caddy image
- **WHEN** Dependabot opens a `docker-compose` update of the Caddy image, grouped for both Compose files or for one of them
- **THEN** it changes only image references in the Compose files, not the Caddyfiles, the test or the workflow; a grouped update is tested with the unchanged request matrix, and an update of only one Compose file fails "Caddy mTLS behaviour" because the two images differ
