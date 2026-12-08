---
status: done             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch: wp/96309dea-release-pipeline-guard # wp/96309dea-release-pipeline-guard, filled in when claiming
assignee: agent          # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: []
requires: []
touches:
  - .github/workflows/release-android.yml
  - .github/workflows/dco.yml
base: c4aac23
size: S
security_relevant: true  # release pipeline, signing keys
---

# Release pipeline guard: releases only from `main`, egress blocked in the release job, robust DCO bot rule

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The release job, which holds the APK keystore and the update manifest key, has two gaps, and the DCO check has one:
1. The release runs for any tag `v*`, even on a commit that never went through a reviewed PR to `main`.
2. Its network egress is only audited, not blocked.
3. The DCO check skips every commit whose author *name* ends in `[bot]`, and anyone can set that name.

After this package a release runs only for commits on `main`, the release job can reach only a fixed list of hosts, and
the DCO check skips only PRs that GitHub itself reports as opened by Dependabot.

Background: security audit of 2026-12-03 (findings M1, I4), threat model rows 29, 36 and 53, `docs/SICHERHEIT.md` Kap. 6.1/6.2.

## Read first
- `.github/workflows/release-android.yml` and `.github/workflows/dco.yml`: the whole files.
- `docs/SICHERHEIT.md` Kap. 6.1 and 6.2 (pipeline rules: pinned actions, minimal permissions, `persist-credentials: false`).
- Any other workflow using `step-security/harden-runner`, to see the syntax of `allowed-endpoints` in this repo.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Ancestor check:**
  - A new step directly after the checkout fetches `main` and fails the job unless the tagged commit is an ancestor of
    `origin/main` (or equal to its head). It runs before Java, .NET or any secret is touched.
  - The tag commit is passed through `env` (`${{ github.sha }}`), never inline in `run`. On failure it prints a
    `::error::` line that names the commit and says the release was refused.
  - The checkout gets `fetch-depth: 0` and keeps `persist-credentials: false`. The repository is public, so `git fetch`
    works without credentials.
- **Egress:**
  - `step-security/harden-runner` in the release job switches from `egress-policy: audit` to `block` with exactly this
    `allowed-endpoints` list (each as `host:443`, one per line in a block scalar):
    - GitHub: `github.com`, `api.github.com`, `codeload.github.com`, `uploads.github.com`, `objects.githubusercontent.com`,
      `release-assets.githubusercontent.com`, `*.actions.githubusercontent.com`, `*.blob.core.windows.net`;
    - Java (Temurin): `api.adoptium.net`;
    - .NET: `builds.dotnet.microsoft.com`, `dotnetcli.azureedge.net`, `ci.dot.net`, `aka.ms`, `dot.net`;
    - NuGet: `api.nuget.org`, `globalcdn.nuget.org`;
    - Android: `dl.google.com`, `maven.google.com`;
    - Sigstore (build provenance): `fulcio.sigstore.dev`, `rekor.sigstore.dev`, `tuf-repo-cdn.sigstore.dev`.
  - Above the list, the comment `# Adding a host needs the owner's review (docs/SICHERHEIT.md Kap. 6.1).`
  - A blocked host makes the release fail, which is the safe failure: no release is published.
  - The other workflows keep `audit` (Phase 2, `docs/SICHERHEIT.md` Kap. 9).
- **DCO bot rule:**
  - The step gets `PR_AUTHOR_TYPE: ${{ github.event.pull_request.user.type }}` and
    `PR_AUTHOR_LOGIN: ${{ github.event.pull_request.user.login }}` in its `env`.
  - The script skips the whole check only if `PR_AUTHOR_TYPE` is `Bot` **and** `PR_AUTHOR_LOGIN` is `dependabot[bot]`;
    it then prints `Dependabot PR, DCO check skipped` and exits 0.
  - The per-commit skip for author names ending in `[bot]` is removed. Commits in a human PR are always checked.

## Out of scope
- Tag rulesets and environment protection rules (already set by the owner on 2026-12-05).
- Play/Direct build variants, manifest expiry (Phase 1).
- Egress blocking in other workflows.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- `.github/workflows/release-android.yml`
- `.github/workflows/dco.yml`

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met.
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'egress-policy: audit' .github/workflows/release-android.yml` → `1`;
      `grep -c '\[bot\]' .github/workflows/dco.yml` → at least `1`.

## Steps

### Step 1: Ancestor check in the release job
- Do: as decided under "Ancestor check".
- Check: `actionlint` and `zizmor` are green (`scripts/security-gate.sh` runs both).

### Step 2: Block egress in the release job
- Do: as decided under "Egress".
- Check: `grep -c 'egress-policy: block' .github/workflows/release-android.yml` → `1`;
  `git diff origin/main -- .github/workflows | grep -c 'egress-policy'` shows changes only in `release-android.yml`.

### Step 3: DCO bot rule
- Do: as decided under "DCO bot rule".
- Check: `actionlint` (includes ShellCheck for `run:` scripts) and `zizmor` are green;
  `grep -c 'author_name.*\[bot\]' .github/workflows/dco.yml` → `0`.

## Tests
There is no test harness for workflows. The checks above and the real runs replace it:
- positive: the DCO check runs on this PR itself (a human PR) and is green.
- negative: none possible before the next release; see "Owner verification".

## Documentation to update
- none: `docs/SICHERHEIT.md` Kap. 6.1/6.2 already describe both rules as the target.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] On the PR, the DCO check ran (not skipped) and is green.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and says that the ancestor check and the egress list can only be verified by
      the next real release.

### Owner verification
- At the next real release: the step "Only release commits that are on main" (or however the worker named it) passed,
  and the harden-runner insights show no blocked host. A blocked host is added only by a reviewed change.

## Stop conditions (in addition to `work/README.md`)
- `zizmor` or `actionlint` reports a finding that cannot be fixed without an ignore.
- The harden-runner version used in this repo does not support wildcard entries in `allowed-endpoints`.

## Log (filled in by the worker)
- Status history:
  - 2026-12-07 in-progress agent
  - 2026-12-07 in-review agent
  - 2026-12-08 done agent (completion rules of #77: status done, archived in this PR)
- Assignee: agent
- PR: https://github.com/relexx/family-home/pull/74
- Time spent: about 20 minutes
- Output of the checks (shortened):
  - Claiming: status open, no deps, no branch, no PR, nothing in progress with overlapping `touches`; anchors → `1`, `1`.
  - Step 1: `actionlint` → no output; `zizmor --offline` → "No findings" (3 suppressed, the same 3 as on `main`).
  - Step 2: `egress-policy: block` → `1`; `git diff origin/main -- .github/workflows | grep -c 'egress-policy'` → `2`
    (the removed `audit` line and the added `block` line), both in `release-android.yml` only.
  - Step 3: `actionlint` → no output; `zizmor` → "No findings" (1 suppressed, as on `main`);
    `grep -c 'author_name.*\[bot\]'` → `0`.
  - Completion: `scripts/security-gate.sh` → "Security Gate bestanden."; diff lists only allowed files; all commits
    signed and signed off.
- Checks not run, with reason: the ancestor check and the egress list can only be verified by the next real release
  (owner verification). The DCO check on this PR is the positive test; see the PR checks.
- Questions to the owner: none
- Deviations/observations:
  - harden-runner v2.23.0 (pinned in this repo) supports wildcard entries in `allowed-endpoints`, so the stop
    condition did not apply. No other workflow in the repo used `allowed-endpoints` yet; the list uses a folded block
    scalar (`>`), one host per line, as in harden-runner's documentation.
  - The ancestor step fetches `main` explicitly (`+refs/heads/main:refs/remotes/origin/main`, `--no-tags`) instead of
    relying on the refs the checkout created; `git merge-base --is-ancestor` also accepts the head of `main` itself.
  - The step name is "Only release commits that are on main" (for the owner verification).
