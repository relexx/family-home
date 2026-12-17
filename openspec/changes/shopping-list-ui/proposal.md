# Proposal

## Why

Lists and items sync between devices (S3–S6), but nobody can see or change them: the "Lists" tab shows the placeholder
"coming in phase 1". This change is S7 in `docs/BACKLOG.md`, the last step of the walking skeleton ("Shopping list in
the app: one list, add, tick off, delete, on Desktop and Android", core of acbb0333 and f68270c8). After it, one
shopping list syncs live between Android and Desktop.

A second gap blocks the goal: a local change only reaches the server with the next sync, and the device starts a sync
only at app start, on the live signal and on reconnect. A new item would wait in the outbox until another device
changes something.

## What Changes

- The "Lists" tab shows one shopping list: the oldest one the device has (lowest id) that is not archived and not a
  template. Without one it shows an empty state with a button that creates a shopping list with a default name.
- One-line input to add an item (Enter or button); the title is trimmed, empty input adds nothing, the input is limited
  to the server's maximum title length.
- Each item has a checkbox to tick it off and back, and a button to delete it. Open items come first, done items below
  them, each group in id order: the creation order by the creating device's clock, the same on every device.
- The view follows the local store: changes from this device and from the server appear without reloading the tab.
- Every local change to a list or an item starts a sync, so that it reaches the server and the other devices at once.
  The sync engine already coalesces requests, so fast typing causes at most one extra run.
- `LocalStore` gets two read methods (shopping lists, items of a list) and an event for local changes only.
- New UI texts in German and English; the placeholder text stays for the other tabs.

## Capabilities

### New Capabilities
- `shopping-list`: what the user sees and can do with the shopping list in the app: which list is shown, creating it,
  adding, ticking off and deleting items, order, live updates.

### Modified Capabilities
- `client-sync`: a local change to a list or an item requests a sync.

## Out of scope

- The lists overview, several lists, list editing, archiving, deleting lists, kinds other than `Shopping` (acbb0333).
- Item details: quantity, unit, category, note, assignee, due date, reorder by drag and drop (f68270c8, 8c4ea6e1).
- Categories in store order, "recently bought" suggestions, merging duplicates, automatic cleanup of done items.
- Hiding actions by role: the device does not know its account yet ("who am I" is c8a3d987). The server enforces
  `PermissionRules`; a rejected change disappears from the list as `client-store` specifies.
- A sync status icon in the top bar and an undo for deletes; the "More" tab keeps its sync button.
- Merging two shopping lists that two devices created offline at the same time: both exist, the oldest is shown.

## Impact

- Allowed files:
  - `src/FamilyHome.Client/Features/Lists/ListsViewModel.cs`, `ListsView.axaml`, `ListsView.axaml.cs`,
    `src/FamilyHome.Client/Features/Lists/ShoppingItemViewModel.cs` (new)
  - `src/FamilyHome.Client/Data/LocalStore.cs` (only the two read methods and the new event)
  - `src/FamilyHome.Client/Sync/SyncEngine.cs` (only the subscription to the new event)
  - `src/FamilyHome.Client/App.axaml.cs` (only if a registration changes)
  - `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new `ShoppingList…` and
    `ShoppingItem…` keys)
  - `tests/FamilyHome.Client.Tests/ListsViewModelTests.cs` (new), `LocalStoreTests.cs`, `SyncEngineTests.cs` (new
    cases only)
  - `docs/SPEZIFIKATION.md` (2.2: the whole "Einkaufsliste" bullet with its three sub-bullets; 4.4, first bullet),
    `docs/BACKLOG.md` (S7 line), `README.md` (only "Testing on the phone")
  - `openspec/changes/shopping-list-ui/`, `openspec/specs/shopping-list/`, `openspec/specs/client-sync/` (by archiving)
- Shared zone: yes (client `Data/`, `Sync/`, `docs/`). The change runs alone.
- API and server: unchanged. Packages: none new.
- Security-relevant: no. The change adds UI on top of the existing local store and sync; it changes no auth,
  permission, crypto, certificate, pipeline or deployment code. Input goes through the existing patch validation.
