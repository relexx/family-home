---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/65c15bb6-translate-code, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [3c247e78]   # configuration done; this is the last translation step
requires: []
touches:                 # .cs/.axaml files with German text at base; later packages add more, hence the precondition that no other package is in progress
  - src/FamilyHome.Client.Android/Platform/AlarmReminderScheduler.cs
  - src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs
  - src/FamilyHome.Client.Android/Platform/Receivers.cs
  - src/FamilyHome.Client/App.axaml.cs
  - src/FamilyHome.Client/Data/LocalDbContext.cs
  - src/FamilyHome.Client/Platform/DesktopPlatformServices.cs
  - src/FamilyHome.Client/Platform/IPlatformServices.cs
  - src/FamilyHome.Client/Sync/SyncEngine.cs
  - src/FamilyHome.Client/Theme/Icons.axaml
  - src/FamilyHome.Client/Theme/MaterialTokens.axaml
  - src/FamilyHome.Client/Views/ListsView.axaml
  - src/FamilyHome.Client/Views/PlaceholderViews.axaml.cs
  - src/FamilyHome.Client/Views/TodayView.axaml
  - src/FamilyHome.Server/Api/DeviceEndpoints.cs
  - src/FamilyHome.Server/Auth/DeviceAuthentication.cs
  - src/FamilyHome.Server/Data/FamilyHomeDbContext.cs
  - src/FamilyHome.Server/Dav/DavSyncWorker.cs
  - src/FamilyHome.Server/Program.cs
  - src/FamilyHome.Server/Security/CertificateAuthorityProvider.cs
  - src/FamilyHome.Server/Security/FamilyCertificateAuthority.cs
  - src/FamilyHome.Server/Security/SecurityExtensions.cs
  - src/FamilyHome.Server/Sync/SyncHub.cs
  - src/FamilyHome.Server/Sync/SyncService.cs
  - src/FamilyHome.Shared/Api/ServerInfo.cs
  - src/FamilyHome.Shared/Holidays/GermanHolidays.cs
  - src/FamilyHome.Shared/Model/Calendar.cs
  - src/FamilyHome.Shared/Model/EntityBase.cs
  - src/FamilyHome.Shared/Model/Enums.cs
  - src/FamilyHome.Shared/Model/People.cs
  - src/FamilyHome.Shared/Model/Todos.cs
  - src/FamilyHome.Shared/Security/PermissionRules.cs
  - src/FamilyHome.Shared/Sync/SyncContracts.cs
  - tests/FamilyHome.Server.Tests/EndpointSecurityTests.cs
  - tests/FamilyHome.Server.Tests/TestServerFactory.cs
  - tests/FamilyHome.Shared.Tests/GermanHolidaysTests.cs
base: c4aac23
size: L                  # text-only translation, see the size note in work/README.md
security_relevant: false # comments and messages only; the code check proves it
---

# Translate the repository to English, part 3: code comments and strings

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Comments and non-user-facing string literals in C# and AXAML are English; afterwards only the German resx file (and
deliberate quotes) contain German. No code changes.

## Read first
- The glossary and decisions in `work/archive/wp-bd2b179e-translate-docs.md`.
- `CLAUDE.md`: the language lines and the `TODO Phase N` convention.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **What is translated:** comments (`//`, `///`, `/* */`, `<!-- -->`) and string literals that are not shown to users:
  log, exception and debug messages, test data. If a test asserts on such a text, the expected text changes with it.
- **What stays:** every identifier (list German identifiers in the log, do not rename them); `TODO Phase N:` markers
  exactly, only the text after them is translated, and identifiers in that text stay (open packages grep for them);
  resx files.
- **User-facing texts** must already be in resx (d188095c). A hard-coded user-facing German text is a stop condition.
- **Code check:** before each commit the worker runs a temporary check, written outside the repo and never committed:
  for every modified `.cs`/`.axaml` file it removes comments and string literals from the version at the base commit and
  from the working copy, normalises whitespace and compares. Any difference means code changed; the file is then
  compared by hand. It is a heuristic; a real change outside comments and strings is a stop condition.

## Out of scope
- Documents, configuration, pipeline (bd2b179e, 3c247e78); resx; `work/`; any refactoring or fix.

## Allowed files
Only these files may be changed in the PR (plus this package file):
- `.cs` and `.axaml` files under `src/` and `tests/` found in step 1 (listed in the log)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (3c247e78 archived).
- [ ] **No other package is in progress** (`grep -l '^status: in-progress' work/wp-*.md` lists nothing else).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor check: `git ls-files docs/SPECIFICATION.md` prints the path.

## Steps

### Step 1: Inventory and baseline
- Do: list the `.cs`/`.axaml` files under `src/` and `tests/` with umlauts or common German words (as in 3c247e78
  step 1); save it and the count `grep -rn "TODO Phase" src | wc -l` outside the repo; copy the list into the log. Write
  the code check.
- Check: the code check against `HEAD` reports no changes on the clean tree.

### Step 2: Shared and server
- Do: translate `src/FamilyHome.Shared`, `src/FamilyHome.Server` and their tests.
- Check: code check against `HEAD` → OK before committing; both test projects green.

### Step 3: Client
- Do: translate `src/FamilyHome.Client*`.
- Check: code check → OK; `dotnet build src/FamilyHome.Client.Android` without warnings.

### Step 4: Leftovers
- Check: `git grep -nIP '[äöüÄÖÜß]' -- . ':!*.resx' ':!work' ':!**/packages.lock.json'` → no output except deliberate
  German (log each); the German-word search from step 1 over the whole repo (same exclusions) → no output after review.
- Check: the `TODO Phase` count equals the baseline.

## Tests
- none new; existing tests stay green (expected texts updated where needed).

## Documentation to update
- none: bd2b179e already wrote the language rules into `CLAUDE.md`.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] Code check against `origin/main` → OK.
- [ ] `dotnet format FamilyHome.slnx --verify-no-changes` passes.
- [ ] `git diff --name-only origin/main...HEAD | grep -vE '\.(cs|axaml)$'` → only this package file.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] Apart from `Strings.resx`, the glossary and logged deliberate quotes, nothing German remains.

### Owner verification
- After the merge, on `work-package-management`: re-run the anchor checks of all open packages.

## Stop conditions (in addition to `work/README.md`)
- The code check shows a real change outside comments and string literals.
- A hard-coded user-facing German text is found.
- A test fails for a reason other than a translated expected text.

## Log (filled in by the worker)
- Status history:
- Assignee and model:
- PR:
- Time spent:
- Files found in step 1:
- German identifiers found (not renamed):
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
