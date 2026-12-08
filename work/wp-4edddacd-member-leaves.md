---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/4edddacd-member-leaves, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [c37e2454, d631cbed, 5e6c1507]
requires: []
touches:
  - src/FamilyHome.Server/Api/AccountEndpoints.cs
  - docs/SPEZIFIKATION.md
  - docs/THREAT-MODEL.md
base: e3c69a4
size: M
security_relevant: true  # deactivating accounts, revoking devices, deleting private data
---

# Members leave the family: deactivation, private export, deletion after 30 days

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
An admin deactivates an account (moving out, coming of age, separation), or a person leaves on their own. Before that,
the person can export their private lists. The account's devices lose access at once and wipe their data; its private
lists and events are deleted after 30 days; shared data stays. For parents and admins the "equal parents" rule applies
(`docs/SPEZIFIKATION.md` Kap. 5.1 "Mitglieder verlassen die Familie").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.1, 5.5.
- `src/FamilyHome.Server/Api/AccountEndpoints.cs`, `AdultChangeHandlerBase` (c37e2454), device revocation fields
  (5e6c1507), export format (d631cbed).

## Background and decisions
- **Routes:** `POST /api/v1/accounts/{id}/deactivate` (admin, step-up `account.deactivate`) and
  `POST /api/v1/accounts/me/leave` (the account itself, step-up `account.leave`).
  - Child accounts: immediate. Parent or admin, deactivated by someone else: `RemoveMember` security action with the
    72-hour rule of c37e2454 (approve/object by the affected person). Leaving on one's own: immediate.
  - Last active admin → `409 last-admin`.
- **Execution:** `Account.IsActive = false`, `DeactivatedAt`; every device `RevokedAt` + `IsActive = false` and hub
  disconnect (they wipe on the next contact: `device-revoked`); passkeys revoked; `Person.AccountId` stays (the person
  remains in the family graph as a contact) — **decision:** keep the person, because shared events and lists refer to
  it; the person's `IsFamilyMember` is set to false.
- **Private data:** a daily job deletes (with tombstones) `Private` lists and events created by accounts deactivated
  more than 30 days ago; `ParentsOnly` and `Family` data stays. Personal reminders of the account are deleted at once.
- **Export before leaving:** the leave dialog in the app offers "Export my private lists" (one JSON file per list with
  the d631cbed format, in one step-up) before the leave step-up. For an admin-initiated deactivation, the pending
  period is the person's chance (the app shows the export hint with the pending action).
- Audit `account.deactivated` / `account.left`.

## Out of scope
- Reactivation (a new invitation creates a new account; Kap. 5.1).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (docs: only the passages in step 3)
- `src/FamilyHome.Server/SecurityActions/RemoveMemberHandler.cs`, `src/FamilyHome.Server/Accounts/DeactivationService.cs`,
  `PrivateDataCleanupService.cs` (new); `src/FamilyHome.Server/Program.cs` (only registrations)
- `src/FamilyHome.Client/Account/Leave*.cs`, `src/FamilyHome.Client/Admin/Account*.cs` and their views (only the
  deactivate/leave actions)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Leave…`, `Deactivate…`)
- `tests/FamilyHome.Server.Tests/MemberLeavesTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (c37e2454, d631cbed, 5e6c1507 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: Server
- Do: routes, handler, execution, cleanup job.
- Check: `MemberLeavesTests` pass.

### Step 2: App
- Do: leave dialog with export, deactivate action in the accounts screen.
- Check: `scripts/security-gate.sh --quick` → green.

### Step 3: Documentation
- Do: Kap. 5.1: the person stays as non-member contact; personal reminders deleted at once; threat-model row "former
  partner keeps access" (devices revoked at once, wiped on contact; residual risk: data already on a device that never
  connects again).
- Check: `grep -c 'never connects again' docs/THREAT-MODEL.md` → at least `1`.

## Tests
`MemberLeavesTests`: child deactivated → devices `device-revoked`, passkeys revoked; parent deactivated by another admin →
pending 72 h, object cancels; leave by oneself → immediate; last admin → `409`; after 31 days private lists and events of
the account are tombstoned, family data stays; personal reminders gone at once; the person is no longer a family member.

## Documentation to update
- `docs/SPEZIFIKATION.md`, `docs/THREAT-MODEL.md`: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant.

### Owner verification
Test account on a second phone: "Leave the family" → export offered → after leaving the phone shows the removed screen.
**UI design needed** for the leave dialog.

## Stop conditions (in addition to `work/README.md`)
- Keeping the person conflicts with a sync rule (ask).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
