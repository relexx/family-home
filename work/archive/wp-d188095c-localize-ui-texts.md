---
status: done             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch: wp/d188095c-localize-ui-texts # wp/d188095c-localize-ui-texts, filled in when claiming
assignee: Claude Opus 5.5 # name/model of the worker, filled in when claiming
depends_on: []
requires: []
touches:
  - src/FamilyHome.Shared/Holidays/GermanHolidays.cs
  - src/FamilyHome.Client/Resources/Strings.resx
  - src/FamilyHome.Client/Resources/Strings.en.resx
  - src/FamilyHome.Client/ViewModels/TabViewModels.cs
  - src/FamilyHome.Client/Views/TodayView.axaml
  - src/FamilyHome.Client/Views/CalendarView.axaml
  - src/FamilyHome.Client/Views/ListsView.axaml
  - tests/FamilyHome.Shared.Tests/FamilyHome.Shared.Tests.csproj
  - tests/FamilyHome.Shared.Tests/GermanHolidaysTests.cs
base: c4aac23
size: M
security_relevant: false
---

# Localize holiday names and hard-coded UI texts (resx)

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
No user-facing text is hard-coded any more; all of them come from `Strings.resx` (German) and `Strings.en.resx`
(English): holiday names, the placeholder texts in the Today, Calendar and Lists views, the sync status in the More
view, and the date format of the Today title.

## Read first
- `src/FamilyHome.Shared/Holidays/GermanHolidays.cs` and `tests/FamilyHome.Shared.Tests/GermanHolidaysTests.cs`.
- `src/FamilyHome.Client/Resources/Strings.resx` and `Strings.en.resx`: the existing entries and their format.
- How existing views use resx texts: search the views for `x:Static` and the namespace of `Strings`.
- `src/FamilyHome.Client/ViewModels/TabViewModels.cs`.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- `FamilyHome.Shared` returns **only stable keys** for holidays (e.g. `new-year`), no names. Shared stays free of UI
  concerns; the client looks up the display name in resx.
- `Holiday` loses its `NameDe` property and becomes `record Holiday(DateOnly Date, string Key)`.
- `GermanHolidays` gets:
  - `public static IReadOnlyList<string> AllKeys` with all 19 keys that `For()` can return;
  - `public static string ResourceName(string key)`: `"Holiday_"` + the key with `-` replaced by `_`
    (e.g. `Holiday_new_year`). Client and tests use this one function.
- The client looks the name up with `Strings.ResourceManager.GetString(GermanHolidays.ResourceName(key), CultureInfo.CurrentUICulture)`.
- The three view placeholders become one entry `ComingInPhase1`. What still has to be built moves into an XAML comment
  with the marker `TODO Phase 1:` (English text). In the Calendar view, that comment also says that the mode names in
  the ComboBox must be localized.
- New resx entries, German / English:

  | Name | `Strings.resx` | `Strings.en.resx` |
  |---|---|---|
  | `ComingInPhase1` | Kommt in Phase 1 | Coming in phase 1 |
  | `TodayTitleFormat` | `dddd, d. MMMM` | `dddd, MMMM d` |
  | `SyncNotConnected` | Nicht verbunden | Not connected |
  | `SyncSucceeded` | Synchronisiert | Synced |
  | `SyncFailed` | Sync fehlgeschlagen | Sync failed |
  | `Holiday_new_year` | Neujahr | New Year's Day |
  | `Holiday_epiphany` | Heilige Drei Könige | Epiphany |
  | `Holiday_womens_day` | Internationaler Frauentag | International Women's Day |
  | `Holiday_good_friday` | Karfreitag | Good Friday |
  | `Holiday_easter_sunday` | Ostersonntag | Easter Sunday |
  | `Holiday_easter_monday` | Ostermontag | Easter Monday |
  | `Holiday_labour_day` | Tag der Arbeit | Labour Day |
  | `Holiday_ascension` | Christi Himmelfahrt | Ascension Day |
  | `Holiday_whit_sunday` | Pfingstsonntag | Whit Sunday |
  | `Holiday_whit_monday` | Pfingstmontag | Whit Monday |
  | `Holiday_corpus_christi` | Fronleichnam | Corpus Christi |
  | `Holiday_assumption` | Mariä Himmelfahrt | Assumption Day |
  | `Holiday_childrens_day` | Weltkindertag | World Children's Day |
  | `Holiday_unity_day` | Tag der Deutschen Einheit | German Unity Day |
  | `Holiday_reformation_day` | Reformationstag | Reformation Day |
  | `Holiday_all_saints` | Allerheiligen | All Saints' Day |
  | `Holiday_repentance_day` | Buß- und Bettag | Day of Repentance and Prayer |
  | `Holiday_christmas_1` | 1. Weihnachtsfeiertag | Christmas Day |
  | `Holiday_christmas_2` | 2. Weihnachtsfeiertag | Second Day of Christmas |

  The German names are the ones `GermanHolidays` contains today; the keys are the ones it uses today.
- `"…"` in `MoreViewModel` is a language-neutral progress indicator and stays.
- **Tests without a client test project:** the Shared test project links both resx files into its output (a `None` item
  with `LinkBase="ClientResources"` and `CopyToOutputDirectory="PreserveNewest"`, with a comment saying why), and a test
  reads them with `System.Xml.Linq`.
- The author built and tested this approach before writing the package: build with `-warnaserror` and `dotnet format`
  green, all tests green, and removing one English holiday name made the test fail naming exactly that key.

## Out of scope
- The mode names in the calendar ComboBox (`Month`, `Week`, …): they come with the real calendar controls in Phase 1;
  only the TODO comment is added here.
- Translating existing German comments (work package bd2b179e).
- The federal state, still hard-coded to `BY` (existing TODO, unchanged).
- New packages or projects.

## Allowed files
Only these files may be changed or created in the PR (plus this package file): the files listed under `touches`.

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met.
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'string NameDe' src/FamilyHome.Shared/Holidays/GermanHolidays.cs` → `1`;
      `grep -c 'Text="TODO:' src/FamilyHome.Client/Views/TodayView.axaml src/FamilyHome.Client/Views/CalendarView.axaml src/FamilyHome.Client/Views/ListsView.axaml`
      → `1` for each file; `grep -c '"Nicht verbunden"' src/FamilyHome.Client/ViewModels/TabViewModels.cs` → `1`.

## Steps

### Step 1: Holiday keys in Shared
- Do: remove `NameDe`, add `AllKeys` and `ResourceName` as decided; adapt the existing tests if they use `NameDe`.
- Check: `dotnet build src/FamilyHome.Shared -warnaserror` succeeds; `grep -rn 'NameDe' src tests` → only hits in the
  client (fixed in step 2).

### Step 2: resx entries and the client
- Do: add the resx entries from the table; use them in `TabViewModels.cs` (title format, holiday name, sync status) and
  in the three views (placeholder plus TODO comment).
- Check: `dotnet build FamilyHome.slnx -warnaserror` → 0 warnings; `grep -rn 'NameDe' src tests` → no output;
  `grep -rnE 'Text="[^{]' src/FamilyHome.Client/Views` → no output;
  `grep -nE '= "[^"]+";|\? "[^"]+" :' src/FamilyHome.Client/ViewModels/TabViewModels.cs | grep -v '"…"'` → no output.

### Step 3: Tests
- Do: the resx link in the test project and the tests below.
- Check: `dotnet test --project tests/FamilyHome.Shared.Tests` → all green; then the negative check below.

## Tests
In `tests/FamilyHome.Shared.Tests/GermanHolidaysTests.cs`:
- positive: for every year 2015–2035 and every federal state, `For()` returns only keys from `AllKeys`;
  `ResourceName("new-year")` → `Holiday_new_year`; every key of `AllKeys` has a non-empty value in `Strings.resx` and in
  `Strings.en.resx` (a theory over both files; the failure message names the file and the key).
- negative (manual, not committed): delete the `Holiday_assumption` line from `Strings.en.resx`, run the tests → exactly
  one failing test whose message contains `Strings.en.resx: assumption`; restore the file
  (`git checkout -- src/FamilyHome.Client/Resources/Strings.en.resx` is only allowed if the file has no other uncommitted
  change; otherwise undo by hand) and run the tests again → green. Record the result in the log.

## Documentation to update
- none: the rule "UI texts only via resx" is already in `CLAUDE.md` and `CONTRIBUTING.md`.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `dotnet format FamilyHome.slnx --verify-no-changes` → exit code 0.
- [ ] The negative check behaved as described.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR mentions that `Holiday.NameDe` was removed.

### Owner verification
- Optional: `dotnet run --project src/FamilyHome.Client.Desktop` in the noVNC desktop; the Today tab shows the date and
  "Kommt in Phase 1" (German UI culture) or "Coming in phase 1" (English).

## Stop conditions (in addition to `work/README.md`)
- You think a translation in the table is wrong. Note it in the log and ask; do not change it yourself.
- `For()` returns a key that is not in the table above.

## Log (filled in by the worker)
- Status history:
  - 2026-12-07 in-progress Claude Opus 5.5
  - 2026-12-07 in-review Claude Opus 5.5
  - 2026-12-08 done owner (PR #69 merged; archived afterwards on work-package-management)
- Assignee and model: Claude Opus 5.5 (claude-opus-5-5), Claude Code in the DevContainer
- PR: https://github.com/relexx/family-home/pull/69
- Time spent: about 30 minutes
- Output of the checks (shortened):
  - Claiming: status open, no branch, no PR, nothing in progress; `main` 2 commits ahead of `base` (#64, #65); anchors →
    `1`, `1` per view, `1`.
  - Step 1: `dotnet build src/FamilyHome.Shared -warnaserror` → 0 errors; `NameDe` only left in `TabViewModels.cs`.
  - Step 2: `dotnet build FamilyHome.slnx -warnaserror` → 0 warnings, 0 errors; the three greps → no output.
  - Step 3: `dotnet test --project tests/FamilyHome.Shared.Tests` → 10 passed, 0 failed (after the MA0002 fix-up).
  - `dotnet format FamilyHome.slnx --verify-no-changes` → exit 2, **only** `CHARSET` errors in
    `src/FamilyHome.Client.Android/Application.cs` and `MainActivity.cs` (UTF-8 BOM, already on `main`, not touched
    here) plus MA0002 in the new test (fixed). With `--exclude src/FamilyHome.Client.Android` → exit 0.
  - Completion: `scripts/security-gate.sh` → "Security Gate bestanden."; diff lists only allowed files and this package;
    all commits signed and signed off.
- Negative check: removed the `Holiday_assumption` line from `Strings.en.resx` → exactly one failing test,
  `EveryKey_HasADisplayName(file: "Strings.en.resx")`, message "No display name for: Strings.en.resx: assumption";
  restored with `git checkout --` (the file had no other change) → 10 passed.
- Checks not run, with reason: the owner's optional desktop check (noVNC) was not run.
- Questions to the owner:
  - Not blocking: `dotnet format FamilyHome.slnx` fails on `main` because of the BOM in two Android files (see above).
    Fixing it needs files outside this package; suggestion: a tiny separate PR that removes the two BOMs.
- Deviations/observations:
  - The format check was run without the Android project, see above; everything this package touches is format-clean.
  - No translation in the table looked wrong to me.
