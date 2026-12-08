---
status: done             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch: wp/0953631b-db-roles-migrate # wp/0953631b-db-roles-migrate, filled in when claiming
assignee: Claude Opus 5.5 # name/model of the worker, filled in when claiming
depends_on: []
requires: []
touches:
  - deploy/docker-compose.yml
  - deploy/.env.example
  - src/FamilyHome.Server/Program.cs
  - .github/workflows/ci.yml
base: c4aac23
size: M
security_relevant: true  # database privileges, deployment, CI
---

# Separate database roles and a one-shot `migrate` command

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Today production has two gaps: `deploy/docker-compose.yml` connects as `familyhome_app`, but nothing creates that role;
and nothing creates the schema either, because `EnsureCreated` only runs in `Development`. After this package an init
script of the database container creates a migrator role (owns the schema, the only role with DDL rights) and an app
role (DML only); a one-shot `migrate` command creates the schema with the migrator connection before the server starts;
the server never holds DDL rights or the migrator password; and `familyhome_app` cannot change or delete audit entries.

Background: security audit of 2026-12-03 (finding M6), threat model rows 22 and 34, `docs/SICHERHEIT.md` Kap. 2.3,
`docs/SPEZIFIKATION.md` Kap. 3. The tamper-evident audit chain follows in work package c3d5d6cb.

## Read first
- `docs/SICHERHEIT.md` Kap. 2.3 (database roles).
- `deploy/docker-compose.yml` (services `db` and `server`, the `x-hardening` anchor, the header comment) and `deploy/.env.example`.
- `src/FamilyHome.Server/Program.cs`: the `--healthcheck` command mode (the pattern for new command modes) and the
  `EnsureCreatedAsync` call in `Development`.
- `.github/workflows/ci.yml`, job `build-test`.
- The documentation of the official `postgres` image on `/docker-entrypoint-initdb.d` (runs only on an empty data volume).

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Init scripts** in a new directory `deploy/db-init/`, mounted read-only to `/docker-entrypoint-initdb.d` of `db`.
  There is no production installation yet, so no upgrade path is needed.
  - `10-roles.sql`: plain SQL (no psql meta commands, so the test can run it with Npgsql), idempotent (roles created in
    `DO` blocks only if missing). It:
    1. creates `familyhome_migrator` and `familyhome_app`, both with `LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS`;
    2. on the current database (`format()` with `current_database()`): revokes everything from `PUBLIC`, grants
       `CONNECT` to both roles;
    3. schema `public`: owner `familyhome_migrator`, all rights revoked from `PUBLIC`, `USAGE` for `familyhome_app`;
    4. default privileges for objects the migrator creates: `SELECT, INSERT, UPDATE, DELETE` on tables and
       `USAGE, SELECT` on sequences for `familyhome_app`.
  - `20-role-passwords.sh`: POSIX `sh` with `set -eu`. It reads `POSTGRES_MIGRATOR_PASSWORD` and
    `POSTGRES_APP_PASSWORD`, fails if either is empty, and sets both passwords via
    `psql -v ON_ERROR_STOP=1 -v app_pw=… -v mig_pw=…` with `ALTER ROLE … PASSWORD :'app_pw'` (psql quotes the values).
    It never echoes a password.
  - The owner role (the image's superuser) stays for `pg_dump` in `update.sh` and is used by nothing else.
- **`migrate` command:** `dotnet FamilyHome.Server.dll migrate`, a command mode in `Program.cs` placed like
  `--healthcheck`, before the web host is built. Logic in `src/FamilyHome.Server/Data/DatabaseMigrator.cs`,
  `public static Task<int> RunAsync(string connectionString, CancellationToken ct)`:
  1. reads `ConnectionStrings:FamilyHomeMigrator` (configuration and environment); missing → exit code 2 with a clear message;
  2. builds the `DbContextOptions` for Npgsql directly, without DI;
  3. `EnsureCreatedAsync`;
  4. on every run: `REVOKE UPDATE, DELETE, TRUNCATE ON "AuditLog" FROM familyhome_app`, so this holds after future
     schema changes too; the SQL lives in a public constant `DatabaseMigrator.AuditLogRevokeSql`, reused by the test;
  5. exit code 0.
  `EnsureCreated` stays until EF migrations are introduced (a separate package before the first release; mention it in
  the PR). `Program.cs` keeps `EnsureCreatedAsync` for `Development` only.
- **Compose:**
  - `db`: the init mount and both password variables (required, same `:?` pattern as the existing ones).
  - new service `migrate`: same image `${FAMILYHOME_IMAGE}`, `command: ["migrate"]`, the `x-hardening` anchor,
    `restart: "no"`, only network `backend`, depends on `db` with `service_healthy`, and as its only environment variable
    `ConnectionStrings__FamilyHomeMigrator` with `Username=familyhome_migrator;Password=${POSTGRES_MIGRATOR_PASSWORD:?POSTGRES_MIGRATOR_PASSWORD fehlt}`
    (rest of the connection string like the server's).
  - `server` additionally depends on `migrate` with `condition: service_completed_successfully`.
  - Remove the comment `# TODO Phase 0: Init-Skript legt familyhome_app (nur DML) und familyhome_migrator an`.
  - `update.sh` does not change: `docker compose up -d server` starts `migrate` first because of the dependency.
- **`.env.example`:** add `POSTGRES_MIGRATOR_PASSWORD=change-me` next to the other passwords.
- **CI:** the `build-test` job gets a `postgres` service (same image and digest as `deploy/docker-compose.yml`,
  `POSTGRES_PASSWORD: ci-only-not-secret` with a comment that this is a throwaway value for an ephemeral CI database and
  not a secret, because a service container starts before any step; a `pg_isready` health check) and the environment
  variables `FAMILYHOME_TEST_POSTGRES` (connection string to it) and `FAMILYHOME_TEST_POSTGRES_REQUIRED=1`.

## Out of scope
- EF migrations, expand/contract, database rollback.
- The audit chain (c3d5d6cb).
- Database roles in the DevContainer (dev keeps the superuser).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`Program.cs` only the `migrate` command mode)
- `deploy/db-init/10-roles.sql` (new), `deploy/db-init/20-role-passwords.sh` (new)
- `src/FamilyHome.Server/Data/DatabaseMigrator.cs` (new)
- `tests/FamilyHome.Server.Tests/DatabaseRoleTests.cs` (new)
- `tests/FamilyHome.Server.Tests/FamilyHome.Server.Tests.csproj` and its lock file, only if the test needs an explicit
  `Npgsql` reference (already pulled in by the server project; no new entry in `Directory.Packages.props`)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met.
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'TODO Phase 0: Init-Skript legt familyhome_app' deploy/docker-compose.yml` → `1`;
      `grep -c 'args.Contains("--healthcheck")' src/FamilyHome.Server/Program.cs` → `1`;
      `grep -c 'POSTGRES_APP_PASSWORD' deploy/.env.example` → `1`.
- [ ] The DevContainer database is reachable: `pg_isready -h db` or a connection with the dev connection string works.

## Steps

### Step 1: Init scripts
- Do: `10-roles.sql` and `20-role-passwords.sh` as decided.
- Check: `shellcheck deploy/db-init/20-role-passwords.sh` → no output;
  `grep -rniE "password *'|password *=" deploy/db-init` shows no literal password.

### Step 2: `migrate` command
- Do: `DatabaseMigrator` and the command mode as decided.
- Check: `dotnet run --project src/FamilyHome.Server -- migrate` without the connection string → exit code 2 and the message.

### Step 3: Role test against PostgreSQL
- Do: `DatabaseRoleTests` as below, and the CI changes.
- Check: `FAMILYHOME_TEST_POSTGRES="Host=db;Username=familyhome;Password=familyhome;Database=postgres" dotnet test --project tests/FamilyHome.Server.Tests`
  runs the role tests (not skipped) and they are green.

### Step 4: Compose and `.env.example`
- Do: as decided.
- Check: `grep -n 'migrate\|db-init\|MIGRATOR' deploy/docker-compose.yml` shows the service, the mount, the variable and
  the dependency; there is no Docker in the DevContainer, so `docker compose config` is checked by the owner.

## Tests
`tests/FamilyHome.Server.Tests/DatabaseRoleTests.cs`:
- Setup: read the admin connection string from `FAMILYHOME_TEST_POSTGRES`. If it is missing, call `Assert.Skip(…)` with a
  clear message, **unless** `FAMILYHOME_TEST_POSTGRES_REQUIRED=1`; then fail. Create a fresh database
  `fh_roles_<random hex>`, run `deploy/db-init/10-roles.sql` in it (read from the repository), set random test passwords
  for both roles via `ALTER ROLE … PASSWORD` with parameters (never logged), run `DatabaseMigrator.RunAsync` with the
  migrator connection. Teardown drops the database.
- positive: as `familyhome_app`, `INSERT` and `SELECT` on `"AuditLog"` work and `UPDATE` on `"Accounts"` works; running
  `DatabaseMigrator.RunAsync` a second time succeeds; running `10-roles.sql` a second time succeeds.
- negative: as `familyhome_app`, `UPDATE`, `DELETE` and `TRUNCATE` on `"AuditLog"` fail with SQL state `42501`;
  `CREATE TABLE x(id int)` fails with `42501`; `DROP TABLE "Accounts"` fails with `42501` or `42P01` and never succeeds.

## Documentation to update
- `deploy/docker-compose.yml` header comment: one line that `migrate` runs before the server and uses its own password.
- none in `docs/`: Kap. 2.3 already describes the roles.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] The role tests ran against PostgreSQL in the DevContainer and in CI (not skipped).

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and mentions: self-hosters need `POSTGRES_MIGRATOR_PASSWORD` in `.env`; the
      init script only runs on an empty data volume; EF migrations are the follow-up before the first release.

### Owner verification
- On a machine with Docker: `docker compose -f deploy/docker-compose.yml config` with a dummy `.env` (all variables of
  `.env.example` filled) renders without errors and shows `server` depending on `migrate` with
  `service_completed_successfully`.

## Stop conditions (in addition to `work/README.md`)
- `EnsureCreated` as `familyhome_migrator` fails because of rights the decided grants do not cover.
- The app needs a privilege that is not in the decided grants.

## Log (filled in by the worker)
- Status history:
  - 2026-12-07 in-progress Claude Opus 5.5
  - 2026-12-07 in-review Claude Opus 5.5
  - 2026-12-08 done owner (PR #72 merged; archived afterwards on work-package-management)
- Assignee and model: Claude Opus 5.5 (claude-opus-5-5), Claude Code in the DevContainer
- PR: https://github.com/relexx/family-home/pull/72
- Time spent: about 45 minutes
- Output of the checks (shortened):
  - Claiming: status open, no deps, no branch, no PR, nothing in progress with overlapping `touches`; anchors → `1`,
    `1`, `1`; `pg_isready -h db` → accepting connections.
  - Step 1: `shellcheck deploy/db-init/20-role-passwords.sh` → no output; password grep → no output.
  - Step 2: `dotnet run --project src/FamilyHome.Server -- migrate` without the connection string → exit 2,
    "migrate: connection string 'FamilyHomeMigrator' is missing (environment variable ConnectionStrings__FamilyHomeMigrator)."
  - Step 3: with `FAMILYHOME_TEST_POSTGRES=…db…` → 22 passed, 0 skipped (7 role tests); without it → 7 skipped; with
    `FAMILYHOME_TEST_POSTGRES_REQUIRED=1` and no database → 7 failed. No `fh_roles_*` database left afterwards.
    `actionlint` and `zizmor` on `ci.yml` → no findings.
  - Step 4: the grep shows the service, the mount, both variables and the dependency.
  - Completion: `scripts/security-gate.sh` → "Security Gate bestanden." (the gate runs without
    `FAMILYHOME_TEST_POSTGRES`, so the role tests are skipped there; they ran separately, see step 3); diff lists only
    allowed files; all commits signed and signed off.
- Role tests in CI: PR #72, job "Build (Analyzer = Fehler), Format, Audit, Test": Server tests "total: 22, succeeded: 22,
  skipped: 0", i.e. the 7 role tests ran against the CI PostgreSQL service.
- Checks not run, with reason:
  - `docker compose config` (no Docker in the DevContainer): owner verification.
- Questions to the owner: none
- Deviations/observations:
  - **Mutation check:** without the `REVOKE` in `DatabaseMigrator`, the UPDATE and DELETE tests on `"AuditLog"` fail
    (TRUNCATE stays blocked anyway, the default privileges never grant it).
  - `20-role-passwords.sh` tested against the dev cluster with a password containing `'`, `"`, `$` and `;`: the app role
    can log in with it; with an empty variable the script exits 1. Afterwards the role tests set random passwords again.
  - Roles are cluster-wide: running the role tests creates `familyhome_migrator` and `familyhome_app` in the dev
    cluster (with random passwords); dev itself keeps the superuser, as decided.
  - `ExecuteSqlRawAsync` is banned (RS0030). The revoke runs via `ExecuteSqlAsync(FormattableStringFactory.Create(AuditLogRevokeSql))`:
    a constant without arguments, so nothing is interpolated.
  - `ALTER ROLE` accepts no bind parameters. The test passes each password as a parameter to `set_config` and lets a
    `DO` block read it with `current_setting(…)`, so a password never appears in SQL text.
  - Program.cs reads `ConnectionStrings:FamilyHomeMigrator` from `appsettings.json` and the environment and passes it
    to `RunAsync(string, CancellationToken)`; `RunAsync` returns 2 for an empty value.
  - The psql `-v` values in `20-role-passwords.sh` are visible in the process list of the db container for the moment
    the init script runs (only on first start, inside the container). As decided; noted for completeness.
