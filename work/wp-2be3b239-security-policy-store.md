---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/2be3b239-security-policy-store, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: []
requires: []
touches:
  - src/FamilyHome.Server/Data/FamilyHomeDbContext.cs
  - src/FamilyHome.Server/Program.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: S
security_relevant: true  # the values that recovery, app lock and outbound sync enforce
---

# Security policy: values, presets, fixed "Balanced" store

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Every value of the security policy (`docs/SPEZIFIKATION.md` Kap. 5.5) exists as a typed record with the three presets
and the fixed lower bounds. The server stores the policy as one row and serves it to its own code through
`ISecurityPolicyStore`. In Phase 0/1 the policy is fixed to "Balanced": there is no endpoint and no way to change it.
Recovery, app lock, CalDAV and the SSRF guard read their values from here instead of hard-coding them.

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.5 (table, "Feste Untergrenzen", "Phasen") and Kap. 6 (`SecurityPolicy`).
- `src/FamilyHome.Server/Data/FamilyHomeDbContext.cs` (singleton tables such as `FamilySettings`, `SequenceCounter`).
- `src/FamilyHome.Shared/Security/` (style of pure rules).

## Background and decisions
- **Record in Shared** (`src/FamilyHome.Shared/Security/SecurityPolicyValues.cs`), pure, no I/O, `sealed record` with
  `init` properties and one enum per multi-choice setting. One property per row of the Kap. 5.5 table **except** the two
  "Kinder dürfen private … anlegen" rows: they live in `FamilySettings` (parents set them, Kap. 5.2). Names (binding):
  `RecoveryPaths` (`CodeOnly`, `CodeAndAdmin`), `CodeRecoveryDelay` (`TimeSpan`), `ActiveDeviceNoAnswerDelay`,
  `NewPasskeyStepUpDelay`, `HostConsoleRecovery` (bool), `SyncedPasskeys` (`Allowed`, `DeviceBoundOnly`),
  `AdultRemoval` (`ConfirmationOnly`, `ConfirmationOrWait`, `SecondAdmin`), `CalDavOutbound` (`ReadOnly`, `FamilyOnly`),
  `AppPropertyFields` (`Off`, `CategoryOnly`, `All`), `PrivateNetworkTargets` (`Blocked`, `PerSource`, `AllPrivate`),
  `ListExport` (`ParentsOnly`, `AllViewers`), `AppLock` (`Off`, `ParentsAndAdmins`, `Everyone`), `AppLockAfter`
  (`TimeSpan`), `StrongBiometricForPrivate` (`Off`, `PerPerson`, `Required`), `LocalWipeWithoutSync` (`TimeSpan?`, null
  = off), `FamilyContentOnLockScreen` (bool), `HardwareBackedDevicesOnly` (bool), `ServerUpdateDelay` (`TimeSpan`),
  `AuditRetention` (`TimeSpan?`, null = unlimited), plus `Preset` (`Strict`, `Balanced`, `Comfort`, `Custom`).
- **Presets:** static `SecurityPolicyValues.Strict`, `.Balanced`, `.Comfort` with exactly the values of the table.
  "Balanced" for 72 h means `TimeSpan.FromHours(72)`; "7 Tage" is `TimeSpan.FromDays(7)`; "1 Jahr" is 365 days.
- **Allowed values and lower bounds:** `SecurityPolicyValues.Validate()` returns a list of violations: every value must
  be one of the options of its row (e.g. `CodeRecoveryDelay` ∈ {24 h, 72 h, 7 days}), and the fixed lower bounds of
  Kap. 5.5 hold (the code-recovery delay is at least 24 h is already covered by the options; the rest are not settings).
  A test asserts that all three presets validate.
- **Is it stricter?** `SecurityPolicyValues.IsRelaxationOf(SecurityPolicyValues current)` → true if any value is looser
  than in `current` (order per row from strict to comfortable as in the table). Not used yet; Phase 2 needs it for
  "relaxing waits", and it is cheap to define now while the table is in view. Tested per row.
- **Storage** (`FamilyHomeDbContext`): table `SecurityPolicy` with `Id = 1`, `Json` (the record serialized with a fixed
  `JsonSerializerOptions` in Shared, enums as strings), `UpdatedAt`, `PendingRelaxationJson?`, `PendingRelaxationAt?`.
  JSON keeps the table stable when Phase 2 adds or renames rows; the record is the schema.
- **`ISecurityPolicyStore`** (`src/FamilyHome.Server/Security/SecurityPolicyStore.cs`), singleton:
  `ValueTask<SecurityPolicyValues> GetAsync(CancellationToken ct)`. On the first call it reads the row; if there is none
  it inserts "Balanced" (race-safe: insert-if-absent, then read). The value is cached in memory; there is no write path
  in this package. If the stored JSON fails to deserialize or to validate, the store logs an error **without** the JSON
  and returns `Strict` (fail closed).
- **No endpoint.** `GET/PUT /api/v1/security-policy` and the admin UI are Phase 2 (Kap. 5.5 "Phasen"). The client uses
  `SecurityPolicyValues.Balanced` from Shared directly until then; app lock (b6a48355) does so.

## Out of scope
- Any endpoint or UI; changing the policy; pending relaxations; making other code read the store (the recovery, CalDAV,
  SSRF and app-lock packages do that).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`Program.cs`: only the registration; `FamilyHomeDbContext.cs`: only the new table;
  `docs/SPEZIFIKATION.md`: only Kap. 5.5 "Phasen" and Kap. 6 `SecurityPolicy`)
- `src/FamilyHome.Shared/Security/SecurityPolicyValues.cs` (new)
- `src/FamilyHome.Server/Security/SecurityPolicyStore.cs` (new)
- `tests/FamilyHome.Shared.Tests/SecurityPolicyValuesTests.cs`, `tests/FamilyHome.Server.Tests/SecurityPolicyStoreTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met.
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'SecurityPolicy' src/FamilyHome.Server/Data/FamilyHomeDbContext.cs` → `0`;
      `grep -c 'Phase 0/1 gilt fest' docs/SPEZIFIKATION.md` → `1`.

## Steps

### Step 1: Values and presets
- Do: `SecurityPolicyValues`, enums, presets, `Validate`, `IsRelaxationOf`, JSON options.
- Check: `dotnet test --project tests/FamilyHome.Shared.Tests` → all pass.

### Step 2: Store
- Do: table, `ISecurityPolicyStore`, registration.
- Check: `dotnet test --project tests/FamilyHome.Server.Tests` → all pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Specification
- Do: Kap. 5.5 "Phasen": the policy is stored as JSON in one row, fixed "Balanced", no endpoint before Phase 2, an
  unreadable policy falls back to "Strict". Kap. 6 `SecurityPolicy`: fields as implemented. English text.
- Check: `grep -c 'Strict' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`SecurityPolicyValuesTests`:
- each preset equals the table (one assertion per row and preset, data-driven).
- all presets validate; a value outside its options (e.g. `CodeRecoveryDelay` = 12 h) is a violation.
- `IsRelaxationOf`: `Comfort` relaxes `Balanced`; `Strict` does not relax `Balanced`; changing one row to a looser
  option is a relaxation, to a stricter one is not (one case per row).
- JSON round trip keeps every value; enums are written as strings.

`SecurityPolicyStoreTests`:
- empty database → `GetAsync` returns `Balanced` and the row exists afterwards.
- two concurrent first calls → exactly one row.
- corrupted JSON in the row → `Strict` returned; the log entry does not contain the JSON.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 5.5 and 6: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `git grep -n 'security-policy' src/FamilyHome.Server` → no route (no endpoint in this package).

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and says that development databases must be recreated.

### Owner verification
None before merging (no visible change).

## Stop conditions (in addition to `work/README.md`)
- A row of the Kap. 5.5 table cannot be ordered from strict to comfortable (ask how `IsRelaxationOf` should treat it).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
