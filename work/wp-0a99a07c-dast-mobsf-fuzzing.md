---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/0a99a07c-dast-mobsf-fuzzing, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [92ed3b38, 984998b2]
requires: []
touches:
  - .github/workflows/ci.yml
  - src/FamilyHome.Server/Program.cs
  - docs/SICHERHEIT.md
base: e3c69a4
size: L
security_relevant: true  # security pipeline
---

# Weekly security runs: OWASP ZAP API scan, MobSF static analysis, parser fuzzing

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
A weekly workflow (and manual trigger) runs a ZAP API scan against the server, a MobSF static scan of the release-config
APK, and fuzzes the iCalendar and CalDAV-XML parsers; findings above "low" fail the run and are reported
(`docs/SICHERHEIT.md` Kap. 6.2 last three bullets).

## Read first
- `docs/SICHERHEIT.md` Kap. 6.2, 7.2; `.github/workflows/*.yml` (pinning, permissions, harden-runner conventions).
- `src/FamilyHome.Server/Dav/IcsImporter.cs` (92ed3b38), `DavXml.cs` (984998b2).

## Background and decisions
- **New workflow** `.github/workflows/security-weekly.yml` (schedule weekly + `workflow_dispatch`; `permissions: {}` at
  the top, `contents: read` per job; `persist-credentials: false`; actions pinned by SHA; harden-runner).
- **OpenAPI:** the server produces an OpenAPI document with `Microsoft.AspNetCore.OpenApi` (built into .NET 10; no new
  package if already referenced — check) at `/openapi/v1.json` **only** in the `Development` environment (not in
  production; avoids exposing the API shape publicly). The scan job starts the server in Development with PostgreSQL as
  a service container.
- **ZAP:** the official ZAP container image pinned by digest, `zap-api-scan.py` against the OpenAPI document. mTLS: the
  scan covers the public routes and the behaviour without a client certificate (all others must answer 401/403); a
  second pass with a test client certificate issued by the test CA is optional and noted as a follow-up if ZAP cannot
  present client certificates in the API-scan mode. Rules tuned in a committed `zap-rules.tsv` with a reason per ignored
  rule.
- **MobSF:** the MobSF container pinned by digest, its REST API from the job to scan an unsigned Release APK built in the
  job; fail on high-severity findings; the JSON report is an artifact (no upload anywhere else).
- **Fuzzing:** SharpFuzz (MIT) with libFuzzer for `IcsImporter` and `DavXml` (two small harness projects under
  `tests/Fuzz/`); 10 minutes each per run; seed corpus from the test fixtures; crashes as artifacts and a failed run.
  Packages pinned in `Directory.Packages.props`, licences checked.
- No secrets are needed.

## Out of scope
- Dynamic testing of the Android app; continuous fuzzing services.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`ci.yml`: nothing unless shared steps must move; `Program.cs`: only the Development
  OpenAPI mapping; docs: only Kap. 6.2)
- `.github/workflows/security-weekly.yml`, `.zap/zap-rules.tsv`, `tests/Fuzz/**`, `Directory.Packages.props` (only new
  packages), lock files (restore)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (92ed3b38, 984998b2 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: OpenAPI in Development and ZAP job
- Do: as decided.
- Check: the workflow runs green via `workflow_dispatch` on the PR branch (or `act` locally if available).

### Step 2: MobSF job
- Do: as decided.
- Check: report artifact present.

### Step 3: Fuzzing
- Do: harnesses, job.
- Check: a local 60-second run per harness without crash.

### Step 4: Documentation
- Do: `docs/SICHERHEIT.md` Kap. 6.2: implemented, schedule, failure policy, where reports go. English text.
- Check: `grep -c 'security-weekly' docs/SICHERHEIT.md` → at least `1`.

## Tests
The workflows themselves; `scripts/security-gate.sh` (actionlint, zizmor) green.

## Documentation to update
- `docs/SICHERHEIT.md` Kap. 6.2: step 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green; one manual run of the new workflow is green or its
      findings are listed in the PR with a plan.
- [ ] The PR is marked security-relevant (pipeline).

### Owner verification
GitHub → Actions → "security-weekly" → "Run workflow"; it finishes and shows three jobs.

## Stop conditions (in addition to `work/README.md`)
- A tool needs a licence key or an account (ask).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
