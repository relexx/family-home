# Proposal

## Why

`README.md` has grown to about 300 lines for three different readers: families who want to use the app, people who
run a family server, and contributors (people and agents). Most of it is developer setup (DevContainer volumes, signing
key, gh login, phone testing, repository settings) that a family never needs, while the page a visitor sees first
says little about where to go. The owner asked to move the content into a structure that is easy to use, works well
with GitHub and keeps every detail; a GitHub wiki was the first idea (design.md, decision 1, explains why the
documentation stays in the repository instead).

## What Changes

- New capability `documentation`: where documentation lives (in the repository, changed only by pull request, wiki
  disabled), how it is organised by audience, that every document is listed in an index, that guides link
  requirements instead of restating them, and that relative links resolve.
- New folders `docs/hosting/` and `docs/development/` and an index `docs/README.md` (GitHub shows it when a reader
  opens `docs/`). `docs/user/` is listed in the index as planned; it is filled by the follow-up change.
- Moved out of `README.md`, without losing a detail:
  - "Development in the DevContainer" with its subsections (named volumes, commit signing key, GitHub CLI login,
    Wayland socket, testing on the phone, development device) → `docs/development/devcontainer.md`;
  - "GitHub-Repository und Regeln" → `docs/development/repository-settings.md`. The ruleset bullets that
    `openspec/specs/contribution-workflow/spec.md` already specifies become a link to it; the rest (code security
    settings, environment `release`, tag rulesets, release secrets) moves as it is;
  - "Selbst hosten (Entwurf)" → `docs/hosting/self-hosting.md`, translated to English.
- `README.md` keeps the sections for families for now; its section "Für Entwickler & Technikinteressierte" becomes a
  short list of links, and step 1 of "So kommt FamilyHome zu euch" links the hosting guide.
- References to the moved README sections are repointed (code comments, `CONTRIBUTING.md`, `docs/SECURITY-CONCEPT.md`).

## Capabilities

### New Capabilities
- `documentation`: how the project's documentation is kept: location and change process, structure by audience,
  index, single source per fact, link integrity.

### Modified Capabilities
None. `contribution-workflow` already requires every change to reach `main` through a pull request; this change
relies on it and does not change it.

## Out of scope

- The family sections of `README.md` (what FamilyHome is, features, installing, inviting, using the app, FAQ). Moving
  them to `docs/user/`, translating them to English and turning `README.md` into a short landing page is the
  follow-up change `move-user-guide` (one line in `docs/BACKLOG.md`), because both together exceed the size limit of
  one pull request.
- A published documentation site (GitHub Pages) and an automatic link check in the CI (design.md, decisions 1 and 4).
- `docs/SPECIFICATION.md`, `docs/SECURITY-CONCEPT.md`, `docs/THREAT-MODEL.md`, `docs/GUIDELINES.md`, `docs/BACKLOG.md`: they
  stay where they are and are only listed in the index; their content does not change apart from one link.
- Translating German text outside the moved sections.

## Impact

- Allowed files:
  - `README.md`
  - `docs/README.md`, `docs/hosting/self-hosting.md`, `docs/development/devcontainer.md`,
    `docs/development/repository-settings.md` (new)
  - `docs/SECURITY-CONCEPT.md` (one link in the ch. 8 stub), `docs/BACKLOG.md` (one line for `move-user-guide`)
  - `CONTRIBUTING.md` (one link)
  - `.devcontainer/Caddyfile.dev`, `.devcontainer/init-firewall.sh`,
    `src/FamilyHome.Client.Android/FamilyHome.Client.Android.csproj`, `src/FamilyHome.Server/Program.cs`
    (reference comments only)
  - `openspec/changes/restructure-documentation/`, `openspec/specs/documentation/` (by archiving)
- Touches the shared zone (`docs/`, `.devcontainer/`), so it runs alone.
- No behaviour of code, API, CI or the DevContainer changes; comment-only edits in two project files and two
  DevContainer files.
- Security-relevant: no. Keeping the wiki disabled preserves an existing control (design.md, decision 1); no control
  changes.
