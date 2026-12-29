# contribution-workflow Specification

## Purpose

How a change goes from a branch to `main`: commit and pull request rules, the protection of `main`, who merges, the OpenSpec flow, the Security Gate and the rules for agents.

## Requirements

### Requirement: Conventional Commit headers
Every commit header and every pull request title SHALL follow Conventional Commits 1.0.0: `<type>[(<scope>)][!]: <description>` with a type from `feat, fix, docs, style, refactor, perf, test, build, ci, chore, revert`, a lower-case scope and at most 100 characters. Headers that git writes itself (merge, revert, `fixup!`, `squash!`, `amend!`) are accepted. The local hook checks every commit; the required check "Conventional Commits" checks the PR title.

#### Scenario: Valid header
- **WHEN** a commit is made with the header `feat(sync): push todo lists`
- **THEN** the hook accepts it

#### Scenario: Invalid header
- **WHEN** a commit is made with the header `test` or `Fix bug`
- **THEN** the hook rejects the commit and names the expected format

#### Scenario: Header too long
- **WHEN** a header follows the format but is longer than 100 characters
- **THEN** the hook rejects the commit

#### Scenario: Invalid PR title
- **WHEN** a pull request title is not a Conventional Commit
- **THEN** the required check "Conventional Commits" fails and the PR cannot be merged

#### Scenario: PR title is attacker-controlled
- **WHEN** a pull request title contains shell syntax such as `$(...)`
- **THEN** the check treats it as data and does not execute it

### Requirement: DCO sign-off
Every commit of a pull request SHALL carry a `Signed-off-by` trailer with the author's e-mail. In the DevContainer a hook adds it to every commit. Only pull requests opened by Dependabot are exempt, determined by GitHub's PR author, not by the commit author name.

#### Scenario: Commit with sign-off
- **WHEN** every commit of a PR has a sign-off with its author's e-mail
- **THEN** the required check "DCO" passes

#### Scenario: Commit without sign-off
- **WHEN** one commit of a human PR has no sign-off, or one with a different e-mail
- **THEN** the check "DCO" fails and names the commit and the fix

#### Scenario: Forged bot name
- **WHEN** a human PR contains a commit whose author name ends in `[bot]` and that has no sign-off
- **THEN** the check "DCO" fails

### Requirement: main changes only through pull requests
`main` SHALL change only by merging a pull request. Direct pushes, force pushes and deleting `main` SHALL be rejected. Repository admins may bypass rules only within a pull request, never by a direct push.

#### Scenario: Direct push
- **WHEN** anyone, including an admin, pushes a commit directly to `main`
- **THEN** GitHub rejects the push

#### Scenario: Force push
- **WHEN** anyone force-pushes to `main`
- **THEN** GitHub rejects the push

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

### Requirement: Reviews while there is a single maintainer
No approving review SHALL be required while the project has a single maintainer: the required checks and the owner's merge are the control. When a second maintainer joins, a review by a code owner SHALL become required. An approval SHALL be dismissed when new commits are pushed to the pull request.

#### Scenario: Single maintainer
- **WHEN** a pull request has no approving review and every required check is green
- **THEN** it can be merged

#### Scenario: Push after an approval
- **WHEN** a pull request was approved and a new commit is pushed
- **THEN** the approval is dismissed

### Requirement: Squash merge with signed, linear history
Pull requests SHALL be merged only by squash merge, so that `main` has a linear history. The squash commit takes the PR title as its header, and GitHub signs it. Commits on `main` SHALL be signed.

#### Scenario: Merge method
- **WHEN** a pull request is merged
- **THEN** it becomes one signed commit on `main` whose header is the PR title

#### Scenario: Other merge method
- **WHEN** someone tries a merge commit or a rebase merge
- **THEN** GitHub does not offer or accept it

### Requirement: Who merges
The owner merges pull requests. An agent SHALL merge a pull request only when the owner has told it to merge that specific pull request and every required check is green. An instruction for one PR does not carry over to another. Dependabot patch updates merge automatically once the required checks are green; minor and major updates need the owner.

#### Scenario: Owner instruction for this PR
- **WHEN** the owner tells an agent to merge PR #N and every required check of #N is green
- **THEN** the agent squash-merges #N

#### Scenario: No instruction
- **WHEN** an agent has finished a PR and the owner has not told it to merge that PR
- **THEN** the agent does not merge and reports the PR to the owner

#### Scenario: Instruction but red checks
- **WHEN** the owner tells an agent to merge a PR whose required checks are not all green
- **THEN** the agent does not merge and reports which checks are red

#### Scenario: Dependabot patch update
- **WHEN** Dependabot opens a patch update and the required checks pass
- **THEN** the PR is merged automatically

#### Scenario: Dependabot minor update
- **WHEN** Dependabot opens a minor or major update
- **THEN** the PR waits for the owner

### Requirement: Pull request description
A pull request description SHALL say what changes and why, link the OpenSpec change if there is one, and mark security-relevant changes (auth, permissions, crypto, certificates, pipeline, deployment) with ` [security]` at the end of the title. It SHALL contain the section "Testing by the owner", which starts with exactly one of "Before merging: needed", "optional", "not needed" or "not possible".

#### Scenario: Complete description
- **WHEN** a PR is opened
- **THEN** its description has "What and why", "Testing by the owner" with a verdict, and the checklists of the template

#### Scenario: Check that could not run
- **WHEN** the author could not run a check
- **THEN** the description reports it as "not run" with the reason, never as passed

### Requirement: Small pull requests
A pull request SHALL do one thing and change about 400 lines at most, not counting lock files, generated files and `.resx`. Larger work SHALL be split into pull requests that each leave `main` working.

#### Scenario: Work too large for one PR
- **WHEN** a planned change would exceed about 400 changed lines
- **THEN** it is split into several changes or PRs, each of which builds and passes the checks on its own

### Requirement: Behaviour changes start as an OpenSpec change
Every new feature and every change in behaviour SHALL start as an OpenSpec change in `openspec/changes/<name>/` with proposal, spec deltas, design and tasks. Tooling, dependency updates, documentation and bug fixes that restore specified behaviour need no change.

#### Scenario: New feature
- **WHEN** someone starts a new feature
- **THEN** a change is proposed before any code is written

#### Scenario: Dependency update
- **WHEN** a dependency is updated
- **THEN** no OpenSpec change is needed

### Requirement: Propose, apply, archive
A change SHALL first be proposed in its own pull request titled `docs(openspec): propose <name>`; the owner's merge approves the plan. It is then applied on a branch `<type>/<name>`. The implementation pull request SHALL end with the commit `docs(openspec): archive <name>`, which moves the change to `openspec/changes/archive/YYYY-MM-DD-<name>/` and merges its deltas into `openspec/specs/`.

#### Scenario: Plan approved
- **WHEN** the owner merges the proposal PR
- **THEN** the change may be applied

#### Scenario: Change finished
- **WHEN** every task is done and the checks are green
- **THEN** the last commit of the implementation PR archives the change, and `openspec validate --all --strict` passes

#### Scenario: Decision not covered by the plan
- **WHEN** applying the change needs a decision the plan does not cover, or a file outside its Impact
- **THEN** the agent stops and asks the owner, and the plan is updated with the answer

### Requirement: Limited open changes
At most five changes SHALL be open in `openspec/changes/` at a time. Everything else is one line in `docs/BACKLOG.md`, and becomes a change only when it is next.

#### Scenario: Sixth change
- **WHEN** five changes are open and a sixth idea comes up
- **THEN** it goes into `docs/BACKLOG.md` instead of `openspec/changes/`

### Requirement: Security Gate before every pull request
The Security Gate (`scripts/security-gate.sh`) SHALL be green before a pull request is opened, and the CI SHALL run the same checks as required checks. The full gate runs only in the DevContainer, where the scanners are installed; elsewhere only the .NET part runs (`--quick`). A missing scanner SHALL fail the gate instead of being skipped.

#### Scenario: Full run in the DevContainer
- **WHEN** the gate runs in the DevContainer and every step passes
- **THEN** it reports success

#### Scenario: Scanner missing
- **WHEN** the full gate runs where a scanner is not installed
- **THEN** the gate fails

### Requirement: Automatic security checks
Every change SHALL pass these checks: .NET analyzers with warnings as errors (security category, Meziantou, nullable), banned APIs (`BannedSymbols.txt`), CodeQL `security-extended` and Semgrep, gitleaks with GitHub push protection, NuGet audit, dependency review and npm audit (vulnerabilities from "moderate", GPL/AGPL licenses), hadolint and ShellCheck, zizmor and actionlint, the security tests, and `dotnet format`.

#### Scenario: Analyzer warning
- **WHEN** a change introduces an analyzer warning
- **THEN** the build fails

#### Scenario: Banned API
- **WHEN** server code uses `DateTime.Now`, `new HttpClient()` or another symbol from `BannedSymbols.txt`
- **THEN** the build fails

#### Scenario: Secret in the diff
- **WHEN** a commit contains a private key or token
- **THEN** gitleaks fails and push protection blocks the push

#### Scenario: Vulnerable dependency
- **WHEN** a dependency with a known vulnerability of "moderate" or higher is added
- **THEN** the audit or the dependency review fails

#### Scenario: Endpoint without authorization
- **WHEN** a new endpoint does not require authorization and is not in the public allow list
- **THEN** the endpoint inventory test fails

#### Scenario: Security test fails
- **WHEN** a change breaks the permission matrix (`docs/SPECIFICATION.md` 5.2), the certificate validation (foreign CA, expired, revoked) or the protection against forged certificate headers
- **THEN** the security tests fail (`FamilyHome.Server.Tests`, `PermissionRulesTests` in `FamilyHome.Shared.Tests`)

#### Scenario: Container image vulnerability
- **WHEN** the server image has a High or Critical vulnerability with a fix available
- **THEN** the image scan fails; it is not a required check, so a fix that only the base image can deliver does not block merges

### Requirement: Findings are fixed, not suppressed
A finding of the Security Gate SHALL be fixed. A suppression (`#pragma`, `.editorconfig`, Semgrep or zizmor ignore) is allowed only with a reason in the code and in the pull request.

#### Scenario: Suppression without a reason
- **WHEN** a PR suppresses a finding without a reason in the code and in the PR
- **THEN** the PR is not done

### Requirement: Extra steps for architecture changes
A change to the architecture or an interface SHALL update `docs/THREAT-MODEL.md`, check the server against OWASP ASVS 5.0 Level 2 (Level 3 for authentication, recovery, cryptography and PKI) and the app against OWASP MASVS v2 (MAS-L2), classify new personal data, and attach the result of a security review of the branch to the pull request.

#### Scenario: New endpoint
- **WHEN** a PR adds an endpoint
- **THEN** it updates the threat model, ticks the ASVS items in the PR and attaches a security review

#### Scenario: Internal refactoring
- **WHEN** a PR changes neither architecture nor interfaces
- **THEN** these extra steps are not required

### Requirement: Agents stop and ask
An agent SHALL stop and ask the owner when a decision is not covered by its change, when it would have to change a file outside the change's Impact, when the same check is still red after two attempts, or when a security rule would be weakened. An agent SHALL never force-push and never name an AI provider, model or tool in commits, pull requests or logs.

#### Scenario: File outside the Impact
- **WHEN** an agent finds that a file outside the Impact must change
- **THEN** it stops and asks before changing it

#### Scenario: Check stays red
- **WHEN** the same check is still red after two attempts to fix it
- **THEN** the agent stops and reports the failure instead of suppressing it

### Requirement: Agents work serially on the shared zone
One agent SHALL work on one task at a time. Two agents may work in parallel only on disjoint feature folders. A task that touches the shared zone (`docs/GUIDELINES.md` section 7) SHALL run alone.

#### Scenario: Two features in separate folders
- **WHEN** two tasks touch only their own feature folders
- **THEN** two agents may work on them at the same time

#### Scenario: Shared zone
- **WHEN** a task touches `AGENTS.md`, `.github/` or another path of the shared zone
- **THEN** no other agent works at the same time
