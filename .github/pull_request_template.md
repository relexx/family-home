## What and why

<!-- Title: a Conventional Commit, e.g. "feat(sync): push todo lists" (AGENTS.md). In short: what changes and why;
     which issue or OpenSpec change (openspec/changes/<name>) does it relate to? -->

## Testing by the owner

<!-- Begins with exactly one of: Before merging: needed | optional | not needed | not possible.
     Then commands with expected output, and what is due after merging (rebuild, recreate dev DB, next release). -->

## Definition of Done (docs/GUIDELINES.md §6)

- [ ] One thing, small PR; builds without warnings, tests green
- [ ] New behaviour has tests (security logic: positive and negative)
- [ ] Documentation updated where needed, and no more

## Security Gate (openspec/specs/contribution-workflow/spec.md)

- [ ] `scripts/security-gate.sh` green (full run in the DevContainer)
- [ ] No new secrets, tokens or real personal data in the diff or in test data
- [ ] New endpoints require authorization and are covered by the endpoint inventory test (public ones only with a reason)
- [ ] Per-object permissions via `PermissionRules` (deny by default), input validated
- [ ] New dependency? → justified, license Apache-2.0-compatible, lock files updated
- [ ] **Security-relevant** (auth, permissions, crypto, certificates, pipeline, deployment)? → mark here: ☐ yes

### Only for architecture or interface changes

- [ ] `docs/THREAT-MODEL.md` updated (data flows, trust boundaries, STRIDE)
- [ ] ASVS L2 (server) or MASVS L2 (app) items checked
- [ ] New personal data fields classified (normal/sensitive); encryption, visibility and deletion described
- [ ] Result of a security review attached
- [ ] App↔server compatibility: old servers (6 months) and old apps keep working or get a clean minimum version
