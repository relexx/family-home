# client-sync Specification

## Purpose

How a device exchanges changes with the family server: when it syncs, in which order it pushes and pulls, how it
reacts to the live signal and to failures, and what it reports to the user.

## Requirements

### Requirement: One sync at a time
A device SHALL run at most one sync at a time. A sync requested while one runs SHALL cause exactly one more run after
it, however many requests arrive.

#### Scenario: Three requests during a run
- **WHEN** three syncs are requested while a sync runs
- **THEN** exactly one more sync runs after the current one

### Requirement: A sync pushes, then pulls
A sync SHALL first push the outbox, then pull. A push request SHALL carry at most 100 outbox entries in outbox order and
the device id of the connection; its results SHALL be applied to the local store. Pushing SHALL repeat while entries
are left and the last round removed at least one.

#### Scenario: More entries than one request takes
- **WHEN** 250 entries are in the outbox and the server accepts all of them
- **THEN** the device sends three push requests with 100, 100 and 50 entries, and the outbox is empty

#### Scenario: Server answers without results
- **WHEN** the server answers a push without results for the sent entries
- **THEN** the device stops pushing for this run and goes on to pull

### Requirement: Pull continues from the cursor
A pull SHALL request `since` = the stored cursor and `limit=500`, apply each page to the local store, and repeat with
the new cursor while `HasMore` is true. A page with `ResyncRequired` SHALL stop the sync with an error and change no
local data.

#### Scenario: Three pages
- **WHEN** the server answers two pages with `HasMore` and a third without
- **THEN** the device sends three pull requests, each with `since` = the previous page's `Cursor`

#### Scenario: Resync required
- **WHEN** a page has `ResyncRequired`
- **THEN** the sync stops with the status "error" and the cursor and local data are unchanged

### Requirement: Failures keep local data
A failed sync SHALL never delete or change local data beyond the pages and results already applied. A network, TLS or
timeout failure SHALL set the status "offline"; an HTTP error status, including 401 and 403, SHALL set "error". The
outbox SHALL keep every entry the server has not answered.

#### Scenario: Server unreachable
- **WHEN** the push fails because the server cannot be reached
- **THEN** the status is "offline" and the outbox is unchanged

#### Scenario: Certificate not accepted
- **WHEN** the server answers a push with 401
- **THEN** the status is "error", no local data is deleted and the outbox is unchanged

### Requirement: Live signal triggers a sync
While connected, a device SHALL keep a SignalR connection to the sync hub over Server-Sent Events only, through the same
HTTP handler as its requests. `ChangesAvailable` with a `Seq` above the stored cursor, and every reconnect, SHALL request
a sync; a `Seq` at or below the cursor SHALL not.

#### Scenario: Signal for changes the device already has
- **WHEN** `ChangesAvailable` arrives with a `Seq` equal to the stored cursor
- **THEN** no sync is requested

#### Scenario: Signal for new changes
- **WHEN** `ChangesAvailable` arrives with a `Seq` above the stored cursor
- **THEN** one sync runs

### Requirement: No connection, no traffic
A device SHALL send requests only through a connection with an `https` server address. Without a connection, or with an
address of another scheme, a sync SHALL send nothing and report "not connected".

#### Scenario: Plain HTTP address
- **WHEN** the connection's server address is `http://localhost:5080`
- **THEN** a sync sends no request and reports "not connected"

### Requirement: Sync status
The device SHALL expose its sync status (`NotConnected`, `Syncing`, `Synced`, `Offline`, `Error`) and raise an event
when it changes.

#### Scenario: Successful sync
- **WHEN** a sync pushes and pulls without failure
- **THEN** the status passes through `Syncing` and ends as `Synced`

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
