---
status: open             # open | in-progress | blocked | in-review | done (only the owner sets done)
branch:                  # wp/96309dea-release-pipeline-guard, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: []
security_relevant: true  # release pipeline, signing keys
---

# Release pipeline guard: releases only from `main`, egress blocked in the release job, robust DCO bot rule

## Language
Everything written into the repo is English: code, string literals, comments, documentation, commit messages, PR texts
and the log below. This also applies where surrounding files are still German. This package adds no UI texts.

## Goal
The release job, which holds the APK keystore and the update manifest key, has three gaps:
1. It runs for any tag `v*`, even on a commit that never went through a reviewed PR to `main`.
2. Its network egress is only audited, not blocked.
3. Separately, the DCO check skips every commit whose author *name* ends in `[bot]`, and anyone can set that name.

After this package:
- a release runs only for commits on `main`;
- the release job can only reach a fixed list of hosts;
- the DCO check only skips PRs that GitHub itself reports as opened by a bot.

Background: security audit of 2026-12-03 (findings M1, I4), threat model rows 29, 36 and 53, `docs/SICHERHEIT.md` Kap. 6.1/6.2.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Ancestor check:**
  - The first step after checkout fetches `main` and stops the job unless the tagged commit is an ancestor of `origin/main` (or equal to its head).
  - It runs before Java, .NET or any secret is touched.
  - The checkout uses `fetch-depth: 0` and keeps `persist-credentials: false`. The repository is public, so `git fetch` works without credentials.
- **Egress:**
  - `step-security/harden-runner` in the release job switches from `egress-policy: audit` to `block` with exactly this `allowed-endpoints` list (one per line, port 443):
    - **GitHub:** `github.com`, `api.github.com`, `codeload.github.com`, `uploads.github.com`, `objects.githubusercontent.com`, `release-assets.githubusercontent.com`, `*.actions.githubusercontent.com`, `*.blob.core.windows.net`;
    - **Java (Temurin):** `api.adoptium.net`;
    - **.NET:** `builds.dotnet.microsoft.com`, `dotnetcli.azureedge.net`, `ci.dot.net`, `aka.ms`, `dot.net`;
    - **NuGet:** `api.nuget.org`, `globalcdn.nuget.org`;
    - **Android:** `dl.google.com`, `maven.google.com`;
    - **Sigstore (build provenance):** `fulcio.sigstore.dev`, `rekor.sigstore.dev`, `tuf-repo-cdn.sigstore.dev`.
  - A blocked host makes the release fail, which is the safe failure: no release is published. Adding a host later is a change to this workflow and needs the owner's review.
  - The other workflows keep `audit` (Phase 2, see `docs/SICHERHEIT.md` Kap. 9).
- **DCO bot rule:**
  - `dco.yml` skips the whole check only if the PR author is a bot according to the event (`github.event.pull_request.user.type == 'Bot'`) **and** the login is `dependabot[bot]`. Pass both values through `env`, never inline in `run`.
  - The author-name rule (`*"[bot]"`) is removed. Commits in a human PR are always checked, whatever their author name.

## Out of scope
- Tag rulesets and environment protection rules in the GitHub settings (owner, by hand).
- Play/Direct build variants, manifest expiry (Phase 1).
- Egress blocking in other workflows.

## Allowed files
Only these files may be changed or created in the PR (plus this work package file itself):
- `.github/workflows/release-android.yml`
- `.github/workflows/dco.yml`

If anything else has to change → **stop** (see below).

## Preconditions
- [ ] All packages listed in `depends_on` are in `work/archive/`.
- [ ] Work happens in the DevContainer, `main` is up to date (`git switch main && git pull --ff-only`).
- [ ] `scripts/security-gate.sh` is green on `main` before you start.

## Claiming
1. `git fetch origin --prune`
2. Check whether the branch already exists: `git branch -a --list "*wp/96309dea*"`, and also `gh pr list --state all --head wp/96309dea-release-pipeline-guard`.
   (Do not search for the work ID in PR texts: the PR that created the package mentions it too.)
   If either finds something, or `status` is not `open` → **do not start**, tell the owner.
3. `git switch -c wp/96309dea-release-pipeline-guard`
4. In the front matter, set `status: in-progress` and fill in `branch` and `assignee`.
5. `git commit -s -am "WP 96309dea: claimed"` and `git push -u origin HEAD`. Only the pushed branch counts as a claim.

## Steps
Code blocks are written exactly as they go into the file, including leading spaces; copy the raw text unchanged.

### Step 1: Ancestor check in the release job
- Do: in `release-android.yml`, set `fetch-depth: 0` on the checkout and insert directly after it:

```yaml
      - name: Only release commits that are on main
        env:
          TAG_SHA: ${{ github.sha }}
        run: |
          git fetch --no-tags origin main
          if ! git merge-base --is-ancestor "$TAG_SHA" origin/main; then
            echo "::error::Tag commit $TAG_SHA is not on main; release refused."
            exit 1
          fi
```

- Check: `actionlint` and `zizmor` (part of the gate) are green.

### Step 2: Block egress in the release job
- Do: change the harden-runner step of the release job to `egress-policy: block` with the `allowed-endpoints` list from "Background and decisions" (a YAML block scalar, one `host:443` per line). Add the comment `# Adding a host needs the owner's review (docs/SICHERHEIT.md Kap. 6.1).`
- Check: `actionlint` green.

### Step 3: DCO bot rule
- Do: in `dco.yml`, add `PR_AUTHOR_TYPE: ${{ github.event.pull_request.user.type }}` and `PR_AUTHOR_LOGIN: ${{ github.event.pull_request.user.login }}` to the step's `env`.
  - At the start of the script: if `PR_AUTHOR_TYPE` is `Bot` and `PR_AUTHOR_LOGIN` is `dependabot[bot]`, print `Dependabot PR, DCO check skipped` and `exit 0`.
  - Remove the per-commit `*"[bot]"` skip.
- Check: `actionlint`, `zizmor`, ShellCheck (via actionlint) green.

## Checks (before the PR, all must pass)
- [ ] `scripts/security-gate.sh` is green.
- [ ] `git diff --name-only origin/main...HEAD` lists only allowed files.
- [ ] `grep -n "egress-policy" .github/workflows/release-android.yml` shows `block`; all other workflows are unchanged.
- [ ] On the PR itself, the DCO check runs and is green (it is a human PR, so it must not be skipped).
- [ ] Every commit is signed: `for c in $(git rev-list origin/main..HEAD); do git cat-file -p "$c" | grep -q 'BEGIN SSH SIGNATURE' || echo "UNSIGNED $c"; done` → no output. After pushing, the PR shows every commit as "Verified".

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and says that the ancestor check and the egress list can only be verified fully by the next real release. The owner checks the harden-runner insights of that run.

## Stop conditions
If any of the following happens, **stop immediately**: set `status: blocked`, write what you found into the log and ask the owner. Do not improvise, weaken or suppress anything:
- A commit cannot be signed. Never disable signing (`--no-gpg-sign`, `-c commit.gpgsign=false`).
- A check cannot really run in your environment. Report it as "not run" with the reason; never report it as green.
- A change outside the allowed files would be needed.
- `zizmor` or `actionlint` reports a finding you cannot fix without an ignore.
- The installed harden-runner version does not support wildcard entries in `allowed-endpoints`.
- A command gives a different result than expected.

## Completion by the worker
1. Fill in the log, set `status: in-review`.
2. Commit with `git commit -s`, push, open a PR against `main` that references this file. Mark the PR as security-relevant.
   Fill in the PR template (`.github/pull_request_template.md`) completely; a list of commits is not a description.
3. Do not merge it yourself.

## Acceptance by the owner
On the PR branch: set `status: done`, `git mv work/wp-96309dea-release-pipeline-guard.md work/archive/`, then squash-merge.
After the next real release: check the harden-runner insights; a blocked host is added only by a reviewed change.

## Log (filled in by the worker)
- Date/assignee:
- PR:
- Output of the checks (shortened):
- Deviations/observations:
