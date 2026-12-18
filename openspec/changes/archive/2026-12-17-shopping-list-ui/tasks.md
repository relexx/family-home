# Tasks

## 1. Local store reads and the sync trigger

- [x] 1.1 `LocalStore`: add `GetShoppingListsAsync()` (kind `Shopping`, not archived, not a template, ordered by id)
  and `GetItemsAsync(Guid listId)` (open before done, then by id), both under the gate (design.md, decision 3). Add the
  event `LocalChangeWritten`, raised after `Changed` by the five local write methods only. Tests in
  `LocalStoreTests.cs`: the read filter and order; `LocalChangeWritten` fires exactly once for each of the five local
  write methods (`AddListAsync`, `AddItemAsync`, `SetItemDoneAsync`, `DeleteItemAsync`, `DeleteListAsync`), not for a
  write that fails validation, and not for `ApplyPullAsync` or `ApplyPushResultsAsync`.
- [x] 1.2 `SyncEngine`: with a usable connection, subscribe to `LocalChangeWritten` and request a sync without awaiting
  it (decision 4); unsubscribe on dispose. Tests in `SyncEngineTests.cs`, one per scenario of the `client-sync` delta:
  a local `AddItemAsync` → one push with the item; a pulled page → no extra request; no connection → no request,
  outbox keeps the entry. Check: `dotnet test --project tests/FamilyHome.Client.Tests` passes.

## 2. View model

- [x] 2.1 `ShoppingItemViewModel` (decision 7) and `ListsViewModel` with `LocalStore` injected (no `SyncEngine`: it
  reacts to local changes itself, decision 4): properties `ListName`, `HasList`, `Items`, `NewItemTitle`, static
  `MaxTitleLength`; commands `CreateList`, `AddItem`, `ToggleItem`, `DeleteItem` (decision 6); reload on `Changed`
  through the captured `SynchronizationContext` with the "latest wins" number taken with `Interlocked.Increment` and
  compared on the UI thread (decision 5); initial load when created. `KeyNotFoundException` from a write is ignored.
- [x] 2.2 `ListsViewModelTests.cs` with a real `LocalStore` on in-memory SQLite, one test per scenario of the
  `shopping-list` spec: oldest of two lists shown; only a general, an archived and a template list (pulled from the
  server) → empty state; create from the empty state; no list after load without a command; "  Milk " → "Milk", input
  cleared; "Bread" typed while "Milk" is written stays in the input; empty and whitespace input → outbox empty, `AddItem` cannot execute; a title of `MaxTitleLength` characters
  is added unchanged, one of `MaxTitleLength + 1` (set on the property, past the view's limit) is added cut to
  `MaxTitleLength`, and `MaxTitleLength` equals `TodoItemPatch.MaxTitleLength`; tick off and back; delete; order after
  ticking off "Milk"; same order on every device: two stores receive the same pulled items in opposite page order,
  including two ids with the same millisecond, and two view models show identical id sequences; a pulled item appears
  after `Changed`; with a test `SynchronizationContext` that queues posts, two reload results applied in reverse order
  → the view shows the newer state; a rejected creation → empty state; toggling an item removed by a pulled tombstone
  → no exception, no outbox entry. Check: client tests pass.

## 3. View and texts

- [x] 3.1 `ListsView.axaml` per decision 8 with compiled bindings: name, input row (`MaxLength` bound to
  `MaxTitleLength`, Enter `KeyBinding`, `TextInputOptions.ReturnKeyType="Done"`), item rows with checkbox and delete
  button, empty-list text, empty state with create button; accessible names for the input and the delete buttons.
  Remove the `TODO(backlog)` comment and the placeholder.
- [x] 3.2 New keys in `Strings.resx` (German) and `Strings.en.resx`: `ShoppingListDefaultName`, `ShoppingListCreate`,
  `ShoppingListNone`, `ShoppingListEmpty`, `ShoppingItemPlaceholder`, `ShoppingItemAdd`, `ShoppingItemDelete`.
  Check: `dotnet build FamilyHome.slnx` has 0 warnings (includes the Android head); the Desktop app in the noVNC
  desktop shows the empty state, creates the list, adds, ticks off and deletes an item, and pasting a text longer than
  `MaxTitleLength` into the input keeps only the maximum (screenshot in the PR).

## 4. End-to-end in the DevContainer

- [x] 4.1 With the dev server, the dev Caddy and two dev devices, each with its own local database: the Desktop app as
  device A, and as device B a second Desktop instance started with its own `HOME` (so that `LocalApplicationData` and
  the dev certificate directory differ; copy B's `desktop.p12` and `caddy-root.crt` into
  `$HOME/.familyhome/dev-devices/`). Before testing, check that the two database files are different paths. Fallback
  if a second instance cannot start: a test client as in client-dev-connection with its own database file. Check: an
  item added on one device appears on the other without pressing anything; ticking off and deleting follow as well.
  Record what ran and what did not in the PR; the phone test stays with the owner.
  Result (2026-12-17): the dev Caddy was not running and cannot be started from the container, so the fallback ran: two
  test clients, each with `ListsViewModel`, `LocalStore` on its own database file and `SyncEngine`, against the dev
  server and its hub, with a test handler that forwards like Caddy (`X-Client-Cert`, `X-Forwarded-Proto`). Add, tick
  off and delete reached the other device by the live signal alone. Not run: the mTLS handshake through Caddy and the
  Desktop app against the server; the Desktop app itself was tested without a connection (task 3.2).

## 5. Documentation

- [x] 5.1 `docs/SPEZIFIKATION.md`: translate the whole 2.2 "Einkaufsliste" bullet with its three sub-bullets to
  English (AGENTS.md: German text is translated when touched); in the first sub-bullet keep "grouped by category in
  store order" as planned and link `openspec/specs/shopping-list/spec.md` for what the app does today; 4.4, first bullet
  (already English): drop "an immediate push after each local change" from "Still to come". `README.md` "Testing on the
  phone" (already English): add the S7 check (add an item on the phone, see it on the Desktop, and back). Check:
  `grep -n "shopping-list/spec.md" docs/SPEZIFIKATION.md` finds the link, and
  `grep -n -A3 '^- \*\*Shopping list:\*\*' docs/SPEZIFIKATION.md` shows the bullet and its sub-bullets in English.

## 6. Finish

- [x] 6.1 Documentation per docs/GUIDELINES.md section 5: group 5; no ADR (design.md, "No ADR"); threat model
  unchanged (design.md). Mark S7 done in `docs/BACKLOG.md` ("– done (shopping-list-ui)").
- [x] 6.2 PR description per `.github/pull_request_template.md` (contribution-workflow, "Pull request description"):
  "Testing by the owner" starts with "Before merging: needed", then Desktop (start server, Caddy and app per README,
  create the list, add, tick off, delete) and phone (same steps, then the cross-device check from README) with the
  expected result per step, and what is due after merging; checks that could not run are listed as "not run" with the
  reason.
- [x] 6.3 Closing check after every other task: `scripts/security-gate.sh` is green (full run) and
  `openspec validate --all --strict` passes.

## Workflow follow-up

- Branch `feat/shopping-list-ui`; PR title e.g. `feat(client): shopping list in the app`.
- Archive as the last commit: `docs(openspec): archive shopping-list-ui`, which creates
  `openspec/specs/shopping-list/spec.md` and adds the requirement to `openspec/specs/client-sync/spec.md`. Then run
  `openspec validate --all --strict` once more before pushing.
