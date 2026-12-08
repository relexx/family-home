---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/bd2b179e-translate-docs, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [3399485c, d188095c, 74a8edc6]   # the first two change translated files; 74a8edc6 is the last Phase 1 package (open packages quote the German documents)
requires: []
touches:                 # main files; the reference update reaches more (see "Allowed files"), hence the precondition that no other package is in progress
  - README.md
  - CONTRIBUTING.md
  - SECURITY.md
  - CLAUDE.md
  - docs/SPEZIFIKATION.md
  - docs/SICHERHEIT.md
  - docs/THREAT-MODEL.md
  - .github/pull_request_template.md
base: c4aac23
size: L                  # text-only translation, see the size note in work/README.md
security_relevant: true  # security concept and CODEOWNERS (text only)
---

# Translate the repository to English, part 1: documents

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The documents are English, the two German-named documents are renamed, and `CLAUDE.md` states the language rules.
Configuration and pipeline follow in 3c247e78, code comments and strings in 65c15bb6.

Language rules of the owner (written into `CLAUDE.md` by this package):
- Repo content is English: documentation, code including string literals, comments, commit messages and PR texts.
- Instructions for worker AIs are English: `CLAUDE.md`, work packages, templates.
- The app supports English and German via resx. This does not change.
- Chat with the owner is German.

## Read first
- `CLAUDE.md` (the convention line starting with `Code-Bezeichner Englisch`).
- `src/FamilyHome.Client/Resources/Strings.en.resx`: UI names used in the documents follow it (tabs: Today, Calendar,
  Lists, People, More).
- The glossary below.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **English only.** German documents are replaced, not kept as copies.
- **The meaning stays exactly the same.** A translation, not a rewrite: no new content, no improvements, no shortened
  sections. Unclear German is translated as literally as possible and recorded in the log.
- **US English**, plain style, short sentences.
- **Renamed documents:** `docs/SPEZIFIKATION.md` → `docs/SPECIFICATION.md`, `docs/SICHERHEIT.md` →
  `docs/SECURITY-CONCEPT.md`; `docs/THREAT-MODEL.md` keeps its name. Every reference outside `work/` is updated.
- **Chapter numbers stay.** "Kap. 6.3" becomes "ch. 6.3"; headings keep their numbers, only their text is translated.
- **Work packages are not touched** (only the author changes them, on `work-package-management`). References in open
  packages to the old names are updated by the author after the merge (see "Owner verification").
- **Glossary** (use consistently):

  | German | English |
  |---|---|
  | Inhaber | owner |
  | Arbeitspaket | work package |
  | Familien-CA | family CA |
  | Gerätezertifikat | device certificate |
  | Beitritt / Einladungscode | join / invite code |
  | Wiederherstellungscode | recovery code |
  | Eltern / Kinder | parents / children |
  | Feiertage / Schulferien | public holidays / school holidays |
  | Bundesland | federal state |
  | Einkaufsliste | shopping list |
  | Fahrdienst | rides |
  | „Wo ist was?“ | "Where Is It?" |
  | Essensplan / Notfallkarte / Geschenkideen | meal plan / emergency card / gift ideas |
  | Security Gate, Zero Trust, Step-up, Passkey | unchanged |
  | Pflicht-Checks | required checks |
  | Ersteinrichtung / Anmeldung (Gerät) | first setup / device sign-in |

- **Language lines in `CLAUDE.md`:** the convention line starting with `Code-Bezeichner Englisch` is replaced by exactly
  the three lines below. `CONTRIBUTING.md` gets the first two lines as well.

```markdown
- Language: everything in the repo is English: code (including string literals such as log and exception messages), comments, documentation, work packages and other instructions for worker AIs, commit messages and PR texts.
- The app supports English and German: user-facing texts only via `Resources/Strings*.resx` (German neutral, English), never hard-coded.
- Chat with the owner is in German.
```

## Out of scope
- Comments and strings in configuration, pipeline and code (3c247e78, 65c15bb6), except replacing the two document
  names in them.
- Any identifier; `Resources/Strings*.resx`; `LICENSE`; lock files; everything under `work/`; the git history.
- Content changes in specification or security concept, even if something looks outdated (log it instead).

## Allowed files
Only these files may be changed in the PR (plus this package file):
- the files listed under `touches` (under their new names after the rename)
- any other tracked file outside `work/`, **only** to replace `SPEZIFIKATION.md` → `SPECIFICATION.md` and
  `SICHERHEIT.md` → `SECURITY-CONCEPT.md` (find them with `git grep -l -e SPEZIFIKATION.md -e SICHERHEIT.md -- ':!work'`)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (3399485c, d188095c and 74a8edc6 archived).
- [ ] No open package outside the translation series quotes `SPEZIFIKATION.md` or `SICHERHEIT.md` in a way that it still
      needs: `grep -l 'SPEZIFIKATION\|SICHERHEIT' work/wp-*.md` lists only the translation series, or the owner has
      agreed in writing to the listed packages being updated after the rename.
- [ ] **No other package is in progress** (`grep -l '^status: in-progress' work/wp-*.md` lists nothing else) and no open
      PR changes `docs/` (`gh pr list --state open --json files`). The rename reaches files outside `touches`.
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `git ls-files docs` lists `docs/SPEZIFIKATION.md` and `docs/SICHERHEIT.md`;
      `grep -c '^- Code-Bezeichner Englisch' CLAUDE.md` → `1`.

## Steps

### Step 1: Baseline
- Do: save the number of headings (`grep -c '^#'`) of every file under `touches` to a file in `${TMPDIR:-/tmp}`
  (outside the repo).
- Check: the file has 8 lines.

### Step 2: Rename and references, no translation yet
- Do: `git mv` both documents; replace the references in every file found by the command under "Allowed files".
- Check: `git grep -n -e SPEZIFIKATION -e SICHERHEIT -- ':!work'` → no output; `dotnet build FamilyHome.slnx` succeeds.

### Step 3: Translate the documents
- Do: translate `README.md`, `CONTRIBUTING.md`, `SECURITY.md`, `docs/SPECIFICATION.md`, `docs/SECURITY-CONCEPT.md`,
  `docs/THREAT-MODEL.md` and `.github/pull_request_template.md` completely. Code blocks, commands, tables, links and
  anchors keep working; anchors that change with a heading are updated in every link to them.
- Check: heading counts equal the baseline (renamed files under their new names).
- Check: every relative Markdown link outside `work/` resolves. A short loop over `git ls-files '*.md' ':!work'` that
  extracts `](target)` without scheme or anchor and tests that the path exists must print nothing.

### Step 4: `CLAUDE.md`
- Do: translate `CLAUDE.md` completely and put in the language lines exactly; add the first two to `CONTRIBUTING.md`.
- Check: heading count equals the baseline; `grep -c 'Chat with the owner is in German' CLAUDE.md` → `1`;
  `git diff origin/main -- CLAUDE.md | grep -E '^[+-](dotnet|scripts/)'` → no output (commands unchanged).

## Tests
- none: text only. The build in step 2 and the gate prove that no code changed.

## Documentation to update
- this package is the documentation update.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `git diff --name-only origin/main...HEAD | grep -E '\.resx$|packages\.lock\.json$|^work/|^LICENSE$'` → only
      this package file.
- [ ] In files outside `touches`, the diff contains only the two name replacements:
      `git diff origin/main...HEAD -- . ':!work' | grep -E '^[+-][^+-]'` reviewed line by line.
- [ ] `git grep -nIP '[äöüÄÖÜß]'` over the files under `touches` (new names) → no output, except places that quote a
      German name on purpose (for example a German UI text next to its English one); each such hit is listed in the log.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant (text-only changes to the security concept and CODEOWNERS).

### Owner verification
- Spot-check the meaning of specification and security concept (ch. 2, 3, 5.1, 6).
- After the merge, on `work-package-management`: replace the old document names and "Kap." in all open work packages
  and re-run their anchor checks.

## Stop conditions (in addition to `work/README.md`)
- A document seems to contain a content error or contradiction (translate it as is and ask).
- A hard-coded user-facing German text appears in code (it belongs in resx; do not touch it).
- A file under `work/` would have to change.

## Log (filled in by the worker)
- Status history:
- Assignee and model:
- PR:
- Time spent:
- Output of the checks (shortened):
- Unclear passages (translated literally):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
