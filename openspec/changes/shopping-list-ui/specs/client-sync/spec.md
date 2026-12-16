## ADDED Requirements

### Requirement: A local change triggers a sync
While a device has a connection, every local change to a list or an item that the local store writes SHALL request a
sync. Applying push results or pulled pages SHALL not request one. Requests made while a sync runs SHALL follow the
rule of one sync at a time.

#### Scenario: New item is pushed at once
- **WHEN** the device is connected and the user adds an item
- **THEN** a sync runs and pushes the item without waiting for a live signal

#### Scenario: Pulled changes do not loop
- **WHEN** a sync applies a pulled page with changes
- **THEN** no further sync is requested because of it

#### Scenario: Without a connection nothing is sent
- **WHEN** the device has no connection and the user adds an item
- **THEN** the item stays in the outbox and no request is sent
