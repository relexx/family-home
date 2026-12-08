---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/c37e2454-account-management, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [0ad3e711, 24cda07e, 56cc0580]
requires: []
touches:
  - src/FamilyHome.Shared/Security/PermissionRules.cs
  - src/FamilyHome.Shared/Security/AccountInvariants.cs
  - docs/SPEZIFIKATION.md
  - docs/THREAT-MODEL.md
base: e3c69a4
size: L
security_relevant: true  # role and admin changes, equal rights of parents
---

# Account management: roles and admin right, with "equal parents" protection

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Admins list accounts and change role and admin right. Changes that weaken a parent or an admin (demote a parent to
child, revoke the admin right) need the affected person's confirmation or a 72-hour waiting period with notification,
during which they can object; the last active admin can never lose the right (`docs/SPEZIFIKATION.md` Kap. 5.1 "Rollen
und Admin-Recht", "Eltern und Admins sind gleichberechtigt", 5.5 row "Elternteil oder Admin entfernen …", Kap. 9
`GET/PATCH /api/v1/accounts`).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.1, 5.5, 9.
- `src/FamilyHome.Shared/Security/AccountInvariants.cs`, `PermissionRules.CanManageAccounts`.
- `src/FamilyHome.Server/SecurityActions/` (0ad3e711), `SyncService.RequireResyncForAccountAsync` (24cda07e).
- The security actions screen and admin area in the app (56cc0580).

## Background and decisions
- **Routes** (admins, step-up on every change):
  - `GET /api/v1/accounts` → `AccountDto(Id, DisplayName, Role, IsAdmin, PersonId, IsActive, PasskeyRequired, DeviceCount, ActiveDeviceCount, LastResetAt)`.
    No content. Admin step-up not required for reading.
  - `PATCH /api/v1/accounts/{id}` with `UpdateAccountRequest(Role?, IsAdmin?, PasskeyRequired?)`, step-up
    `account.update`, resource = id.
- **Immediate vs. delayed:**
  - Strengthening changes take effect at once: child → parent, granting admin, `PasskeyRequired` false → true.
  - `PasskeyRequired` true → false: only for children, by a parent **or** admin (Kap. 5.1), immediate.
  - Weakening changes of adults: parent → child (`DemoteParent`), revoking admin (`RevokeAdmin`). If the caller **is**
    the affected account: immediate (with step-up). Otherwise: a security action with `ExecutableAfter = now + 72 h`
    (policy `AdultRemoval = ConfirmationOrWait`), `ExecutesAutomatically`; the affected account may **approve**
    (immediate) or **object** (cancel) with step-up; every admin is notified.
  - The removal of a member is 4edddacd's `RemoveMember`; this package only shares the handler base.
- **Invariants** (`AccountInvariants` and server checks): children are never admins (a demotion of an admin parent to
  child requires revoking admin in the same request → both delayed together as one action); the **last active admin**
  cannot lose the right or be demoted (`409 last-admin`), also not by a pending action executing later (re-check at
  execution, cancel if violated); `Role = None` only with admin.
- **Effects:** role or admin changes call `RequireResyncForAccountAsync` (visibility of `ParentsOnly` content changes);
  audit `account.role-changed`, `account.admin-changed`; signal `AccountSecurityChanged` to the account.
- **App:** "Verwaltung" → "Accounts": list and an edit dialog; pending demotions appear in the security actions screen
  (56cc0580) with approve/object for the affected person.

## Out of scope
- Deactivation and leaving (4edddacd); policy option "second admin's consent" (Phase 2, other preset).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (docs: only the passages in step 4)
- `src/FamilyHome.Server/Api/AccountEndpoints.cs`, `src/FamilyHome.Server/SecurityActions/DemoteParentHandler.cs`,
  `RevokeAdminHandler.cs`, `AdultChangeHandlerBase.cs`, `src/FamilyHome.Shared/Api/AccountContracts.cs` (new or extend)
- `src/FamilyHome.Server/Program.cs` (only mapping)
- `src/FamilyHome.Client/Admin/Account*.cs`, `src/FamilyHome.Client/Views/Admin/Account*` (new)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Accounts…`)
- `tests/FamilyHome.Server.Tests/AccountManagementTests.cs`, `tests/FamilyHome.Client.Tests/AccountsViewModelTests.cs` (new),
  `EndpointSecurityTests.cs` (inventory only)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (0ad3e711, 24cda07e, 56cc0580 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'IsValid' src/FamilyHome.Shared/Security/AccountInvariants.cs` → at least `1`.

## Steps

### Step 1: Routes and immediate changes
- Do: `GET`, `PATCH`, invariants, resync, audit.
- Check: tests for immediate changes pass.

### Step 2: Delayed changes
- Do: handlers, approval/objection by the affected account, re-check at execution.
- Check: `AccountManagementTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 3: App
- Do: accounts list and edit dialog.
- Check: `AccountsViewModelTests` pass.

### Step 4: Documentation
- Do: Kap. 5.1 and 9 (who, what is immediate, what waits, `last-admin`), threat model row "one parent sidelines the
  other" (72 h, objection, notification, audit).
- Check: `grep -c 'last-admin' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`AccountManagementTests`: admin promotes child to parent → immediate, resync flag set; admin A revokes admin B → pending,
executes after 72 h; B approves → immediate; B objects → cancelled; A demotes themselves → immediate; last admin → `409`;
a pending revoke that would leave no admin at execution (other admin left meanwhile) → cancelled; non-admin → `403`;
without step-up → `428`; child made admin → `400`.

## Documentation to update
- `docs/SPEZIFIKATION.md`, `docs/THREAT-MODEL.md`: step 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant.

### Owner verification
Two admin phones: A revokes B's admin right → B sees the pending action and can object. **UI design needed** for the
accounts list and edit dialog.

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
