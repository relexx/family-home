# Tasks

Precondition (met): #160 is merged and "Caddy mTLS behaviour" is green on `main`. The branch `ci/require-caddy-behaviour-check` starts from the current `main`.

## 1. Comments and threat model

- [x] 1.1 If `restructure-documentation` has not yet repointed them, point the header comment of `.devcontainer/Caddyfile.dev` (line 1) and the comment in `.devcontainer/init-firewall.sh` (line 20) at the README section "Testing on the phone". Change nothing but the comment text. If it has (the comments already point at its new guide), leave them and note that in the PR. Verify: `git diff -- .devcontainer` shows only those two comment lines, or nothing.
- [x] 1.2 Correct the comment of the `caddy` group in `.github/dependabot.yml`: Dependabot has no security updates for `docker-compose`, so every Caddy image update is a version update; the group puts it into one PR for both directories while the two pins are compatible, and separate PRs remain possible otherwise. Verify: `git diff -- .github/dependabot.yml` shows only comment lines.
- [x] 1.3 In `docs/THREAT-MODEL.md` row 3, say that the Caddyfile test is a required check. Add a row after the last one that is specific to auto-merge and refers to row 9, which stays as it is (boundary TB6, STRIDE T, status "accepted"): a compromised GitHub Action arrives as a Dependabot patch update and merges automatically, without the owner's review; countermeasures are SHA pinning, zizmor and actionlint, the dependency review and minimal workflow permissions; remaining risk: they make the update visible but do not prevent the merge; owner's decision 2026-12-29 to keep auto-merge for `github-actions`. Verify: `git diff -- docs/THREAT-MODEL.md` changes row 3 and adds that one row, with the next free number and a reference to row 9.
- [x] 1.4 Check: `grep -rn "Auf dem Handy testen" --exclude-dir=.git --exclude-dir=archive .` prints nothing (except inside `openspec/changes/`), the section the two comments name exists (`grep -n "#### Testing on the phone" README.md`, or after `restructure-documentation` the heading in `docs/development/devcontainer.md` that its comments name), and `shellcheck .devcontainer/init-firewall.sh` is clean.

## 2. Ruleset "Protect main"

- [ ] 2.1 Open the PR and wait until its "Caddy mTLS behaviour" run is green. Verify: `gh pr checks <n>` shows "Caddy mTLS behaviour" as pass.
- [ ] 2.2 Build the payload for ruleset 25871884 from `gh api repos/relexx/family-home/rulesets/25871884` with only `name`, `target`, `enforcement`, `bypass_actors`, `conditions` and `rules`, and add exactly `{"context": "Caddy mTLS behaviour", "integration_id": 15368}` to `required_status_checks`. Show the diff of the complete `rules` before and after. Verify: the diff adds that one entry and nothing else.
- [ ] 2.3 After the owner confirms the diff, write the payload with `gh api -X PUT repos/relexx/family-home/rulesets/25871884 --input <payload>`. Verify with an assertion, not a printout: the command below exits 0. It checks that exactly one required-status-checks rule applies to `main`, that `strict_required_status_checks_policy` is true, and that its checks are exactly the twelve of the spec, each bound to 15368:
  ```bash
  gh api repos/relexx/family-home/rules/branches/main | jq -e '
    [.[] | select(.type == "required_status_checks") | .parameters] as $r
    | ($r | length) == 1 and $r[0].strict_required_status_checks_policy == true
    and ([$r[0].required_status_checks[] | "\(.context)|\(.integration_id)"] | sort) == ([
      "Build (analyzers as errors), format, audit, test", "Android APK (debug)", "Caddy mTLS behaviour",
      "Secrets (gitleaks)", "Semgrep", "Workflows (zizmor, actionlint)", "Dockerfiles and scripts (hadolint, ShellCheck)",
      "Analyze (csharp)", "Analyze (actions)", "review", "DCO", "Conventional Commits"] | map(. + "|15368") | sort)'
  ```
- [ ] 2.4 Check: `gh pr checks <n> --required` lists "Caddy mTLS behaviour" for the apply PR.

## 3. Finish

- [ ] 3.1 `scripts/security-gate.sh` green (full run in the DevContainer) and `openspec validate --all --strict` green. Verify: both exit 0.
- [ ] 3.2 Documentation per `docs/GUIDELINES.md` section 5: the spec delta, the threat model row and the corrected comments are all this change needs; the README list is left to `restructure-documentation` (design.md, decision 6). Verify: the PR diff touches only the files named in the proposal's Impact.
- [ ] 3.3 Write the PR section "Testing by the owner" with the verdict "needed": confirm the ruleset diff of task 2.2 before the PUT, then see "Caddy mTLS behaviour" among the required checks in Settings → Rules → "Protect main". Verify: the PR body contains the section with exactly one verdict.
- [ ] 3.4 Archive the change as the last commit of the implementation PR (`docs(openspec): archive require-caddy-behaviour-check`). Verify: `openspec list` no longer shows the change and `openspec/specs/contribution-workflow/spec.md` lists "Caddy mTLS behaviour".
After the archive commit is pushed, the final head is checked before the merge. The command below exits 0 only when, for each required check, the latest check run from GitHub Actions for exactly the head SHA is completed and successful; an older success does not hide a newer failure or a run still in progress:
```bash
sha=$(gh pr view <n> --json headRefOid --jq .headRefOid)
gh api "repos/relexx/family-home/commits/$sha/check-runs?filter=all&per_page=100" --paginate | jq -s -e --arg sha "$sha" '
  [.[].check_runs[] | select(.app.id == 15368 and .head_sha == $sha)]
  | group_by(.name) | map(max_by(.id)) as $latest
  | ["Build (analyzers as errors), format, audit, test", "Android APK (debug)", "Caddy mTLS behaviour",
     "Secrets (gitleaks)", "Semgrep", "Workflows (zizmor, actionlint)", "Dockerfiles and scripts (hadolint, ShellCheck)",
     "Analyze (csharp)", "Analyze (actions)", "review", "DCO", "Conventional Commits"]
  | all(.[]; . as $c | any($latest[]; .name == $c and .status == "completed" and .conclusion == "success"))'
```
No commit follows the archive commit. If review asks for a change after it, the archive commit is reverted with `git revert` (a new commit, no force push), the fix is committed, the change is archived again as the last commit, and this check is repeated for the new head (design.md, decision 5). This part has no checkbox because it comes after the archive; the ruleset enforces the same condition.
