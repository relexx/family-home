---
status: done             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch: wp/62b65119-auto-dco-signoff # wp/62b65119-auto-dco-signoff, filled in when claiming
assignee: Claude Opus 5.5 # name/model of the worker, filled in when claiming
depends_on: []
requires: []
touches:
  - .devcontainer/setup-signing.sh
  - .github/CODEOWNERS
  - CONTRIBUTING.md
base: c4aac23
size: S
security_relevant: true  # git hooks run code on the developer machine
---

# Add the DCO sign-off automatically in the DevContainer

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
A forgotten `-s` can no longer fail the required check DCO: a committed git hook adds
`Signed-off-by: <user.name> <user.email>` to every commit message in this repository, and the DevContainer enables the
hook on every start.

## Read first
- `.devcontainer/setup-signing.sh`: runs on every container start (via `post-start.sh`), exits early without `user.email`.
- `CONTRIBUTING.md`, section on the DCO.
- `.github/CODEOWNERS`.
- `git help interpret-trailers` (options `--in-place`, `--if-exists`, `--trailer`) and `git help githooks`
  (`prepare-commit-msg`, `core.hooksPath`).

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Why:** in PR #13 the DCO check failed because one commit was made without `-s`.
- **A committed hook directory**, `.githooks/`, instead of a hook in `.git/hooks`: the hook is versioned and reviewed
  like any other code. The hook is `.githooks/prepare-commit-msg` (bash, executable, `set -euo pipefail`).
- **Behaviour of the hook:**
  - It reads `user.name` and `user.email` from git; if either is empty, it does nothing and exits 0.
  - It adds the trailer to the message file (`$1`) with `git interpret-trailers --in-place --if-exists addIfDifferent`,
    so an identical `Signed-off-by` (e.g. from `-s`) is never added twice and other trailers such as
    `Co-Authored-By` stay.
  - Merge commits get a sign-off as well. That is harmless; the DCO check ignores merges.
  - A header comment says what it does, that `.devcontainer/setup-signing.sh` enables it, and that it is idempotent.
- **Enabling:** `setup-signing.sh` sets `core.hooksPath` to `.githooks` **repo-locally** (not `--global`), right after the
  existing `git config --global` lines. It must work no matter from which directory the script is started, so it
  resolves the repository from the script's own location. The header comment of the script gets one sentence saying
  that it also enables the repo's git hooks. Without `user.email` the script already exits early; that is correct,
  because a sign-off would be useless then.
- **Security:** with `core.hooksPath`, every file in `.githooks/` runs on the developer machine. Therefore
  `.githooks/` gets its own line in `.github/CODEOWNERS`, aligned like the `/.devcontainer/` line, with the same owner.
- **Documentation:** `CONTRIBUTING.md` keeps `git commit -s` for contributors outside the DevContainer and gets, after
  the first code block of the DCO section, exactly this sentence:
  `In the DevContainer, the hook .githooks/prepare-commit-msg adds the sign-off automatically (enabled by .devcontainer/setup-signing.sh).`
  (with the two paths in backticks). The rest of `CONTRIBUTING.md` stays German (work package bd2b179e translates it).
- The author built and tested this approach before writing the package (throwaway `HOME` and repository): sign-off
  added for `-m`, together with other trailers and for merges; no duplicate with `-s`; nothing without `user.email`;
  `core.hooksPath` set correctly when started from another directory; commit still signed; ShellCheck green.

## Out of scope
- Other hooks (no pre-commit or pre-push checks).
- The DCO workflow.
- Translating `CONTRIBUTING.md`.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- `.githooks/prepare-commit-msg` (new, mode 755)
- `.devcontainer/setup-signing.sh`
- `.github/CODEOWNERS`
- `CONTRIBUTING.md` (only the one sentence)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met.
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] `git config --global --get commit.gpgsign` → `true` (signing from wp-30936f54 is active).
- [ ] Anchor checks: `grep -c 'git config --global tag.gpgsign true' .devcontainer/setup-signing.sh` → `1`;
      `grep -c '^/.devcontainer/' .github/CODEOWNERS` → `1`.

## Steps

### Step 1: The hook
- Do: write `.githooks/prepare-commit-msg` as decided; make it executable and commit the mode
  (`git update-index --chmod=+x` if needed).
- Check: `git ls-files -s .githooks/prepare-commit-msg` starts with `100755`;
  `shellcheck .githooks/prepare-commit-msg` → no output (the Security Gate only checks `*.sh`, so run it explicitly).

### Step 2: Enable it, CODEOWNERS, CONTRIBUTING
- Do: the changes to `setup-signing.sh`, `CODEOWNERS` and `CONTRIBUTING.md` as decided.
- Check: `shellcheck .devcontainer/setup-signing.sh` → no output.

### Step 3: Test in a throwaway environment, then use it
- Do: run the test from "Tests" (never with the real `HOME`).
- Do: `bash .devcontainer/setup-signing.sh`, then `git config core.hooksPath` → `.githooks`.
- From now on, make the remaining commits of this package **without** `-s`.

## Tests
No test file is committed; run this check in a shell and record the output in the log. It uses a temporary `HOME` and
repository so that the real git configuration is not touched:

```bash
real_home="$HOME"; t="$(mktemp -d)"; export HOME="$t/home"; mkdir -p "$HOME/.signing"
git config --global user.email test@example.org; git config --global user.name Test
git init -q "$t/r"; mkdir -p "$t/r/.devcontainer" "$t/r/.githooks"
cp .devcontainer/setup-signing.sh "$t/r/.devcontainer/"; cp .githooks/prepare-commit-msg "$t/r/.githooks/"
(cd "$t" && FAMILYHOME_SIGNING_DIR="$HOME/.signing" bash r/.devcontainer/setup-signing.sh > /dev/null)
git -C "$t/r" config core.hooksPath
(cd "$t/r" && git commit -q --allow-empty -m one && git log -1 --format=%B | grep -c "Signed-off-by: Test <test@example.org>")
(cd "$t/r" && git commit -q --allow-empty -s -m two && git log -1 --format=%B | grep -c "Signed-off-by")
(cd "$t/r" && git commit -q --allow-empty -m three -m "Co-Authored-By: X <x@example.org>" && git log -1 --format=%B | grep -c -e "Co-Authored-By" -e "Signed-off-by")
(cd "$t/r" && git config user.email "" && git commit -q --allow-empty -m four && git log -1 --format=%B | grep -c "Signed-off-by" || true)
(cd "$t/r" && git log -2 --format='sig=%G?' | tail -1)
rm -rf "$t"; export HOME="$real_home"
```

Expected, in this order: `.githooks`, `1` (positive), `1` (no duplicate with `-s`), `2` (other trailers kept), `0`
(negative: no sign-off without an e-mail), `sig=G` (commit three still signed). Afterwards
`git config --global user.email` prints the real address again.

## Documentation to update
- `CONTRIBUTING.md`: the one sentence above. Nothing else.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] The test above gave exactly the expected output.
- [ ] At least one commit of this PR was made without `-s` and has a sign-off.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green, including DCO.
- [ ] The PR is marked security-relevant (git hooks run code on the developer machine).

### Owner verification
- After the next container start: `git config core.hooksPath` → `.githooks`, and a commit without `-s` has a sign-off.

## Stop conditions (in addition to `work/README.md`)
- The test changed the real git configuration.
- The sign-off is missing for a commit without `-s`, or appears twice with `-s`.

## Log (filled in by the worker)
- Status history:
  - 2026-12-07 in-progress Claude Opus 5.5
  - 2026-12-07 in-review Claude Opus 5.5
  - 2026-12-07 done owner (PR merged; archived afterwards by Claude Opus 5.5 on work-package-management)
- Assignee and model: Claude Opus 5.5 (claude-opus-5-5), Claude Code in the DevContainer
- PR: https://github.com/relexx/family-home/pull/67
- Time spent: about 20 minutes
- Output of the checks (shortened):
  - Claiming: status open, no branch, no PR, nothing in progress; `main` 2 commits ahead of `base` (#64, #65, docs and
    work packages only); anchors → `1`, `1`; `commit.gpgsign` → `true`. Security Gate on `main` was green earlier the
    same night (82905b3; #65 changes only docs).
  - Step 1: `git ls-files -s .githooks/prepare-commit-msg` → `100755 …`; `shellcheck` → no output.
  - Step 2: `shellcheck .devcontainer/setup-signing.sh` → no output.
  - Step 3: `bash .devcontainer/setup-signing.sh`, then `git config core.hooksPath` → `.githooks`.
  - Completion: `scripts/security-gate.sh` → "Security Gate bestanden."; diff, signature and sign-off checks below in the PR.
- Output of the test: `.githooks`, `1`, `1`, `2`, `0`, `sig=G` (exactly as expected); `git config --global user.email`
  unchanged afterwards.
- Commit made without `-s`: "WP 62b65119: in review" (this log commit); its sign-off comes from the hook.
- Checks not run, with reason: none
- Questions to the owner: none
- Deviations/observations:
  - `core.hooksPath` is repo-local, so it also applies to other worktrees and branches of the clone. On branches
    without `.githooks/` (all branches cut before this PR is merged) git finds no hook and commits behave as before;
    `-s` is still needed there.
