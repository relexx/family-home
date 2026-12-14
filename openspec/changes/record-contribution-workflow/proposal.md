# Proposal

## Why

The rules for how a change reaches `main` are spread over `AGENTS.md`, `docs/GUIDELINES.md`, `CONTRIBUTING.md`, `openspec/config.yaml` and `docs/SICHERHEIT.md` (6.1 and ch. 7). Several came in only recently: OpenSpec replaced the work packages, Conventional Commits are checked locally and in the CI. There is no single contract to write deltas against, and one rule no longer matches practice: "agents never merge", although the owner has told agents to merge specific PRs (#103, #104, #107).

## What Changes

- New capability `contribution-workflow`. It records the current rules for:
  - commits: Conventional Commits, DCO sign-off, signatures;
  - pull requests: title, description, "Testing by the owner", size;
  - the protection of `main` (ruleset "main schützen");
  - the OpenSpec flow (propose, apply, archive, at most five open changes, backlog);
  - the Security Gate (`docs/SICHERHEIT.md` ch. 7, local and in the CI);
  - the rules for agents.
- **Changed rule:** an agent merges a PR only when the owner tells it to for that PR, and only when every required check is green. Otherwise only the owner merges. Dependabot patch updates keep merging automatically after green required checks (`dependabot-automerge.yml`).
  - The rule is updated in `openspec/config.yaml` (context), `docs/GUIDELINES.md` (sections 6 and 7) and `AGENTS.md`.
- `docs/SICHERHEIT.md` ch. 7 and the ruleset bullet of 6.1 are replaced by links to the spec. The other parts of ch. 6 stay for now: repository settings, workflows, supply chain and release.
- References to `SICHERHEIT.md` ch. 7, 7.1 and 7.2 in code comments, configuration and docs point at the spec. German comment lines touched this way are translated.

## Capabilities

### New Capabilities
- `contribution-workflow`: how a change goes from a branch to `main`: commits, pull requests, branch protection, merging, the OpenSpec flow, the Security Gate and the rules for agents.

### Modified Capabilities
None. `dev-environment` already requires that agents work through pull requests and is not changed.

## Out of scope

- The rest of `docs/SICHERHEIT.md` ch. 6: repository settings other than the ruleset, the workflow table, supply chain in the build, release secrets. That is a later change (for example `ci-pipeline`).
- New checks or changes to the ruleset or the workflows. The spec records what exists; only the merge rule changes, and only in documentation.
- Shortening `AGENTS.md` or `docs/GUIDELINES.md` to links. They stay the instructions agents read (design.md).

## Impact

- Allowed files:
  - `openspec/config.yaml` (context: merge rule)
  - `AGENTS.md` (merge rule; reference to ch. 7)
  - `docs/GUIDELINES.md` (sections 6 and 7: merge rule; link to the spec)
  - `docs/SICHERHEIT.md` (6.1 ruleset bullet, ch. 7, references to ch. 7 in lines 25 and 97 and in the workflow table)
  - `docs/THREAT-MODEL.md` (reference to ch. 7.1)
  - `CONTRIBUTING.md` (link to the spec)
  - `.github/pull_request_template.md`, `.github/workflows/security-lint.yml` (references only)
  - `scripts/security-gate.sh`, `.semgrep/familyhome.yml`, `.editorconfig`, `Directory.Build.props` (reference comments only)
  - `src/FamilyHome.Server/Api/DeviceEndpoints.cs`, `tests/FamilyHome.Server.Tests/EndpointSecurityTests.cs` (reference comments only)
  - `openspec/changes/record-contribution-workflow/`
  - `openspec/specs/contribution-workflow/` (by archiving)
- Touches the shared zone (`AGENTS.md`, `openspec/config.yaml`, `docs/`, `.github/`, `scripts/`, `Directory.*.props`), so it runs alone.
- No behaviour of code, API or CI changes; comment-only edits in two C# files.
- Security-relevant: yes. It records the Security Gate and the branch protection, and changes who may merge.
