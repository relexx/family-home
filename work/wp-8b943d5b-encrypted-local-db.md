---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/8b943d5b-encrypted-local-db, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [760084d4, 3399485c]
requires: []
touches:
  - Directory.Packages.props
  - src/FamilyHome.Client/FamilyHome.Client.csproj
  - src/FamilyHome.Client/Data/LocalDbContext.cs
  - src/FamilyHome.Client/App.axaml.cs
  - src/FamilyHome.Client/packages.lock.json
  - src/FamilyHome.Client.Desktop/packages.lock.json
  - src/FamilyHome.Client.Android/packages.lock.json
  - FamilyHome.slnx
  - scripts/security-gate.sh
  - .github/workflows/ci.yml
  - docs/SICHERHEIT.md
  - docs/SPEZIFIKATION.md
  - docs/THREAT-MODEL.md
base: e3c69a4
size: L
security_relevant: true  # encryption at rest on the device, new dependency
---

# Encrypted local database (SQLite3 Multiple Ciphers) and the client test project

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The app's local SQLite database is encrypted from the first byte on every device, with a random 256-bit key kept in
`ISecureStorage` (Android Keystore, 760084d4). No unencrypted family data is ever written to a device, so the
encryption moves from Phase 1 to Phase 0. The package also creates `tests/FamilyHome.Client.Tests`, which every later
client package uses.

## Read first
- `docs/SICHERHEIT.md` Kap. 4 (row "Gerät"), `docs/SPEZIFIKATION.md` Kap. 5.3 and 10, `docs/THREAT-MODEL.md` rows 8 and 14.
- `src/FamilyHome.Client/Data/LocalDbContext.cs` (static `DatabasePath`, `OnConfiguring`, outbox and sync state).
- `src/FamilyHome.Client/App.axaml.cs` (`BuildServices`: how the context and `Func<LocalDbContext>` are registered).
- `src/FamilyHome.Client/Platform/IPlatformServices.cs` (`ISecureStorage`, as changed by 760084d4).
- `tests/FamilyHome.Shared.Tests/FamilyHome.Shared.Tests.csproj` and one test file: the pattern for the new test project.
- `scripts/security-gate.sh` (`PROJECTS`, `TESTS`) and `.github/workflows/ci.yml` (`PROJECTS`, the test step).

## Background and decisions
- **Library: SQLite3 Multiple Ciphers** via `SQLite3MC.PCLRaw.bundle` **2.7.1** (MIT; SQLite 3.54.1; maintained by the
  author of SQLite3MC, https://github.com/utelle/SQLite3MultipleCiphers-NuGet). Reasons, verified by the author of this
  package on 2026-12-08:
  - SQLitePCLRaw 3.x deprecated its free SQLCipher bundle (`bundle_e_sqlcipher` stays at 2.1.11 with a SQLite older
    than the CVE-2025-6965 fix); Zetetic's SQLCipher packages for .NET are commercial only, which an open-source app
    that anyone must be able to build cannot use.
  - The `SQLite3MC.PCLRaw.lib` package contains `libsqlite3mc.so` for android-arm, android-arm64, android-x64 and
    android-x86 (16 KB aligned LOAD segments, required by Google Play for Android 15+), plus linux-x64 and win-x64.
  - A scratch console app with `Microsoft.EntityFrameworkCore.Sqlite.Core` 10.0.15 and the bundle: the database file
    contains neither the SQLite header nor plain text, the default cipher is ChaCha20-Poly1305 (`chacha20`), FTS5
    works, a wrong key fails with `SQLite Error 26: 'file is not a database'`, `PRAGMA rekey` works, and
    `SQLitePCLRaw.core` resolves to 3.0.2 without problems. No explicit `Batteries_V2.Init()` call is needed (the bundle
    ships `SQLitePCLRaw.batteries_v2.dll`).
- **Packages** (`Directory.Packages.props`, then `dotnet restore` for all projects so every `packages.lock.json` is
  current): add `Microsoft.EntityFrameworkCore.Sqlite.Core` (same version as the other EF Core packages) and
  `SQLite3MC.PCLRaw.bundle` `2.7.1`. In `FamilyHome.Client.csproj` replace `Microsoft.EntityFrameworkCore.Sqlite` by
  these two. **Never two SQLitePCLRaw bundles in one app:** after the restore, `grep -c 'bundle_e_sqlite3' src/FamilyHome.Client/packages.lock.json`
  must be `0` (same for the Desktop and Android lock files). `Microsoft.EntityFrameworkCore.Sqlite` stays in
  `Directory.Packages.props` because `tests/FamilyHome.Server.Tests` uses it.
- **Cipher:** the library default `chacha20` (ChaCha20-Poly1305, authenticated). It is not configured explicitly; a test
  asserts `select sqlite3mc_config('cipher')` returns `chacha20`, so a future change of the default fails the tests
  instead of silently producing a different format.
- **Key:** 32 bytes from `RandomNumberGenerator`, hex-encoded (64 characters), stored under the `ISecureStorage` name
  `localdb.key`, passed as `Password` of `SqliteConnectionStringBuilder` (the library derives the page key from it).
  The key is never logged, never part of an exception message and never put into a connection string that is logged.
- **New class `LocalDatabase`** (`src/FamilyHome.Client/Data/LocalDatabase.cs`): owns the path, the key and the
  connection string.
  - `Task InitializeAsync(ISecureStorage storage, CancellationToken ct)`: reads the key; if there is none, creates one
    and stores it; then opens the database once and runs `EnsureCreated`.
  - **Key and file do not match** (key missing while the file exists, or opening fails with SQLite error 26, e.g. an
    old unencrypted development database): delete the database file and its `-wal`/`-shm` files, create a new key,
    create a new database, and log a warning without any key material. Reason: the local database is a replica of the
    server; a full pull restores it (the sync cursor lives in the same file, so it restarts at 0). Pending outbox
    entries in an undecryptable file are lost; that is unavoidable.
  - `DbContextOptions<LocalDbContext> CreateOptions()` for the context; `string DatabasePath` stays configurable (tests
    use a temporary directory).
- **`LocalDbContext`** gets a constructor taking `DbContextOptions<LocalDbContext>`; `OnConfiguring` and the static
  `DatabasePath` are removed. `OnModelCreating` does not change.
- **`App.axaml.cs`:** `LocalDatabase` is a singleton; it is initialized once at startup before the first view model
  that touches the database is created (await it in `OnFrameworkInitializationCompleted` before the main view is
  assigned, or in a startup step that the main view waits for; do not block the UI thread with `.Result`). The
  `Func<LocalDbContext>` registration creates contexts from `LocalDatabase.CreateOptions()`.
- **Client test project** `tests/FamilyHome.Client.Tests` (xUnit v3 like the Shared tests; `net10.0`; references
  `FamilyHome.Client`). Add it to `FamilyHome.slnx`, to `PROJECTS` and `TESTS` in `scripts/security-gate.sh`, and to
  `PROJECTS` and the test step in `.github/workflows/ci.yml`. Tests use a temporary directory per test and an
  in-memory `ISecureStorage` fake in the test project.
- **Client database schema changes** (EnsureCreated on an existing file) are out of scope; the local store package
  decides how the schema is versioned.

## Out of scope
- Using the database for features (local store, outbox writer: 32f39afd).
- App lock / biometrics; wiping the database on device revocation (15c7bae5).
- Server-side database.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (docs: only the passages named in step 5)
- `src/FamilyHome.Client/Data/LocalDatabase.cs` (new)
- `tests/FamilyHome.Client.Tests/**` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (status, `depends_on`, nobody else, `touches`).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'options.UseSqlite(\$"Data Source={DatabasePath}")' src/FamilyHome.Client/Data/LocalDbContext.cs` → `1`;
      `grep -c 'Microsoft.EntityFrameworkCore.Sqlite"' src/FamilyHome.Client/FamilyHome.Client.csproj` → `1`;
      `grep -c '^TESTS=(tests/FamilyHome.Shared.Tests tests/FamilyHome.Server.Tests)$' scripts/security-gate.sh` → `1`;
      `test -f src/FamilyHome.Client.Android/packages.lock.json && echo yes` → `yes` (from 3399485c).

## Steps

### Step 1: Packages
- Do: as decided; `dotnet restore` every project of the solution.
- Check: `dotnet build FamilyHome.slnx -warnaserror` (Android included) → 0 warnings; the three `bundle_e_sqlite3`
  greps → `0`; `grep -c 'SQLite3MC.PCLRaw.bundle' src/FamilyHome.Client/packages.lock.json` → at least `1`.

### Step 2: Client test project
- Do: create `tests/FamilyHome.Client.Tests` with one trivial passing test; wire it into the solution, the gate and CI.
- Check: `dotnet test --project tests/FamilyHome.Client.Tests` → passes; `scripts/security-gate.sh --quick` → green.

### Step 3: `LocalDatabase` and `LocalDbContext`
- Do: as decided, with the tests below.
- Check: `dotnet test --project tests/FamilyHome.Client.Tests` → all pass.

### Step 4: Startup
- Do: the change in `App.axaml.cs` as decided.
- Check: desktop Debug (`dotnet run --project src/FamilyHome.Client.Desktop`, shown in noVNC): the app starts, the
  file `~/.local/share/FamilyHome/familyhome.db` exists, `head -c 16 ~/.local/share/FamilyHome/familyhome.db | grep -c 'SQLite format'`
  → `0`; stop and start again → starts without warning (same key, from the desktop secure storage of 760084d4).

### Step 5: Documentation
- Do: replace "SQLCipher" by "SQLite3 Multiple Ciphers (ChaCha20-Poly1305)" and "ab Phase 1" by "from Phase 0" in:
  `docs/SICHERHEIT.md` Kap. 4 row "Gerät" (also: the key is 256 random bits in `ISecureStorage`) and the Phase 1 row
  of Kap. 9 (remove "SQLCipher" there and add it to the Phase 0 row); `docs/SPEZIFIKATION.md` Kap. 5.3 (bullet "Lokale
  DB …"), Kap. 8 row "Ortserinnerungen" ("lokalen SQLCipher-DB" → "local encrypted database") and Kap. 10 (remove
  "SQLCipher" from Phase 1, add "encrypted local database" to Phase 0); `docs/THREAT-MODEL.md` lines with "SQLCipher"
  (diagram TB5 label, rows 8 and 14). New text in English.
- Check: `grep -rn 'SQLCipher' docs` → no output.

## Tests
File `tests/FamilyHome.Client.Tests/LocalDatabaseTests.cs`:
- positive: initialize, write an entity with a known text, close; the file contains neither `SQLite format 3` at the
  start nor the text anywhere; a second `InitializeAsync` with the same storage reads the entity back.
- positive: the key is stored under `localdb.key`, is 64 hex characters, and differs between two fresh storages.
- positive: `select sqlite3mc_config('cipher')` returns `chacha20`; an FTS5 virtual table can be created and queried.
- negative: opening the file with a different key fails (SQLite error 26) when done directly with Microsoft.Data.Sqlite.
- negative: the storage loses the key while the file exists → `InitializeAsync` succeeds with a new, empty database
  and a new key; the old data is gone.
- negative: a plain unencrypted SQLite file at the path → replaced by a new encrypted database.

## Documentation to update
- `docs/SICHERHEIT.md`, `docs/SPEZIFIKATION.md`, `docs/THREAT-MODEL.md`: step 5.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `dotnet build src/FamilyHome.Client.Android -c Release -warnaserror` → 0 warnings.
- [ ] `grep -rn 'localdb.key' src` shows the name only in `LocalDatabase.cs`; `git grep -n 'Password' src/FamilyHome.Client`
      shows no logging of the connection string.
- [ ] The dependency-review check on the PR is green (license MIT).

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant (encryption at rest, new dependency with license and reason) and says that
      existing development databases on devices are replaced automatically.

### Owner verification
On a device or emulator with the Debug APK (`dotnet build src/FamilyHome.Client.Android -t:Install`), start the app once:
- `adb shell run-as app.familyhome sh -c 'head -c 16 files/.local/share/FamilyHome/familyhome.db' | grep -c 'SQLite format'`
  → `0` (adjust the path if `adb shell run-as app.familyhome find . -name familyhome.db` shows another one).
- Force-stop and start the app again → it opens without the warning "local database recreated" in `adb logcat -d`.
- The checks of 760084d4's owner verification (SharedPreferences contain only Base64; StrongBox/TEE log line).

## Stop conditions (in addition to `work/README.md`)
- A second SQLitePCLRaw bundle cannot be removed from a lock file.
- The Android build fails to load `libsqlite3mc.so` (e.g. missing ABI) or the 16 KB alignment check of the build complains.
- `SQLite3MC.PCLRaw.bundle` 2.7.1 is no longer the latest version, or a newer one has a different license: ask which
  version to use.

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
