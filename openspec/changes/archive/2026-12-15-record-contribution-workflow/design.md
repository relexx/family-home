# Design

## Context

- The rules are written as instructions in `AGENTS.md` (loaded automatically by the agents), `docs/GUIDELINES.md` sections 6–8, `CONTRIBUTING.md` (for outside contributors) and `openspec/config.yaml`. The Security Gate and the ruleset are described in German prose in `docs/SICHERHEIT.md` 6.1 and ch. 7.
- What enforces them today:
  - the hooks `.githooks/commit-msg` and `.githooks/prepare-commit-msg`;
  - the workflows `commit-messages.yml`, `dco.yml`, `ci.yml`, `security-lint.yml`, `codeql.yml`, `dependency-review.yml`, `container.yml` and `dependabot-automerge.yml`;
  - the ruleset "main schützen" (id 25871884);
  - `scripts/security-gate.sh`.
- `docs/SICHERHEIT.md` ch. 7 is referenced from 15 places, including comments in `.editorconfig`, `Directory.Build.props` and two C# files.

## Goals / Non-Goals

**Goals:**
- One spec, `contribution-workflow`, that states the current rules as testable requirements.
- The merge rule matches practice, everywhere it is written.
- No reference points to a chapter that no longer holds the rule.

**Non-Goals:**
- Enforcing the merge rule technically. GitHub cannot tell an agent from the owner, because both act with the owner's credentials. The rule binds agents through their instructions; the ruleset and the required checks stay the technical control.

## Decisions

### Merge rule: only on the owner's instruction for that PR (owner decision 2026-12-14)
An agent merges a PR only when the owner has told it to merge that PR and every required check is green. Otherwise only the owner merges.
- **Rejected:** "agents never merge". The owner already uses agents to merge reviewed PRs while away from the desk. A rule that is broken in practice weakens every other rule.
- **Rejected:** agents merge whenever the checks are green. The owner's merge is the acceptance of a change (`openspec/config.yaml`) and stays a human decision.

### Scope: ch. 7 and the ruleset, not all of ch. 6 (owner decision 2026-12-14)
The spec covers what a contributor must do and what blocks a merge: commits, PRs, the ruleset, the Security Gate. The other parts of ch. 6 describe the pipeline and the supply chain. They are a separate capability for a later change.
- **Rejected:** moving ch. 6 and 7 at once. It would exceed one PR of about 400 lines and mix two capabilities.

### Instructions stay, the spec is the contract
`AGENTS.md`, `docs/GUIDELINES.md` and `CONTRIBUTING.md` keep their instructions, because agents and contributors read them, not the spec. They get a link to the spec, and only the merge rule changes in them. `docs/SICHERHEIT.md` ch. 7 and the ruleset bullet of 6.1 are replaced by a link, as `openspec/config.yaml` asks, because they describe behaviour rather than instruct.
- **Rejected:** shortening `AGENTS.md` and GUIDELINES to links. Agents load `AGENTS.md` automatically; a link would cost every agent a second read and make the rules easier to miss.
- **Accepted trade-off:** a rule now appears in the spec and in an instruction file. A later change that alters a rule updates both; the spec delta makes that visible in review.

### Tool names in the spec
The requirement "Automatic security checks" names the tools (CodeQL, Semgrep, gitleaks …) and the required check names. These are the external contract: the ruleset refers to the check names, and an exchanged tool is a change in behaviour that deserves a delta.

### References
All 15 references to `docs/SICHERHEIT.md` ch. 7, 7.1 and 7.2 point to `openspec/specs/contribution-workflow/spec.md`. A German comment line touched this way is translated, nothing else in the file. The reference to 6.1 in `release-android.yml` stays, because it is about the egress allow list of the release job, which remains in 6.1.

No ADR: the merge rule is a working agreement recorded in the spec and the guidelines; it changes no architecture. No update to `docs/THREAT-MODEL.md` other than its reference: row 58 already names the merge by the owner as the control, and the new rule keeps it, because an agent merges only on the owner's word.

## Risks / Trade-offs

- [An agent misreads a general approval as an instruction to merge] → The spec requires an instruction for that PR, and the scenario "No instruction" makes the default explicit.
- [The list of required checks in the spec drifts from the ruleset] → Task 1 compares the spec with the ruleset via `gh api`. A later change to the ruleset needs a spec delta.
- [Comment-only edits in C# files trip the analyzers or `dotnet format`] → The Security Gate in the last group builds and formats everything.

## Migration Plan

None. The change is documentation only; it takes effect when it is merged.
