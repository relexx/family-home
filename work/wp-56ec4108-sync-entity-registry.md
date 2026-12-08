---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/56ec4108-sync-entity-registry, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [0267980f, 63a65391]
requires: []
touches:
  - src/FamilyHome.Shared/Sync/SyncContracts.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: L
security_relevant: true  # input validation of every client change (push)
---

# Sync entity registry: which fields a client may change, validation, patches

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
One place in `FamilyHome.Shared` defines, for every synchronized entity type, which fields exist on the wire, which a
client may set, how each is validated, and how a patch is created (client) and applied (server). Push (04c66a07), pull
(24cda07e) and the client's outbox writer (32f39afd) use only this registry, so a field the registry does not know can
never be written by a client (deny by default, `docs/SPEZIFIKATION.md` Kap. 4.2 "Prüfung der Patches").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 4.1–4.3 (patches, server-set fields, membership fields, limits) and Kap. 6 (model).
- `docs/SICHERHEIT.md` Kap. 2.3 (bullet "Patches").
- `src/FamilyHome.Shared/Sync/SyncContracts.cs` (`ClientChange`, `ChangeOperation`, `ServerChange`, `EntityTypes`).
- `src/FamilyHome.Shared/Model/*.cs` as left by 0267980f (`Visibility`), and `EntityBase`.
- `src/FamilyHome.Shared/Calendar/RecurrenceRules.cs` from 63a65391.

## Background and decisions
- **Location:** `src/FamilyHome.Shared/Sync/` new files `SyncJson.cs`, `SyncField.cs`, `SyncEntityRegistry.cs`,
  `SyncPatch.cs`. `SyncContracts.cs` only gets XML comments pointing to the registry (no contract change).
- **Wire format (`SyncJson.Options`, one shared `JsonSerializerOptions`, created once):** camelCase property names;
  enums as integers; `DateTime` (local wall time, `StartLocal`, `EndLocal`, `ExDates`, `RecurrenceId`) as
  `yyyy-MM-ddTHH:mm:ss` without offset or `Z` (a value with offset is invalid); `DateTimeOffset` as ISO 8601 with offset;
  `DateOnly` as `yyyy-MM-dd`; `decimal` as JSON number; `Guid` as lowercase `D` format. Unknown properties are an error
  where the registry reads them.
- **Field kinds and limits** (one row per kind; the registry assigns a kind to every field):

| Kind | Rule |
|---|---|
| `Text(max, required)` | string, trimmed length ≤ max, no control characters except `\n` and `\t`; required = not empty after trim |
| `Color` | `#RRGGBB` (uppercase or lowercase hex), or `null` where the property is nullable |
| `Icon` | `null` or `^[a-z0-9_-]{1,64}$` |
| `Guid` / `Guid?` | not `Guid.Empty` |
| `Int(min, max)` | integer in range |
| `Decimal(min, max, scale)` | number in range, at most `scale` decimal places |
| `Bool` | `true`/`false` |
| `Enum<T>` | a defined value of `T` |
| `LocalDateTime` | format above; year 1900–2200 |
| `DateTimeOffset` | ISO with offset; year 1900–2200 |
| `DateOnly` | `yyyy-MM-dd`; year 1900–2200 |
| `TimeZone` | IANA id that `TimeZoneInfo.FindSystemTimeZoneById` resolves; ≤ 64 characters |
| `RRule` | `RecurrenceRules.IsValid` (63a65391) |
| `LocalDateTimeList(max)` | JSON array of `LocalDateTime`, ≤ max entries, no duplicates |

- **Field roles:** every field is exactly one of
  - `Patchable`: the client may set it on create and change it later;
  - `CreateOnly`: the client sets it on create, a later patch containing it is rejected (`"immutable-field"`);
  - `Membership`: patchable, but push must check the permission on the old **and** the new value (the registry only
    marks it; the check is in the push package);
  - `ServerManaged`: the server sets it; a value from the client is **ignored** (spec Kap. 4.2), not an error;
  - `Computed`: derived by `SyncEntityRegistry.Normalize` on both sides, never taken from a patch (ignored like
    server-managed).
- **Entity types and fields** (after 0267980f; `EntityBase` fields `id`, `seq`, `createdAt`, `createdBy`, `updatedAt`,
  `updatedBy`, `deletedAt` are `ServerManaged` for every type):

| Type | Fields (kind, role) |
|---|---|
| `person` | displayName (Text 100 req), color (Color), birthday (DateOnly?), isFamilyMember (Bool); accountId ServerManaged |
| `calendar` | name (Text 100 req), color (Color), isVisibleByDefault (Bool); sourceId, externalHref, direction ServerManaged |
| `eventCategory` | name (Text 100 req), color (Color), icon (Icon), sortOrder (Int 0–100000) |
| `event` | calendarId (Guid, Membership), title (Text 200 req), description (Text 4000), location (Text 500), startLocal, endLocal (LocalDateTime), timeZoneId (TimeZone), isAllDay (Bool), rRule (RRule), exDates (LocalDateTimeList 1000), categoryId, dropOffPersonId, pickUpPersonId (Guid?), visibility (Enum, Membership); startUtc, endUtc Computed; externalUid, externalEtag ServerManaged |
| `eventOverride` | eventId (Guid, CreateOnly), recurrenceId (LocalDateTime, CreateOnly), isCancelled (Bool), title (Text 200), location (Text 500), startLocal, endLocal (LocalDateTime?) |
| `eventAttendee` | eventId, personId (Guid, CreateOnly) |
| `reminder` | ownerType (Enum, CreateOnly), ownerId (Guid, CreateOnly), offsetMinutes (Int? 0–40320), absoluteAt (DateTimeOffset?), accountId (Guid?, CreateOnly) |
| `todoList` | name (Text 100 req), kind (Enum), icon (Icon), color (Color?), isTemplate, isArchived (Bool), visibility (Enum, Membership), sortOrder (Int 0–100000), linkedEventId (Guid?) |
| `todoCategory` | name (Text 100 req), icon (Icon), color (Color?), storeSortOrder (Int 0–100000) |
| `todoItem` | listId (Guid, Membership), title (Text 200 req), quantity (Decimal? 0–100000, scale 3), unit (Text 20), categoryId (Guid?), note (Text 4000), isDone (Bool), assigneePersonId, linkedEventId (Guid?), dueAt (DateTimeOffset?), sortOrder (Int 0–1000000); doneAt, doneBy ServerManaged |
| `purchaseHistory` | **not client-writable at all** (the server derives it; every client change of this type is rejected with `"read-only-type"`) |

- **References:** every `Guid` field names the entity type it points to (`SyncField.References`): `calendarId` →
  `calendar`; `event.categoryId` → `eventCategory`; `todoItem.categoryId` → `todoCategory`; `dropOffPersonId`,
  `pickUpPersonId`, `assigneePersonId`, `eventAttendee.personId` → `person`; `eventId`, `linkedEventId` → `event`;
  `listId` → `todoList`; `reminder.ownerId` → `event` or `todoItem` depending on `ownerType`; `reminder.accountId` →
  the special value `account` (checked against the actor, not a synced entity). The push package uses this to require
  that every reference points to an existing, non-deleted entity the actor can see.
- **Cross-field rules** (`Validate(entity)` after a patch is applied, on create and update): `event.endLocal >= startLocal`;
  for `isAllDay` both times are midnight; `reminder` has exactly one of `offsetMinutes` and `absoluteAt`;
  `eventOverride.endLocal >= startLocal` when both are set.
- **Normalize(entity):** `event.startUtc`/`endUtc` from `startLocal`/`endLocal` in `timeZoneId` (all-day: the dates at
  midnight UTC, as in `RecurrenceExpander`). Server and client call it after every applied change.
- **Increment:** only `todoItem.quantity`; the patch is `{ "quantity": <delta> }` with a delta in −100000…100000, scale 3;
  `null` quantity counts as 0; the result must stay within the field range.
- **Limits** (constants in `SyncLimits`): at most 200 changes per push; a patch's raw JSON at most 16 KiB; a push body at
  most 1 MiB (the server package configures the request limit with this constant).
- **API** (names are binding; shapes may get optional parameters):
  - `SyncEntityRegistry.TryGet(string entityType, out SyncEntityDescriptor descriptor)`; `descriptor.ClrType`,
    `descriptor.Fields`, `descriptor.ClientWritable`.
  - `SyncPatch.TryApply(SyncEntityDescriptor d, EntityBase target, JsonElement patch, bool isCreate, out IReadOnlyList<string> changedFields, out string? error)`:
    applies `Patchable`/`Membership` fields and `CreateOnly` fields on create; ignores `ServerManaged`/`Computed`;
    rejects unknown fields (`"unknown-field:<name>"`), invalid values (`"invalid:<name>"`), `CreateOnly` on update
    (`"immutable-field:<name>"`), cross-field violations (`"invalid-entity"`). On error the target is unchanged.
  - `SyncPatch.Create(SyncEntityDescriptor d, EntityBase? before, EntityBase after)`: a `JsonElement` with exactly the
    client-settable fields that differ (all of them when `before` is null). Used by the client outbox.
  - `SyncPatch.Serialize(EntityBase entity)` / `Deserialize(string entityType, JsonElement)`: the full entity as sent in
    `ServerChange.Entity` (all wire fields including server-managed and computed ones).
  - Error strings are machine codes, never user text.
- **Completeness is enforced by a test:** for every `EntityBase` subclass in `FamilyHome.Shared.Model`, every public
  settable property is registered (or is `EntityBase` metadata). Adding a model property without registering it fails
  the tests. This is also the rule for every later package (documented in step 4).

## Out of scope
- Permission checks (89f4d69d) and their use in push/pull; the server push/pull itself; the client outbox.
- `FamilySettings` on the wire (3e2cd614).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- `src/FamilyHome.Shared/Sync/SyncContracts.cs` (only: XML comments)
- `src/FamilyHome.Shared/Sync/SyncJson.cs`, `SyncField.cs`, `SyncEntityRegistry.cs`, `SyncPatch.cs`, `SyncLimits.cs` (new)
- `tests/FamilyHome.Shared.Tests/SyncEntityRegistryTests.cs`, `tests/FamilyHome.Shared.Tests/SyncPatchTests.cs` (new)
- `docs/SPEZIFIKATION.md` (only: Kap. 4.2, the paragraph "Prüfung der Patches auf dem Server")

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (0267980f and 63a65391 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'public Visibility Visibility' src/FamilyHome.Shared/Model/Calendar.cs src/FamilyHome.Shared/Model/Todos.cs`
      → `1` per file; `grep -c 'public static bool IsValid' src/FamilyHome.Shared/Calendar/RecurrenceRules.cs` → `1`;
      `grep -c 'Größe eines Patches und Zahl der Änderungen pro Push sind begrenzt' docs/SPEZIFIKATION.md` → `1`.
- [ ] The model has no fields beyond the table above: `grep -h 'public .* { get; set; }' src/FamilyHome.Shared/Model/Calendar.cs src/FamilyHome.Shared/Model/Todos.cs`
      and compare. If a field exists that the table does not list (another package added it), **stop** and ask.

## Steps

### Step 1: JSON options and field kinds
- Do: `SyncJson`, `SyncField` (kinds, roles, validation per kind) with tests for every kind.
- Check: `dotnet test --project tests/FamilyHome.Shared.Tests` → all pass.

### Step 2: Registry and completeness test
- Do: `SyncEntityRegistry` with all types and fields of the table, `SyncLimits`, the completeness test.
- Check: tests pass; temporarily adding a dummy property to `TodoList` makes the completeness test fail (do not commit
  that; note the result in the log).

### Step 3: Patches
- Do: `SyncPatch` (`TryApply`, `Create`, `Serialize`, `Deserialize`), `Normalize`, cross-field rules, increment.
- Check: tests pass; `scripts/security-gate.sh --quick` → green.

### Step 4: Documentation
- Do: `docs/SPEZIFIKATION.md` Kap. 4.2, after "Größe eines Patches …": English sentences saying that the field list per
  entity type, the field roles (patchable, create-only, membership, server-managed, computed), the limits (200
  changes, 16 KiB per patch, 1 MiB per push) and the validation live in `SyncEntityRegistry` (Shared); unknown fields
  are rejected; and that **every new model field must be registered there** (a test enforces it).
- Check: `grep -c 'SyncEntityRegistry' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`SyncPatchTests` (positive and negative for each rule; examples, not exhaustive):
- create `todoItem` with all patchable fields → applied, `changedFields` lists them; `doneBy` in the patch → ignored.
- update with an unknown field `"isAdmin"` → `"unknown-field:isAdmin"`, target unchanged.
- update `eventAttendee.personId` → `"immutable-field:personId"`.
- `title` of 201 characters, `title` with a control character, `color` `red`, `icon` `../x`, `timeZoneId` `Mars/Base`,
  `rRule` `FREQ=SECONDLY`, `startLocal` with offset `2026-01-01T10:00:00+01:00` → each `"invalid:<field>"`.
- `event` with `endLocal` before `startLocal` → `"invalid-entity"`; reminder with both offset and absolute → `"invalid-entity"`.
- any change of type `purchaseHistory` → `"read-only-type"`; unknown entity type → `TryGet` false.
- increment: quantity null + 2 → 2; 99999 + 2 → invalid (range); delta with 4 decimals → invalid.
- `Create(before, after)` contains exactly the changed client-settable fields; never `seq`, `createdBy`, `startUtc`.
- `Normalize`: Europe/Berlin 2026-07-01 10:00 → `startUtc` 08:00Z; all-day → midnight UTC.
- round trip `Serialize` → `Deserialize` keeps every wire field.
`SyncEntityRegistryTests`: completeness (reflection); every registered type maps to an `EntityTypes` constant.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 4.2: step 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant (input validation) and contains the field table as implemented.

### Owner verification
None.

## Stop conditions (in addition to `work/README.md`)
- The model contains fields the table does not cover (see Preconditions), or a field's type does not fit its kind.
- `TimeZoneInfo.FindSystemTimeZoneById` does not resolve IANA ids in the test environment.

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
