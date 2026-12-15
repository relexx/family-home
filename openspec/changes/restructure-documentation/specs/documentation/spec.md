# Spec Delta

## Purpose

How FamilyHome keeps its documentation: where it lives, how it changes, how it is organised for families, server
operators and contributors, and how readers find and trust it.

## ADDED Requirements

### Requirement: Documentation lives in the repository
All project documentation SHALL be Markdown files in the repository and SHALL reach `main` only through a pull request
like any other change (`openspec/specs/contribution-workflow/spec.md`). The GitHub wiki of the repository SHALL stay
disabled, so that no documentation can change without review and required checks.

#### Scenario: Wiki is disabled
- **WHEN** the repository settings are read with `gh api repos/relexx/family-home --jq .has_wiki`
- **THEN** the result is `false`

#### Scenario: Documentation changes with the code it describes
- **WHEN** a pull request changes user-visible behaviour, operation or the development setup
- **THEN** the same pull request updates the affected document in `docs/`

### Requirement: Documentation is organised by audience
Guides SHALL be kept in one folder per audience: `docs/user/` for families who use the app, `docs/hosting/` for people
who run a family server, and `docs/development/` for contributors, people and agents alike. Reference documents that
serve several audiences (specification, security concept, threat model, guidelines, backlog, ADRs) SHALL stay directly
in `docs/` or in `openspec/specs/`.

#### Scenario: A developer setup detail is added
- **WHEN** a contributor documents a new DevContainer volume
- **THEN** the detail goes into `docs/development/`, not into `README.md` or a user guide

#### Scenario: A hosting step is added
- **WHEN** an operator-facing step is documented, for example a new variable in `deploy/.env`
- **THEN** it goes into `docs/hosting/`

### Requirement: Every document is listed in the index
`docs/README.md` SHALL list every Markdown document under `docs/` (except ADRs, which are listed by their folder) with
one line that names its audience and what it answers. A planned folder that holds no document yet SHALL be marked as
planned.

#### Scenario: A new guide is added
- **WHEN** a pull request adds a Markdown file under `docs/`
- **THEN** the same pull request adds it to `docs/README.md`

#### Scenario: A guide is missing from the index
- **WHEN** a Markdown file under `docs/` (outside `docs/adr/`) is not named in `docs/README.md`
- **THEN** the documentation does not meet this requirement and the pull request that added the file is incomplete

### Requirement: One source per fact
A guide SHALL link a requirement in `openspec/specs/` instead of restating it, and SHALL restate it only as far as a
reader needs to act (for example the command to run). When a requirement and a guide disagree, the requirement
applies and the guide is corrected.

#### Scenario: Branch protection in the repository settings guide
- **WHEN** the repository settings guide covers the protection of `main`
- **THEN** it links `openspec/specs/contribution-workflow/spec.md` and does not list the required checks itself

### Requirement: Relative links resolve
Every relative link in a Markdown file of the repository, outside `openspec/changes/archive/`, SHALL point to a file or
folder that exists. A pull request that moves or renames a document SHALL update every link and every reference
comment that points to it.

#### Scenario: A section moves to another file
- **WHEN** a section of `README.md` moves to `docs/development/devcontainer.md`
- **THEN** every link and code comment that named the old place points to the new file

#### Scenario: A link points to a missing file
- **WHEN** a relative link in a Markdown file points to a path that does not exist
- **THEN** the documentation does not meet this requirement, and the link is fixed in the pull request that broke it
