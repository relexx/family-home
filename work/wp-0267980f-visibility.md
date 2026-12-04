---
status: open             # open | in-progress | blocked | in-review | done (only the owner sets done)
branch:                  # wp/0267980f-visibility, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [20729c23]   # roles and admin privilege (new Actor with HasFamilyRole)
security_relevant: true  # permissions on private and parents-only content
---

# Visibility `Family | ParentsOnly | Private` for events and lists

## Language
Everything written into the repo is English: code, string literals, comments, documentation, commit messages, PR texts
and the log below. This also applies where surrounding files are still German. This package adds no UI texts.

## Goal
Events and to-do lists get one shared `Visibility` enum instead of `CalendarEvent.IsPrivate` and `TodoList.ParentsOnly`. `Private` takes precedence over the role, also for parents and admins. This fixes a bug: today `PermissionRules.CanSeeEvent` lets parents see other people's private events, which contradicts `docs/SPEZIFIKATION.md` Kap. 2.1, 2.2 and 5.2.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Who sees what:**
  - `Family`: everyone with a family role.
  - `ParentsOnly`: parents only. Children never, not even as attendees of an event.
  - `Private`, list: only the account that created it.
  - `Private`, event: the creator and the accounts of the attending persons.
  - Admin-only accounts see nothing (from work package `20729c23`).
- **Private objects are changed only by their creator:** edit, delete and changing the visibility of a private event or list. Attendees of a private event only read it. There is no exception for parents or admins.
- **Children:**
  - Children never create `ParentsOnly` objects.
  - Children create `Private` lists only if `FamilySettings.ChildrenMayCreatePrivateLists` is on, and `Private` events only if `FamilySettings.ChildrenMayCreatePrivateEvents` is on. These are two separate settings, both default `false`.
  - Turning a setting off keeps existing private objects private.
- **Changing visibility** (checked on the old and the new state, Kap. 4.2):
  - A change to or from `Private` is made only by the creator.
  - Parents may switch other people's non-private lists and events between `Family` and `ParentsOnly`.
  - Children may switch their own objects between `Family` and `Private`, according to the setting.
- **External DAV:** only `Family` objects may ever be written to an external CalDAV collection (fixed floor, Kap. 5.5). The rule is added now; the CalDAV sync that uses it comes later.
- The sync is not implemented yet (pull/push are stubs). Filtering pull and push with these rules is part of the sync work package, **not** this one.
- **Database:** `EnsureCreated`, no migrations, no production data. Do not add migrations. Enums are stored as integers (`Family = 0`, `ParentsOnly = 1`, `Private = 2`).
- `EntityBase.CreatedBy` is `Guid?`; "creator" means `CreatedBy == actor.AccountId`.

## Out of scope
- Filtering in `SyncService` (pull/push), CalDAV sync, search, purchase history by scope, notifications, shared devices, UI and client code.

## Allowed files
Only these files may be changed or created in the PR (plus this work package file itself):
- `src/FamilyHome.Shared/Model/Enums.cs`
- `src/FamilyHome.Shared/Model/Calendar.cs`
- `src/FamilyHome.Shared/Model/Todos.cs`
- `src/FamilyHome.Shared/Model/People.cs`
- `src/FamilyHome.Shared/Security/PermissionRules.cs`
- `tests/FamilyHome.Shared.Tests/PermissionRulesTests.cs`
- `tests/FamilyHome.Shared.Tests/VisibilityRulesTests.cs` (new)

If anything else has to change → **stop** (see below).

## Preconditions
- [ ] All packages listed in `depends_on` are in `work/archive/`.
- [ ] Work happens in the DevContainer, `main` is up to date (`git switch main && git pull --ff-only`).
- [ ] `scripts/security-gate.sh --quick` is green on `main` before you start.

## Claiming
1. `git fetch origin --prune`
2. Check whether the branch already exists: `git branch -a --list "*wp/0267980f*"`, and also `gh pr list --state all --head wp/0267980f-visibility`.
   (Do not search for the work ID in PR texts: the PR that created the package mentions it too.)
   If either finds something, or `status` is not `open` → **do not start**, tell the owner.
3. `git switch -c wp/0267980f-visibility`
4. In the front matter, set `status: in-progress` and fill in `branch` and `assignee`.
5. `git commit -s -am "WP 0267980f: claimed"` and `git push -u origin HEAD`. Only the pushed branch counts as a claim.

## Steps
Code blocks are written exactly as they go into the file, including leading spaces; copy the raw text unchanged.

### Step 1: Model
- Do: in `src/FamilyHome.Shared/Model/Enums.cs`, add:

```csharp
/// <summary>Who may see an event or a list (docs/SPEZIFIKATION.md Kap. 2.1, 2.2, 5.2). Private takes precedence over the role.</summary>
public enum Visibility
{
    Family = 0,
    ParentsOnly = 1,
    Private = 2,
}
```

- Do: in `src/FamilyHome.Shared/Model/Calendar.cs`, replace `public bool IsPrivate { get; set; }` in `CalendarEvent` with `public Visibility Visibility { get; set; } = Visibility.Family;`.
- Do: in `src/FamilyHome.Shared/Model/Todos.cs`, replace `public bool ParentsOnly { get; set; }` in `TodoList` with `public Visibility Visibility { get; set; } = Visibility.Family;`.
- Do: in `src/FamilyHome.Shared/Model/People.cs`, add to `FamilySettings`:

```csharp
    /// <summary>Children may create private lists (docs/SPEZIFIKATION.md Kap. 2.2). Existing private lists stay private when turned off.</summary>
    public bool ChildrenMayCreatePrivateLists { get; set; }
    /// <summary>Children may create private events (docs/SPEZIFIKATION.md Kap. 2.1). Existing private events stay private when turned off.</summary>
    public bool ChildrenMayCreatePrivateEvents { get; set; }
```

- Check: `grep -rn "IsPrivate\|ParentsOnly\b" src --include=*.cs | grep -v "Visibility.ParentsOnly\|ParentsOnly = 1"` → only hits in `PermissionRules.cs` (fixed in step 2). Any hit in other files → **stop**.

### Step 2: PermissionRules
- Do: in `src/FamilyHome.Shared/Security/PermissionRules.cs`, replace the content rules section (`CanSeeEvent` up to and including `CanCheckItem`) and `CanChangeChildrenMayCreatePrivateLists` with the following. `Actor`, the administration rules and `LeavesAtLeastOneAdmin` from work package `20729c23` stay unchanged; keep the private helper `IsAttendee`.

```csharp
    // Content (docs/SPEZIFIKATION.md Kap. 2.1, 2.2, 5.2). Private takes precedence over the role, also for admins.

    public static bool CanSeeEvent(Actor actor, CalendarEvent ev, IReadOnlyCollection<Guid> attendeePersonIds) =>
        actor.HasFamilyRole && ev.Visibility switch
        {
            Visibility.Family => true,
            Visibility.ParentsOnly => actor.IsParent,
            Visibility.Private => IsCreator(actor, ev) || IsAttendee(actor, attendeePersonIds),
            _ => false,
        };

    /// <summary>Private events: only the creator edits; attendees only read.</summary>
    public static bool CanEditEvent(Actor actor, CalendarEvent ev, IReadOnlyCollection<Guid> attendeePersonIds) =>
        CanSeeEvent(actor, ev, attendeePersonIds)
        && (ev.Visibility == Visibility.Private
            ? IsCreator(actor, ev)
            : actor.IsParent || IsCreator(actor, ev) || IsAttendee(actor, attendeePersonIds));

    public static bool CanDeleteEvent(Actor actor, CalendarEvent ev, IReadOnlyCollection<Guid> attendeePersonIds) =>
        CanSeeEvent(actor, ev, attendeePersonIds)
        && (ev.Visibility == Visibility.Private ? IsCreator(actor, ev) : actor.IsParent || IsCreator(actor, ev));

    public static bool CanCreateEvent(Actor actor, Visibility visibility, FamilySettings settings) =>
        CanCreateWithVisibility(actor, visibility, settings.ChildrenMayCreatePrivateEvents);

    public static bool CanChangeEventVisibility(
        Actor actor, CalendarEvent ev, IReadOnlyCollection<Guid> attendeePersonIds, Visibility newVisibility, FamilySettings settings) =>
        CanEditEvent(actor, ev, attendeePersonIds)
        && VisibilityChangeAllowed(actor, ev, ev.Visibility, newVisibility, settings.ChildrenMayCreatePrivateEvents);

    public static bool CanSeeList(Actor actor, TodoList list) =>
        actor.HasFamilyRole && list.Visibility switch
        {
            Visibility.Family => true,
            Visibility.ParentsOnly => actor.IsParent,
            Visibility.Private => IsCreator(actor, list),
            _ => false,
        };

    public static bool CanAddItem(Actor actor, TodoList list) =>
        CanSeeList(actor, list) && (actor.IsParent || list.Kind == TodoListKind.Shopping || IsCreator(actor, list));

    public static bool CanCheckItem(Actor actor, TodoList list) => CanSeeList(actor, list);

    /// <summary>Rename, delete, cleanup period. Private lists: only the creator.</summary>
    public static bool CanManageList(Actor actor, TodoList list) =>
        CanSeeList(actor, list)
        && (list.Visibility == Visibility.Private ? IsCreator(actor, list) : actor.IsParent || IsCreator(actor, list));

    public static bool CanCreateList(Actor actor, Visibility visibility, FamilySettings settings) =>
        CanCreateWithVisibility(actor, visibility, settings.ChildrenMayCreatePrivateLists);

    public static bool CanChangeListVisibility(Actor actor, TodoList list, Visibility newVisibility, FamilySettings settings) =>
        CanManageList(actor, list)
        && VisibilityChangeAllowed(actor, list, list.Visibility, newVisibility, settings.ChildrenMayCreatePrivateLists);

    /// <summary>Only family objects ever leave the server to an external DAV provider (fixed floor, Kap. 5.5).</summary>
    public static bool CanSendToExternalDav(Visibility visibility) => visibility == Visibility.Family;

    public static bool CanManageListsAndCategories(Actor actor) => actor.IsParent;

    /// <summary>The settings "children may create private lists" and "children may create private events".</summary>
    public static bool CanChangeChildPrivacySettings(Actor actor) => actor.IsParent;
```

- Do: add these private helpers next to `IsAttendee`:

```csharp
    private static bool IsCreator(Actor actor, EntityBase entity) => entity.CreatedBy == actor.AccountId;

    private static bool CanCreateWithVisibility(Actor actor, Visibility visibility, bool childrenMayCreatePrivate) =>
        actor.HasFamilyRole && (actor.IsParent || visibility switch
        {
            Visibility.Family => true,
            Visibility.Private => childrenMayCreatePrivate,
            _ => false,
        });

    /// <summary>
    /// To or from Private: only the creator (children only to Private if allowed, never to ParentsOnly).
    /// Between Family and ParentsOnly: parents.
    /// </summary>
    private static bool VisibilityChangeAllowed(
        Actor actor, EntityBase entity, Visibility oldVisibility, Visibility newVisibility, bool childrenMayCreatePrivate)
    {
        if (oldVisibility == newVisibility)
            return true;
        if (oldVisibility == Visibility.Private || newVisibility == Visibility.Private)
            return IsCreator(actor, entity) && CanCreateWithVisibility(actor, newVisibility, childrenMayCreatePrivate);
        return actor.IsParent;
    }
```

- Note: `CanDeleteEvent` now also takes the attendee IDs (needed for the visibility check). `CanChangeChildrenMayCreatePrivateLists` is renamed to `CanChangeChildPrivacySettings`; adapt its tests in `PermissionRulesTests.cs`.
- Check: `dotnet build src/FamilyHome.Shared -warnaserror` → succeeds; `grep -rn "CanChangeChildrenMayCreatePrivateLists\|CanDeleteEvent(" src tests` shows no caller outside the allowed files.

### Step 3: Tests
Write `tests/FamilyHome.Shared.Tests/VisibilityRulesTests.cs`. Actors: parent, parent with admin, child, other child, admin-only (`Role.None`). Use theories so that every combination is visible in the test names. Positive **and** negative cases are required; at least:
- **Events, see:**
  - A parent does **not** see another person's private event (regression for the old bug), but sees it as an attendee.
  - A child sees `Family`, does **not** see `ParentsOnly` (also not as an attendee), sees `Private` as creator or attendee.
  - A parent with admin does **not** see another person's private event.
  - Admin-only sees nothing.
- **Events, edit and delete:**
  - Private: only the creator; an attending parent can neither edit nor delete.
  - Family: parents yes; a child only its own event or as an attendee (edit) and only its own (delete).
- **Lists:**
  - See: `Family` all, `ParentsOnly` parents only, `Private` creator only (also not parents or admins).
  - `CanAddItem`: as today, but only on visible lists.
  - `CanManageList`: private lists only by the creator; `Family` lists by parents and the creator.
- **Create:**
  - Parents: every visibility.
  - Children: `Family` yes, `ParentsOnly` never, `Private` only with the matching setting.
  - Each setting must be tested separately: the list setting does not allow private events, and the event setting does not allow private lists.
- **Change visibility:**
  - Parent changes another person's `Family` list to `ParentsOnly` and back → allowed.
  - Parent changes another person's `Family` list to `Private` → denied.
  - Creator changes own `Private` list to `Family` → allowed.
  - Child changes own `Family` list to `Private` → only with the setting; to `ParentsOnly` → denied.
  - The same for events, using the event setting.
- **External DAV:** only `Family` → true; `ParentsOnly` and `Private` → false.
- Check: `dotnet test --project tests/FamilyHome.Shared.Tests` → all green.

## Checks (before the PR, all must pass)
- [ ] `scripts/security-gate.sh` is green.
- [ ] `git diff --name-only origin/main...HEAD` lists only allowed files.
- [ ] `git diff origin/main...HEAD -- src | grep -n "Migrations"` → no output.
- [ ] `grep -rn "IsPrivate" src --include=*.cs` → no output.
- [ ] Every commit is signed: `for c in $(git rev-list origin/main..HEAD); do git cat-file -p "$c" | grep -q 'BEGIN SSH SIGNATURE' || echo "UNSIGNED $c"; done` → no output. After pushing, the PR shows every commit as "Verified".

## Acceptance criteria ("done")
- [ ] All checks passed.
- [ ] All required checks on the PR are green.
- [ ] The PR is marked security-relevant, names the fixed bug (parents saw private events) and states that development databases must be recreated.

## Stop conditions
If any of the following happens, **stop immediately**: set `status: blocked`, write what you found into the log and ask the owner. Do not improvise, weaken or suppress anything:
- A commit cannot be signed. Never disable signing (`--no-gpg-sign`, `-c commit.gpgsign=false`).
- A check cannot really run in your environment. Report it as "not run" with the reason; never report it as green.
- A change outside the allowed files would be needed (e.g. server or client code uses `IsPrivate`, `ParentsOnly` or `CanDeleteEvent`).
- Work package `20729c23` is not merged, or `PermissionRules.cs` on `main` does not match its end state.
- A command gives a different result than expected.
- The Security Gate or a CI check is red and the cause is not obviously a typo of your own.
- The task would deviate from the specification or the security concept in `docs/`.

## Completion by the worker
1. Fill in the log, set `status: in-review`.
2. Commit with `git commit -s`, push, open a PR against `main` that references this file. Mark the PR as security-relevant.
   Fill in the PR template (`.github/pull_request_template.md`) completely; a list of commits is not a description.
3. Do not merge it yourself.

## Acceptance by the owner
On the PR branch: set `status: done`, `git mv work/wp-0267980f-visibility.md work/archive/`, then squash-merge.

## Log (filled in by the worker)
- Date/assignee:
- PR:
- Output of the checks (shortened):
- Deviations/observations:
