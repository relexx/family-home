---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/c3d5d6cb-audit-trail, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [0953631b]   # Program.cs command modes and compose header next to `migrate`; REVOKE on AuditLog
requires: []
touches:
  - src/FamilyHome.Server/Program.cs
  - src/FamilyHome.Server/Data/FamilyHomeDbContext.cs
  - deploy/docker-compose.yml
  - docs/THREAT-MODEL.md
base: c4aac23
size: M
security_relevant: true  # audit log integrity, cryptography (HMAC), Data Protection keys
---

# Tamper-evident audit log (`AuditTrail`)

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Audit entries are written only through a new `AuditTrail` service. It chains them with an HMAC, so that changes made
directly in the database (a leaked backup, the migrator or owner role) can be detected. A console command checks the chain.

Background: security audit of 2026-12-03 (finding M6), threat model rows 22 and 34, `docs/SICHERHEIT.md` Kap. 2.3.

## Read first
- `src/FamilyHome.Server/Data/FamilyHomeDbContext.cs`: `AuditLogEntry`, the singleton row `SequenceCounter` (pattern for
  the chain head), and how the CA key is protected with Data Protection (`CertificateAuthorityProvider`).
- `src/FamilyHome.Server/Program.cs`: the command modes `--healthcheck` and `migrate` (from 0953631b).
- `src/FamilyHome.Server/Data/DatabaseMigrator.cs` (from 0953631b): the `REVOKE` on `"AuditLog"`.
- `docs/THREAT-MODEL.md`: row format and numbering.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Chain head:** new entity `AuditChainHead`, a singleton row like `SequenceCounter`: `Id = 1`, `long LastIndex`,
  `byte[] LastMac` (32 bytes), `string KeyProtected`, `DateTimeOffset CreatedAt`.
- **Entries:** `AuditLogEntry` gets `long ChainIndex` (unique index, starting at 1) and `byte[] Mac` (32 bytes).
- **Key:** 32 random bytes from `RandomNumberGenerator`, created lazily with the head row on the first append,
  protected with `IDataProtectionProvider.CreateProtector("FamilyHome.AuditChain.v1")`. Someone with database access only
  cannot recompute valid MACs, because the Data Protection keys live in the server's volume.
- **Service** `src/FamilyHome.Server/Data/AuditTrail.cs`, registered as scoped:
  - `Task AppendAsync(string action, Guid? accountId, Guid? deviceId, string? details, CancellationToken ct)`: runs in
    the caller's transaction if there is one, otherwise in its own. On PostgreSQL it locks the head row with
    `SELECT … FOR UPDATE` (raw SQL, only if `Database.IsNpgsql()`); SQLite (tests) serialises writes itself. It sets `At`
    from `TimeProvider`, `ChainIndex = LastIndex + 1` and `Mac = HMAC-SHA256(key, encoding)`, updates the head row and saves.
  - `Task<long?> VerifyAsync(CancellationToken ct)`: walks all entries ordered by `ChainIndex`, returns the first index
    whose MAC does not match or whose index is not the previous + 1, also checks that the last entry equals the head row
    (`LastIndex`, `LastMac`), and returns `null` if everything matches. MACs are compared with
    `CryptographicOperations.FixedTimeEquals`.
- **Canonical encoding** (big-endian, length-prefixed, no JSON). The MAC is computed over, in this order:
  1. the previous MAC (32 bytes; 32 zero bytes for index 1);
  2. `ChainIndex` (int64);
  3. `At.UtcTicks` (int64);
  4. `AccountId`: a presence byte (0/1), then 16 bytes from `Guid.TryWriteBytes(span, bigEndian: true, out _)` if present;
  5. `DeviceId`, encoded the same way;
  6. `Action`: uint32 byte length, then UTF-8;
  7. `Details`: a presence byte, then uint32 length and UTF-8 if present.
- **Limits** (validated in `AppendAsync`, `ArgumentException` otherwise, nothing written): `Action` 1–64 characters of
  `[a-z0-9.-]`; `Details` at most 1024 characters.
- **Known limit:** cutting off the newest entries and resetting the head row to an earlier valid state is not detectable
  without an external anchor. It is documented in the threat model; an anchor is out of scope.
- **`verify-audit` command:** `dotnet FamilyHome.Server.dll verify-audit` runs with the normal app connection and Data
  Protection as a minimal host without Kestrel; prints `audit chain ok (<n> entries)` with exit code 0 or
  `audit chain broken at <index>` with exit code 1. Self-hosters run it with `docker compose run --rm server verify-audit`;
  this line goes into the header comment of `deploy/docker-compose.yml`.
- **Only path:** from now on, audit entries are written only through `AuditTrail`; `AuditLog.Add` outside `AuditTrail.cs`
  is forbidden, enforced by a test.

## Out of scope
- An external anchor, the audit log UI or endpoint, retention.
- Writing actual audit events: later packages (passkeys, device renewal, enrollment) do that through `AuditTrail`.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`Program.cs` only the `verify-audit` command mode and the registration;
  `docker-compose.yml` only the header comment; `THREAT-MODEL.md` only the new row and `Stand`)
- `src/FamilyHome.Server/Data/AuditTrail.cs` (new)
- `tests/FamilyHome.Server.Tests/AuditTrailTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (0953631b archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'class AuditLogEntry' src/FamilyHome.Server/Data/FamilyHomeDbContext.cs` → `1`;
      `grep -c 'AuditLogRevokeSql' src/FamilyHome.Server/Data/DatabaseMigrator.cs` → at least `1`;
      `grep -rn 'AuditLog.Add' src` → no output.

## Steps

### Step 1: Entities
- Do: `AuditChainHead` and the two new `AuditLogEntry` fields with their model configuration.
- Check: `dotnet build src/FamilyHome.Server -warnaserror` succeeds.

### Step 2: `AuditTrail`
- Do: the service as decided, registered as scoped in `Program.cs`.
- Check: build succeeds; the tests below are green.

### Step 3: `verify-audit` command and compose comment
- Do: as decided.
- Check: `dotnet run --project src/FamilyHome.Server -- verify-audit` against the DevContainer database prints
  `audit chain ok (0 entries)` (or the current count) and exits 0.

### Step 4: Threat model
- Do: see "Documentation to update".
- Check: the new row has the next free number and the status `open`.

## Tests
`tests/FamilyHome.Server.Tests/AuditTrailTests.cs` (SQLite via `TestServerFactory` or a plain `DbContext`, an ephemeral
Data Protection provider, `FakeTimeProvider` from `Microsoft.Extensions.TimeProvider.Testing`, already referenced):
- positive: three appends give `ChainIndex` 1, 2, 3 and `VerifyAsync` returns `null`; the head row matches the last
  entry; `KeyProtected` is not the plain key (not the 44-character Base64 of 32 bytes).
- negative, each modification made directly through the `DbContext`, bypassing `AuditTrail`: changing `Action` of entry
  2 → `VerifyAsync` returns 2; changing `Details` of entry 1 → 1; deleting entry 2 → 3; swapping the MACs of entries 2
  and 3 → 2; setting the head row's `LastMac` to that of entry 2 → reported as broken.
- limits: an empty action, an action with an upper-case letter or a space, and `Details` of 1025 characters →
  `ArgumentException`, and nothing is written.
- encoding: a fixed key and fixed input give a fixed MAC (golden value computed once and written into the test).
- only path: a test reads all `*.cs` files under `src/FamilyHome.Server` and finds `AuditLog.Add` only in `Data/AuditTrail.cs`.

## Documentation to update
- `docs/THREAT-MODEL.md`: new row with the next free number for the known limit (tail truncation with a reset head row
  is not detectable without an external anchor; mitigation "external anchor"; status `open`), and the `Stand:` date.
- `deploy/docker-compose.yml` header comment: the `verify-audit` line.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `grep -rn 'AuditLog.Add' src` → only `src/FamilyHome.Server/Data/AuditTrail.cs`.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and names the known limit of the chain and the `verify-audit` command.

### Owner verification
None.

## Stop conditions (in addition to `work/README.md`)
- The head row cannot be locked inside the caller's transaction on PostgreSQL.
- `familyhome_app` would need `UPDATE` on `"AuditLog"` for this design (it must not get it).

## Log (filled in by the worker)
- Status history:
- Assignee and model:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
