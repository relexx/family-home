---
status: done             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch: wp/3399485c-lockfiles-sdk-pin # wp/3399485c-lockfiles-sdk-pin, filled in when claiming
assignee: agent          # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: []
requires: []
touches:
  - global.json
  - .devcontainer/Dockerfile
  - .github/workflows/ci.yml
  - .github/workflows/release-android.yml
  - .github/workflows/devcontainer.yml
  - .github/dependabot.yml
  - docs/SICHERHEIT.md
base: c4aac23
size: L
security_relevant: true  # pipeline (workflows) and supply chain (lock files, SDK)
---

# Commit the Android lock file and pin the .NET SDK exactly for Android

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The Android project gets a committed `packages.lock.json`, so that it is restored in locked mode like all other
projects. So that the Android build does not break on every SDK patch as a result, the SDK version is pinned exactly in
one place (`global.json`), and the DevContainer and the Android CI jobs use and check exactly that version.

## Read first
- `docs/SICHERHEIT.md` Kap. 6.3 (supply chain in the build) and the workflow table in Kap. 6.2.
- `global.json`, the `# .NET SDK` section of `.devcontainer/Dockerfile`.
- `.github/workflows/ci.yml` (jobs `build-test` and `android`), `.github/workflows/release-android.yml`,
  `.github/workflows/devcontainer.yml` (step `Werkzeuge im Image prüfen`), `.github/dependabot.yml`.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Why the SDK matters:** the Android lock file contains `Microsoft.NET.ILLink.Tasks`, an implicit dependency added by
  the SDK. Its version is the runtime version shipped with the SDK (SDK `10.0.403` → `10.0.14`). With any other SDK,
  locked restore fails (NU1004). Other projects are not affected.
- **The lock file is generated fresh** by the worker with `dotnet restore src/FamilyHome.Client.Android --force-evaluate`.
  An untracked copy in someone's working tree is not used: the author found that such a copy from before the package
  updates of PR #53/#62 lacks `Microsoft.NET.ILLink.Tasks`, while a freshly generated one (2026-12-05) has `10.0.14`.
- **Single source:** `global.json` names the exact version `10.0.403`. `rollForward: latestFeature` and the `test`
  section stay, so that the server image (`sdk:10.0`) and other machines keep building; for them it is a minimum.
- **Exact only where the Android lock file is created or checked:**
  - DevContainer: `ARG DOTNET_CHANNEL=10.0` becomes `ARG DOTNET_SDK_VERSION=10.0.403` with the comment
    `# Must match global.json (Android lock file, docs/SICHERHEIT.md 6.3); checked in devcontainer.yml`, and the install
    script gets `--version ${DOTNET_SDK_VERSION}` instead of `--channel ${DOTNET_CHANNEL}`.
  - `devcontainer.yml`: `global.json` is added to `paths` of both triggers. A new step directly after
    `Werkzeuge im Image prüfen`, named `SDK version matches global.json`, compares `jq -r .sdk.version global.json` with
    `dotnet --version` inside the built image (`familyhome-devcontainer:ci`, as the existing steps use it) and fails on a
    mismatch, printing both values.
  - Android CI jobs (`android` in `ci.yml` and the job in `release-android.yml`): the version is read from
    `global.json` in a step with an `id`; `setup-dotnet` (same pinned SHA as today) installs exactly that version into an
    isolated directory (`DOTNET_INSTALL_DIR: ${{ runner.temp }}/dotnet`), so that no newer SDK preinstalled on the
    runner wins through roll-forward; a step `Check SDK version` fails unless `dotnet --version` equals it. The version
    reaches `run:` only through `env`. A comment above `setup-dotnet` explains the reason (ILLink in the lock file).
  - `ci.yml`, `android` job only: a step `Restore (locked mode)` before `Build APK` runs
    `dotnet restore src/FamilyHome.Client.Android --locked-mode`, so that a lock mismatch gives a clear error.
  - The `build-test` job keeps `global-json-file: global.json`.
- **SDK updates from now on:** Dependabot (`package-ecosystem: dotnet-sdk`, `directory: /`, weekly) bumps `global.json`.
  A comment says: update the DevContainer version and the Android lock file in the same PR (`docs/SICHERHEIT.md` 6.3).
  Until then the Android check is red; that is intended, so auto-merge cannot merge anything inconsistent. Automating
  that follow-up is a later package.

## Out of scope
- Updating packages, actions, images or the SDK itself; the version stays `10.0.403`.
- The `build-test` job, the server `Dockerfile`, `Directory.Build.props`, the workload version.
- Any other `packages.lock.json`.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- `src/FamilyHome.Client.Android/packages.lock.json` (new)
- `global.json`
- `.devcontainer/Dockerfile` (only the SDK version)
- `.github/workflows/ci.yml` (`android` job only)
- `.github/workflows/release-android.yml` (only the SDK steps)
- `.github/workflows/devcontainer.yml`
- `.github/dependabot.yml`
- `docs/SICHERHEIT.md` (only Kap. 6.3 and the workflow table)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met.
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] `dotnet --version` → `10.0.403`; `dotnet --list-runtimes | grep NETCore.App` shows `10.0.14`.
- [ ] Anchor checks: `jq -r .sdk.version global.json` → `10.0.100`;
      `grep -c 'ARG DOTNET_CHANNEL=10.0' .devcontainer/Dockerfile` → `1`;
      `grep -c 'global-json-file: global.json' .github/workflows/ci.yml` → `2`;
      `grep -c 'global-json-file: global.json' .github/workflows/release-android.yml` → `1`;
      `grep -c 'name: Werkzeuge im Image prüfen' .github/workflows/devcontainer.yml` → `1`.
- [ ] `git ls-files src/FamilyHome.Client.Android/packages.lock.json` → no output (not committed yet).

## Steps

### Step 1: Generate and commit the Android lock file
- Do: if an untracked `src/FamilyHome.Client.Android/packages.lock.json` exists, move it out of the repository first
  (do not delete someone else's file). Then `dotnet restore src/FamilyHome.Client.Android --force-evaluate`.
- Check: `CI=true dotnet restore src/FamilyHome.Client.Android --locked-mode` succeeds;
  `jq -r '.dependencies[]["Microsoft.NET.ILLink.Tasks"].resolved // empty' src/FamilyHome.Client.Android/packages.lock.json`
  → `10.0.14`; `dotnet restore FamilyHome.slnx` followed by `git status --short` shows no other changed lock file.

### Step 2: `global.json` and the DevContainer
- Do: `global.json` version `10.0.403`; the Dockerfile change as decided.
- Check: `jq -r .sdk.version global.json` → `10.0.403`; `grep -n DOTNET_ .devcontainer/Dockerfile` shows no
  `DOTNET_CHANNEL` and `DOTNET_SDK_VERSION` exactly twice; `hadolint` green (part of the gate).

### Step 3: `devcontainer.yml` checks the version
- Do: as decided.
- Check: `actionlint` and `zizmor` green.

### Step 4: The Android jobs use exactly this version
- Do: as decided for both workflows.
- Check: `grep -n 'global-json-file' .github/workflows/*.yml` → only the `build-test` job of `ci.yml`;
  `git diff origin/main -- .github/workflows/ci.yml` shows no change in the `build-test` job; the `setup-dotnet` SHA is
  unchanged everywhere.

### Step 5: Dependabot and documentation
- Do: the Dependabot entry after the `nuget` entry, and the documentation below.
- Check: the GitHub docs "Dependabot options reference" list `dotnet-sdk` as a valid `package-ecosystem`.

## Tests
No unit tests; the pipeline checks are the tests:
- positive: on the PR, "Android-APK" shows `10.0.403` in `Check SDK version` and a green `Restore (locked mode)`;
  the "DevContainer" workflow runs (because of `.devcontainer/**` and `global.json`) and `SDK version matches global.json`
  is green.
- negative (local, not committed): set `global.json` to `10.0.404` temporarily and run the comparison command of the new
  `devcontainer.yml` step by hand against the local SDK → it must fail; restore `global.json` afterwards.

## Documentation to update
- `docs/SICHERHEIT.md` Kap. 6.3: a new bullet (English) "**.NET SDK pinned exactly:**" that says `global.json` is the
  single source, the DevContainer and the Android CI jobs install and check exactly that version because of
  `Microsoft.NET.ILLink.Tasks` in the Android lock file, and gives the update procedure: align `DOTNET_SDK_VERSION`,
  rebuild the container, `dotnet restore src/FamilyHome.Client.Android --force-evaluate`, commit the lock file in the
  same PR; until then the Android check is red, so auto-merge does not apply.
- Workflow table, row `devcontainer.yml`: trigger also on `global.json`; append "SDK version = global.json" to the description.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `CI=true dotnet restore src/FamilyHome.Client.Android --locked-mode` succeeds.
- [ ] `dotnet build src/FamilyHome.Client.Android -c Debug` runs without warnings.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The positive pipeline checks from "Tests" are visible in the PR's check logs.
- [ ] The PR is marked security-relevant (pipeline, supply chain) and summarizes the decision.

### Owner verification
- After merging: rebuild the DevContainer; `dotnet --version` → `10.0.403`. The next Dependabot `dotnet-sdk` PR shows the
  red Android check until the follow-up is done in the same PR.

## Stop conditions (in addition to `work/README.md`)
- The ILLink version in the generated lock file differs from the runtime version, or another lock file changes.
- "Check SDK version" shows a different version in CI (then `DOTNET_INSTALL_DIR` does not isolate as expected). Do not
  work around it.
- `dotnet-sdk` is not a valid Dependabot ecosystem.
- A different action version or SHA seems necessary.

## Log (filled in by the worker)
- Status history:
  - 2026-12-07 in-progress agent
  - 2026-12-07 in-review agent
  - 2026-12-08 done agent (completion rules of #77: status done, archived in this PR)
- Assignee: agent
- PR: https://github.com/relexx/family-home/pull/75
- Time spent: about 35 minutes
- Output of the checks (shortened):
  - Claiming: status open, no deps, no branch, no PR, nothing in progress with overlapping `touches`;
    `dotnet --version` → `10.0.403`, runtime `10.0.14`; anchors → `10.0.100`, `1`, `2`, `1`, `1`; lock file not committed.
  - Step 1: generated in a fresh worktree (no untracked copy there; the untracked copy in the owner's main working
    tree was left alone); `CI=true dotnet restore … --locked-mode` succeeds; ILLink → `10.0.14`;
    `dotnet restore FamilyHome.slnx` → no other lock file changed.
  - Step 2: `jq -r .sdk.version global.json` → `10.0.403`; `DOTNET_SDK_VERSION` exactly twice, no `DOTNET_CHANNEL`;
    hadolint green in the gate (only the existing info DL3066 at line 78).
  - Step 3: `actionlint` → no output; `zizmor` → no findings (1 suppressed, as before).
  - Step 4: `global-json-file` only in `build-test` of `ci.yml`; `build-test` unchanged; `setup-dotnet` SHA unchanged;
    actionlint/zizmor green.
  - Step 5: GitHub docs "Dependabot options reference": "| .NET SDK | `dotnet-sdk` | >=.NET Core 3.1 |".
  - Completion: `CI=true dotnet restore src/FamilyHome.Client.Android --locked-mode` succeeds;
    `dotnet build src/FamilyHome.Client.Android -c Debug` → 0 warnings, 0 errors; `scripts/security-gate.sh` →
    "Security Gate bestanden."; diff lists only allowed files; all commits signed and signed off.
- Checks not run, with reason: the positive pipeline checks (Android "Check SDK version", "Restore (locked mode)",
  DevContainer "SDK version matches global.json") run on the PR; see the PR checks.
- Negative check: `global.json` temporarily set to `10.0.404`; the comparison of the new devcontainer.yml step against
  the local SDK printed `expected=10.0.404 actual=10.0.403` → mismatch, the step would fail. Restored afterwards.
- Questions to the owner: none
- Deviations/observations:
  - `DOTNET_INSTALL_DIR` is set in the `env` of the `setup-dotnet` step (the `runner` context is not available in
    job-level `env`).
  - Merge order: this PR and #74 (96309dea) both change `release-android.yml`, and this PR and #72 (0953631b) both
    change `ci.yml`, in different places; whichever is merged second may need `main` merged in.
