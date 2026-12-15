# Tasks

## 1. Contract and page

- [x] 1.1 `SyncContracts.cs`: add `long Cursor` to `PullResponse` (after `LatestSeq`). Translate the German comments
  of `PullResponse` and `ServerChange` you touch. Check: `dotnet build FamilyHome.slnx` has 0 warnings.
  → done, build 0 warnings; `SyncService.PullAsync` passes the cursor (highest examined `Seq`) to keep the commit building.
- [x] 1.2 `SyncEndpoints.cs`: `since < 0` → 400 before anything is read; the 403 for accounts without a family role
  stays first. Check: test "negative since → 400" in 2.4.
  → done: 400 after the 403, before `PullAsync`; test `NegativeSince_Is400` passes.

## 2. Filtered pull for lists and items

- [x] 2.1 Add the pull reader interface in `src/FamilyHome.Server/Sync/` (design.md, decision 3) and implement it for
  `todoList` and `todoItem` in `src/FamilyHome.Server/Features/Lists/`: batch-load the entities of the page (items
  also their lists), decide visibility with `PermissionRules.CanSeeList` on the current state (for a tombstone: on the
  last state, ignoring the deletion), and serialise the state with the API's JSON settings.
  → done: `IEntityPullReader` + `PullContext` in `Sync/`, `TodoListPullReader` and `TodoItemPullReader` in
  `Features/Lists/`; visibility on the current state via `CanSeeList` (a deleted list still decides its items'
  tombstones); state serialised with `IOptions<JsonOptions>.Value.SerializerOptions`.
- [x] 2.2 `SyncService.PullAsync`: read at most `limit` entries after `since`, group them by type, skip types without
  a reader, ask the readers, merge several entries of one entity into one change with the highest `Seq`, keep the order
  by `Seq`, set `Cursor` (highest examined `Seq`, or `since` when none), `HasMore` and `LatestSeq`. Remove the TODO
  S4 comment. Check: `grep -c "TODO(backlog): S4" src/FamilyHome.Server/Sync/SyncService.cs` → `0`.
  → done; grep returns 0.
- [x] 2.3 The number of database queries per page does not depend on the number of entries: one for the page, one per
  type, one for the lists of the items, one for `LatestSeq`. Check: read the code; no query inside a loop over entries.
  → done: page (1) + lists reader (1) + items reader (items and their lists, 2) + `LatestSeq` (1); readers batch-load,
  no query in any loop.
- [x] 2.4 `tests/FamilyHome.Server.Tests/SyncPullTests.cs`, through the HTTP endpoint with registered devices (as
  `SyncPushTests` does), one test per spec scenario:
  - positive: child pulls a family list with two items from 0 (three changes, full state with server fields,
    `Cursor` = last `Seq`); same item created, renamed, ticked → one change with the last state and `Seq`; nothing new →
    empty, `Cursor = since`, `HasMore` false; family list deleted → child gets tombstones for list and item;
  - negative: parents-only list (set in the database) with an item added by a parent → parent sees both, child sees
    neither and its `Cursor` advances; page `limit=2` of two invisible entries → empty, `Cursor` advanced, `HasMore`
    true; parents-only list deleted → child gets nothing; admin-only account → 403; `since=-1` → 400; a change-log
    entry of type `event` (inserted in the database) → no change, `Cursor` past it; `limit=10000` with 501 entries
    (six pushes) → 500 examined, `HasMore` true.
  Check: `dotnet test --project tests/FamilyHome.Server.Tests` passes, including the existing push and role tests.
  → done: 11 tests, one per spec scenario, all through the endpoint; the project passes (56 passed, 7 skipped:
  DatabaseRoleTests without `FAMILYHOME_TEST_POSTGRES`, as before).

## 3. Documentation

- [x] 3.1 Move `docs/SPEZIFIKATION.md` 4.2 step 4 into the spec (done by this change's delta) and replace the step with
  one English sentence linking `openspec/specs/sync/spec.md`. Replace the first sentence of the "Sync" bullet in
  `docs/SICHERHEIT.md` 2.3 the same way; the sentence about the device id stays (translated). Check:
  `grep -n "sync/spec.md" docs/SPEZIFIKATION.md docs/SICHERHEIT.md` finds both.
  → done: both lines found by the grep, in English, linking the spec.
- [x] 3.2 `docs/THREAT-MODEL.md` row 12: mark the pull filter as implemented for lists and items (link the spec);
  revocation on visibility change stays open. `docs/BACKLOG.md`: append "needs revocations in pull first
  (sync-pull-lists, design decision 5)" to the line of 0267980f, and mark S4 as done when archiving. Check: both lines
  read as described.
  → done: row 12 status is "partially (pull filter implemented for lists and items …; revocation on visibility change
  open)"; the 0267980f line carries the note. The S4 marker comes with the archive commit, as the task says.

## 4. Finish

- [x] 4.1 `scripts/security-gate.sh` is green (full run in the DevContainer); `openspec validate --all --strict`
  passes.
  → done: full gate green (all 11 steps, Release build with analyzers, tests, scanners); `openspec validate --all
  --strict`: 5 passed, 0 failed (re-checked after the archive).
- [x] 4.2 Documentation per docs/GUIDELINES.md section 5: groups 3; no ADR (no lasting architectural decision beyond
  the spec).
  → done: group 3 updated SPEZIFIKATION, SICHERHEIT, THREAT-MODEL and BACKLOG, translated the touched German text;
  no ADR needed.
- [x] 4.3 Write the PR section "Testing by the owner": before merging optional (read the pull tests); after merging
  nothing (no schema change). Mark the PR as security-relevant (`[security]` in the title).
  → done: PR title `feat(sync): pull lists and items filtered by permissions [security]`; the description carries the
  section "Testing by the owner" (before merging: optional, read the pull tests; after merging: nothing).

## Workflow follow-up

- Archive as the last commit of the implementation PR: `docs(openspec): archive sync-pull-lists`. The folder is
  `openspec/changes/archive/YYYY-MM-DD-sync-pull-lists/`, and the archive creates `openspec/specs/sync/spec.md`.
- Implementation branch: `feat/sync-pull-lists`; PR title e.g. `feat(sync): pull lists and items filtered by permissions [security]`.
