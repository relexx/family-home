---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/61bacd9b-local-search, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [32f39afd, f68270c8]
requires: []
touches:
  - src/FamilyHome.Client/Data/LocalDatabase.cs
  - src/FamilyHome.Client/Data/LocalStore.cs
  - src/FamilyHome.Client/Views/MainView.axaml
  - src/FamilyHome.Client/ViewModels/MainViewModel.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: M
security_relevant: false
---

# Local full-text search (FTS5) over lists, items and events

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
A search field (magnifier in the top bar) finds lists and items (title, note) and events (title, description, location)
on the device, globally or inside one list; from 2 characters, 300 ms debounce, results grouped by kind
(`docs/SPEZIFIKATION.md` Kap. 2.2 "Suche", Kap. 7 "Überall").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 2.2, 7.
- `src/FamilyHome.Client/Data/LocalDatabase.cs` (8b943d5b: SQLite3 Multiple Ciphers), `LocalStore.cs` (32f39afd:
  `Rebuild`, `ApplyServerChangesAsync`, `ResetForResyncAsync`).

## Background and decisions
- **Verified by the author:** SQLite3 Multiple Ciphers 2.7.1 (SQLite 3.54.1, the bundle used by 8b943d5b) has FTS5 on an
  encrypted database; `tokenize='unicode61 remove_diacritics 2'` makes `musl*` find "Müsli".
- **Index:** one FTS5 table `SearchIndex(kind UNINDEXED, entityId UNINDEXED, listId UNINDEXED, title, body)` with the
  tokenizer above, created by `LocalDatabase` (bump `LocalSchemaVersion`). Not an external-content table: the store
  writes it explicitly. `kind` ∈ `list`, `item`, `event`; `body` = note / description + location.
- **Maintenance inside `LocalStore`:** every place that writes or removes a list, item or event updates its index row in
  the same transaction (local writes, `Rebuild`, server changes, revocations, resync). Trashed lists and their items are
  removed from the index while trashed (9ba2be17, if merged; otherwise when it lands — note in the PR).
- **Query** (`SearchService.SearchAsync(string text, Guid? listId, CancellationToken)`): trim; < 2 characters → empty;
  each word becomes a prefix term in double quotes (`"word"*`), so user input cannot inject FTS syntax; at most 50 hits,
  `ORDER BY rank`; grouped into lists, items, events. Events show their next occurrence (expanded with
  `RecurrenceExpander` from today, or the last one if all lie in the past).
- **UI:** magnifier in the top bar opens `SearchView` (raw) with a field, debounce 300 ms, grouped results; tapping
  opens the list, item detail or event. Inside a list, the list's own search uses `listId`.
- The index contains only what the device may see (Kap. 2.2); nothing else is needed for privacy.

## Out of scope
- Search in "Wo ist was?" (Phase 3); highlighting.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`MainView.axaml`/`MainViewModel.cs`: only the magnifier and navigation; docs: only
  Kap. 2.2 "Suche")
- `src/FamilyHome.Client/Search/*.cs`, `src/FamilyHome.Client/Views/SearchView.axaml(.cs)` (new); the list view model
  (only the in-list search field)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Search…`)
- `tests/FamilyHome.Client.Tests/SearchServiceTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (32f39afd, f68270c8 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'LocalSchemaVersion' src/FamilyHome.Client/Data/LocalDatabase.cs` → at least `1`.

## Steps

### Step 1: Index and maintenance
- Do: table, store hooks.
- Check: tests for maintenance pass.

### Step 2: Query and UI
- Do: `SearchService`, views.
- Check: `SearchServiceTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Specification
- Do: Kap. 2.2 "Suche": prefix terms, diacritics folded, 50 hits. English text.
- Check: `grep -c 'remove_diacritics' docs/SPEZIFIKATION.md` → `1`.

## Tests
`SearchServiceTests` (temporary encrypted database): `müs` and `mus` find "Müsli"; `zahn` finds "Zahnarzt"; `zahn xyz`
finds nothing (all terms must match); input `"*) OR (` does not throw
and returns nothing; one-character input → empty; in-list search returns only that list; after a revocation of a list
its items are not found; after resync the index is rebuilt from pulled data.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 2.2: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.

### Owner verification
Phone: magnifier → type "mil" → the milk item appears under "Items". **UI design needed** for the search screen.

## Stop conditions (in addition to `work/README.md`)
- FTS5 is missing in the Android build of the bundle (check `PRAGMA compile_options` on a device; ask).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
