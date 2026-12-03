---
status: open             # open | in-progress | blocked | in-review | done (only the owner sets done)
branch:                  # wp/0953631b-db-roles-audit-log, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: []
security_relevant: true  # database privileges, audit log integrity, deployment
---

# Separate database roles, a one-shot `migrate` command and a tamper-evident audit log

## Language
Everything written into the repo is English: code, string literals, comments, documentation, commit messages, PR texts
and the log below. This also applies where surrounding files are still German. This package adds no UI texts.

## Goal
Today, production has two gaps:
- `deploy/docker-compose.yml` connects as `familyhome_app`, but nothing creates that role.
- Nothing creates the schema either: `EnsureCreated` only runs in `Development`.
- `docs/SICHERHEIT.md` Kap. 2.3 promises separate roles and an append-only audit log; neither exists.

After this package:
- An init script of the database container creates the roles:
  - `familyhome_migrator` owns the schema and is the only role with DDL rights;
  - `familyhome_app` has DML rights only.
- A one-shot `migrate` command creates the schema with the migrator connection. It runs before the server on every start; the server never holds DDL rights or the migrator password.
- `familyhome_app` cannot `UPDATE`, `DELETE` or `TRUNCATE` the audit log.
- Audit entries are written only through a new `AuditTrail` service. It chains them with an HMAC, so changes made directly in the database (backup, migrator, owner) can be detected.

Background: security audit of 2026-12-03 (finding M6), threat model rows 22 and 34, `docs/SICHERHEIT.md` Kap. 2.3, `docs/SPEZIFIKATION.md` Kap. 3.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.

### Roles (init script)
- Directory `deploy/db-init/`, mounted read-only to `/docker-entrypoint-initdb.d` of the `db` service. The postgres image runs it only when it initialises an empty data volume. There is no production installation yet, so no upgrade path is needed.
- `deploy/db-init/10-roles.sql` is plain SQL (no psql meta commands), so that the test can run it with Npgsql. It is idempotent: roles are created in `DO` blocks only if missing. It does the following:
  1. Creates the roles:
     - `familyhome_migrator`: `LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS`;
     - `familyhome_app`: the same attributes.
  2. Database access, via `format()` with `current_database()`:
     - `REVOKE ALL ON DATABASE <current> FROM PUBLIC`;
     - `GRANT CONNECT ON DATABASE <current> TO familyhome_migrator, familyhome_app`.
  3. Schema `public`:
     - `ALTER SCHEMA public OWNER TO familyhome_migrator`;
     - `REVOKE ALL ON SCHEMA public FROM PUBLIC`;
     - `GRANT USAGE ON SCHEMA public TO familyhome_app`.
  4. Default privileges for objects the migrator will create:
     - `ALTER DEFAULT PRIVILEGES FOR ROLE familyhome_migrator IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO familyhome_app`;
     - `… GRANT USAGE, SELECT ON SEQUENCES TO familyhome_app`.
- `deploy/db-init/20-role-passwords.sh` (POSIX `sh`, `set -eu`) sets both passwords:
  - it reads them from `POSTGRES_MIGRATOR_PASSWORD` and `POSTGRES_APP_PASSWORD`;
  - it calls `psql -v ON_ERROR_STOP=1 -v app_pw="$POSTGRES_APP_PASSWORD" -v mig_pw="$POSTGRES_MIGRATOR_PASSWORD"` with `ALTER ROLE … PASSWORD :'app_pw'`, so psql quotes the values;
  - it never echoes a password and fails if either variable is empty.
- The owner role `familyhome_owner` (the image's superuser) stays for `pg_dump` in `update.sh` and is used by nothing else.

### `migrate` command
- `dotnet FamilyHome.Server.dll migrate` is a command mode in `Program.cs`, placed like `--healthcheck` before the web host is built.
  1. It reads the connection string `ConnectionStrings:FamilyHomeMigrator` from configuration and environment variables, and fails with exit code 2 and a clear message if it is missing.
  2. It builds `DbContextOptions` for Npgsql directly, without DI.
  3. It calls `EnsureCreatedAsync`.
  4. It then runs `REVOKE UPDATE, DELETE, TRUNCATE ON "AuditLog" FROM familyhome_app`, on every run, so that this is enforced even after future schema changes.
  5. It exits with 0.
- The SQL from step 4 lives in a public constant `DatabaseMigrator.AuditLogRevokeSql`, which the test reuses. The logic lives in `src/FamilyHome.Server/Data/DatabaseMigrator.cs` (`static Task<int> RunAsync(string connectionString, CancellationToken ct)`).
- `EnsureCreated` stays until EF migrations are introduced. Introducing them is a separate package before the first release; mention it in the PR as a follow-up.
- Compose:
  - a new service `migrate` uses the same image `${FAMILYHOME_IMAGE}`, with `command: ["migrate"]` and the `x-hardening` anchor, but `restart: "no"`;
  - its only network is `backend`, and it depends on `db` being `service_healthy`;
  - its only environment variable is `ConnectionStrings__FamilyHomeMigrator` with `Username=familyhome_migrator;Password=${POSTGRES_MIGRATOR_PASSWORD:?POSTGRES_MIGRATOR_PASSWORD fehlt}`;
  - `server` additionally depends on `migrate` with `condition: service_completed_successfully`;
  - `update.sh` does not change: `docker compose up -d server` starts `migrate` first because of that dependency.
- `Program.cs` keeps `EnsureCreatedAsync` for `Development` only (dev database user is the DevContainer superuser).

### Tamper-evident audit log (`AuditTrail`)
- New entity `AuditChainHead`, a singleton row like `SequenceCounter`:
  - `Id = 1`;
  - `LastIndex long`;
  - `LastMac byte[32]`;
  - `KeyProtected string`: the HMAC key, protected with Data Protection;
  - `CreatedAt`.
- `AuditLogEntry` gets:
  - `ChainIndex long`, unique index, starting at 1;
  - `Mac byte[]`, 32 bytes.
- The HMAC key:
  - is 32 random bytes from `RandomNumberGenerator`;
  - is created lazily with the head row on the first append;
  - is protected with `IDataProtectionProvider.CreateProtector("FamilyHome.AuditChain.v1")`.
  - Someone with database access only (a leaked backup, the migrator or owner role) cannot recompute valid MACs, because the Data Protection keys live in the server's volume.
- `src/FamilyHome.Server/Data/AuditTrail.cs`, registered as scoped:
  - `Task AppendAsync(string action, Guid? accountId, Guid? deviceId, string? details, CancellationToken ct)`
    - It runs in the caller's transaction if there is one, otherwise in its own.
    - On PostgreSQL it locks the head row with `SELECT … FOR UPDATE` (raw SQL, only if `Database.IsNpgsql()`). SQLite (tests) serialises writes itself.
    - It sets `At` from `TimeProvider`, `ChainIndex = LastIndex + 1` and `Mac = HMAC-SHA256(key, encoding)`, then updates the head row and saves.
  - `Task<long?> VerifyAsync(CancellationToken ct)`
    - It walks all entries ordered by `ChainIndex` and returns the first `ChainIndex` whose MAC does not match or whose index is not the previous index + 1.
    - It also checks that the last entry equals the head row (`LastIndex`, `LastMac`).
    - It returns `null` if everything matches. Compare MACs with `CryptographicOperations.FixedTimeEquals`.
- **Canonical encoding** (big-endian, length-prefixed, no JSON). The MAC is computed over:
  1. the previous MAC (32 bytes; 32 zero bytes for index 1);
  2. `ChainIndex` (int64);
  3. `At.UtcTicks` (int64);
  4. `AccountId`: one presence byte (0/1), then 16 bytes `Guid.TryWriteBytes(span, bigEndian: true, out _)` if present;
  5. `DeviceId`, encoded the same way;
  6. `Action`: uint32 byte length, then UTF-8;
  7. `Details`: a presence byte, then uint32 length and UTF-8 if present.
- **Limits** (validated in `AppendAsync`, `ArgumentException` otherwise):
  - `Action`: 1–64 characters of `[a-z0-9.-]`;
  - `Details`: at most 1024 characters.
- **Known limit:** cutting off the newest entries and resetting the head row to an earlier valid state is not detectable without an external anchor. Step 6 documents it in `docs/THREAT-MODEL.md`; an anchor (for example on the admins' devices) is out of scope.
- New console command `dotnet FamilyHome.Server.dll verify-audit`:
  - runs with the normal app connection and Data Protection, as a minimal host without Kestrel;
  - prints `audit chain ok (<n> entries)` with exit code 0, or `audit chain broken at <index>` with exit code 1.
  - Self-hosters run it with `docker compose run --rm server verify-audit`; add that line to the comment block at the top of `deploy/docker-compose.yml`.
- From now on, audit entries are written only through `AuditTrail`; `db.AuditLog.Add` outside `AuditTrail` is forbidden. Enforce this with a test that searches the server sources for `AuditLog.Add` (only `AuditTrail.cs` may match).

## Out of scope
- EF migrations, expand/contract, rollback of the database (follow-up before the first release).
- An external anchor for the audit chain, the audit log UI or endpoint, retention (security policy).
- Writing actual audit events: the packages for passkeys, device renewal and enrollment do that through `AuditTrail`.
- The DevContainer database roles (dev keeps the superuser).

## Allowed files
Only these files may be changed or created in the PR (plus this work package file itself):
- `deploy/db-init/10-roles.sql` (new), `deploy/db-init/20-role-passwords.sh` (new)
- `deploy/docker-compose.yml` (only: `db` init mount and password variables, the `migrate` service, `server.depends_on`, the header comment; remove the comment `TODO Phase 0: Init-Skript …`)
- `deploy/.env.example` (only: `POSTGRES_MIGRATOR_PASSWORD=change-me`)
- `src/FamilyHome.Server/Program.cs` (only: the `migrate` and `verify-audit` command modes, `AuditTrail` registration)
- `src/FamilyHome.Server/Data/FamilyHomeDbContext.cs` (only: `AuditChainHead`, the two new `AuditLogEntry` fields, their model configuration)
- `src/FamilyHome.Server/Data/DatabaseMigrator.cs` (new), `src/FamilyHome.Server/Data/AuditTrail.cs` (new)
- `tests/FamilyHome.Server.Tests/AuditTrailTests.cs` (new), `tests/FamilyHome.Server.Tests/DatabaseRoleTests.cs` (new)
- `tests/FamilyHome.Server.Tests/FamilyHome.Server.Tests.csproj` and its lock file (only if the PostgreSQL test needs a package reference to `Npgsql`, which the server project already pulls in; no new package in `Directory.Packages.props`)
- `.github/workflows/ci.yml` (only: a `postgres` service for the test job and the two environment variables below)
- `docs/THREAT-MODEL.md` (only: the known limit of the audit chain)

If anything else has to change → **stop** (see below).

## Preconditions
- [ ] All packages listed in `depends_on` are in `work/archive/`.
- [ ] Work happens in the DevContainer, `main` is up to date (`git switch main && git pull --ff-only`).
- [ ] `scripts/security-gate.sh` is green on `main` before you start.

## Claiming
1. `git fetch origin --prune`
2. Check whether the branch already exists: `git branch -a --list "*wp/0953631b*"`, and also `gh pr list --state all --head wp/0953631b-db-roles-audit-log`.
   (Do not search for the work ID in PR texts: the PR that created the package mentions it too.)
   If either finds something, or `status` is not `open` → **do not start**, tell the owner.
3. `git switch -c wp/0953631b-db-roles-audit-log`
4. In the front matter, set `status: in-progress` and fill in `branch` and `assignee`.
5. `git commit -s -am "WP 0953631b: claimed"` and `git push -u origin HEAD`. Only the pushed branch counts as a claim.

## Steps

### Step 1: Init scripts
- Do: write `10-roles.sql` and `20-role-passwords.sh` as decided.
- Check: ShellCheck green for the shell script.

### Step 2: Entities and `AuditTrail`
- Do: add the entity changes and `AuditTrail` as decided. Register `AuditTrail` as scoped in `Program.cs`.
- Do: `AuditTrailTests` (SQLite via `TestServerFactory` or a plain `DbContext`, ephemeral Data Protection provider, `FakeTimeProvider` if the test project already has it, otherwise a small fixed `TimeProvider`):
  - **positive:**
    - three appends give `ChainIndex` 1, 2, 3, and `VerifyAsync` returns `null`;
    - the head row matches the last entry;
    - the key is stored protected, not as raw bytes (`KeyProtected` is not 44 characters of Base64 of 32 bytes in plain).
  - **negative** (each modification made directly through the `DbContext`, bypassing `AuditTrail`):
    - changing `Action` of entry 2 → `VerifyAsync` returns 2;
    - changing `Details` of entry 1 → 1;
    - deleting entry 2 → 3 (index gap);
    - swapping the MACs of entries 2 and 3 → 2;
    - setting the head row's `LastMac` to that of entry 2 → reported as broken.
  - **limits:** an empty action, an action with an upper-case letter or a space, and `Details` of 1025 characters → `ArgumentException`, and nothing is written.
  - **encoding:** a fixed key and fixed input give a fixed MAC (golden value computed once and written into the test). This guards the encoding against accidental changes.
  - **only path:** a test reads all `*.cs` files under `src/FamilyHome.Server` and finds `AuditLog.Add` only in `Data/AuditTrail.cs`.
- Check: all server tests green.

### Step 3: `migrate` and `verify-audit` commands
- Do: `DatabaseMigrator.RunAsync` and both command modes in `Program.cs`, as decided.
- Check: `dotnet run --project src/FamilyHome.Server -- migrate` without the connection string ends with exit code 2 and the message.

### Step 4: Database role test against PostgreSQL
- Do: `DatabaseRoleTests`:
  - It reads the admin connection string from the environment variable `FAMILYHOME_TEST_POSTGRES`. If it is missing, the test calls `Assert.Skip(...)` with a clear message, **unless** `FAMILYHOME_TEST_POSTGRES_REQUIRED=1` is set; then it fails.
  - Setup:
    1. create a fresh database `fh_roles_<random hex>`;
    2. run `deploy/db-init/10-roles.sql` in it (read from the repository);
    3. set test passwords for both roles via `ALTER ROLE … PASSWORD` with Npgsql parameters (random per run, never logged);
    4. run `DatabaseMigrator.RunAsync` with the migrator connection.
  - Teardown: drop the database.
  - Assert as `familyhome_app`:
    - `INSERT` and `SELECT` on `"AuditLog"` work;
    - `UPDATE`, `DELETE` and `TRUNCATE` on `"AuditLog"` fail with SQL state `42501`;
    - `UPDATE` on `"Accounts"` works;
    - `CREATE TABLE x(id int)` fails with `42501`;
    - `DROP TABLE "Accounts"` fails with `42501` or `42P01`, never succeeds.
  - Assert as `familyhome_migrator`: running `DatabaseMigrator.RunAsync` a second time succeeds (idempotent).
  - Running `10-roles.sql` a second time succeeds (idempotent).
- Do: in `ci.yml`, give the job that runs the server tests:
  - a `postgres` service:
    - same image and digest as `deploy/docker-compose.yml`;
    - `POSTGRES_PASSWORD: ci-only-not-secret`, with a comment that this is a throwaway value for an ephemeral CI database and not a secret (a service container starts before any step, so a generated value is not possible);
    - a `pg_isready` health check;
  - `FAMILYHOME_TEST_POSTGRES` pointing to it;
  - `FAMILYHOME_TEST_POSTGRES_REQUIRED=1`.
- Check: in the DevContainer, `FAMILYHOME_TEST_POSTGRES="Host=db;Username=familyhome;Password=familyhome;Database=postgres" dotnet test --project tests/FamilyHome.Server.Tests` runs the role test (not skipped) and is green. On the PR, the CI job runs it and it is green.

### Step 5: Compose
- Do: the compose and `.env.example` changes as decided.
- Check: `docker compose -f deploy/docker-compose.yml config` with a dummy `.env` (all variables of `.env.example` filled with dummy values) renders without errors and shows `server` depending on `migrate` with `service_completed_successfully`. If Docker is not available in your environment, report this check as "not run".

### Step 6: Threat model
- Do: in `docs/THREAT-MODEL.md`, add the known limit of the audit chain (tail truncation with a reset head row is not detectable without an external anchor; mitigation "external anchor", phase "open") as a new row with the next free number.

## Checks (before the PR, all must pass)
- [ ] `scripts/security-gate.sh` is green.
- [ ] The role test ran against PostgreSQL (in the DevContainer and in CI), not skipped.
- [ ] `grep -rn "AuditLog.Add" src` → only `src/FamilyHome.Server/Data/AuditTrail.cs`.
- [ ] `grep -rn "PASSWORD\|Password" deploy/db-init` shows no literal password.
- [ ] `git diff --name-only origin/main...HEAD` lists only allowed files.
- [ ] Every commit is signed: `for c in $(git rev-list origin/main..HEAD); do git cat-file -p "$c" | grep -q 'BEGIN SSH SIGNATURE' || echo "UNSIGNED $c"; done` → no output. After pushing, the PR shows every commit as "Verified".

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and mentions:
  - that self-hosters need `POSTGRES_MIGRATOR_PASSWORD` in `.env`;
  - that the init script only runs on an empty data volume;
  - that EF migrations are the follow-up before the first release;
  - the known limit of the audit chain.

## Stop conditions
If any of the following happens, **stop immediately**: set `status: blocked`, write what you found into the log and ask the owner. Do not improvise, weaken or suppress anything:
- A commit cannot be signed. Never disable signing (`--no-gpg-sign`, `-c commit.gpgsign=false`).
- A check cannot really run in your environment. Report it as "not run" with the reason; never report it as green.
- A change outside the allowed files would be needed.
- `EnsureCreated` as `familyhome_migrator` fails because of missing rights that the decided grants do not cover.
- The app needs a privilege that is not in the decided grants (for example on a sequence or for `FOR UPDATE`).
- A command gives a different result than expected.

## Completion by the worker
1. Fill in the log, set `status: in-review`.
2. Commit with `git commit -s`, push, open a PR against `main` that references this file. Mark the PR as security-relevant.
   Fill in the PR template (`.github/pull_request_template.md`) completely; a list of commits is not a description.
3. Do not merge it yourself.

## Acceptance by the owner
On the PR branch: set `status: done`, `git mv work/wp-0953631b-db-roles-audit-log.md work/archive/`, then squash-merge.

## Log (filled in by the worker)
- Date/assignee:
- PR:
- Output of the checks (shortened):
- Deviations/observations:
