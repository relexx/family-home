---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/89f4d69d-permission-rules-all-entities, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [0267980f]
requires: []
touches:
  - src/FamilyHome.Shared/Security/PermissionRules.cs
  - tests/FamilyHome.Shared.Tests/PermissionRulesTests.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: M
security_relevant: true  # authorization rules
---

# Permission rules for every synchronized entity type

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
`PermissionRules` answers "may this actor see / create / change / delete this object?" for **every** entity type that
is synchronized, not only events and lists. Push and pull (04c66a07, 24cda07e) call these rules and nothing else; the
client uses the same rules to hide what it may not do (`docs/SPEZIFIKATION.md` Kap. 5.2, `docs/SICHERHEIT.md` Kap. 2.3).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 2.1, 2.2, 4.5 (external calendars), 5.2 (table), 6 (model).
- `src/FamilyHome.Shared/Security/PermissionRules.cs` and `tests/FamilyHome.Shared.Tests/PermissionRulesTests.cs` and
  `VisibilityRulesTests.cs` as left by 0267980f: existing rules, private helpers, test style.
- `src/FamilyHome.Shared/Model/*.cs` (types, `CalendarInfo.SourceId`, `Direction`, `Reminder.AccountId`).

## Background and decisions
All rules require `actor.HasFamilyRole` (admin-only accounts see and change no content), and every rule that changes an
object also requires that the actor can see it. Rules about events and lists from 0267980f stay unchanged and are
reused, not copied.

- **People** (Phase 0/1: family members; the graph comes in Phase 2):
  `CanSeePerson(Actor, Person)` → everyone with a family role; `CanManagePeople(Actor)` → parents.
- **Calendars:** `CanSeeCalendar(Actor, CalendarInfo)` → everyone with a family role; `CanManageCalendars(Actor)` →
  parents. `CanWriteToCalendar(Actor, CalendarInfo)` → visible and `Direction != ReadOnly` (read-only calendars such
  as ICS subscriptions accept no client change at all, not even from parents).
  `CanPlaceEventInCalendar(Visibility, CalendarInfo)` → `Family` anywhere writable; `ParentsOnly` and `Private` only in
  a server calendar (`SourceId == null`), Kap. 2.1 and 4.5.
- **Event categories:** see → family role; manage (create, change, delete) → parents (`CanManageEventCategories`).
- **To-do categories:** see → family role; manage → the existing `CanManageListsAndCategories` (parents).
- **Children of an event** (`EventOverride`, `EventAttendee`): see = `CanSeeEvent` of the event; create, change and
  delete = `CanEditEvent` of the event. Signatures take the event and its attendee person ids.
- **Reminders:**
  - shared (`AccountId == null`): see = see its owner (event or item); create/change/delete = `CanEditEvent` (event
    owner) or `CanEditItem` (item owner, below).
  - personal (`AccountId != null`): see, change and delete **only** by that account, and only while it can see the
    owner; on create `AccountId` must equal `actor.AccountId` (no reminders for other people).
- **To-do items** (the list is the context):
  - see = `CanSeeList`; create = `CanAddItem`;
  - `CanCheckItem` (only `isDone` changes) = `CanSeeList` (existing);
  - `CanEditItem(Actor, TodoList, TodoItem)` (any other field) = `CanAddItem` of the list, or the actor created the
    item and sees the list;
  - `CanDeleteItem(Actor, TodoList, TodoItem)` = parents in any list they see; children only items they created, or
    any item in a list they created;
  - `CanAssignItem(Actor, TodoList, Guid? assigneePersonId, Guid? listOwnerPersonId)`: in a `Private` list only `null`
    or the owner's person (Kap. 2.2 "In privaten Listen kann nur der Besitzer zugewiesen werden"); elsewhere any person.
- **Purchase history:** no rule in this package; it is server-derived and its visibility scope arrives with the shopping
  package. Until then pull and push treat it as **not visible, not writable** (deny by default).
- **Deny by default:** a new public helper `PermissionRules.IsKnownSyncType(string entityType)` lists exactly the types
  that have rules here; push and pull reject or hide every other type.
- **Signatures** (new; parameters as needed, names binding):
  `CanSeePerson`, `CanManagePeople`, `CanSeeCalendar`, `CanManageCalendars`, `CanWriteToCalendar`,
  `CanPlaceEventInCalendar`, `CanSeeEventCategory`, `CanManageEventCategories`, `CanSeeTodoCategory`,
  `CanSeeEventChild`, `CanEditEventChild`, `CanSeeReminder`, `CanCreateReminder`, `CanEditReminder`,
  `CanSeeItem`, `CanEditItem`, `CanDeleteItem`, `CanAssignItem`, `IsKnownSyncType`.

## Out of scope
- Using the rules in push/pull; membership checks across old and new state (push uses `CanChange…Visibility` from
  0267980f and the rules here on both states).
- Purchase history scope; shared devices (Phase 2); guests (later).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`docs/SPEZIFIKATION.md`: only Kap. 5.2)
- `tests/FamilyHome.Shared.Tests/EntityPermissionRulesTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (0267980f archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'public static bool CanManageList' src/FamilyHome.Shared/Security/PermissionRules.cs` → `1`;
      `grep -c 'public static bool CanCheckItem' src/FamilyHome.Shared/Security/PermissionRules.cs` → `1`;
      `grep -c '^| Termin-Kategorien verwalten | ja | nein |$' docs/SPEZIFIKATION.md` → `1`.

## Steps

### Step 1: Calendars, categories, people
- Do: the rules for people, calendars, event placement, categories, with tests.
- Check: `dotnet test --project tests/FamilyHome.Shared.Tests` → all pass.

### Step 2: Event children, reminders, items
- Do: the rules for overrides, attendees, reminders, items, `IsKnownSyncType`, with tests.
- Check: tests pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Specification
- Do: `docs/SPEZIFIKATION.md` Kap. 5.2: add rows (English) for: read-only calendars accept no client change;
  `ParentsOnly`/`Private` events only in server calendars; personal reminders only for oneself; to-do items edit/delete
  (parents: all in visible lists; children: own items or items in own lists); assigning in private lists only the owner.
  Mark rows that already exist instead of duplicating them.
- Check: `grep -c 'read-only' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`EntityPermissionRulesTests`: for each rule at least one positive and one negative case, and in particular:
- admin-only account (role `None`) → false for every see and change rule.
- child: cannot manage calendars or categories; can see persons; cannot change a person.
- parent: cannot write to a `ReadOnly` calendar; `Private` event in a calendar with `SourceId` → not allowed.
- personal reminder of account A: invisible to account B (also a parent), B cannot create one with `AccountId = A`.
- shared reminder on a `Private` event of A: invisible to a parent who is not an attendee.
- child edits an item they created in a family list → yes; another child's item in a family non-shopping list → no;
  child deletes in a list they created → yes.
- assigning another person in a `Private` list → no; `null` → yes.
- `IsKnownSyncType("purchaseHistory")` → false; `"todoItem"` → true; `"account"` → false.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 5.2: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant (authorization).

### Owner verification
None.

## Stop conditions (in addition to `work/README.md`)
- A rule here would contradict a row of `docs/SPEZIFIKATION.md` Kap. 5.2 or a rule of 0267980f.

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
