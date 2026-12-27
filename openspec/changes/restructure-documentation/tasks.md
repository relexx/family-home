# Tasks

## 1. Developer guides

- [ ] 1.1 Create `docs/development/devcontainer.md` from the README sections "Development in the DevContainer" (with
  "Named volumes", "Commit signing key", "GitHub CLI login", "Wayland socket") and "Testing on the phone" (with the
  paragraph "Development device"). Keep the text; adjust only relative links (they now start from
  `docs/development/`) and add a short list of the sections at the top. Check: every sentence of those README sections
  is in the new file (compare with `git show main:README.md`).
- [ ] 1.2 Create `docs/development/repository-settings.md` from "GitHub-Repository und Regeln", translated to English.
  Replace the bullets of the ruleset "main schützen" (pull request only, signatures, squash, reviews, bypass, required
  checks, auto-merge) with one paragraph that links `openspec/specs/contribution-workflow/spec.md`; keep "Code
  security", environment `release`, the two tag rulesets and the release secrets as they are. Check: every fact of the
  old section is either in the new file or in the contribution-workflow spec.

## 2. Hosting guide and index

- [ ] 2.1 Create `docs/hosting/self-hosting.md` from "Selbst hosten (Entwurf)", translated to English, keeping the
  draft marker, the tips, the command block and the link to `docs/SECURITY-CONCEPT.md`. Check: the command block is byte for
  byte the old one.
- [ ] 2.2 Create `docs/README.md`: one line per document under `docs/` (audience and what it answers) for the three
  new guides, `SPECIFICATION.md`, `SECURITY-CONCEPT.md`, `THREAT-MODEL.md`, `GUIDELINES.md`, `BACKLOG.md`, the folder `adr/`
  if it exists, a pointer to `openspec/specs/`, and `docs/user/` marked as planned. Check: the command
  `for f in $(find docs -name '*.md' ! -path 'docs/adr/*' ! -name README.md); do grep -q "${f#docs/}" docs/README.md || echo "missing: $f"; done`
  prints nothing.

## 3. README and references

- [ ] 3.1 `README.md`: remove the moved sections. "Für Entwickler & Technikinteressierte" keeps its intro list and the
  status line and gets links to `docs/README.md`, the two developer guides and the hosting guide; for each removed
  heading leave one line "moved to …" so old anchors still lead somewhere. In step 1 of "So kommt FamilyHome zu euch",
  link `docs/hosting/self-hosting.md`. The family sections stay unchanged. Check: `wc -l README.md` is below 200.
- [ ] 3.2 Repoint the references to moved README sections, translating only the comment lines you touch:
  `.devcontainer/Caddyfile.dev` (2), `.devcontainer/init-firewall.sh`, `src/FamilyHome.Client.Android/FamilyHome.Client.Android.csproj`,
  `src/FamilyHome.Server/Program.cs`, `CONTRIBUTING.md` (step 4), `docs/SECURITY-CONCEPT.md` (ch. 8 stub). Leave the
  donation-link mentions in `docs/SECURITY-CONCEPT.md` and `docs/SPECIFICATION.md`; that link stays in the README. Check:
  `git grep -n -E 'README[^.]|README\.md' -- ':!openspec/changes/archive' ':!README.md'` shows only the donation-link
  mentions, `docs/README.md` and links to the new guides.
- [ ] 3.3 `docs/BACKLOG.md`: add one line for `move-user-guide`: move the family sections of the README to `docs/user/`,
  translate them, make `README.md` a landing page (and add its requirement to the `documentation` spec). Check: the
  line is in the section that matches its priority (after the walking skeleton).
- [ ] 3.4 Check all relative links: for every Markdown file outside `openspec/changes/archive/`, every link target of
  the form `](path)` that is not a URL or an anchor exists relative to the file. A short shell loop (find, grep -o,
  test -e) is enough; it prints nothing. Record the loop and its result in this task.

## 4. Finish

- [ ] 4.1 `openspec validate --all --strict` passes; `scripts/security-gate.sh` is green (two comment-only edits in
  project files, so the build and `dotnet format` must pass).
- [ ] 4.2 Documentation per docs/GUIDELINES.md section 5: this change is the documentation; no ADR (design.md
  records the decisions, none changes the architecture).
- [ ] 4.3 Write the PR section "Testing by the owner": before merging optional (open `docs/` on the branch in the
  GitHub web view and follow the links); after merging nothing.

## Workflow follow-up

- Archive as the last commit of the implementation PR: `docs(openspec): archive restructure-documentation`. The folder
  is `openspec/changes/archive/YYYY-MM-DD-restructure-documentation/`, and the archive creates
  `openspec/specs/documentation/spec.md`.
