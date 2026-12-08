---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/9077508f-stage3-host-console, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [c6e2c588, 14aab0cb]
requires: []
touches:
  - src/FamilyHome.Server/Program.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: S
security_relevant: true  # console command that issues recovery codes
---

# Recovery stage 3: host console issues a new recovery code

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
If no other admin is reachable and no recovery code exists, whoever has the host runs a console command that issues a
new recovery code for an account; the person then uses stage 2b (`docs/SPEZIFIKATION.md` Kap. 5.4 stage 3, 5.5 row
"Notfallzugang über die Host-Konsole").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.1 ("Ersteinrichtung": console command style), 5.4 (stage 3).
- `src/FamilyHome.Server/Enrollment/SetupCodeCommand.cs` (14aab0cb: command mode, stdout only, never logged).
- `EnrollmentCodes` (recovery code format), `ISecurityPolicyStore` (`HostConsoleRecovery`), `AuditTrail`.

## Background and decisions
- **Commands** (same command-mode pattern as `setup-code`, no web server starts):
  - `dotnet FamilyHome.Server.dll accounts` → lists active accounts: id, display name, role, admin flag, number of
    active devices (no other content).
  - `dotnet FamilyHome.Server.dll recovery-code <account-id>` → issues a new recovery code (replacing the hash), prints
    it to stdout only, writes audit `recovery.console-code-issued` (actor null, details: account id). Exit code 1 with a
    message if: the policy has `HostConsoleRecovery = false`; the account is unknown or inactive; R2 lock applies.
- A banner on the account's devices is not needed (stage 2b's execution sets the R4 banner when the code is used).
- The 2b delay still applies when the code is redeemed (the console does not bypass it): "keine Frist" in the table
  refers to issuing; the spec text is clarified.

## Out of scope
- Anything in the app.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`Program.cs`: only the command dispatch; docs: only Kap. 5.4 stage 3)
- `src/FamilyHome.Server/Recovery/ConsoleCommands.cs` (new)
- `tests/FamilyHome.Server.Tests/ConsoleRecoveryTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (c6e2c588, 14aab0cb archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'setup-code' src/FamilyHome.Server/Program.cs` → at least `1`.

## Steps

### Step 1: Commands
- Do: as decided.
- Check: `ConsoleRecoveryTests` pass (call the command classes directly with a test database and a captured stdout and
  logger); `scripts/security-gate.sh --quick` → green.

### Step 2: Specification
- Do: Kap. 5.4 stage 3: the two commands; issuing has no delay, redeeming the code follows stage 2b. English text.
- Check: `grep -c 'recovery-code <account-id>' docs/SPEZIFIKATION.md` → `1`.

## Tests
`ConsoleRecoveryTests`: code printed once and its hash stored; the logger never receives the code (assert on all log
messages); policy off → exit 1; unknown account → exit 1; audit entry exists; `accounts` prints no content fields.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 5.4: step 2.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant.

### Owner verification
On the dev stack: `docker compose exec server dotnet FamilyHome.Server.dll accounts`, then `recovery-code <id>`; the code
appears only in the terminal, `docker compose logs server | grep -c <first 8 characters>` → `0`.

## Stop conditions (in addition to `work/README.md`)
- None beyond `work/README.md`.

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
