---
status: done             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch: wp/20729c23-roles-admin-privilege # wp/20729c23-roles-admin-privilege, filled in when claiming
assignee: Claude Opus 5.5 # name/model of the worker, filled in when claiming
depends_on: []
requires: []
touches:
  - src/FamilyHome.Shared/Model/Enums.cs
  - src/FamilyHome.Shared/Model/People.cs
  - src/FamilyHome.Shared/Security/PermissionRules.cs
  - src/FamilyHome.Server/Data/FamilyHomeDbContext.cs
  - src/FamilyHome.Server/Auth/DeviceAuthentication.cs
  - src/FamilyHome.Server/Sync/SyncEndpoints.cs
  - tests/FamilyHome.Server.Tests/TestServerFactory.cs
  - tests/FamilyHome.Server.Tests/EndpointSecurityTests.cs
base: c4aac23
size: L
security_relevant: true  # permissions, authentication claims, data model of accounts
---

# Roles and admin privilege

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
"Admin" becomes a privilege separate from the family role. Admin-only accounts without a family role become possible
and verifiably receive no content. `PermissionRules` covers the administration and device rows of the permission tables
in `docs/SPEZIFIKATION.md` Kap. 5.1 and 5.2.

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.1 (roles, admin) and 5.2 (permission tables).
- `src/FamilyHome.Shared/Security/PermissionRules.cs`, `src/FamilyHome.Shared/Model/People.cs` (`Account`),
  `src/FamilyHome.Shared/Model/Enums.cs` (`Role`).
- `src/FamilyHome.Server/Auth/DeviceAuthentication.cs`: how claims are built on every request and how `GetActor` reads them.
- `tests/FamilyHome.Server.Tests/TestServerFactory.cs` and `EndpointSecurityTests.cs`: test style and helpers.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Roles:** `Role` gets a third value `None = 2` ("no family role", only valid together with admin). Existing values
  keep their numbers (`Parent = 0`, `Child = 1`). Admin is a separate flag `Account.IsAdmin`.
- **Invariants**, enforced in a new pure class `AccountInvariants.IsValid(Role role, bool isAdmin, Guid? personId)`
  **and** as a database check constraint:
  - `Parent` ⇒ person set (admin or not);
  - `Child` ⇒ person set and never admin;
  - `None` ⇒ no person and admin.
  - `Account.PersonId` becomes `Guid?`. The same rules apply to `Invitation` (which gets `Guid? PersonId` and `bool IsAdmin`).
  - Check constraints `CK_Accounts_RoleAdminPerson` and `CK_Invitations_RoleAdminPerson`, one shared SQL expression
    over the columns `Role`, `PersonId`, `IsAdmin` (EF default names, quoted for PostgreSQL). It must work on
    PostgreSQL and on SQLite (tests).
- **Actor:** `Actor(Guid AccountId, Guid? PersonId, Role Role, bool IsAdmin)` with `IsParent`, `IsChild` and
  `HasFamilyRole` (Parent or Child). Attendee checks work only if the actor has a person.
- **Content rules** (`CanSeeEvent`, `CanEditEvent`, `CanDeleteEvent`, `CanSeeList`, `CanAddItem`, `CanCheckItem`)
  keep their current logic, but every one of them returns `false` without a family role. Visibility
  (`Family | ParentsOnly | Private`) and the fact that parents currently see private events are fixed in work package
  0267980f; do **not** touch that logic here.
- **Rules after this package** (all pure functions in `PermissionRules`):

  | Rule | true for |
  |---|---|
  | `CanManageListsAndCategories`, `CanManageSources`, `CanChangeChildrenMayCreatePrivateLists` | parents (with or without admin) |
  | `CanManageAccounts`, `CanUnblockDevice`, `CanSeeAuditLog`, `CanChangeSecurityPolicy` | admins (parent admins and admin-only) |
  | `CanInviteChildDevice` | admins and parents |
  | `CanSeeDevice(actor, ownerAccountId, ownerRole)` | own device; parents also children's devices; admins all |
  | `CanBlockDevice(…)` | same as `CanSeeDevice` (blocking only tightens access) |
  | `LeavesAtLeastOneAdmin(Account target, bool newIsAdmin, bool newIsActive, int activeAdminCount)` | false if the change would leave no active admin |

  `CanManageSourcesAccountsDevices` is removed (split into the rules above). Group the rules with short English
  comments: content, family settings (parents), administration (admins; step-up comes with the passkey packages).
- **Last admin:** the last active admin can never lose the admin privilege, be demoted to `Child`, or be deactivated.
  Here this is only the pure rule `LeavesAtLeastOneAdmin`; endpoints using it come later.
- **Authentication:** the server already loads device and account from the database on every request. The admin flag
  is read there, so revoking it takes effect on the next request. New claim `fh_admin` with value `true` or `false`
  (constant `FamilyHomeClaims.IsAdmin`). The person claim is added only if `PersonId` has a value; `GetActor` reads a
  missing person claim as `null`.
- **Sync guard:** both sync handlers answer `403` for an actor without a family role, before doing anything else, with
  the comment `// Admin-only accounts never receive content (docs/SPEZIFIKATION.md Kap. 5.1).`
- **No step-up yet:** the rules only say *who* may do something.
- **Database:** `EnsureCreated`, no migrations, no production data. Do not add migrations. Existing development
  databases must be recreated (mention it in the PR).
- New comments are English; existing German comments in touched files may stay.

## Out of scope
- Step-up, passkeys, setup, join, recovery.
- Endpoints for managing accounts, devices, audit log or security policy.
- Visibility and the private-event bug (0267980f).
- Waiting periods and confirmations for removing or demoting admins/parents.
- UI and client code.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`EndpointSecurityTests.cs` only for the helper move and the changed
  `CreateRegisteredDevice` calls)
- `src/FamilyHome.Shared/Security/AccountInvariants.cs` (new)
- `tests/FamilyHome.Shared.Tests/PermissionRulesTests.cs` (new)
- `tests/FamilyHome.Shared.Tests/AccountInvariantsTests.cs` (new)
- `tests/FamilyHome.Server.Tests/AccountRoleTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met.
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh --quick` is green on `main`.
- [ ] Anchor checks: `grep -c 'public sealed record Actor(Guid AccountId, Guid PersonId, Role Role)' src/FamilyHome.Shared/Security/PermissionRules.cs` → `1`;
      `grep -c 'CanManageSourcesAccountsDevices' src/FamilyHome.Shared/Security/PermissionRules.cs` → `1`;
      `grep -rn 'CanManageSourcesAccountsDevices' src tests --include=*.cs | grep -v PermissionRules.cs` → no output;
      `grep -c 'public X509Certificate2 CreateRegisteredDevice(' tests/FamilyHome.Server.Tests/TestServerFactory.cs` → `1`.

## Steps

### Step 1: Role enum, account model, invariants
- Do: `Role.None` (with a summary), `Account.PersonId` nullable, `Account.IsAdmin` (summary: admin privilege, see
  Kap. 5.1), `AccountInvariants` as decided.
- Check: `dotnet build src/FamilyHome.Shared -warnaserror` succeeds.

### Step 2: Actor and PermissionRules
- Do: as decided (Actor, family-role guard on content rules, new rule table, removal of `CanManageSourcesAccountsDevices`).
- Check: `dotnet build src/FamilyHome.Shared -warnaserror` succeeds; `grep -rn 'CanManageSourcesAccountsDevices' src tests` → no output.

### Step 3: Database model and check constraints
- Do: `Invitation.PersonId` nullable and `Invitation.IsAdmin`; both check constraints in `OnModelCreating`, with a
  comment pointing to `AccountInvariants`.
- Check: `dotnet build src/FamilyHome.Server -warnaserror` succeeds.

### Step 4: Claims and sync guard
- Do: claim `fh_admin`, optional person claim, `GetActor`, sync guard, as decided.
- Check: `dotnet build src/FamilyHome.Server -warnaserror` succeeds.

### Step 5: Test infrastructure
- Do: `CreateRegisteredDevice(Role role = Role.Parent, bool active = true, bool isAdmin = false)` creates a valid
  account for every allowed combination (no person for `None`) and returns the account ID as well as the certificate
  (e.g. a tuple). Move `SendViaProxyAsync` from `EndpointSecurityTests` into `TestServerFactory` as a public method with
  an additional `method` parameter (default `"GET"`), same behaviour otherwise; adapt the calls.
- Check: `dotnet test --project tests/FamilyHome.Server.Tests` → all existing tests green.

### Step 6: Tests
- Do: the tests below.
- Check: `dotnet test --project tests/FamilyHome.Shared.Tests` and `dotnet test --project tests/FamilyHome.Server.Tests` → all green.

## Tests
Test names say what they check.
- `tests/FamilyHome.Shared.Tests/AccountInvariantsTests.cs`: a theory over all 12 combinations of role × admin ×
  person (set or null); exactly Parent+admin+person, Parent+person, Child+person and None+admin+no person are valid.
- `tests/FamilyHome.Shared.Tests/PermissionRulesTests.cs`:
  - negative: every content rule returns `false` for an admin-only actor, even for an event or list it created;
    the admin rules are `false` for a parent without admin and for a child; the parent rules are `false` for children
    and admin-only; `CanInviteChildDevice` is `false` for children; parent → other parent's device and child → other
    child's device are `false`; `LeavesAtLeastOneAdmin` is `false` for removing the admin flag, deactivating, or both,
    when the target is the only active admin.
  - positive: a parent who is also admin keeps today's content results; each admin rule is `true` for parent admins and
    admin-only; own device `true` for everyone; parent → child's device and admin → any device `true`;
    `LeavesAtLeastOneAdmin` is `true` when another active admin exists, or when the target is not an admin or already inactive.
- `tests/FamilyHome.Server.Tests/AccountRoleTests.cs`:
  - an admin device gets `fh_admin = true`, a parent without admin `false` (read the claims via `HttpContext.User`);
  - an admin-only account is authenticated (`/api/v1/info` → `200`) but gets `403` on `GET /api/v1/sync/pull?since=0`
    and `POST /api/v1/sync/push`; a parent gets no `403` on the pull;
  - saving an account with `Child` + admin, `None` with a person, or `None` without admin throws `DbUpdateException`
    (check constraint);
  - revoking the admin flag in the database changes the claim to `false` on the next request.

## Documentation to update
- none: `docs/SPEZIFIKATION.md` Kap. 5.1/5.2 already describe this model; the package implements it.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `git diff origin/main...HEAD -- src | grep -n "Migrations"` → no output.
- [ ] `DeviceEndpoints.PublicRoutes` unchanged; endpoint inventory test green.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and states that development databases must be recreated.
- [ ] Admin-only accounts provably get no content (rule tests and sync endpoint tests).

### Owner verification
None.

## Stop conditions (in addition to `work/README.md`)
- Code outside the allowed files uses `Account.PersonId` as non-nullable or `CanManageSourcesAccountsDevices`.
- The check constraint does not behave identically on SQLite and PostgreSQL.

## Log (filled in by the worker)
- Status history:
  - 2026-12-07 in-progress Claude Opus 5.5
  - 2026-12-07 in-review Claude Opus 5.5
  - 2026-12-08 done owner (PR #71 merged; archived afterwards on work-package-management)
- Assignee and model: Claude Opus 5.5 (claude-opus-5-5), Claude Code in the DevContainer
- PR: https://github.com/relexx/family-home/pull/71
- Time spent: about 1 hour
- Output of the checks (shortened):
  - Claiming: status open, no deps, no branch, no PR, nothing in progress; anchors → `1`, `1`, no output, `1`.
  - Step 1: `dotnet build src/FamilyHome.Shared -warnaserror` → 0 warnings, 0 errors.
  - Step 2: same → 0/0; `grep -rn 'CanManageSourcesAccountsDevices' src tests` → no output.
  - Steps 3 and 4: `dotnet build src/FamilyHome.Server -warnaserror` → 0/0, but only together: after step 2 the server
    does not compile until `GetActor` passes the admin flag (step 4); the two steps are separate commits.
  - Step 5: `dotnet test --project tests/FamilyHome.Server.Tests` → 15/15 (existing tests).
  - Step 6: Shared tests 31/31, Server tests 22/22.
  - `git diff origin/main...HEAD -- src | grep -n "Migrations"` → no output; `DeviceEndpoints.cs` unchanged; endpoint
    inventory tests green.
  - Completion: `scripts/security-gate.sh` → "Security Gate bestanden."; diff lists only allowed files; all commits
    signed and signed off.
- Checks not run, with reason: none
- Questions to the owner: none
- Deviations/observations:
  - **Check constraint on both databases:** verified by hand that the same SQL expression accepts exactly the four
    valid combinations of all 12 on PostgreSQL 18 (temp table in the dev database `db`, rolled back) and on SQLite.
  - **Mutation check:** with the sync guard disabled, `AdminOnly_IsAuthenticated_ButGetsNoContent` fails.
  - `SendViaProxyAsync` got, besides `method`, an optional `jsonBody` parameter, and it now splits a query string off
    the path. Both were needed for the sync tests: a path with `?since=0` used to end up in `Request.Path` (→ 404, which
    made "parent gets no 403" pass vacuously; the test now also asserts 200), and `TestServer.SendAsync` marks requests
    as bodiless (`IHttpRequestBodyDetectionFeature`), so minimal APIs ignored the push body (→ 400). Existing calls behave
    as before.
  - The push guard runs inside the handler, i.e. after model binding: a malformed body still gets `400` before `403`.
    No content is read or returned either way.
  - `Actor.IsAttendee` (internal helper) wraps the attendee check, which only works with a person.
