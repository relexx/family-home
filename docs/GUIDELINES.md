# Engineering guidelines

How we keep FamilyHome small, clear and easy to change. These rules are binding for people and agents. They are
deliberately short; if something is not covered here, choose the simplest option that keeps the security rules in
`AGENTS.md` intact, and ask when in doubt.

FamilyHome has one maintainer. Every rule here is judged by one question: does it help one person (plus local
agents) ship working features safely? Process that does not pass that test is removed.

## 1. Principles

1. **Working software first.** Build thin vertical slices that run end to end (UI → client store → sync → server →
   database) before widening or hardening them. A feature counts once it works on a device, not once it is specified.
2. **YAGNI.** Build what the current slice needs. No speculative extension points, options or layers "for later".
3. **One source of truth.** Every fact lives in one place: required behaviour in `openspec/specs/`, its implementation
   in code and tests, reasons in an ADR, plans in an OpenSpec change or the backlog. Other places link to it instead of
   repeating it.
4. **Small steps.** Small PRs, small files, small changes. Large changes are split.
5. **Security is part of the foundation, not a layer on top.** The rules in `AGENTS.md` ("Security") always apply.
   Hardening beyond the foundation is planned like a feature: when it is needed, not up front.

## 2. Repository layout

```
src/FamilyHome.Shared/      entities, sync contracts, permission rules – no UI or server dependencies
src/FamilyHome.Server/      API, sync, auth, data
src/FamilyHome.Client/      Avalonia UI, view models, local store, sync engine, platform interfaces
src/FamilyHome.Client.*/    platform heads (Android, Desktop): only platform code
tests/<Project>.Tests/      tests, mirroring the folder structure of the project under test
docs/                       GUIDELINES (this file), BACKLOG, architecture, security, threat model, docs/adr/
openspec/                   specs/ (required behaviour), changes/ (planned work), changes/archive/ (done)
```

**Feature folders.** New code is organised by feature, not by technical layer:

```
src/FamilyHome.Server/Features/<Feature>/   <Feature>Endpoints.cs, <Feature>Service.cs, …
src/FamilyHome.Client/Features/<Feature>/   <Feature>ViewModel.cs, <Feature>View.axaml(.cs), …
src/FamilyHome.Shared/Features/<Feature>/   entities and contracts of the feature
```

Cross-cutting code (auth, security, sync engine, data context, platform, theme) stays in its own top-level folder.
Existing code moves into this layout when a change touches it anyway; there is no big-bang move.

## 3. Code

- **One public type per file**, file named after the type. Soft limits: a file ≤ 300 lines, a method ≤ 40 lines.
  Crossing them is a signal to split, not a hard error.
- **Abstractions need a reason.** An interface exists only if there are two implementations today or it is a
  platform or test boundary (an interface in `FamilyHome.Client/Platform` with one implementation per head). No generic repositories over EF Core (the `DbContext` is the unit of
  work), no mediator or CQRS libraries, no base classes for a single subclass.
- **Fail loudly.** Unfinished code throws `NotSupportedException` (the analyzers reject `NotImplementedException`)
  or returns an explicit error; it never reports success for work it did not do. Catch only exceptions you can handle; `catch (Exception)` is allowed only at a
  boundary (hosted service loop, UI command, request pipeline) and must log.
- **Comments explain why, not what.** XML docs only where a public member is not self-explanatory.
- **TODOs** reference an OpenSpec change or the backlog: `TODO(<change-name>)` or `TODO(backlog)`. Free-floating TODOs are not
  added; existing `TODO Phase N` markers are converted when their code is touched.
- **No template leftovers or dead code.** Delete what is not used; git keeps the history.
- **Dependencies:** only with a reason, version in `Directory.Packages.props`, license compatible with Apache-2.0.

## 4. Tests

- Test behaviour through the public surface (endpoints via `TestServerFactory`, view models, services), not private
  details.
- Security logic gets positive **and** negative tests; every bug fix gets a regression test.
- Tests are fast and deterministic: time via `TimeProvider`, no network except the test database.

## 5. Documentation

- `docs/` explains **what** the system does and **why**; the code and the tests show **how**. Do not restate code in
  prose.
- Decisions with lasting impact get an **ADR**: `docs/adr/NNNN-short-title.md`, at most one page with the sections
  Context, Decision, Consequences. Accepted ADRs are not edited; a new ADR supersedes an old one.
- A PR updates documentation only where user-visible behaviour, operation or an architectural decision changed.
- **Language:** everything in the repository is English. Existing German text is translated when a change touches it
  (the section or file you edit). The app UI is German and English, only via `Resources/Strings*.resx`.

## 6. Pull requests and Definition of Done

One task = one branch = one PR, squash-merged by the owner — an agent merges only on the owner's instruction for that PR with every required check green ([contribution-workflow spec](../openspec/specs/contribution-workflow/spec.md)). A PR is done when:

- [ ] it does one thing and stays small (guideline: ≤ 400 changed lines, not counting lock files, generated files and
      `.resx`); larger work is split into PRs that each leave `main` working;
- [ ] it builds without warnings (analyzers are errors) and all tests pass;
- [ ] `scripts/security-gate.sh` is green;
- [ ] new behaviour has tests (security logic: positive and negative);
- [ ] documentation is updated where section 5 requires it, and no more;
- [ ] the PR title is a Conventional Commit (`AGENTS.md`, "Commits and branches"); the description says what changed
      and why, links the OpenSpec change if there is one, marks security-relevant changes, and has the section
      "Testing by the owner".

**Testing by the owner** starts with exactly one of "Before merging: needed", "optional", "not needed" or "not
possible", followed by commands with their expected output and what is due after merging (rebuild the DevContainer,
recreate the dev database, next release). Run every check you can run yourself and report the result instead of
handing it over; a check that could not run is reported as "not run" with the reason, never as passed.

Rule of thumb: the process and documentation part of a PR is not larger than its code part, except in PRs that are
only about documentation.

## 7. Working with agents

- **Serial by default.** One agent works on one task at a time.
- **Parallel only on disjoint features.** Two agents may work at the same time only if each stays inside its own
  feature folders (section 2) and neither touches the **shared zone**:
  - `src/FamilyHome.Shared/Sync/`, `src/FamilyHome.Shared/Security/` (incl. `PermissionRules`), `EntityBase`
  - `src/FamilyHome.Server/Program.cs`, `src/FamilyHome.Server/Data/`, `src/FamilyHome.Server/Auth/`,
    `src/FamilyHome.Server/Security/`
  - `src/FamilyHome.Client/App.axaml*`, `src/FamilyHome.Client/Data/`, `src/FamilyHome.Client/Sync/`,
    `src/FamilyHome.Client/Views/MainView.axaml*`
  - `Directory.*.props`, `*.slnx`, `.github/`, `.devcontainer/`, `deploy/`, `scripts/`, `docs/`, `AGENTS.md`,
    `openspec/config.yaml`, `openspec/specs/` (a change edits specs only through its deltas, merged on archive)

  A task that touches the shared zone runs alone. `Strings*.resx` is shared too, but add-only changes may run in
  parallel; the later PR resolves the conflict.
- **An agent reads** `AGENTS.md`, this file and its OpenSpec change before it starts, and follows the existing patterns
  of the code it touches.
- **An agent stops and asks** when a decision is not covered by the change, when it would have to change files
  outside the change's Impact, when the same check is still red after two attempts, or when a security rule would be
  weakened. It never suppresses findings to get a check green.
- **An agent merges a pull request only when the owner has told it to merge that specific pull request and every required check is green**; otherwise only the owner merges ([contribution-workflow spec](../openspec/specs/contribution-workflow/spec.md)). An agent never force-pushes and never names an AI provider, model or tool in commits, PRs or logs.

## 8. Planning

- **Active work** lives in `openspec/changes/` as OpenSpec changes: at most **five** open at a time, each leading to one
  PR. The flow (propose, apply, archive) is in `AGENTS.md`, the rules for the artifacts in `openspec/config.yaml`.
- **Everything else** is one line in `docs/BACKLOG.md`. A backlog line becomes a change only when it is next, written
  against the current code.
- **Phases** describe the order of features, not a schedule. The next phase is planned when the current one works.
