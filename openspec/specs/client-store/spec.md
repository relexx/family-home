# client-store Specification

## Purpose

How a device keeps family data and its own unsent changes: what it writes locally, what it sends, and how server
results and pulled changes update what the user sees, without losing a change that has not reached the server yet.

## Requirements

### Requirement: Local changes go through the outbox
Every local change to a list or an item SHALL write the visible row and one outbox entry (`ChangeId`, entity type and
id, operation, patch, `BaseSeq`) in one transaction. `BaseSeq` SHALL be the `Seq` of the entity's server copy, or 0
when there is none. No other code SHALL write lists, items, the outbox or the sync state.

#### Scenario: Add an item
- **WHEN** the user adds the item "Milk" to a local list
- **THEN** the item row exists and the outbox holds one `Upsert` with `listId` and `title`, `BaseSeq` 0

#### Scenario: Tick off an item the server knows
- **WHEN** the user ticks off an item whose server copy has `Seq` 7
- **THEN** the row shows the item as done and the new outbox entry has the patch `{"isDone":true}` and `BaseSeq` 7

### Requirement: Local input is validated with the server's patch rules
A local change SHALL be validated with the patch rules the server applies (`TodoListPatch`, `TodoItemPatch`). Invalid
input, or a change to an entity that does not exist locally, SHALL write nothing and fail with the reason.

#### Scenario: Title too long
- **WHEN** the user adds an item with a title of 201 characters
- **THEN** the store fails with `invalid-field:title` and neither a row nor an outbox entry is written

#### Scenario: Item for an unknown list
- **WHEN** an item is added to a list id that does not exist locally
- **THEN** the store fails and writes nothing

### Requirement: The visible row is the server copy plus unconfirmed changes
The device SHALL keep a server copy of each entity: its state as last received from or confirmed by the server. The
visible row SHALL be the server copy with the entity's outbox entries applied in outbox order. Without a server copy,
the first entry is applied as a creation. An outbox delete removes the row; no server copy and no entries means no row.

#### Scenario: Pulled change does not undo an unsent change
- **WHEN** an item is ticked off locally and, before the push, a pulled change renames it on the server copy
- **THEN** the row shows the new name and stays ticked off, and the outbox entry is kept

### Requirement: Outbox order is kept
Outbox entries SHALL be handed to the push in the order in which they were written, oldest first, at most the requested
number. The store SHALL never reorder or merge entries.

#### Scenario: Create, then tick off
- **WHEN** an item is added and ticked off within the same millisecond
- **THEN** the push receives the creation before the tick

### Requirement: Accepted changes move into the server copy
A push result `Accepted` or `Merged` SHALL apply the entry to the server copy, set the copy's `Seq` to the result's
`Seq` and remove the entry from the outbox. An accepted delete SHALL remove the server copy. A result without `Seq`
SHALL only remove the entry. Results for unknown `ChangeId` values SHALL be ignored.

#### Scenario: Creation accepted
- **WHEN** the push result for a new item is `Accepted` with `Seq` 5
- **THEN** the outbox is empty, the server copy has `Seq` 5 and the row is unchanged

### Requirement: Rejected changes are rolled back
A push result `Rejected` SHALL remove the entry from the outbox and rebuild the row without it. The device SHALL not
send the entry again.

#### Scenario: Tick rejected
- **WHEN** ticking off an item with a server copy is rejected
- **THEN** the outbox is empty and the row shows the item as in the server copy, not done

#### Scenario: Creation rejected
- **WHEN** the creation of an item that has no server copy is rejected
- **THEN** the item row is removed

### Requirement: Pulled pages update the server copy and the cursor together
Applying a pulled page SHALL, in one transaction, replace the server copy of each changed entity, rebuild its row and
store the page's `Cursor` as the device's cursor. A change with a `Seq` lower than the server copy's SHALL be ignored.
The cursor SHALL never move backwards.

#### Scenario: Page applied
- **WHEN** a page with a list and two items and `Cursor` 12 is applied to an empty store
- **THEN** the three rows exist with the server's state, including `doneAt` and `doneBy`, and the cursor is 12

#### Scenario: Older state arrives late
- **WHEN** a pulled change has `Seq` 4 and the server copy already has `Seq` 6
- **THEN** the server copy and the row stay unchanged

### Requirement: Tombstones win over local changes
A pulled tombstone SHALL remove the entity's row and server copy and drop all of its outbox entries, so that an edit
of a deleted entity is not sent.

#### Scenario: Item deleted on another device while ticked off here
- **WHEN** an item is ticked off locally and a pulled tombstone for it arrives before the push
- **THEN** the row, the server copy and the outbox entry are gone

### Requirement: Malformed pulled changes are skipped
A pulled change of an unsupported type, without state, with state that cannot be read, or whose state carries another
id SHALL be skipped without changing local data. The rest of the page and the cursor SHALL still be applied.

#### Scenario: State with another id
- **WHEN** a pulled change for item A carries the state of item B
- **THEN** neither A nor B changes and the cursor advances to the page's `Cursor`
