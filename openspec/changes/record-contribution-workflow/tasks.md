# Tasks

## 1. Check the spec against the repository

- [ ] 1.1 Compare the requirement "Required checks before merging" with the ruleset. `gh api repos/relexx/family-home/rulesets/25871884` lists the same 11 check names, strict up-to-date and `allowed_merge_methods: ["squash"]`. The bypass of RepositoryRole 5 has `bypass_mode: "pull_request"`.
- [ ] 1.2 Compare "Conventional Commit headers" with `scripts/check-commit-msg.sh` (types, 100 characters, accepted git headers) and "DCO sign-off" with `.github/workflows/dco.yml` (Dependabot exemption by PR author).
- [ ] 1.3 Compare "Automatic security checks" with the steps of `scripts/security-gate.sh` and the table in `docs/SICHERHEIT.md` 7.2. No check in the table or the gate is missing from the requirement.
- [ ] 1.4 Check: run `scripts/check-commit-msg.sh --title "test"` (exit 1) and `scripts/check-commit-msg.sh --title "feat(sync): push todo lists"` (exit 0). Any difference found in 1.1–1.3 is fixed in the spec delta of this change, not in the code; a difference that would need a code change stops the work (ask the owner).

## 2. Merge rule

- [ ] 2.1 `openspec/config.yaml`, `context`: replace "Agents never merge." with the rule from the spec (only on the owner's instruction for that PR, all required checks green).
- [ ] 2.2 `docs/GUIDELINES.md`: section 6 "squash-merged by the owner" and section 7 "An agent never merges". State the same rule there and link the spec.
- [ ] 2.3 `AGENTS.md`: add the rule to "Security (zero trust)" next to "never push to `main` directly".
- [ ] 2.4 Check: `grep -rn -i "never merge" AGENTS.md docs/ openspec/config.yaml CONTRIBUTING.md` finds nothing, and `openspec instructions proposal --change record-contribution-workflow --json` shows the new rule in its `context`.

## 3. Spec instead of SICHERHEIT.md ch. 7 and the ruleset bullet

- [ ] 3.1 `docs/SICHERHEIT.md`: replace ch. 7 (7, 7.1, 7.2) with a short English paragraph linking `openspec/specs/contribution-workflow/spec.md`. Replace the bullet "Ruleset „main schützen“" in 6.1 with a link to the same spec. The other bullets of 6.1 stay unchanged.
- [ ] 3.2 Repoint every reference to `SICHERHEIT.md` ch. 7 / Kap. 7 / 7.1 / 7.2 at the spec:
  - `AGENTS.md`, `docs/SICHERHEIT.md` (lines 25 and 97, and the `ci.yml` row of the workflow table), `docs/THREAT-MODEL.md`;
  - `.github/pull_request_template.md`, `.github/workflows/security-lint.yml`;
  - `scripts/security-gate.sh`, `.semgrep/familyhome.yml`, `.editorconfig`, `Directory.Build.props`;
  - `src/FamilyHome.Server/Api/DeviceEndpoints.cs`, `tests/FamilyHome.Server.Tests/EndpointSecurityTests.cs`.
  Translate each German comment line you touch, nothing else.
- [ ] 3.3 `CONTRIBUTING.md`: link the spec in "How to contribute", step 2.
- [ ] 3.4 Check: `grep -rnE "SICHERHEIT(\.md)?,? ?(ch\.|Kap\.) ?7" --include=*.md --include=*.sh --include=*.yml --include=*.yaml --include=*.cs --include=*.props --include=.editorconfig . | grep -v openspec/changes` finds nothing. References inside `docs/SICHERHEIT.md` omit the file name, so also run `grep -nE "(Kap\.|ch\.) ?7" docs/SICHERHEIT.md`: it finds nothing outside the heading of the ch. 7 stub. `openspec validate --all --strict` passes.

## 4. Finish

- [ ] 4.1 `scripts/security-gate.sh` is green, with the full run in the DevContainer. Because two C# files change, the build, `dotnet format` and the tests must pass too.
- [ ] 4.2 Documentation per docs/GUIDELINES.md section 5: covered by groups 2 and 3; no ADR (design.md).
- [ ] 4.3 Write the PR section "Testing by the owner":
  - Before merging: optional. Read the spec and check that the merge rule says what you want.
  - After merging: nothing.

## Workflow follow-up

- Archive as the last commit of the implementation PR: `docs(openspec): archive record-contribution-workflow`. The folder is `openspec/changes/archive/YYYY-MM-DD-record-contribution-workflow/`, and the archive creates `openspec/specs/contribution-workflow/spec.md`.
