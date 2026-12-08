---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/3e2cd614-family-settings-sync, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [24cda07e, 32f39afd]
requires: []
touches:
  - src/FamilyHome.Shared/Model/People.cs
  - src/FamilyHome.Shared/Sync/SyncEntityRegistry.cs
  - src/FamilyHome.Shared/Security/PermissionRules.cs
  - src/FamilyHome.Server/Data/FamilyHomeDbContext.cs
  - src/FamilyHome.Server/Sync/SyncService.cs
  - src/FamilyHome.Client/Data/LocalDbContext.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: M
security_relevant: true  # who may change family-wide settings, including the children's privacy settings
---

# Family settings through the sync

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The single `FamilySettings` record (name, time zone, federal state, the two "children may create private …" settings)
reaches every family device through the normal sync, and parents change it through the normal push. The calendar
(holidays), the setup screen and the list and event rules read it locally (`docs/SPEZIFIKATION.md` Kap. 5.2, 6).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.2 (who sets the children's settings), 6 (`FamilySettings`).
- `src/FamilyHome.Shared/Model/People.cs` (`FamilySettings` with `int Id = SingletonId`).
- `src/FamilyHome.Shared/Sync/SyncEntityRegistry.cs` (56ec4108), `SyncService.cs` (push 04c66a07, pull 24cda07e).
- `src/FamilyHome.Shared/Security/PermissionRules.cs`.

## Background and decisions
- **Model:** `FamilySettings` inherits `EntityBase` and gets the fixed id
  `FamilySettings.SingletonId = new Guid("01890000-0000-7000-8000-000000000001")` (a valid UUIDv7 shape; the constant is
  the only instance). `int Id` is removed. The server creates the row at startup if missing (via
  `AppendServerChangeAsync`, so it gets a `Seq`) and the setup package fills `Name`.
- **Registry entry `familySettings`:** fields `name` (1–100 characters), `timeZoneId` (must be a known IANA id;
  `TimeZoneInfo.TryFindSystemTimeZoneById` with IANA ids), `federalState` (enum), `childrenMayCreatePrivateLists`,
  `childrenMayCreatePrivateEvents` — all `Patchable`. No create and no delete from clients (`"read-only-type"`-style
  reasons `"singleton"` for create/delete).
- **Rules:** `CanSeeFamilySettings(Actor)` = has a family role; `CanEditFamilySettings(Actor)` = role `Parent`. Admin-only
  accounts neither see nor change them (they are content in the sense of Kap. 5.1: the family name and state). Children
  read them (the app needs the state for holidays and the flags to hide "private" options).
- **Pull:** visible to every family account; no revocations needed (visibility never changes).
- **Client:** a `FamilySettings` table in the local database; `LocalStore` handles it like other entities; a small
  `IFamilySettingsReader` (`Task<FamilySettings?> GetAsync()`) for view models.

## Out of scope
- A settings screen (the setup screen 63eda24d sets the values; a "family settings" screen for parents is listed in the
  notes as UI work and comes with the account screens).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`docs/SPEZIFIKATION.md`: only Kap. 6 `FamilySettings` and Kap. 5.2 one sentence)
- `src/FamilyHome.Client/Data/FamilySettingsReader.cs` (new)
- tests: `tests/FamilyHome.Shared.Tests/SyncEntityRegistryTests.cs`, `PermissionRulesTests.cs` (new cases),
  `tests/FamilyHome.Server.Tests/FamilySettingsSyncTests.cs` (new), `tests/FamilyHome.Client.Tests/LocalStoreTests.cs` (new cases)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (24cda07e, 32f39afd archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'public int Id { get; set; } = SingletonId;' src/FamilyHome.Shared/Model/People.cs` → `1`;
      `grep -c 'ChildrenMayCreatePrivateLists' src/FamilyHome.Shared/Model/People.cs` → at least `1`.

## Steps

### Step 1: Model, registry, rules
- Do: as decided; fix every use of the old `int Id` (`git grep -n 'SingletonId'`).
- Check: `dotnet test --project tests/FamilyHome.Shared.Tests` → all pass.

### Step 2: Server and client
- Do: creation at startup, push/pull handling, local table, reader.
- Check: `FamilySettingsSyncTests` and client tests pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Specification
- Do: Kap. 6: `FamilySettings` is a synced entity with a fixed id; parents change it, admin-only accounts do not see it.
  English text.
- Check: `grep -c '01890000-0000-7000-8000-000000000001' docs/SPEZIFIKATION.md` → `1`.

## Tests
- parent pushes `federalState = NW` → accepted; child's next pull contains it.
- child pushes a change → rejected (`forbidden`); admin-only account → `403` on pull (existing) and no settings.
- create or delete from a client → rejected; unknown time zone → rejected (`invalid-value`); name of 101 characters →
  rejected.
- fresh server → exactly one row with the fixed id and a `Seq`.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 5.2, 6: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and says that development databases must be recreated.

### Owner verification
None before merging.

## Stop conditions (in addition to `work/README.md`)
- The registry cannot express "no create and no delete" for a type (ask before changing the registry's design).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
