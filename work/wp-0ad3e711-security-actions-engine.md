---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/0ad3e711-security-actions-engine, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [fd8c42ce, 5e6c1507, 2be3b239]
requires: []
touches:
  - src/FamilyHome.Server/Api/SecurityActionEndpoints.cs
  - src/FamilyHome.Server/Enrollment/EnrollmentCleanup.cs
  - src/FamilyHome.Server/Data/FamilyHomeDbContext.cs
  - src/FamilyHome.Server/Program.cs
  - src/FamilyHome.Shared/Api/EnrollmentContracts.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: L
security_relevant: true  # the machinery behind recovery, approvals, objections and waiting periods
---

# Security actions engine: kinds, decisions, waiting periods, objections

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
`PendingSecurityAction` becomes a general mechanism: each kind (Kap. 6: `NewDevice`, `CodeRecovery`, `AdminReset`,
`RemoveMember`, `DemoteParent`, `RevokeAdmin`, `RelaxPolicy`) has a handler that says who may see, approve, reject and
object, and what happens on execution. A background executor runs actions whose waiting period has passed. The
recovery stages (dc8b5fd5, 1536555c, c6e2c588, a29a88cf) and "equal parents" (c37e2454) only add handlers
(`docs/SPEZIFIKATION.md` Kap. 5.4, 5.5, 9).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.4 (all rules, "Einspruch der Admins"), 5.5 ("Lockern wirkt erst nach …"), 6, 9.
- `src/FamilyHome.Server/Api/SecurityActionEndpoints.cs`, `src/FamilyHome.Server/Enrollment/EnrollmentCleanup.cs`
  (fd8c42ce: `NewDevice` logic to be moved into a handler, behaviour unchanged).
- `src/FamilyHome.Server/Sync/HubConnectionRegistry.cs` (`SendToAccountAsync` from 5e6c1507), `StepUp.cs`, `AuditTrail.cs`.

## Background and decisions
- **Handler interface** (`src/FamilyHome.Server/SecurityActions/ISecurityActionHandler.cs`), one implementation per
  kind, registered in DI and resolved by `Kind`:
  - `SecurityActionKind Kind { get; }`
  - `bool CanSee(Actor actor, PendingSecurityAction action)` — default: admins, and the target account.
  - `DecisionRule Approve`, `DecisionRule Reject` — who may decide (`Func<Actor, PendingSecurityAction, bool>`) and the
    step-up action name or `null` (no step-up). `Object`: admins only, step-up `security-action.object`, only if the
    kind allows objections.
  - `Task ApproveAsync(context, action, JsonElement? body, ct)`, `Task RejectAsync(…)`, `Task ExecuteAsync(…)`,
    `Task CancelAsync(…)` (expiry or objection).
  - `bool ExecutesAutomatically` — true for kinds that take effect after `ExecutableAfter` without approval (code
    recovery without active devices, relaxing the policy, demotion with waiting period).
- **R3 – strong factor for decisions:** every approve, reject, object and cancel of a recovery-related kind
  (`CodeRecovery`, `AdminReset`, `RemoveMember`, `DemoteParent`, `RevokeAdmin`, `RelaxPolicy`) requires a passkey
  step-up. The server cannot verify `BIOMETRIC_STRONG`; the spec's "Passkey bzw. `BIOMETRIC_STRONG`" becomes "passkey"
  (stricter; spec updated). `NewDevice` keeps fd8c42ce's rules (approve with code and step-up, reject without).
- **Routes** (generalised, same paths): `GET /api/v1/security-actions` (filtered by `CanSee`; DTO gets `Status`,
  `ExecutableAfter`, `RequestedByDisplayName`, `CanApprove`, `CanReject`, `CanObject`), `POST …/{id}/approve`
  (body depends on kind; `NewDevice` keeps `ApproveSecurityActionRequest`), `POST …/{id}/reject`,
  `POST …/{id}/object`. The step-up action is chosen per kind; the filter `RequireStepUp` gets a variant that takes
  the action name from a selector run **after** loading the action (`RequireStepUpFor(Func<HttpContext, Task<string?>>)`;
  `null` = none). Unknown id or not visible → `404` (no existence oracle).
- **Objections:** table `SecurityActionObjection` (`ActionId`, `AdminAccountId`, `At`). An admin who objected to an
  action of a target account cannot object to a **new** action of the same kind for the same target for 30 days
  (`403` `objection-cooldown`); another admin can (Kap. 5.4 "Einspruch der Admins"). An objection sets `Objected` and
  calls `CancelAsync`.
- **Executor** (hosted service `SecurityActionExecutor`, replaces the expiry part of `EnrollmentCleanup`; every minute,
  `TimeProvider`): `Pending` with `ExecutesAutomatically` and `ExecutableAfter ≤ now` → `ExecuteAsync`, status
  `Executed`; `Pending` past `ExpiresAt` → `CancelAsync`, status `Cancelled`. Each action in its own transaction; a
  failing handler logs and leaves the action for the next run (at most 5 attempts, then `Cancelled` with audit
  `security-action.failed`).
- **Notifications:** on create, decide, execute, cancel: `SecurityActionsChanged` to the `admins` group and, via
  `SendToAccountAsync`, to the target account's connections. Recovery kinds also to **every admin** — already covered.
- **Delays from the policy:** handlers read waiting periods from `ISecurityPolicyStore` (2be3b239), never constants.
- **Audit:** `security-action.created|approved|rejected|objected|executed|cancelled` with kind and target id, through
  `AuditTrail`.
- This package ships **no new kind** besides moving `NewDevice`; tests use a test-only handler registered in
  `TestServerFactory`.

## Out of scope
- The recovery stages and other kinds (their own packages); app screens for non-`NewDevice` actions (56cc0580).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`Program.cs`: only registrations; `FamilyHomeDbContext.cs`: only the objection table;
  `EnrollmentContracts.cs`: only the DTO fields; docs: only Kap. 5.4 R3 and Kap. 9 security-actions lines)
- `src/FamilyHome.Server/SecurityActions/*.cs` (new), `src/FamilyHome.Server/Auth/StepUp.cs` (only `RequireStepUpFor`)
- `tests/FamilyHome.Server.Tests/SecurityActionEngineTests.cs` (new), `tests/FamilyHome.Server.Tests/TestServerFactory.cs`
  (only the test handler), existing approval tests (only to keep them passing unchanged in meaning)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (fd8c42ce, 5e6c1507, 2be3b239 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'security-actions' src/FamilyHome.Server/Api/SecurityActionEndpoints.cs` → at least `1`;
      `grep -c 'SendToAccountAsync' src/FamilyHome.Server/Sync/HubConnectionRegistry.cs` → at least `1`.

## Steps

### Step 1: Interface, `NewDevice` handler, routes
- Do: move fd8c42ce's logic into `NewDeviceHandler`; generic routes; `RequireStepUpFor`.
- Check: all existing enrollment approval tests pass unchanged.

### Step 2: Executor, objections, notifications
- Do: as decided.
- Check: `SecurityActionEngineTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Specification
- Do: Kap. 5.4 R3: passkey for every decision of recovery-related kinds (reason: the server can verify only that);
  Kap. 9: DTO fields and the object route rules. English text.
- Check: `grep -c 'objection-cooldown' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`SecurityActionEngineTests` (test handler with configurable rules):
- `CanSee` filters the list; an invisible id → `404` for approve, reject, object.
- approve/reject require the handler's step-up action; a step-up for another action → `403`.
- auto-executing action at `ExecutableAfter` → `Executed` (fake time); one past `ExpiresAt` → `Cancelled`.
- objection by admin A → `Objected`; a new action for the same target and kind: A objects within 30 days → `403`
  `objection-cooldown`; admin B → allowed; A after 31 days → allowed.
- a handler that throws 5 times → `Cancelled`, audit `security-action.failed`.
- notifications reach admins and the target account, not other accounts.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 5.4, 9: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and says that development databases must be recreated.

### Owner verification
None before merging (no new visible behaviour; approvals work as before).

## Stop conditions (in addition to `work/README.md`)
- The step-up filter cannot learn the action name after the action is loaded without reading the body twice (ask).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
