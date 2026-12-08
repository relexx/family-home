---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/<work-id>-<short-name>, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [62b65119]   # the repo-local core.hooksPath=.githooks that makes the new hook run
requires: []
touches:
  - .github/CODEOWNERS
  - .github/pull_request_template.md
  - CLAUDE.md
  - CONTRIBUTING.md
  - README.md
  - docs/SICHERHEIT.md
  - docs/THREAT-MODEL.md
base: 8b0c621
size: L
security_relevant: true  # new required pipeline check, a git hook that runs on the developer machine, agent settings
---

# No AI attribution in commits and PRs

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Commit messages and PR texts no longer say which AI provider, model or tool was used. Agents are configured not to add
such lines, a git hook rejects them locally, and a required check rejects them in every PR. Process descriptions in the
docs use neutral terms. Reason: such mentions let an attacker look for vulnerabilities typical of a known model.

## Read first
- `.githooks/prepare-commit-msg`: the existing hook (style, header comment, `set -euo pipefail`).
- `.devcontainer/setup-signing.sh`: sets `core.hooksPath=.githooks` repo-locally, so every file in `.githooks/` runs.
- `.github/workflows/dco.yml`: the pattern for a PR check over commit messages (permissions, pinned checkout, bot skip).
- `scripts/test-firewall-refresh.sh`: the style of a shell test script in this repo.
- `docs/SICHERHEIT.md` ch. 6.2 (workflow table) and ch. 8 (development environment), `docs/THREAT-MODEL.md` (row format).
- `git help githooks` (`commit-msg`) and `git help stripspace` (`--strip-comments`).

## Background and decisions
All decisions are settled with the owner (2026-12-07); do not decide anything differently.
- **Why:** after an internal security meeting the owner decided that agents never sign or label their work with a
  provider or model. So far Claude Code added `Co-Authored-By: <model> <noreply@…>` to commits and
  "Generated with …" to PRs. Because squash merges use the commit messages (`squash_merge_commit_message:
  COMMIT_MESSAGES`, verified with `gh api repos/{owner}/{repo}`), these lines reached `main`.
- **The history is not rewritten** (owner's decision). Older commits on `main` and the files in `work/archive/` stay as
  they are.
- **Term list** (single source, owner's decisions 2026-12-07):
  - Matched as a **substring**, case-insensitive: `claude`, `opus`, `sonnet`, `anthropic`, `openai`, `codex`,
    `copilot`, `gemini`, `qwen`, `mistral`, `gpt`, `chatgpt`, `llama`, `deepseek`, `kilocode`. Glued forms such as
    `claude-opus-5-5`, `ClaudeCode`, `Sonnett`, `gpt-4o`, `codellama` and `noreply@anthropic.com` are caught as well.
  - Matched as a **whole word**, case-insensitive: `cline`, `kilo`, `grok`. A word here means: not directly preceded
    or followed by an ASCII letter (digits, `-`, `_`, `.` and spaces are boundaries). Reason: as substrings they hit
    ordinary words (`decline`, `incline`, `kilobyte`, `kilometre`, `grokking`); "decline" is likely in the coming
    enrollment packages. `Cline`, `cline-3`, `Kilo Code`, `grok4` and `Grok-2` are caught.
  - Both lists live only in `scripts/check-no-ai-attribution.sh`, as two arrays at the top (substring, whole word)
    with a comment saying that they are the single source and that extending them is an owner decision. Hook and CI
    call this script; nothing else holds its own copy.
- **What is checked:** commit messages (subject, body, all trailers) and PR title and body. **Not** checked: file
  contents. File names, tool configuration and commands must keep working (`CLAUDE.md`, `.claude/`, the claude-code
  DevContainer feature, firewall host names, `claude-config` volume).
- **Consequence for everyone, including you:** commit messages and PR texts cannot mention the agent instructions file
  or the agent settings directory by name. Write "agent instructions" and "agent settings" instead. This applies to the
  commits and the PR of this package.
- **Script `scripts/check-no-ai-attribution.sh`** (bash, executable, `set -euo pipefail`, header comment):
  - Usage: `scripts/check-no-ai-attribution.sh [FILE…]`; without arguments it reads standard input.
  - For every hit it prints one line `<source>:<line>: names an AI provider or model: <term>` (`<source>` is the file
    name or `stdin`) and exits `1`. Without a hit it prints nothing and exits `0`. An unreadable file exits `2`.
  - Behaviour must not depend on the locale.
- **Hook `.githooks/commit-msg`** (bash, executable, `set -euo pipefail`, header comment like the existing hook):
  - It checks the message in `$1` **without** comment lines and without everything from the scissors line on
    (`git commit -v`). Reason: git's comment block lists changed files, and a file such as the agent instructions file
    would otherwise reject every commit that touches it. Use `git stripspace --strip-comments` (it honours
    `core.commentChar`) after cutting at the scissors line.
  - On a hit it prints the script's output and then exactly
    `commit-msg: commit rejected. Remove AI provider and model names from the message (see CONTRIBUTING.md).`
    and exits `1`.
  - It finds the script relative to the repository root (`git rev-parse --show-toplevel`). If the script is missing or
    not executable, the hook fails closed with exit `1` and a one-line message saying so.
  - `.githooks/` is already enabled by `setup-signing.sh` and owned in `CODEOWNERS`; nothing to change there.
- **Workflow `.github/workflows/no-ai-attribution.yml`**, workflow and job name `No AI attribution` (this becomes the
  required check):
  - Trigger `pull_request` with types `opened`, `edited`, `synchronize`, `reopened` (`edited`: a changed PR text is
    checked again).
  - `permissions: {}` at the top, the job only `contents: read`; checkout with the same pinned SHA as `dco.yml`
    (`actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1`), `persist-credentials: false`,
    `fetch-depth: 0`, `ref` = head SHA.
  - Steps: run `bash scripts/test-no-ai-attribution.sh`; then check PR title and body; then every commit message in
    `base.sha..head.sha` (merge commits included).
  - PR title and body only via `env:` from `github.event.pull_request.title` / `.body`, never interpolated into `run:`
    (template injection; zizmor). An empty body is fine.
  - Bots are skipped, as in `dco.yml`: commits whose author name ends in `[bot]`, and title/body if
    `github.event.pull_request.user.login` ends in `[bot]`. Reason: Dependabot updates the claude-code DevContainer
    feature and names it in its texts; that only repeats what the configuration shows anyway. Print a line for every
    skip.
  - Every hit becomes an `::error::` annotation with the script's line.
- **Agent setting:** a new `.claude/settings.json` with exactly this content and nothing else (no permissions, no
  hooks, no environment):

```json
{ "attribution": { "commit": "", "pr": "" } }
```

  Empty strings switch off the commit trailer and the PR line of Claude Code. The `.claude/` directory then becomes
  part of the repo, and project settings there can change what an agent may do; so it gets a `CODEOWNERS` line
  `/.claude/` aligned like the others, with the same owner. The rule in `CLAUDE.md` (below) also covers agents that
  do not read this file.
- **Neutral wording (only these places):** statements about *who works* on the code get neutral terms.
  Names that identify a tool the repo installs or configures stay (DevContainer files, firewall, setup instructions
  in `README.md`, `docs/SICHERHEIT.md` ch. 8 apart from the one bullet below, rows 55 and 58 of the threat model,
  `/security-review` as a command name, file names, commands). New text is English, as `work/README.md` requires;
  a German sentence that is changed is translated as a whole.

| File | Exact current text (anchor) | New text |
|---|---|---|
| `CLAUDE.md` | `# FamilyHome – Hinweise für Claude` | `# FamilyHome – notes for AI agents` |
| `README.md` | `- Hinweise für die Arbeit mit Claude Code: [CLAUDE.md](CLAUDE.md)` | `- Notes for AI agents: [CLAUDE.md](CLAUDE.md)` |
| `.github/pull_request_template.md` | `` - [ ] Ergebnis von `/security-review` (Claude Code) bzw. manuelles Security-Review angehängt `` | `` - [ ] Result of `/security-review` or of a manual security review attached `` |
| `docs/SICHERHEIT.md` ch. 7.1 | item 4 starting with `**Review durch CODEOWNER.**` | `` 4. **Review by the CODEOWNER.** Whoever works with an AI agent also runs `/security-review` on the branch and attaches the result to the PR. `` |
| `docs/SICHERHEIT.md` ch. 8 | the bullet starting with `- Claude arbeitet auf Feature-Branches` | `` - AI agents work on feature branches, run the Security Gate and open PRs. Merges into `main` go only through the required checks and the owner's approval. `` |
| `docs/THREAT-MODEL.md` | `[DevContainer: Claude, AI workers, project code, dependencies]` | `[DevContainer: AI agents, project code, dependencies]` |

- **New rules in the docs** (English):
  - `CLAUDE.md`, section "Sicherheit (Zero Trust)", a new bullet right after the one starting with
    `- Keine Telemetrie- oder Tracking-SDKs`, exactly:
    `` - No attribution: commit messages, PR titles and texts and work package logs never name an AI provider, model or tool (no `Co-Authored-By` for an agent, no "Generated with …" line). Enforced by `.githooks/commit-msg` and the required check **No AI attribution**; the term list is in `scripts/check-no-ai-attribution.sh`. ``
  - `CONTRIBUTING.md`, after the sentence starting with `In the DevContainer, the hook`, exactly:
    `` Commit messages and PR texts never name an AI provider, model or tool (no `Co-Authored-By` trailer for an agent). The hook `.githooks/commit-msg` and the required check **No AI attribution** reject them; outside the DevContainer, enable the hooks with `git config core.hooksPath .githooks`. ``
  - `docs/SICHERHEIT.md` ch. 6.2: a table row for `no-ai-attribution.yml`, trigger `PR`, content: PR title, PR text and
    every commit message contain no AI provider or model name (term list in `scripts/check-no-ai-attribution.sh`, bots
    exempt). Ch. 8: a new bullet after the replaced one, saying that agents add no attribution, how this is enforced
    (agent setting, hook, required check), and the remaining risk (next item).
  - `docs/THREAT-MODEL.md`: row `59`, boundary `–` (public repository), STRIDE `I`. Threat: public commit messages
    and PR texts name the AI provider or model, and an attacker searches the code for weaknesses typical of that
    model. Countermeasure: agent setting, commit-msg hook, required check over PR title, text and commit messages.
    Remaining risk: the DevContainer configuration names the tooling, older commits on `main` keep their trailers (the
    history is not rewritten, owner's decision 2026-12-07), the code style may hint at AI authorship. Status
    `implemented`. The `Stand:` date in line 3 becomes the date of your change.
- The author verified on `main` at `base`: all anchors (see "Preconditions"); `.claude/` does not exist and is not
  ignored by `.gitignore`; the Security Gate and `security-lint.yml` run ShellCheck only on `*.sh`, so the hook needs
  an explicit ShellCheck run; `scripts/test-firewall-refresh.sh` is not run by any workflow, which is why the new test
  script is run by the new workflow itself.

## Out of scope
- Rewriting history or editing `work/archive/`.
- File contents outside the six neutral-wording places (no repo-wide search and replace).
- Repository settings and the ruleset (squash message, required checks): the owner does that, see "Owner verification".
- Extending the term list beyond the eighteen terms above.
- Running the check from `scripts/security-gate.sh`.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- `scripts/check-no-ai-attribution.sh` (new, mode 755)
- `scripts/test-no-ai-attribution.sh` (new, mode 755)
- `.githooks/commit-msg` (new, mode 755)
- `.github/workflows/no-ai-attribution.yml` (new)
- `.claude/settings.json` (new)
- `.github/CODEOWNERS` (only the `/.claude/` line)
- `.github/pull_request_template.md`, `README.md` (only the line in the table)
- `CLAUDE.md` (only the heading and the new bullet)
- `CONTRIBUTING.md` (only the new sentence)
- `docs/SICHERHEIT.md` (only ch. 6.2 and the places in ch. 7.1 and 8 named above)
- `docs/THREAT-MODEL.md` (only line 3, the boundary line and row 59)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met.
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] `git config core.hooksPath` → `.githooks`.
- [ ] Anchor checks, each → `1`:
      `grep -cF '# FamilyHome – Hinweise für Claude' CLAUDE.md`;
      `grep -c '^- Keine Telemetrie- oder Tracking-SDKs' CLAUDE.md`;
      `grep -cF -- '- Hinweise für die Arbeit mit Claude Code: [CLAUDE.md](CLAUDE.md)' README.md`;
      `` grep -cF 'Ergebnis von `/security-review` (Claude Code) bzw. manuelles Security-Review angehängt' .github/pull_request_template.md ``;
      `grep -cF 'Wer mit Claude arbeitet, lässt zusätzlich' docs/SICHERHEIT.md`;
      `grep -c '^- Claude arbeitet auf Feature-Branches' docs/SICHERHEIT.md`;
      `grep -cF '[DevContainer: Claude, AI workers, project code, dependencies]' docs/THREAT-MODEL.md`;
      `grep -c '^| 58 | TB12 |' docs/THREAT-MODEL.md`;
      `grep -c '^In the DevContainer, the hook' CONTRIBUTING.md`;
      `` grep -c '^| `dco.yml` | PR |' docs/SICHERHEIT.md ``;
      `grep -c '^/.githooks/' .github/CODEOWNERS`.
- [ ] `git ls-files .claude scripts/check-no-ai-attribution.sh .githooks/commit-msg` → no output.

## Steps

### Step 1: Check script and its tests
- Do: write `scripts/check-no-ai-attribution.sh` as decided, and `scripts/test-no-ai-attribution.sh` with the script
  cases from "Tests".
- Check: `bash scripts/test-no-ai-attribution.sh` → exit `0`;
  `printf 'fix\n\nCo-Authored-By: X <noreply@anthropic.com>\n' | scripts/check-no-ai-attribution.sh; echo $?` →
  `stdin:3: names an AI provider or model: anthropic` and `1`; `shellcheck scripts/*-no-ai-attribution.sh` → no output.

### Step 2: The commit-msg hook
- Do: write `.githooks/commit-msg` as decided and add the hook cases from "Tests" to the test script.
- Check: `bash scripts/test-no-ai-attribution.sh` → exit `0`; `shellcheck .githooks/commit-msg` → no output;
  `git ls-files -s .githooks/commit-msg scripts/check-no-ai-attribution.sh scripts/test-no-ai-attribution.sh` → all
  start with `100755`. From now on the hook checks your own commits.

### Step 3: The workflow
- Do: write `.github/workflows/no-ai-attribution.yml` as decided.
- Check: `actionlint` → no output; `zizmor .github/workflows/no-ai-attribution.yml` → no findings.

### Step 4: Agent setting and CODEOWNERS
- Do: `.claude/settings.json` with exactly the content above; the `/.claude/` line in `.github/CODEOWNERS`.
- Check: `python3 -m json.tool .claude/settings.json` → valid; `grep -c '^/.claude/' .github/CODEOWNERS` → `1`.

### Step 5: Neutral wording
- Do: the six replacements from the table.
- Check: `grep -cE 'Hinweise für Claude|Arbeit mit Claude Code|Wer mit Claude|^- Claude arbeitet|DevContainer: Claude|\(Claude Code\) bzw' CLAUDE.md README.md docs/SICHERHEIT.md docs/THREAT-MODEL.md .github/pull_request_template.md`
  → `0` for every file.

### Step 6: Rules in the docs
- Do: the new bullet in `CLAUDE.md`, the sentence in `CONTRIBUTING.md`, the row and the bullet in
  `docs/SICHERHEIT.md`, row 59 and the date in `docs/THREAT-MODEL.md`.
- Check: `grep -c '^- No attribution: ' CLAUDE.md` → `1`; `grep -c 'core.hooksPath .githooks' CONTRIBUTING.md` → `1`;
  `grep -c 'no-ai-attribution.yml' docs/SICHERHEIT.md` → `1`; `grep -c '^| 59 |' docs/THREAT-MODEL.md` → `1`.

## Tests
File `scripts/test-no-ai-attribution.sh` (bash, `set -euo pipefail`, temporary directory removed by a `trap`, exits
non-zero on the first failed assertion and prints which one). It must neither read nor change the real git
configuration: for the hook cases use a throwaway repository with `GIT_CONFIG_GLOBAL` pointing to a temporary file and
`GIT_CONFIG_NOSYSTEM=1`. Commit signing is then simply not configured there; that is not "disabling signing" in the
sense of `work/README.md`.
- Script, positive (exit `0`, no output): a plain message; `Decline an invitation`, `incline`, `64 kilobytes`,
  `grokking`; a message with only a `Signed-off-by` trailer; empty input;
  two clean files given as arguments.
- Script, negative (exit `1`): each of the eighteen terms once in upper or mixed case; `Kilo Code`; `grok4`;
  `cline-3`; `Sonnett`; `claude-opus-5-5`; a
  `Co-Authored-By` trailer with `noreply@anthropic.com`; the line
  `🤖 Generated with [Claude Code](https://claude.com/claude-code)`; a hit in line 2 of the second of two files
  (the output names that file and line `2`); an unreadable file (exit `2`).
- Hook, positive (commit created): a clean message; a message whose only hit is in a comment line
  (`#	modified:   CLAUDE.md`); a hit only below the scissors line of `git commit -v`.
- Hook, negative (commit rejected, exit status non-zero, the exact rejection line printed): a hit in the subject; a hit
  in a trailer; the script missing from the throwaway repository.

## Documentation to update
- `CLAUDE.md`, `CONTRIBUTING.md`, `docs/SICHERHEIT.md` ch. 6.2 and 8, `docs/THREAT-MODEL.md`: as in "Background and
  decisions". Nothing else.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `bash scripts/test-no-ai-attribution.sh` → exit `0`.
- [ ] Your own commit messages pass: `git log --format=%B origin/main..HEAD | scripts/check-no-ai-attribution.sh` →
      no output, exit `0`.
- [ ] Your PR title and text pass: write both into a file and run the script on it → no output, exit `0`.
- [ ] The workflow `No AI attribution` ran on your PR and is green.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green, and `No AI attribution` is green.
- [ ] The PR is marked security-relevant (new pipeline check, git hook, agent settings).

### Owner verification
- After merging, in the ruleset for `main`: add `No AI attribution` as a required status check. PRs opened before
  this package still carry old trailers in their commits; when squash-merging them, remove the `Co-Authored-By`
  lines in the merge dialog, or merge them before making the check required.
- In the DevContainer, in a throwaway clone (`git clone -q . /tmp/t && cd /tmp/t && git config core.hooksPath .githooks`):
  `git commit --allow-empty -m test -m "Co-Authored-By: X <noreply@anthropic.com>"` → rejected with the exact
  rejection line; `git commit --allow-empty -m test` → commit created. Then `rm -rf /tmp/t`.
- Start a new agent session and let it make a commit and open a draft PR: neither contains a trailer or a
  "Generated with" line.

## Stop conditions (in addition to `work/README.md`)
- The hook rejects a commit of this package and the only way out would be to name a file or tool differently than
  "agent instructions" / "agent settings", or to bypass the hook.
- The agent setting needs more keys than `attribution` to work.
- zizmor or actionlint report a finding in the new workflow that cannot be fixed without changing a decision above.

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
