---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/0267980f-visibility, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [20729c23]   # Actor with HasFamilyRole, PermissionRulesTests
requires: []
touches:
  - src/FamilyHome.Shared/Model/Enums.cs
  - src/FamilyHome.Shared/Model/Calendar.cs
  - src/FamilyHome.Shared/Model/Todos.cs
  - src/FamilyHome.Shared/Model/People.cs
  - src/FamilyHome.Shared/Security/PermissionRules.cs
  - tests/FamilyHome.Shared.Tests/PermissionRulesTests.cs
base: c4aac23
size: M
security_relevant: true  # permissions on private and parents-only content
---

# Visibility `Family | ParentsOnly | Private` for events and lists

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Events and to-do lists get one shared `Visibility` enum instead of `CalendarEvent.IsPrivate` and `TodoList.ParentsOnly`.
`Private` takes precedence over the role, also for parents and admins. This fixes a bug: today `PermissionRules.CanSeeEvent`
lets parents see other people's private events, which contradicts `docs/SPEZIFIKATION.md` Kap. 2.1, 2.2 and 5.2.

## Read first
- `docs/SPEZIFIKATION.md` Kap. 2.1 (calendar), 2.2 (lists), 4.2 (changes checked on old and new state), 5.2, 5.5
  (external DAV floor).
- `src/FamilyHome.Shared/Security/PermissionRules.cs` as left by work package 20729c23 (`Actor`, `HasFamilyRole`,
  administration rules, `LeavesAtLeastOneAdmin`, the private helper `IsAttendee`).
- `tests/FamilyHome.Shared.Tests/PermissionRulesTests.cs` (from 20729c23): test style.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Model:** `enum Visibility { Family = 0, ParentsOnly = 1, Private = 2 }` in `Enums.cs` with a summary (who may see an
  event or a list; Private takes precedence over the role). `CalendarEvent.IsPrivate` and `TodoList.ParentsOnly` are
  replaced by `Visibility Visibility` (default `Family`). `FamilySettings` gets two separate settings, both default
  `false`: `ChildrenMayCreatePrivateLists` and `ChildrenMayCreatePrivateEvents`, each with a summary saying that
  existing private objects stay private when it is turned off.
- **"Creator"** means `entity.CreatedBy == actor.AccountId` (`EntityBase.CreatedBy` is `Guid?`).
- **Who sees what** (everyone needs a family role; admin-only accounts see nothing):

  | Visibility | Event | List |
  |---|---|---|
  | `Family` | everyone | everyone |
  | `ParentsOnly` | parents only (children never, not even as attendees) | parents only |
  | `Private` | creator and attending persons | creator only |

- **Private objects are changed only by their creator:** editing, deleting, managing and changing the visibility.
  Attendees of a private event only read it. No exception for parents or admins.
- **Non-private objects** keep today's edit rules, but only if the actor can see the object:
  - events: edit = parent, creator or attendee; delete = parent or creator;
  - lists: add item = parent, any shopping list, or creator; check item = whoever sees the list;
    manage (rename, delete, cleanup period) = parent or creator.
- **Creating:** parents may create every visibility. Children create `Family`; `Private` lists only with
  `ChildrenMayCreatePrivateLists`, `Private` events only with `ChildrenMayCreatePrivateEvents`; `ParentsOnly` never.
- **Changing visibility** (checked on old and new state): no change is always allowed (for someone who may edit or
  manage); a change to or from `Private` only by the creator, and only if the creator may create the new visibility;
  a change between `Family` and `ParentsOnly` only by parents.
- **External DAV:** only `Family` objects may ever be written to an external CalDAV collection. The rule is added now;
  the CalDAV sync that uses it comes later.
- **Signatures** (new or changed; keep all other rules from 20729c23 unchanged):
  - `CanSeeEvent(Actor, CalendarEvent, IReadOnlyCollection<Guid> attendeePersonIds)`
  - `CanEditEvent(Actor, CalendarEvent, IReadOnlyCollection<Guid> attendeePersonIds)`
  - `CanDeleteEvent(Actor, CalendarEvent, IReadOnlyCollection<Guid> attendeePersonIds)` (now takes the attendees)
  - `CanCreateEvent(Actor, Visibility, FamilySettings)`
  - `CanChangeEventVisibility(Actor, CalendarEvent, IReadOnlyCollection<Guid> attendeePersonIds, Visibility newVisibility, FamilySettings)`
  - `CanSeeList(Actor, TodoList)`, `CanAddItem(Actor, TodoList)`, `CanCheckItem(Actor, TodoList)`
  - `CanManageList(Actor, TodoList)` (new)
  - `CanCreateList(Actor, Visibility, FamilySettings)`
  - `CanChangeListVisibility(Actor, TodoList, Visibility newVisibility, FamilySettings)`
  - `CanSendToExternalDav(Visibility)`
  - `CanChangeChildPrivacySettings(Actor)` replaces `CanChangeChildrenMayCreatePrivateLists` (parents; it covers both settings)
  Shared logic (creator check, create-with-visibility, visibility change) goes into private helpers, not copied per rule.
- **Not here:** filtering in pull and push (`SyncService`) belongs to the sync package; pull/push are still stubs.
- **Database:** `EnsureCreated`, no migrations, no production data. Enums are stored as integers.

## Out of scope
- Filtering in `SyncService`, CalDAV sync, search, purchase history by scope, notifications, shared devices, UI and client code.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches`
- `tests/FamilyHome.Shared.Tests/VisibilityRulesTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (20729c23 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh --quick` is green on `main`.
- [ ] Anchor checks: `grep -c 'public bool HasFamilyRole' src/FamilyHome.Shared/Security/PermissionRules.cs` → `1`;
      `grep -c 'public bool IsPrivate' src/FamilyHome.Shared/Model/Calendar.cs` → `1`;
      `grep -c 'public bool ParentsOnly' src/FamilyHome.Shared/Model/Todos.cs` → `1`.
- [ ] Nothing outside the allowed files uses the old properties or rules:
      `grep -rnE 'IsPrivate|\.ParentsOnly|CanDeleteEvent\(|CanChangeChildrenMayCreatePrivateLists' src tests --include=*.cs | grep -vE 'Shared/Model/(Calendar|Todos)\.cs|PermissionRules(Tests)?\.cs'` → no output.

## Steps

### Step 1: Model
- Do: the enum, the two properties and the two settings as decided.
- Check: `grep -rn 'IsPrivate' src --include=*.cs` → only `PermissionRules.cs` (fixed in step 2).

### Step 2: PermissionRules
- Do: implement the rules and signatures from "Background and decisions"; adapt the existing tests in
  `PermissionRulesTests.cs` to the renamed and changed rules.
- Check: `dotnet build src/FamilyHome.Shared -warnaserror` succeeds; `grep -rn 'IsPrivate' src --include=*.cs` → no output.

### Step 3: Tests
- Do: `VisibilityRulesTests.cs` as below.
- Check: `dotnet test --project tests/FamilyHome.Shared.Tests` → all green.

## Tests
`tests/FamilyHome.Shared.Tests/VisibilityRulesTests.cs`. Actors: parent, parent with admin, child, other child,
admin-only (`Role.None`). Use theories so that every combination is visible in the test names.
- **Events, see:** negative: a parent does **not** see another person's private event (regression of the old bug); a
  parent with admin neither; a child does not see `ParentsOnly`, also not as an attendee; admin-only sees nothing.
  positive: a parent sees a private event as an attendee; a child sees `Family`, and `Private` as creator or attendee.
- **Events, edit and delete:** private: only the creator; an attending parent can neither edit nor delete (negative).
  `Family`: parents yes; a child only its own event or as an attendee (edit) and only its own (delete).
- **Lists:** see: `Family` all, `ParentsOnly` parents only, `Private` creator only (negative: also not parents or
  admins); `CanAddItem` only on visible lists; `CanManageList`: private lists only by the creator, `Family` lists by
  parents and the creator.
- **Create:** parents every visibility; children `Family` yes, `ParentsOnly` never, `Private` only with the matching
  setting. Each setting separately: the list setting does not allow private events, and the event setting does not allow
  private lists.
- **Change visibility:** parent changes another person's `Family` list to `ParentsOnly` and back → allowed; parent
  changes another person's `Family` list to `Private` → denied; creator changes own `Private` list to `Family` →
  allowed; child changes own `Family` list to `Private` → only with the setting, to `ParentsOnly` → denied. The same for
  events with the event setting.
- **External DAV:** `Family` → true; `ParentsOnly` and `Private` → false.

## Documentation to update
- none: the specification already describes these rules; the package aligns the code with it.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `git diff origin/main...HEAD -- src | grep -n "Migrations"` → no output.
- [ ] `grep -rn 'IsPrivate' src --include=*.cs` → no output.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant, names the fixed bug (parents saw private events) and states that development
      databases must be recreated.

### Owner verification
None.

## Stop conditions (in addition to `work/README.md`)
- Server or client code outside the allowed files uses `IsPrivate`, `ParentsOnly`, `CanDeleteEvent` or
  `CanChangeChildrenMayCreatePrivateLists`.
- `PermissionRules.cs` on `main` does not match the end state of 20729c23.

## Log (filled in by the worker)
- Status history:
- Assignee and model:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
