---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/8c4ea6e1-shopping, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [f68270c8, 24cda07e]
requires: []
touches:
  - src/FamilyHome.Server/Sync/SyncService.cs
  - src/FamilyHome.Shared/Security/PermissionRules.cs
  - src/FamilyHome.Shared/Model/Todos.cs
  - docs/SPEZIFIKATION.md
  - docs/SICHERHEIT.md
base: e3c69a4
size: L
security_relevant: true  # purchase history must not leak items of private or parents-only lists
---

# Shopping: store order, merged duplicates, "recently bought" suggestions

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Shopping lists are grouped by category in store order with done items at the bottom; typing an item that is already open
increases its quantity instead of adding a duplicate; the quick-add line suggests recently bought items from a history
that the **server** derives and that respects the list's visibility (`docs/SPEZIFIKATION.md` Kap. 2.2 "Einkaufsliste",
"Kategorien"; decision: `PurchaseHistory` is server-derived).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 2.2, 6 (`PurchaseHistory`, `TodoCategory`).
- `src/FamilyHome.Server/Sync/SyncService.cs` (push pipeline 04c66a07, pull visibility 24cda07e, `AppendServerChangeAsync`).
- `src/FamilyHome.Shared/Model/Todos.cs` (`PurchaseHistory`), the registry entry `purchaseHistory` (read-only type).
- `src/FamilyHome.Client/Lists/` (f68270c8).

## Background and decisions
- **Server derivation:** when push accepts a change that sets a `todoItem` in a `Shopping` list to `IsDone = true`, the
  server upserts a `PurchaseHistory` row in the same transaction (via `AppendServerChangeAsync`): key = normalised title
  (trimmed, case-folded with the invariant culture) + scope; fields `Title` (last spelling), `CategoryId`, `Unit`,
  `LastUsedAt`, `UseCount + 1`, and the scope from the list's visibility: `Family` → `Family`; `ParentsOnly` → `Parents`;
  `Private` → `Account` with `OwnerAccountId` = the list's creator. Model fields as in Kap. 6 (add `Scope`,
  `OwnerAccountId`, `LastUsedAt`, `UseCount`, `Unit` if missing; `Scope` enum `PurchaseScope { Family, Parents, Account }`).
- **Visibility:** `PermissionRules.CanSeePurchaseHistory(Actor, PurchaseHistory)`: `Family` → family role; `Parents` →
  role `Parent`; `Account` → `OwnerAccountId == actor`. Pull uses it (`IsKnownSyncType("purchaseHistory")` becomes
  true, still not client-writable). At most 500 rows per scope; the server deletes the least recently used beyond that.
- **Client — grouping:** in a shopping list, open items are grouped by category ordered by `StoreSortOrder` (no category
  last), done items in one section at the bottom. Category management screen (rename, color, icon, reorder by up/down)
  reachable from the shopping list menu; reordering changes `StoreSortOrder` (family-wide, hint shown).
- **Client — duplicates:** quick add in a shopping list: if an **open** item with the same normalised title exists, call
  `LocalStore.IncrementQuantityAsync(id, 1)` (or the typed quantity, see parsing) instead of creating a new item; show a
  short note "Quantity increased".
- **Quick-add parsing** (shopping only, pure function `ShoppingInput.Parse`): leading number and optional unit from a
  small list (`g`, `kg`, `ml`, `l`, `Stk`, `x`, `pck`/`Pck.`) → quantity and unit, e.g. `2 l Milch` → 2, "l", "Milch";
  otherwise title only.
- **Suggestions:** while typing (from 1 character), up to 8 entries from the visible `PurchaseHistory` matching the
  prefix, ranked by `UseCount` and `LastUsedAt`; choosing one fills title, category and unit.

## Out of scope
- Suggestions for other list kinds (Phase 2); automatic list assignment (Phase 2).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`SyncService.cs`: only the derivation hook and the pull rule; docs: only the
  passages in step 4)
- `src/FamilyHome.Server/Sync/PurchaseHistoryDeriver.cs` (new), `src/FamilyHome.Shared/Sync/SyncEntityRegistry.cs`
  (only the `purchaseHistory` entry's server-managed fields)
- `src/FamilyHome.Client/Lists/Shopping*.cs`, `Category*.cs`, `src/FamilyHome.Client/Views/Lists/*` (new or changed)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Shopping…`, `Category…`)
- `tests/FamilyHome.Server.Tests/PurchaseHistoryTests.cs`, `tests/FamilyHome.Client.Tests/ShoppingInputTests.cs`,
  `ShoppingListViewModelTests.cs` (new); `tests/FamilyHome.Shared.Tests/PermissionRulesTests.cs` (new cases)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (f68270c8, 24cda07e archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'class PurchaseHistory' src/FamilyHome.Shared/Model/Todos.cs` → `1`.

## Steps

### Step 1: Server derivation and visibility
- Do: model fields, deriver, rule, pull, cap of 500.
- Check: `PurchaseHistoryTests` pass.

### Step 2: Client grouping, duplicates, parsing, suggestions, categories
- Do: as decided.
- Check: client tests pass; `scripts/security-gate.sh --quick` → green.

### Step 3: End-to-end on the dev stack
- Do: tick "Milch" in a family shopping list on one desktop profile; type "Mi" on another.
- Check: "Milch" is suggested.

### Step 4: Documentation
- Do: `docs/SPEZIFIKATION.md` Kap. 2.2 (derivation on "done", scopes, 500 cap, parsing units) and Kap. 6
  (`PurchaseHistory` fields); `docs/SICHERHEIT.md` Kap. 2.3 one sentence: history entries inherit the visibility of the
  list they came from. English text.
- Check: `grep -c 'PurchaseScope\|Scope(Family|Parents|Account)' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
- `PurchaseHistoryTests`: ticking in a family list → `Family` row visible to a child's pull; in a parents-only list →
  `Parents` row, child never receives it; in A's private list → `Account` row only for A; a client push of
  `purchaseHistory` → rejected; 501st row → the oldest deleted (tombstone only for those who could see it).
- `ShoppingInputTests`: `2 l Milch`, `500g Mehl`, `Milch`, `3x Joghurt`, `0,5 kg Käse` (German culture).
- `ShoppingListViewModelTests`: grouping by store order; duplicate → increment, no new item; suggestion ranking.

## Documentation to update
- `docs/SPEZIFIKATION.md`, `docs/SICHERHEIT.md`: step 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant (read authorization of the history) and says that development databases must
      be recreated.

### Owner verification
Phone: shopping list, add "2 l Milch", tick it, then type "Mi" → "Milch" suggested; add "Milch" while an open "Milch"
exists → quantity increases. **UI design needed** for the grouped shopping list, suggestions and category management.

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
