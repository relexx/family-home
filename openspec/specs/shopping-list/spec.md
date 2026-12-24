# shopping-list Specification

## Purpose

How the app shows the family shopping list and lets people add, tick off and delete its items, on Desktop and Android,
on top of the local store and the sync.

## Requirements

### Requirement: The Lists tab shows one shopping list
The "Lists" tab SHALL show one shopping list: among the lists of kind `Shopping` on the device that are neither
archived nor a template, the one with the lowest id. Devices with the same lists SHALL therefore show the same list.

#### Scenario: Oldest shopping list is shown
- **WHEN** the device has two shopping lists, A created before B
- **THEN** the tab shows list A with its items

#### Scenario: Other lists are not shown
- **WHEN** the device has only a list of kind `General`, an archived shopping list and a shopping list that is a
  template
- **THEN** the tab shows the empty state of the next requirement

### Requirement: Creating the shopping list
Without a list to show, the tab SHALL show an empty state with a button that creates a shopping list. The new list SHALL
be of kind `Shopping` and carry the default name in the app's language. The empty state SHALL not create a list by
itself.

#### Scenario: Create from the empty state
- **WHEN** the device has no shopping list and the user presses the create button
- **THEN** a shopping list with the default name exists and the tab shows it, empty

#### Scenario: No list without the user
- **WHEN** the app starts on a device without a shopping list
- **THEN** no list is created and the empty state is shown

### Requirement: Adding an item
The user SHALL add an item by entering a title in a single-line input and pressing Enter or the add button. The title
SHALL be trimmed. The input SHALL accept at most the server's maximum title length. After the item is added the input
SHALL be empty, unless the user typed new text while it was being added; that text SHALL stay.

#### Scenario: Add with Enter
- **WHEN** the user enters "  Milk " and presses Enter
- **THEN** an open item "Milk" appears in the list and the input is empty

#### Scenario: Text typed while adding stays
- **WHEN** the user types "Bread" while "Milk" is still being added
- **THEN** "Milk" is added and the input still contains "Bread"

#### Scenario: Empty input adds nothing
- **WHEN** the input is empty or contains only spaces and the user presses the add button
- **THEN** no item is added and nothing is written to the outbox

#### Scenario: Overlong input is cut off
- **WHEN** the user types more characters than the maximum title length
- **THEN** the input keeps only the maximum number of characters

### Requirement: Ticking off an item
Each item SHALL have a checkbox showing whether it is done. Toggling it SHALL mark the item done or open again.

#### Scenario: Tick off and back
- **WHEN** the user ticks off the open item "Milk" and then unticks it
- **THEN** "Milk" is shown as done after the first toggle and as open after the second

### Requirement: Deleting an item
Each item SHALL have a delete button. Pressing it SHALL remove the item from the list on this device and, after the
sync, on every device.

#### Scenario: Delete an item
- **WHEN** the user presses the delete button of "Milk"
- **THEN** "Milk" is no longer shown

### Requirement: Order of the items
Open items SHALL be shown before done items. Within each group items SHALL be shown in the order of their ids. The ids
are UUIDv7, so this is the creation order by the clock of the device that created each item; items created in the same
millisecond, or on a device with a wrong clock, keep an order that is fixed and the same on every device.

#### Scenario: Done item moves down
- **WHEN** the list holds the open items "Milk", "Bread" and "Eggs" in this order and the user ticks off "Milk"
- **THEN** the order is "Bread", "Eggs", "Milk"

#### Scenario: Same order on every device
- **WHEN** two devices hold the same items of the shown list
- **THEN** both show them in the same order

### Requirement: The list follows the local data
The tab SHALL show the current local state of the list and its items: changes made on this device and changes received
from the server SHALL appear without user action. An item or list that disappears, for example because the server
rejected or deleted it, SHALL disappear from the tab.

#### Scenario: Change from another device
- **WHEN** another device adds "Bread" to the shown list and this device receives the change
- **THEN** "Bread" appears without the user reloading the tab

#### Scenario: Rejected creation disappears
- **WHEN** the server rejects the creation of the shopping list this device created
- **THEN** the tab shows the empty state again

#### Scenario: Action on an item that vanished
- **WHEN** the user ticks off an item that a sync removed a moment before
- **THEN** nothing is written, no error is shown and the item is not shown
