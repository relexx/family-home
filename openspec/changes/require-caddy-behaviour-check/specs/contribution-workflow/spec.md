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

#### Scenario: Caddy update changes the mTLS boundary
- **WHEN** a pull request, including a Dependabot patch update of the Caddy image, makes either Caddyfile let a request without a device certificate reach a non-public path, pass a forged `X-Client-Cert` to the server, or accept a certificate of another CA
- **THEN** "Caddy mTLS behaviour" fails and the pull request is neither merged automatically nor mergeable without an admin bypass

#### Scenario: Caddy keeps its behaviour
- **WHEN** a pull request leaves the behaviour of both Caddyfiles unchanged
- **THEN** "Caddy mTLS behaviour" passes and does not stand in the way of the merge
