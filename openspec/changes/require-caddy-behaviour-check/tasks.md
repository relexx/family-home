# Tasks

Precondition: #160 is merged into `main`, and the branch `ci/require-caddy-behaviour-check` starts from that `main`.

## 1. Documentation and stale references

- [ ] 1.1 In `README.md`, section "GitHub-Repository und Regeln", add "Caddy mTLS behaviour" to the list of required checks, in the order of the spec, and translate the list to English. Verify: the list names the same twelve checks as the requirement "Required checks before merging" in the spec delta.
- [ ] 1.2 Point the header comment of `.devcontainer/Caddyfile.dev` (line 1) and the comment in `.devcontainer/init-firewall.sh` (line 20) at the README section "Testing on the phone". Change nothing but the comment text. Verify: `git diff` shows only those two comment lines in `.devcontainer/`.
- [ ] 1.3 Check: `grep -rn "Auf dem Handy testen" --exclude-dir=.git --exclude-dir=archive .` prints nothing, `grep -n "#### Testing on the phone" README.md` prints the heading, and `shellcheck .devcontainer/init-firewall.sh` is clean.

## 2. Ruleset

- [ ] 2.1 Open the PR and wait until its "Caddy mTLS behaviour" run is green. Verify: `gh pr checks <n>` shows "Caddy mTLS behaviour" as pass.
- [ ] 2.2 Update the ruleset that protects `main` by read-modify-write: read it with `gh api repos/relexx/family-home/rulesets/<id>`, add `{"context": "Caddy mTLS behaviour", "integration_id": 15368}` to `required_status_checks`, keep every other field, show the resulting list and write it back only after confirmation. Verify: `gh api repos/relexx/family-home/rulesets/<id> --jq '.rules[] | select(.type=="required_status_checks") | .parameters.required_status_checks[] | "\(.context) \(.integration_id)"'` prints exactly the twelve checks of the spec, each with 15368, and `strict_required_status_checks_policy` is still true.
- [ ] 2.3 Check: `gh pr checks <n> --required` lists "Caddy mTLS behaviour" for the apply PR.

## 3. Finish

- [ ] 3.1 `scripts/security-gate.sh` green (full run in the DevContainer) and `openspec validate --all --strict` green. Verify: both exit 0.
- [ ] 3.2 Documentation per `docs/GUIDELINES.md` section 5: spec delta, README list and comments are the only documentation this change needs (design.md, decision 6). Verify: no other file lists the required checks (`grep -rln "Android APK (debug)" --exclude-dir=.git --exclude-dir=archive .` names only the spec, the README and `ci.yml`).
- [ ] 3.3 Write the PR section "Testing by the owner" with the verdict "optional": in Settings → Rules → the ruleset for `main`, "Caddy mTLS behaviour" is among the required checks, and the PR's checks show it as "Required". Verify: the PR body contains the section with exactly one verdict.

## Workflow follow-up

- Archive the change as the last commit of the implementation PR (`docs(openspec): archive require-caddy-behaviour-check`), once every task is done and the checks are green.
- The owner merges the implementation PR; that is the acceptance.
