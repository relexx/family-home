---
status: open             # open | in-progress | blocked | in-review | done (only the owner sets done)
branch:                  # wp/20729c23-roles-admin-privilege, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: []           # work IDs that must be done first
security_relevant: true  # permissions, authentication claims, data model of accounts
---

# Roles and admin privilege

## Language
Everything written into the repo is English: code, string literals, comments, documentation, commit messages, PR texts
and the log below. This also applies where surrounding files are still German. The app UI supports English and German;
user-facing texts go only into `Resources/Strings*.resx` (German neutral, English), never hard-coded. This package adds no UI texts.

## Goal
"Admin" becomes a privilege that is separate from the family role. Admin-only accounts without a family role become possible and verifiably receive no content. `PermissionRules` maps the administration and device rows of the permission tables in `docs/SPEZIFIKATION.md` Kap. 5.1 and 5.2.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Roles:** `Role` gets a third value `None` ("no family role"). Admin is a separate flag `Account.IsAdmin`.
- **Invariants** (enforced in `AccountInvariants` **and** as a database check constraint):
  - `Child` ⇒ `IsAdmin == false` (children are never admins).
  - `None` ⇒ `IsAdmin == true` (an account without a role and without admin privilege makes no sense).
  - `Parent`/`Child` ⇒ `PersonId` is set; `None` ⇒ `PersonId` is null.
  - The same rules apply to `Invitation` (role, admin flag, person).
- **Last admin:** The last active admin can never lose the admin privilege, be demoted to `Child`, or be deactivated. This is a pure rule in `PermissionRules` (`LeavesAtLeastOneAdmin`); endpoints that use it come in a later package.
- **Admin-only accounts get no content:** every content rule in `PermissionRules` returns `false` for accounts without a family role, and the sync endpoints answer them with `403`.
- **Authentication:** the server already loads device and account from the database on every request (`DeviceAuthentication.OnCertificateValidatedAsync`). The admin flag is read there, so revoking it takes effect on the next request. New claim `fh_admin` with value `true` or `false`. The person claim is only added if `PersonId` is set.
- **Content logic stays unchanged** apart from the family-role guard. Visibility (`Family | ParentsOnly | Private`) and the fact that parents can currently see private events are fixed in a separate package; do **not** touch them here.
- **No step-up yet:** passkeys and step-up do not exist yet. The rules only say *who* may do something. Step-up for admin actions comes with the passkey package.
- **Database:** the server uses `EnsureCreated`, there are no migrations and no production data. Do not add migrations. Existing development databases must be recreated (mention this in the PR).
- Column and table names are the EF Core defaults (table `Accounts` and `Invitations`, columns named like the properties). Enums are stored as integers (`Parent = 0`, `Child = 1`, `None = 2`).

## Out of scope
- Step-up, passkeys, setup, join, recovery
- Endpoints for managing accounts, devices, audit log or security policy
- Visibility enum and the private-event bug (separate package)
- Waiting periods and confirmations for removing or demoting admins/parents (later package)
- UI and client code

## Allowed files
Only these files may be changed or created in the PR (plus this work package file itself):
- `src/FamilyHome.Shared/Model/Enums.cs`
- `src/FamilyHome.Shared/Model/People.cs`
- `src/FamilyHome.Shared/Security/PermissionRules.cs`
- `src/FamilyHome.Shared/Security/AccountInvariants.cs` (new)
- `src/FamilyHome.Server/Data/FamilyHomeDbContext.cs`
- `src/FamilyHome.Server/Auth/DeviceAuthentication.cs`
- `src/FamilyHome.Server/Sync/SyncEndpoints.cs`
- `tests/FamilyHome.Shared.Tests/PermissionRulesTests.cs` (new)
- `tests/FamilyHome.Shared.Tests/AccountInvariantsTests.cs` (new)
- `tests/FamilyHome.Server.Tests/TestServerFactory.cs`
- `tests/FamilyHome.Server.Tests/EndpointSecurityTests.cs` (only to move the `SendViaProxyAsync` helper and adapt calls, see step 6)
- `tests/FamilyHome.Server.Tests/AccountRoleTests.cs` (new)

If anything else has to change → **stop** (see below).

## Preconditions
- [ ] All packages listed in `depends_on` are in `work/archive/`.
- [ ] Work happens in the DevContainer, `main` is up to date (`git switch main && git pull --ff-only`).
- [ ] `scripts/security-gate.sh --quick` is green on `main` before you start.

## Claiming
1. `git fetch origin --prune`
2. Check whether the branch already exists: `git branch -a --list "*wp/20729c23*"`, and also `gh pr list --state all --head wp/20729c23-roles-admin-privilege`.
   (Do not search for the work ID in PR texts: the PR that created the package mentions it too.)
   If either finds something, or `status` is not `open` → **do not start**, tell the owner.
3. `git switch -c wp/20729c23-roles-admin-privilege`
4. In the front matter, set `status: in-progress` and fill in `branch` and `assignee`.
5. `git commit -s -am "WP 20729c23: claimed"` and `git push -u origin HEAD`. Only the pushed branch counts as a claim.

## Steps
Code blocks are written exactly as they go into the file, including leading spaces; copy the raw text unchanged.
Existing German comments in files you touch may stay; new comments are English.

### Step 1: Role enum and account model
- Do: in `src/FamilyHome.Shared/Model/Enums.cs`, replace the `Role` enum with:

```csharp
public enum Role
{
    Parent = 0,
    Child = 1,
    /// <summary>No family role. Only valid together with the admin privilege (admin-only account, sees no content).</summary>
    None = 2,
}
```

- Do: in `src/FamilyHome.Shared/Model/People.cs`, change `Account`:
  - `public Guid PersonId { get; set; }` becomes `public Guid? PersonId { get; set; }`
  - add after `Role`:

```csharp
    /// <summary>Admin privilege: manage accounts, devices, recovery and security policy (docs/SPEZIFIKATION.md Kap. 5.1).</summary>
    public bool IsAdmin { get; set; }
```

- Check: `dotnet build src/FamilyHome.Shared -warnaserror` → succeeds.

### Step 2: AccountInvariants
- Do: create `src/FamilyHome.Shared/Security/AccountInvariants.cs`:

```csharp
using FamilyHome.Shared.Model;

namespace FamilyHome.Shared.Security;

/// <summary>
/// Valid combinations of role, admin privilege and person (docs/SPEZIFIKATION.md Kap. 5.1).
/// Also enforced as a database check constraint.
/// </summary>
public static class AccountInvariants
{
    public static bool IsValid(Role role, bool isAdmin, Guid? personId) => role switch
    {
        Role.Parent => personId is not null,
        Role.Child => personId is not null && !isAdmin,
        Role.None => personId is null && isAdmin,
        _ => false,
    };
}
```

- Check: build succeeds.

### Step 3: Actor and PermissionRules
- Do: replace the whole content of `src/FamilyHome.Shared/Security/PermissionRules.cs` with:

```csharp
using FamilyHome.Shared.Model;

namespace FamilyHome.Shared.Security;

/// <summary>Who is acting: enough context to evaluate the permissions in docs/SPEZIFIKATION.md Kap. 5.2.</summary>
public sealed record Actor(Guid AccountId, Guid? PersonId, Role Role, bool IsAdmin)
{
    public bool IsParent => Role == Role.Parent;
    public bool IsChild => Role == Role.Child;
    /// <summary>False for admin-only accounts. Without a family role there is no access to any content.</summary>
    public bool HasFamilyRole => Role is Role.Parent or Role.Child;
}

/// <summary>
/// Permission rules shared by server (enforcement) and app (hiding UI elements).
/// </summary>
public static class PermissionRules
{
    // Content. Visibility (Family | ParentsOnly | Private) is fixed in a separate work package.

    public static bool CanSeeEvent(Actor actor, CalendarEvent ev, IReadOnlyCollection<Guid> attendeePersonIds) =>
        actor.HasFamilyRole
        && (actor.IsParent || !ev.IsPrivate || ev.CreatedBy == actor.AccountId || IsAttendee(actor, attendeePersonIds));

    public static bool CanEditEvent(Actor actor, CalendarEvent ev, IReadOnlyCollection<Guid> attendeePersonIds) =>
        actor.HasFamilyRole
        && (actor.IsParent || ev.CreatedBy == actor.AccountId || IsAttendee(actor, attendeePersonIds));

    public static bool CanDeleteEvent(Actor actor, CalendarEvent ev) =>
        actor.HasFamilyRole && (actor.IsParent || ev.CreatedBy == actor.AccountId);

    public static bool CanSeeList(Actor actor, TodoList list) =>
        actor.HasFamilyRole && (actor.IsParent || !list.ParentsOnly);

    public static bool CanAddItem(Actor actor, TodoList list) =>
        actor.HasFamilyRole
        && (actor.IsParent || list.Kind == TodoListKind.Shopping || list.CreatedBy == actor.AccountId);

    public static bool CanCheckItem(Actor actor, TodoList list) => CanSeeList(actor, list);

    public static bool CanManageListsAndCategories(Actor actor) => actor.IsParent;

    // Family settings and data flows (content-related, therefore parents, not admins)

    public static bool CanManageSources(Actor actor) => actor.IsParent;

    public static bool CanChangeChildrenMayCreatePrivateLists(Actor actor) => actor.IsParent;

    // Administration (admin privilege; step-up is added with the passkey work package)

    public static bool CanManageAccounts(Actor actor) => actor.IsAdmin;

    public static bool CanInviteChildDevice(Actor actor) => actor.IsAdmin || actor.IsParent;

    public static bool CanUnblockDevice(Actor actor) => actor.IsAdmin;

    public static bool CanSeeAuditLog(Actor actor) => actor.IsAdmin;

    public static bool CanChangeSecurityPolicy(Actor actor) => actor.IsAdmin;

    /// <summary>Own devices; parents also those of children; admins all.</summary>
    public static bool CanSeeDevice(Actor actor, Guid ownerAccountId, Role ownerRole) =>
        ownerAccountId == actor.AccountId || actor.IsAdmin || (actor.IsParent && ownerRole == Role.Child);

    /// <summary>Blocking only tightens access, so the same group as <see cref="CanSeeDevice"/> may do it.</summary>
    public static bool CanBlockDevice(Actor actor, Guid ownerAccountId, Role ownerRole) =>
        CanSeeDevice(actor, ownerAccountId, ownerRole);

    /// <summary>
    /// False if the change would leave no active admin: the last active admin can never lose the admin privilege,
    /// be demoted to child or be deactivated.
    /// </summary>
    public static bool LeavesAtLeastOneAdmin(Account target, bool newIsAdmin, bool newIsActive, int activeAdminCount) =>
        !(target.IsAdmin && target.IsActive) || (newIsAdmin && newIsActive) || activeAdminCount > 1;

    private static bool IsAttendee(Actor actor, IReadOnlyCollection<Guid> attendeePersonIds) =>
        actor.PersonId is { } personId && attendeePersonIds.Contains(personId);
}
```

- Check: `dotnet build src/FamilyHome.Shared -warnaserror` → succeeds. `CanManageSourcesAccountsDevices` no longer exists; `grep -rn "CanManageSourcesAccountsDevices" src tests` → no output. If it is still used anywhere outside the allowed files → **stop**.

### Step 4: Database model and check constraints
- Do: in `src/FamilyHome.Server/Data/FamilyHomeDbContext.cs`:
  - In class `Invitation`, change `public Guid PersonId { get; set; }` to `public Guid? PersonId { get; set; }` and add after `Role`:

```csharp
    /// <summary>Grants the admin privilege to the new account. Same rules as <see cref="Account"/>.</summary>
    public bool IsAdmin { get; set; }
```

  - In `OnModelCreating`, add after the existing `HasIndex` lines:

```csharp
        // Role, admin privilege and person must fit together (AccountInvariants, docs/SPEZIFIKATION.md Kap. 5.1).
        const string roleAdminPerson =
            "(\"Role\" = 0 AND \"PersonId\" IS NOT NULL) OR " +
            "(\"Role\" = 1 AND \"PersonId\" IS NOT NULL AND \"IsAdmin\" = FALSE) OR " +
            "(\"Role\" = 2 AND \"PersonId\" IS NULL AND \"IsAdmin\" = TRUE)";
        modelBuilder.Entity<Account>().ToTable(t => t.HasCheckConstraint("CK_Accounts_RoleAdminPerson", roleAdminPerson));
        modelBuilder.Entity<Invitation>().ToTable(t => t.HasCheckConstraint("CK_Invitations_RoleAdminPerson", roleAdminPerson));
```

- Check: build succeeds. The constraint must work on PostgreSQL and on SQLite (tests); step 7 proves it for SQLite.

### Step 5: Claims and sync guard
- Do: in `src/FamilyHome.Server/Auth/DeviceAuthentication.cs`:
  - In `FamilyHomeClaims`, add `public const string IsAdmin = "fh_admin";`
  - Replace `GetActor` with:

```csharp
    public static Actor GetActor(this ClaimsPrincipal user) => new(
        Guid.Parse(user.FindFirstValue(FamilyHomeClaims.AccountId)!),
        user.FindFirstValue(FamilyHomeClaims.PersonId) is { } personId ? Guid.Parse(personId) : null,
        Enum.Parse<Role>(user.FindFirstValue(ClaimTypes.Role)!),
        user.FindFirstValue(FamilyHomeClaims.IsAdmin) == "true");
```

  - In `OnCertificateValidatedAsync`, build the claims list so that the person claim is only added if `device.Account.PersonId` has a value, and add `new Claim(FamilyHomeClaims.IsAdmin, device.Account.IsAdmin ? "true" : "false")`.
- Do: in `src/FamilyHome.Server/Sync/SyncEndpoints.cs`, both handlers first get the actor and return `Results.StatusCode(StatusCodes.Status403Forbidden)` if `!actor.HasFamilyRole`; otherwise unchanged. Add the comment `// Admin-only accounts never receive content (docs/SPEZIFIKATION.md Kap. 5.1).`
- Check: `dotnet build src/FamilyHome.Server -warnaserror` → succeeds.

### Step 6: Test infrastructure
- Do: in `tests/FamilyHome.Server.Tests/TestServerFactory.cs`, change `CreateRegisteredDevice` to `CreateRegisteredDevice(Role role = Role.Parent, bool active = true, bool isAdmin = false)`. It sets `IsAdmin = isAdmin` and `PersonId = role == Role.None ? null : Guid.CreateVersion7()`. Return the account ID as well, e.g. as `(X509Certificate2 Certificate, Guid AccountId)`; adapt the existing calls in `EndpointSecurityTests.cs`.
- Do: move `SendViaProxyAsync` from `EndpointSecurityTests` into `TestServerFactory` as a public method (same behaviour, plus a `method` parameter with default `"GET"`), and use it from both test classes. No other change to `EndpointSecurityTests` than this move and adapting the calls of `CreateRegisteredDevice`.
- Check: `dotnet test --project tests/FamilyHome.Server.Tests` → all existing tests green.

### Step 7: Tests
Each test name says what it checks. Positive **and** negative cases are required.
- `tests/FamilyHome.Shared.Tests/AccountInvariantsTests.cs`: all 12 combinations of `Role` × `isAdmin` × `personId` (null / set) as a theory; exactly these are valid: Parent+admin+person, Parent+person, Child+person, None+admin+no person.
- `tests/FamilyHome.Shared.Tests/PermissionRulesTests.cs`:
  - Every content rule returns `false` for an admin-only actor (`Role.None`, admin), even for a list or event the actor created.
  - A parent who is also admin keeps the current content results.
  - `CanManageAccounts`, `CanUnblockDevice`, `CanSeeAuditLog`, `CanChangeSecurityPolicy`: true only for admins (parent admin and admin-only), false for a parent without admin and for a child.
  - `CanManageSources`, `CanChangeChildrenMayCreatePrivateLists`: true for parents (with or without admin), false for children and admin-only.
  - `CanInviteChildDevice`: true for parents and admins, false for children.
  - `CanSeeDevice` / `CanBlockDevice`: own device true for everyone; parent → child's device true; parent → other parent's device false; child → other child's device false; admin → any device true.
  - `LeavesAtLeastOneAdmin`: false for removing the admin flag, deactivating, or both, when the target is the only active admin; true when another active admin exists; true when the target is not an admin or already inactive.
- `tests/FamilyHome.Server.Tests/AccountRoleTests.cs`:
  - An admin device gets claim `fh_admin = true`; a parent without admin gets `false` (read the claims via `HttpContext.User` from `SendViaProxyAsync`).
  - An admin-only account (`Role.None`, admin) is authenticated (`/api/v1/info` → 200) but gets `403` on `GET /api/v1/sync/pull?since=0` and `POST /api/v1/sync/push`.
  - A parent gets no `403` on `GET /api/v1/sync/pull?since=0`.
  - Saving an account with `Role.Child` and `IsAdmin = true` throws `DbUpdateException` (check constraint); the same for `Role.None` with a `PersonId`, and for `Role.None` without admin.
  - Revoking the admin flag in the database changes the claim to `false` on the next request.
- Check: `dotnet test --project tests/FamilyHome.Shared.Tests` and `dotnet test --project tests/FamilyHome.Server.Tests` → all green.

## Checks (before the PR, all must pass)
- [ ] `scripts/security-gate.sh` is green.
- [ ] `git diff --name-only origin/main...HEAD` lists only allowed files.
- [ ] `git diff origin/main...HEAD -- src | grep -n "Migrations"` → no output (no migrations added).
- [ ] Every commit is signed: `for c in $(git rev-list origin/main..HEAD); do git cat-file -p "$c" | grep -q 'BEGIN SSH SIGNATURE' || echo "UNSIGNED $c"; done` → no output. After pushing, the PR shows every commit as "Verified".
- [ ] No public route added: `DeviceEndpoints.PublicRoutes` unchanged, endpoint inventory test green.

## Acceptance criteria ("done")
- [ ] All checks passed.
- [ ] All required checks on the PR are green.
- [ ] The PR is marked security-relevant and states that development databases must be recreated.
- [ ] Admin-only accounts provably get no content (tests for `PermissionRules` and for the sync endpoints).

## Stop conditions
If any of the following happens, **stop immediately**: set `status: blocked`, write what you found into the log and ask the owner. Do not improvise, weaken or suppress anything:
- A commit cannot be signed. Never disable signing (`--no-gpg-sign`, `-c commit.gpgsign=false`).
- A check cannot really run in your environment (e.g. a Security Gate step fails for environmental reasons). Report it as "not run" with the reason; never report it as green.
- A change outside the allowed files would be needed (e.g. client code uses `Account.PersonId` or `CanManageSourcesAccountsDevices`).
- A command gives a different result than expected.
- The Security Gate or a CI check is red and the cause is not obviously a typo of your own.
- The check constraint does not work identically on SQLite and PostgreSQL.
- The task would deviate from the specification or the security concept in `docs/`.

## Completion by the worker
1. Fill in the log, set `status: in-review`.
2. Commit with `git commit -s`, push, open a PR against `main` that references this file. Mark the PR as security-relevant.
   Fill in the PR template (`.github/pull_request_template.md`) completely; a list of commits is not a description.
3. Do not merge it yourself.

## Acceptance by the owner
On the PR branch: set `status: done`, `git mv work/wp-20729c23-roles-admin-privilege.md work/archive/`, then squash-merge.

## Log (filled in by the worker)
- Date/assignee:
- PR:
- Output of the checks (shortened):
- Deviations/observations:
