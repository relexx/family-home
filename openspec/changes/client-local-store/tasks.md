# Tasks

## 1. Schema and client test project

- [x] 1.1 `LocalDbContext.cs`: add a constructor with `DbContextOptions<LocalDbContext>` and configure the file path in
  `OnConfiguring` only when no options are set. `PendingChange` gets `long Position` as auto-increment primary key;
  `ChangeId` gets a unique index (design.md, decision 4). Add `ServerCopy` in `Data/ServerCopy.cs` (`EntityType`,
  `EntityId` as composite key, `Seq`, `Json`) and its `DbSet`. Translate the German comments in the file.
- [x] 1.2 Create `tests/FamilyHome.Client.Tests` like `tests/FamilyHome.Server.Tests` (xUnit v3, Microsoft.Testing.Platform,
  no new packages), referencing the client project; run `dotnet restore` so that its `packages.lock.json` exists. Add
  it to `FamilyHome.slnx`, to `PROJECTS` and `TESTS` in `scripts/security-gate.sh`, and to the `PROJECTS` list and
  the test step in `.github/workflows/ci.yml` (translate the German step name and comment you touch). First test:
  `EnsureCreated` on an in-memory SQLite connection creates the outbox and server copy tables. Check:
  `dotnet test --project tests/FamilyHome.Client.Tests` passes; `grep -c FamilyHome.Client.Tests
  scripts/security-gate.sh .github/workflows/ci.yml FamilyHome.slnx` reports at least 1 per file.

## 2. Local writes and rebuild

- [x] 2.1 `src/FamilyHome.Client/Data/LocalStore.cs`: singleton with its own gate, a `Func<LocalDbContext>` and
  `EnsureCreatedAsync` on first use (decision 8); `Rebuild(type, id)` from server copy plus outbox entries (decision 1),
  using web JSON defaults to read the copy. Register it in `App.axaml.cs`.
- [x] 2.2 `AddListAsync`, `AddItemAsync`, `SetItemDoneAsync`, `DeleteItemAsync`, `DeleteListAsync` and `Changed`
  (decisions 2, 3, 6): build the patch with the field constants of `TodoListPatch`/`TodoItemPatch`, `TryParse`, write
  the outbox entry with `BaseSeq` from the server copy, rebuild, commit, raise `Changed`.
- [x] 2.3 Tests in `LocalStoreTests.cs`, one per scenario of the requirements "Local changes go through the outbox",
  "Local input is validated …" and "The visible row is …": add an item; tick off an item with copy `Seq` 7; title of
  201 characters → `invalid-field:title`, nothing written; item for an unknown list → nothing written; text is trimmed
  in the row; local list delete removes the list row and writes one entry. Check:
  `dotnet test --project tests/FamilyHome.Client.Tests` passes.

## 3. Outbox and push results

- [ ] 3.1 `GetPendingAsync(max)`: outbox entries as `ClientChange`, ordered by `Position`. `ApplyPushResultsAsync`:
  `Accepted`/`Merged` with `Seq` → into the server copy, entry removed; accepted delete → copy removed; without `Seq` →
  entry removed; `Rejected` → entry removed, row rebuilt; unknown `ChangeId` ignored (decision 5).
- [ ] 3.2 Tests: creation and tick in the same millisecond come out in order; creation accepted with `Seq` 5 → outbox
  empty, copy `Seq` 5, row unchanged; tick rejected → row as in the copy; creation without copy rejected → row
  removed; result for an unknown `ChangeId` changes nothing. Check: client tests pass.

## 4. Pulled pages

- [ ] 4.1 `ApplyPullAsync(page)` and `GetCursorAsync()`: per change replace the copy when its `Seq` is equal or higher,
  tombstone removes copy, row and outbox entries, malformed changes are skipped (decisions 6, 7); store
  `max(cursor, page.Cursor)`; one transaction for the page.
- [ ] 4.2 Tests: page with a list and two items into an empty store (server fields such as `doneAt` present, cursor
  12); pulled rename while a tick is unsent → both visible, entry kept; `Seq` 4 against copy `Seq` 6 → unchanged;
  tombstone while a tick is unsent → row, copy and entry gone; negative: unsupported type, missing state, unreadable
  state and state with another id are skipped while the cursor advances; a page with a lower `Cursor` does not move
  the cursor back. Check: client tests pass.

## 5. Documentation

- [ ] 5.1 Replace `docs/SPEZIFIKATION.md` 4.2 step 1 with one English sentence linking
  `openspec/specs/client-store/spec.md`. Add the skeleton note to `docs/THREAT-MODEL.md` row 8 (design.md, "Threat
  model"). Check: `grep -n "client-store/spec.md" docs/SPEZIFIKATION.md` finds the link.

## 6. Finish

- [ ] 6.1 `scripts/security-gate.sh` is green (full run in the DevContainer) and runs the client tests;
  `openspec validate --all --strict` passes.
- [ ] 6.2 Documentation per docs/GUIDELINES.md section 5: group 5; no ADR (the model is recorded in the spec and was
  already decided in 32f39afd). Mark S5 as done in `docs/BACKLOG.md` when archiving.
- [ ] 6.3 Write the PR section "Testing by the owner": before merging optional (read the store tests); after merging
  nothing (no device has a local database yet). Mark the PR as security-relevant (`[security]` in the title, CI and
  gate changed).

## Workflow follow-up

- Apply only after `sync-pull-lists` (#121) is merged: the store reads `PullResponse.Cursor`.
- Archive as the last commit of the implementation PR: `docs(openspec): archive client-local-store`, which creates
  `openspec/specs/client-store/spec.md`.
- Implementation branch: `feat/client-local-store`; PR title e.g. `feat(client): local store with outbox and server copy [security]`.
