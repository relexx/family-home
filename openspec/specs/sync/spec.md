# sync Specification

## Purpose

How devices exchange changes with the family server: what a device sends, what it receives, in which order, and what
it may learn about data it cannot see.

## Requirements

### Requirement: Pull pages through the change log
`GET /api/v1/sync/pull?since={seq}&limit={n}` SHALL examine the change-log entries with `Seq` greater than `since` in
ascending order, at most `limit` of them. `limit` defaults to 500; values outside 1–500 SHALL be clamped. A `since`
below 0 SHALL be rejected with 400.

#### Scenario: Negative cursor
- **WHEN** a device pulls with `since=-1`
- **THEN** the server answers 400 and returns no changes

#### Scenario: Limit above the maximum
- **WHEN** a device pulls with `limit=10000`
- **THEN** the server examines at most 500 entries

### Requirement: Pull returns a cursor
The response SHALL contain `Cursor`, the highest `Seq` examined, including entries that were not returned, or `since`
when no entry was examined; `HasMore`, true when entries after `Cursor` exist; and `LatestSeq`, the highest `Seq` on
the server. A device continues with `since = Cursor`.

#### Scenario: Page ends with entries the device may not see
- **WHEN** a child pulls with `limit=2` and both examined entries belong to a list the child cannot see
- **THEN** the response has no changes, `Cursor` is the `Seq` of the second entry and `HasMore` is true when more entries follow

#### Scenario: Nothing new
- **WHEN** a device pulls with `since` equal to `LatestSeq`
- **THEN** the response has no changes, `Cursor` equals `since` and `HasMore` is false

### Requirement: Pull returns the current state of visible entities
For each examined entry whose entity the requesting account may see, the pull SHALL return a change with the entity's
current state as JSON: every field with camelCase names, including the fields the server sets (`seq`, `createdAt`,
`createdBy`, `updatedAt`, `updatedBy`, `doneAt`, `doneBy`).

#### Scenario: Child receives a family shopping list
- **WHEN** a parent pushes a family list with two items and a child pulls from 0
- **THEN** the child receives three changes with the full current state of the list and both items, and `Cursor` is the `Seq` of the last item

### Requirement: One change per entity and page
Several entries of the same entity in one page SHALL become one change carrying the highest of their `Seq` values.

#### Scenario: Same entity changed several times
- **WHEN** an item is created, renamed and ticked off, and a device pulls all three entries in one page
- **THEN** the page contains one change for the item with the state after ticking and the `Seq` of the third entry

### Requirement: Only supported types are pulled
Only `todoList` and `todoItem` SHALL be pulled. Entries of other types SHALL be skipped, while `Cursor` still advances
past them.

#### Scenario: Entry of a type without pull support
- **WHEN** the page contains an entry of type `event`
- **THEN** the response contains no change for it and `Cursor` is at least its `Seq`

### Requirement: Pull reveals nothing about entities the account cannot see
Visibility SHALL be decided with `PermissionRules` on the entity's current state: a list by the list rules, an item by
the rules of its list. For an entity the account cannot see, the pull SHALL return nothing: no state, no id, no type
and no deletion. Accounts without a family role (admin-only) SHALL receive 403, as for push.

#### Scenario: Parents-only list and its items
- **WHEN** a list is parents-only and a parent adds an item to it
- **THEN** a parent's pull contains the list and the item, and a child's pull contains neither, while the child's `Cursor` still advances past both entries

#### Scenario: Admin-only account
- **WHEN** an account without a family role pulls
- **THEN** the server answers 403

### Requirement: Tombstones only for entities the account could see
A deleted entity SHALL be returned as a change with `IsDeleted = true` and no state, and only to accounts that may see
the entity in its last state before the deletion. Deleting a list SHALL produce a tombstone for the list and for each
of its items.

#### Scenario: Family list deleted
- **WHEN** a parent deletes a family list with one item and a child pulls the entries of the deletion
- **THEN** the child receives tombstones for the list and the item

#### Scenario: Parents-only list deleted
- **WHEN** a parent deletes a parents-only list and a child pulls the entries of the deletion
- **THEN** the child receives no change for the list or its items
