---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/3c247e78-translate-config, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [bd2b179e]   # glossary, renamed documents, language rules in CLAUDE.md
requires: []
touches:                 # files with German text at base; more may follow from later packages, hence the precondition that no other package is in progress
  - .devcontainer/Dockerfile
  - .devcontainer/docker-compose.yml
  - .devcontainer/post-create.sh
  - .editorconfig
  - .github/CODEOWNERS
  - .github/dependabot.yml
  - .github/workflows/ci.yml
  - .github/workflows/container.yml
  - .github/workflows/dco.yml
  - .github/workflows/dependabot-automerge.yml
  - .github/workflows/devcontainer.yml
  - .github/workflows/release-android.yml
  - .github/workflows/scorecard.yml
  - .github/workflows/security-lint.yml
  - .gitignore
  - .gitleaks.toml
  - .semgrep/familyhome.yml
  - BannedSymbols.txt
  - Directory.Build.props
  - deploy/.env.example
  - deploy/Caddyfile
  - deploy/docker-compose.yml
  - deploy/update.sh
  - scripts/security-gate.sh
  - src/FamilyHome.Server/FamilyHome.Server.csproj
  - src/FamilyHome.Client.Android/Properties/AndroidManifest.xml
  - src/FamilyHome.Client.Android/Resources/xml/data_extraction_rules.xml
  - src/FamilyHome.Client.Android/Resources/xml/network_security_config.xml
base: c4aac23
size: L                  # text-only translation, see the size note in work/README.md
security_relevant: true  # pipeline, deployment, firewall (comments and messages only)
---

# Translate the repository to English, part 2: configuration, pipeline, deployment

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Comments, messages and step names in configuration, pipeline, deployment and scripts are English. Nothing else changes.

## Read first
- The glossary and decisions in `work/archive/wp-bd2b179e-translate-docs.md`; the language lines in `CLAUDE.md`.
- `docs/SECURITY-CONCEPT.md` ch. 6.2 and the ruleset section: which check names are required on `main`.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **What is translated:** comments (`#`, `<!-- -->`, `//`); `echo`/`printf` texts and other messages in shell scripts;
  `message:` in `.semgrep/**`; the text after `;` in `BannedSymbols*.txt`; in workflows the **step** names (`- name:`
  inside `steps:`).
- **What stays:** workflow and job names (`name:` at workflow and job level). The ruleset requires checks by these
  names; renaming them would block every PR. All keys, values, commands, paths, image references and pins stay.
- Same translation rules as bd2b179e: meaning unchanged, US English, glossary.
- If the output of `scripts/security-gate.sh` is translated and a test or workflow greps for it, both change together.

## Out of scope
- C#/AXAML comments and strings (65c15bb6); documents (done in bd2b179e); resx; `work/`; lock files.
- Any functional change, even an obvious fix (log it instead).

## Allowed files
Only these files may be changed in the PR (plus this package file):
- the files listed under `touches`
- any other tracked configuration, pipeline, deployment or script file outside `src/**/*.cs`, `src/**/*.axaml`, `tests/`
  and `work/` in which German text is found in step 1 (listed in the log)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (bd2b179e archived).
- [ ] **No other package is in progress** (`grep -l '^status: in-progress' work/wp-*.md` lists nothing else).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `git ls-files docs/SPECIFICATION.md` prints the path; `grep -c 'Chat with the owner is in German' CLAUDE.md` → `1`.

## Steps

### Step 1: Inventory
- Do: list all tracked files outside `src/**/*.cs`, `src/**/*.axaml`, `tests/`, `work/`, resx and lock files that contain
  umlauts or common German words (`und`, `nicht`, `oder`, `wird`, `für`, `mit`, `wenn`, `ist`); save the list outside the
  repo and copy it into the log.
- Check: every file in the list is under `touches` or covered by "Allowed files".

### Step 2: Workflows and GitHub configuration
- Do: translate `.github/**` as decided.
- Check: `git diff -U0 HEAD~1 -- .github/workflows | grep -E '^[+-]\s*(- )?name:'` shows only step names (indented under
  `steps:`); `actionlint` and `zizmor` in the gate stay green.

### Step 3: DevContainer, deployment, scripts
- Do: translate `.devcontainer/**`, `deploy/**`, `scripts/**`.
- Check: `git diff HEAD~1 -- .devcontainer deploy scripts` reviewed line by line: only comments and message texts
  changed; ShellCheck and hadolint in the gate stay green.

### Step 4: Remaining configuration
- Do: `.editorconfig`, `.gitleaks.toml`, `.gitignore`, `.semgrep/**`, `BannedSymbols*.txt`, `Directory.*.props`,
  `*.csproj`, Android XML resources.
- Check: `dotnet build FamilyHome.slnx -warnaserror` and `dotnet build src/FamilyHome.Client.Android` succeed; the gate's
  Semgrep step stays green.

## Tests
- none new. The gate and both test projects must stay green; a test that asserts on a translated message is updated to
  the same English text.

## Documentation to update
- none.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] No workflow or job `name:` changed (step 2 check over `origin/main...HEAD`).
- [ ] The step 1 search over the same files → no output, except deliberate German (log each one).
- [ ] `git diff --name-only origin/main...HEAD | grep -E '\.(cs|axaml|resx)$|packages\.lock\.json$|^work/'` → only this
      package file.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green **with unchanged names**.
- [ ] The PR is marked security-relevant (text-only changes in pipeline, deployment and firewall).

### Owner verification
- After the merge, on `work-package-management`: re-run the anchor checks of open packages that grep text in these files.

## Stop conditions (in addition to `work/README.md`)
- A workflow or job name would change.
- A change beyond comments, messages and step names would be needed.

## Log (filled in by the worker)
- Status history:
- Assignee and model:
- PR:
- Time spent:
- Files found in step 1:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
