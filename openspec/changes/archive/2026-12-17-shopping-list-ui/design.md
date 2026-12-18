# Design

## Context

- `ListsViewModel` is empty and `ListsView.axaml` shows `Strings.ComingInPhase1`. `MainViewModel` gets the view model
  by constructor injection; `App.BuildServices` registers it as transient and resolves it on the UI thread.
- `LocalStore` (S5) is the only writer: `AddListAsync(name, kind)`, `AddItemAsync(listId, title)`,
  `SetItemDoneAsync(id, isDone)`, `DeleteItemAsync(id)`, `DeleteListAsync(id)`. Invalid input throws
  `ArgumentException`, a missing entity `KeyNotFoundException`. All writes, push results and pulled pages go through
  `TransactAsync`, which raises `Changed` after the commit, on the caller's thread (often a sync thread). There is no
  read method; the visible rows are the `TodoLists` and `TodoItems` tables of `LocalDbContext`.
- `SyncEngine` (S6) syncs at start, on `ChangesAvailable` above the cursor and on reconnect. `SyncNowAsync` coalesces
  requests (one run at a time, at most one more). Without a connection it sends nothing and returns false.
- New items get `SortOrder` 0 from the store. Ids are UUIDv7 from `Guid.CreateVersion7()`: 48 bits of Unix time in
  milliseconds first, then random bits, so the id order is the creation order by the creating device's clock.
- The device does not know its account or role yet (c8a3d987); `PermissionRules` cannot be evaluated on the client.
- Server rules that matter here: creating a list needs a parent (`CanManageListsAndCategories`); adding, ticking off
  and deleting items in a family shopping list is allowed to every family member.

## Goals / Non-Goals

**Goals:**
- The skeleton's end-to-end path: type an item on one device, see it on the other within a second or two.
- Simple, testable view model with no Avalonia types in its logic.
- Same behaviour on Desktop and Android from one view.

**Non-Goals:** everything listed under "Out of scope" in proposal.md; visual design (raw Fluent controls with the
existing Material tokens; the owner designs later).

## Decisions

### 1. Which list: the lowest id among active shopping lists

`LocalStore.GetShoppingListsAsync()` returns the lists with `Kind == Shopping`, `!IsArchived`, `!IsTemplate`, ordered
by id; the view model takes the first. UUIDv7 ids sort by creation time and are the same on every device, so two
devices that both hold a duplicate show the same list. Rejected: by name (two lists can have the same name), by
`CreatedAt` (set by the client clock, can tie or differ), showing all shopping lists (that is the overview, acbb0333).

### 2. Create on request, never automatically

The empty state has a "Create shopping list" button; the name is `Strings.ShoppingListDefaultName` ("Einkauf" /
"Shopping"), stored as it is. Rejected: creating the list at first start, which would make every new device add its
own list before its first pull, and on a child's device produce a creation the server always rejects.

### 3. Read methods and a local-change event on `LocalStore`

Two read methods, both under the store's gate so they never see a half-applied page: `GetShoppingListsAsync()` and
`GetItemsAsync(Guid listId)` (ordered by `IsDone`, then id). The id order is the canonical big-endian order of the
UUID (its text form), which starts with the timestamp and is the same on every device; within one millisecond the
random bits decide. Rejected: `CreatedAt` (client clock as well, and ties), a counter (`SortOrder` is reserved for
manual ordering in f68270c8). The local write methods raise a new event `LocalChangeWritten` after `Changed`;
`ApplyPushResultsAsync` and `ApplyPullAsync` do not. The store returns the entity objects of a context that is
disposed after the read, so callers get detached snapshots. Rejected: letting the view model query `LocalDbContext`
directly, which would bypass the gate and spread the visible-row rule.

### 4. The sync engine subscribes to local changes

When the engine has a usable connection, its constructor subscribes to `LocalChangeWritten` and calls `SyncNowAsync()`
without awaiting it (failures end up in the status, as for the other triggers). The coalescing rule turns a burst of
changes into at most one extra run. Rejected: the view model calling `SyncNowAsync()` after each write, which every
future feature would have to repeat; subscribing to `Changed`, which also fires after push and pull and would start a
new run after every run.

### 5. Reload on `Changed`, marshalled to the UI thread, latest wins

The view model subscribes to `LocalStore.Changed`. Each event starts a reload (lists, then items of the chosen list) and
applies the result through the `SynchronizationContext` captured when the view model was created (the UI thread in the
app; none in tests, then it applies inline). `Changed` arrives on the sync thread as well as on the UI thread, so the
reload number is taken with `Interlocked.Increment` on a field when the event arrives, before the read starts. The
result is applied on the UI thread only if its number still equals the field (read with `Volatile.Read`) at that
moment; otherwise it is dropped. This is correct because every commit raises `Changed` after it, so the reload with
the highest number reads after the newest commit, and only that one is applied. The item collection is replaced as a
whole. Rejected: an
`IUiThread` abstraction (more code for one consumer), Avalonia's `Dispatcher` in the view model (does not run in plain
unit tests), diffing the collection (not needed for a short list; the owner's design work may add it).

### 6. Commands and input

- `AddItemCommand`: trims `NewItemTitle`; if empty it does nothing; otherwise cuts it to `MaxTitleLength` (the view
  already limits typing and pasting; the cut covers any other way the property is set), calls `AddItemAsync`, then
  clears the input, but only if it still holds the submitted text: text typed while the write ran stays. Its
  `CanExecute` follows whether the trimmed input is non-empty and a list is shown.
- The `TextBox` has `MaxLength = TodoItemPatch.MaxTitleLength` (bound to a static property of the view model, so the
  limit has one source), a `KeyBinding` for Enter on `AddItemCommand`, and `TextInputOptions.ReturnKeyType="Done"` so
  the Android keyboard shows a fitting key. The add button stays as the always-working path.
- `ToggleItemCommand(item)` calls `SetItemDoneAsync(id, !item.IsDone)`; the checkbox binds `IsChecked` one way and
  runs the command, so a reload never writes back. `DeleteItemCommand(item)` calls `DeleteItemAsync(id)`, no
  confirmation (one tap, like ticking off; undo is later work).
- `CreateListCommand` calls `AddListAsync(Strings.ShoppingListDefaultName, TodoListKind.Shopping)`.
- A `KeyNotFoundException` from a write (the entity vanished in a sync just before) is caught and ignored; the next
  reload shows the current state. Other exceptions are not caught.

### 7. Row view model

`ShoppingItemViewModel` is an immutable record-like class (`Id`, `Title`, `IsDone`) built from a `TodoItem` snapshot.
Rejected: binding `TodoItem` directly, which would put a shared model type with setters into the view and invite
two-way bindings around the store.

### 8. View layout

One `Grid`: top row with the list name; input row with `TextBox` and add button; a `ScrollViewer` with an
`ItemsControl` whose rows hold a `CheckBox` (content: title, done items with reduced opacity and strikethrough) and a
delete button with an icon and `AutomationProperties.Name` = `Strings.ShoppingItemDelete`. The input gets
`AutomationProperties.Name` = `Strings.ShoppingItemPlaceholder` (a watermark is no accessible name), the add button
shows the text `Strings.ShoppingItemAdd`, and the checkbox content is the item title, so screen readers name every
control. Empty-list text when the list has no items; the empty state (text plus create button) when there is no list.
Touch targets at least 48 px tall; the checkbox fills its whole row, so the row is the touch target, and a style
centres the box, which the Fluent template puts at the top. Compiled bindings throughout.

## Risks / Trade-offs

- [Two devices create a shopping list offline at the same time] → both lists sync; both devices show the older one;
  items added to the newer one before the sync are hidden until the overview exists (acbb0333). Acceptable for the
  skeleton, named in the proposal.
- [A child presses "Create shopping list"] → the server rejects it and the list disappears again without a message.
  Hiding the button needs the account role (c8a3d987).
- [Reload on every `Changed` during a long pull] → several reloads of a short list; the "latest wins" number keeps
  the result right. The cost is small at family scale; a debounce can come with the design work.
- [Android keyboard Enter behaviour differs between keyboards] → the add button always works; the owner's phone test
  covers Enter.
- [A local change while the device is offline] → the requested sync fails with "offline" and the entry stays in the
  outbox; it is pushed by the next trigger: the hub's reconnect, the next local change or "Sync now". No retry timer is
  added here; foreground and network-change triggers come with the lifecycle work (c8a015c5).

## No ADR

Decisions 3 and 4 add an event and two read methods to `LocalStore` and let `SyncEngine` listen to it. Both are
internal to the client, have one producer and one consumer, and can be changed in a later change without touching the
server, the sync protocol or stored data. The behaviour that has to last, "a local change triggers a sync", is a
requirement in the `client-sync` spec, which is where it stays binding. An ADR records a decision with lasting impact
(docs/GUIDELINES.md section 5), such as the sync protocol or the authentication model; this wiring can be replaced in
any later client change.

## Threat model

No update: no new entry point, data flow or trust boundary. Input goes through the existing `TodoItemPatch` and
`TodoListPatch` validation before it reaches the outbox, and the server validates again.
