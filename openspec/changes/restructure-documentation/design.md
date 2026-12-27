# Design

## Context

- `README.md` (297 lines) mixes three audiences: lines 25–152 are for families (German), lines 155–297 for
  contributors and operators (mostly English, the repository rules and self-hosting parts German).
- The GitHub wiki of the repository is disabled (`has_wiki: false`); GitHub Pages is not set up.
- `docs/` holds reference documents (specification, security concept, threat model, guidelines, backlog) without an
  index. `openspec/specs/` holds the requirements that have moved already (`dev-environment`, `contribution-workflow`).
- Six places reference README sections by name: `.devcontainer/Caddyfile.dev` (twice), `.devcontainer/init-firewall.sh`,
  `src/FamilyHome.Client.Android/FamilyHome.Client.Android.csproj`, `src/FamilyHome.Server/Program.cs`,
  `CONTRIBUTING.md` and `docs/SECURITY-CONCEPT.md` (ch. 8 stub). `docs/SECURITY-CONCEPT.md` 176 and `docs/SPECIFICATION.md` 614
  mention "the README" as the place of the donation link, which stays in `README.md`.

## Goals / Non-Goals

**Goals:**
- A reader finds the guide for their role in two clicks from the repository page.
- Every detail of the current README survives, in exactly one place.
- Documentation keeps going through the same review and checks as code.

**Non-Goals:**
- Rewriting the content. Sections move; only the German ones are translated, as the language rule requires for text
  that a change touches.
- New tooling (site generator, link checker).

## Decisions

### 1. Documentation stays in the repository; no GitHub wiki

A GitHub wiki is a separate git repository (`family-home.wiki.git`). Pushes to it are not pull requests: no required
checks, no ruleset, no signed commits, no CODEOWNERS, no history in `main`. Every collaborator with write access can
change a page directly, and the change is live at once.

For FamilyHome this matters more than usual. The hosting guide tells families which commands to run as root on their
server, including the signature check of the server image (`deploy/update.sh`, cosign). An unreviewed edit there is a
supply-chain risk, and it would bypass `openspec/specs/contribution-workflow/spec.md`. A wiki also cannot change in
the same pull request as the code it describes, so the Definition of Done ("documentation updated in the same PR")
could not be met, and agents could not update it on their branches.

Rejected alternatives:
- **Wiki**, for the reasons above.
- **Wiki generated from `docs/` by a workflow:** the workflow needs `contents: write`, which also covers the code
  repository, and the wiki stays editable by hand next to it. It duplicates every page and gives readers two places
  that can disagree.
- **GitHub Pages site now** (for example MkDocs): better navigation and search, but a new toolchain in the DevContainer
  and the CI, and a deployment workflow with `pages: write` and `id-token: write`. GitHub already renders Markdown in
  `docs/` with an outline menu per file, and `docs/README.md` is shown as the folder's start page. A site can be added
  later on top of the same folders without moving a file; it goes into the backlog only when the user guide exists.

### 2. Folders by audience, reference documents stay put

`docs/user/`, `docs/hosting/`, `docs/development/` hold guides ("how do I …"). The reference documents stay where they
are, because many files, comments and specs link them by path and they serve several audiences. `docs/README.md` is
the index over both. `CONTRIBUTING.md` and `SECURITY.md` stay in the root, where GitHub looks for them.

Rejected: one folder per document type (how-to, reference, explanation). It fits large projects; here it would split
the few developer pages over three folders.

### 3. Mapping of the README sections

| README section | New place |
|---|---|
| Was ist FamilyHome?, Was kann die App?, So kommt FamilyHome zu euch, So benutzt ihr die App, Häufige Fragen, Mitmachen & Unterstützen | stay in `README.md` until `move-user-guide` |
| Für Entwickler & Technikinteressierte (intro list, Stand) | stays in `README.md` as a short list of links |
| Development in the DevContainer, Named volumes, Commit signing key, GitHub CLI login, Wayland socket | `docs/development/devcontainer.md` |
| Testing on the phone, Development device | `docs/development/devcontainer.md`, own section "Testing on the phone" |
| GitHub-Repository und Regeln | `docs/development/repository-settings.md`; the ruleset bullets become a link to the contribution-workflow spec |
| Selbst hosten (Entwurf) | `docs/hosting/self-hosting.md`, translated |

The repository settings guide keeps the parts that no spec covers yet: code security settings, environment
`release`, the two tag rulesets and the release secrets. They belong to the later `ci-pipeline` change; until then
the guide is their only place.

### 4. Link integrity is checked by a command in the tasks, not by a new CI job

The tasks check every relative link with a short shell loop (find, grep, test -e). A CI job (for example lychee)
would need a new pinned action or binary, its own review and a place in the required checks. It goes into the backlog;
the requirement already holds without it.

### 5. Two changes instead of one

Moving and translating everything at once changes about 650 lines, more than the limit of about 400 per pull
request. This change moves the developer and hosting parts (mostly English already). The follow-up `move-user-guide`
moves and translates the family sections, makes `README.md` a landing page and adds the requirement for its shape to
this capability. Each change leaves the spec true when it is archived.

## Risks / Trade-offs

- [External links to README anchors break, for example `README.md#named-volumes`] → `README.md` keeps a one-line
  pointer per moved section ("moved to …") until `move-user-guide` rewrites it.
- [Readers on GitHub's mobile view miss the outline menu] → each new guide starts with a short list of its sections.
- [The index goes stale] → the requirement makes an unlisted file an incomplete pull request; the check in the tasks
  lists unlisted files.

## Migration Plan

Pure documentation move. Rollback is a revert of the pull request.
