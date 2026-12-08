---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/74a8edc6-initial-ef-migration, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [bdaac85e, 4edddacd, 9ba2be17, 8c4ea6e1, 1536555c, a29a88cf, 9077508f, d631cbed, 60993fe4]
requires: []
touches:
  - src/FamilyHome.Server/Data/DatabaseMigrator.cs
  - src/FamilyHome.Server/Program.cs
  - src/FamilyHome.Server/FamilyHome.Server.csproj
  - docs/SPEZIFIKATION.md
  - docs/SICHERHEIT.md
  - CLAUDE.md
base: e3c69a4
size: M
security_relevant: true  # schema changes in production from now on
---

# Initial EF Core migration; migrations from now on

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Before the first release, the schema is created by an EF Core migration instead of `EnsureCreated`, and every later
model change comes with a migration that is backwards compatible (expand/contract, `docs/SICHERHEIT.md` Kap. 5.2).

## Read first
- `src/FamilyHome.Server/Data/DatabaseMigrator.cs` (`TODO Phase 1: replace EnsureCreated by EF migrations before the first
  release`), `Program.cs` (the development `EnsureCreatedAsync`), the `migrate` command (0953631b) and the role grants.
- `docs/SICHERHEIT.md` Kap. 2.3 (roles), 5.2 (expand/contract).

## Background and decisions
- **Why this late:** until now many packages changed the model in parallel; a migration snapshot would have conflicted
  in every PR. This package runs **last** in Phase 1 (its `depends_on` are the last model-changing packages; it must
  also wait until **no other package is in progress**, which the claiming rule for `touches` does not catch — check it by
  hand: `grep -l 'status: in-progress' work/wp-*.md` → no output).
- **Tooling:** `dotnet-ef` as a local tool (`.config/dotnet-tools.json`, version matching EF Core 10), pinned; no global
  install. Migrations in `src/FamilyHome.Server/Data/Migrations/`.
- **Initial migration** `Initial` created from the current model; the `migrate` command calls `Database.MigrateAsync`
  (as the migrator role), then the existing grants and the `REVOKE` on `AuditLog`. The development path in `Program.cs`
  also migrates (no more `EnsureCreated` anywhere; the test factory may keep `EnsureCreated` for SQLite in-memory tests).
- **Rule for later packages** (into `CLAUDE.md` "Konventionen" and `work/README.md` authoring rules, one sentence each):
  every model change adds a migration in the same PR; migrations must be expand-only within a release (no drop/rename of
  columns that the previous image uses; contract in a later release); a CI check verifies the model and the migrations
  are in sync (`dotnet ef migrations has-pending-model-changes`, EF 8+).
- **CI:** add that check to `ci.yml`.

## Out of scope
- Data migrations of existing development databases (they are recreated once more).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`CLAUDE.md`: only the one sentence; docs: only Kap. 5.2 "Ist" text)
- `src/FamilyHome.Server/Data/Migrations/*` (generated), `.config/dotnet-tools.json`, `.github/workflows/ci.yml` (only the
  pending-changes check), `work/README.md` (only the one authoring sentence)
- `tests/FamilyHome.Server.Tests/MigrationTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (all `depends_on` archived) **and** no package is in progress.
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'EnsureCreatedAsync' src/FamilyHome.Server/Data/DatabaseMigrator.cs` → `1`.

## Steps

### Step 1: Tooling and initial migration
- Do: local tool, `dotnet ef migrations add Initial`, `MigrateAsync` in the migrator and dev path.
- Check: `docker compose` dev stack from an empty database: `migrate` succeeds, the server starts.

### Step 2: Tests and CI
- Do: `MigrationTests` (PostgreSQL via the dev database service, as the other PostgreSQL tests do, or Testcontainers if
  the project already uses it): migrate an empty database, then `has-pending-model-changes` false.
- Check: tests pass; `scripts/security-gate.sh` → green.

### Step 3: Rules and documentation
- Do: `CLAUDE.md`, `work/README.md`, `docs/SICHERHEIT.md` Kap. 5.2.
- Check: `git grep -n 'TODO Phase 1: replace EnsureCreated'` → no output.

## Tests
`MigrationTests` as described.

## Documentation to update
- `docs/SICHERHEIT.md`, `CLAUDE.md`, `work/README.md`: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and says that development databases and the test server's database must be
      recreated once more (the test server holds no real data yet — confirm with the owner before merging).

### Owner verification
Test server: back up (if anything matters), recreate the database volume, `sudo ./update.sh`.

## Stop conditions (in addition to `work/README.md`)
- Another package is in progress (wait; do not start).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
