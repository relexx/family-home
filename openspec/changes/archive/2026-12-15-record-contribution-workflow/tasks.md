# Tasks

## 1. Check the spec against the repository

- [x] 1.1 Compare the requirement "Required checks before merging" with the ruleset. `gh api repos/relexx/family-home/rulesets/25871884` lists the same 11 check names, strict up-to-date and `allowed_merge_methods: ["squash"]`. The bypass of RepositoryRole 5 has `bypass_mode: "pull_request"`. Match: the ruleset has exactly these 11 contexts, `strict_required_status_checks_policy: true`, `required_signatures`, `required_linear_history`, `deletion` + `non_fast_forward`, `required_review_thread_resolution: true`, and the bypass of RepositoryRole 5 is `pull_request`. No spec change needed.
- [x] 1.2 Compare "Conventional Commit headers" with `scripts/check-commit-msg.sh` (types, 100 characters, accepted git headers) and "DCO sign-off" with `.github/workflows/dco.yml` (Dependabot exemption by PR author). Match: the script accepts the same types, enforces 100 characters and the lower-case scope, and accepts the git-written headers (merge, revert, fixup!/squash!/amend!); dco.yml checks every commit's sign-off against the author e-mail and exempts only Dependabot PRs by PR author type/login. No spec change needed.
- [x] 1.3 Compare "Automatic security checks" with the steps of `scripts/security-gate.sh` and the table in `docs/SICHERHEIT.md` 7.2. No check in the table or the gate is missing from the requirement. Match: every gate step and every 7.2 table row is covered by the requirement. The only table item not named is lock-file consistency; it is a supply-chain control that stays documented in SICHERHEIT.md ch. 6.3 (out of scope per design.md), so the requirement is intentionally unchanged.
- [x] 1.4 Check: run `scripts/check-commit-msg.sh --title "test"` (exit 1) and `scripts/check-commit-msg.sh --title "feat(sync): push todo lists"` (exit 0). Any difference found in 1.1–1.3 is fixed in the spec delta of this change, not in the code; a difference that would need a code change stops the work (ask the owner). Result: `--title "test"` exits 1, `--title "feat(sync): push todo lists"` exits 0. No difference found, so the spec delta is unchanged.

## 2. Merge rule

- [x] 2.1 `openspec/config.yaml`, `context`: replace "Agents never merge." with the rule from the spec (only on the owner's instruction for that PR, all required checks green). Done: the context now states the rule and links the spec.
- [x] 2.2 `docs/GUIDELINES.md`: section 6 "squash-merged by the owner" and section 7 "An agent never merges". State the same rule there and link the spec. Done: section 6 and section 7 now state the rule and link `../openspec/specs/contribution-workflow/spec.md`.
- [x] 2.3 `AGENTS.md`: add the rule to "Security (zero trust)" next to "never push to `main` directly". Done: added to the "Work on feature branches" bullet with a link to the spec.
- [x] 2.4 Check: `grep -rn -i "never merge" AGENTS.md docs/ openspec/config.yaml CONTRIBUTING.md` finds nothing, and `openspec instructions proposal --change record-contribution-workflow --json` shows the new rule in its `context`. Result: grep finds nothing; the instructions context shows the new rule.

## 3. Spec instead of SICHERHEIT.md ch. 7 and the ruleset bullet

- [x] 3.1 `docs/SICHERHEIT.md`: replace ch. 7 (7, 7.1, 7.2) with a short English paragraph linking `openspec/specs/contribution-workflow/spec.md`. Replace the bullet "Ruleset „main schützen“" in 6.1 with a link to the same spec. The other bullets of 6.1 stay unchanged. Done: ch. 7 is now a heading plus one English paragraph linking the spec; the 6.1 ruleset bullet is now a single link.
- [x] 3.2 Repoint every reference to `SICHERHEIT.md` ch. 7 / Kap. 7 / 7.1 / 7.2 at the spec:
  - `AGENTS.md`, `docs/SICHERHEIT.md` (lines 25 and 97, and the `ci.yml` row of the workflow table), `docs/THREAT-MODEL.md`;
  - `.github/pull_request_template.md`, `.github/workflows/security-lint.yml`;
  - `scripts/security-gate.sh`, `.semgrep/familyhome.yml`, `.editorconfig`, `Directory.Build.props`;
  - `src/FamilyHome.Server/Api/DeviceEndpoints.cs`, `tests/FamilyHome.Server.Tests/EndpointSecurityTests.cs`.
  Translate each German comment line you touch, nothing else. Done: every listed location now links the spec and the German comment lines touched were translated. Clarification: `docs/SICHERHEIT.md` line 5 was not in the list but holds a "Kap. 7" reference that check 3.4 catches, so it is repointed too; `docs/SPEZIFIKATION.md` line 211 "(Kap. 7)" is a self-reference to SPEZIFIKATION's own chapter and stays.
- [x] 3.3 `CONTRIBUTING.md`: link the spec in "How to contribute", step 2. Done: step 2 now links the spec.
- [x] 3.4 Check: `grep -rnE "SICHERHEIT(\.md)?,? ?(ch\.|Kap\.) ?7" --include=*.md --include=*.sh --include=*.yml --include=*.yaml --include=*.cs --include=*.props --include=.editorconfig . | grep -v openspec/changes` finds nothing. References inside `docs/SICHERHEIT.md` omit the file name, so also run `grep -nE "(Kap\.|ch\.) ?7" docs/SICHERHEIT.md`: it finds nothing outside the heading of the ch. 7 stub. `openspec validate --all --strict` passes. Done: both greps find nothing (the only other "Kap. 7" in the repo is the self-reference in `docs/SPEZIFIKATION.md` line 211); validate passes (2 passed, 0 failed).

## 4. Finish

- [x] 4.1 `scripts/security-gate.sh` is green, with the full run in the DevContainer. Because two C# files change, the build, `dotnet format` and the tests must pass too. Done: the full gate is green – build 0 warnings, format, tests (45 passed, 7 skipped DatabaseRoleTests), NuGet audit, gitleaks, Semgrep, actionlint, zizmor, hadolint, ShellCheck, npm audit.
- [x] 4.2 Documentation per docs/GUIDELINES.md section 5: covered by groups 2 and 3; no ADR (design.md). Done: no user-visible behaviour or architecture change, so no ADR is needed.
- [x] 4.3 Write the PR section "Testing by the owner":
  - Before merging: optional. Read the spec and check that the merge rule says what you want.
  - After merging: nothing. (Drafted; it goes into the PR description when the PR is opened.)

## Workflow follow-up

- Archive as the last commit of the implementation PR: `docs(openspec): archive record-contribution-workflow`. The folder is `openspec/changes/archive/YYYY-MM-DD-record-contribution-workflow/`, and the archive creates `openspec/specs/contribution-workflow/spec.md`.
