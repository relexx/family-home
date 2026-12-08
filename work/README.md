# Work packages

A work package (`work/wp-<work-id>-<short-name>.md`) is one task for one worker (an agent or a person) and leads to
exactly one PR. General rules for code, PRs and agents are in [docs/GUIDELINES.md](../docs/GUIDELINES.md); this file
only adds what is specific to work packages.

- At most **five** packages are open or in progress at a time. Everything else is one line in
  [BACKLOG.md](BACKLOG.md).
- Finished packages are in `archive/`.
- **Legacy packages:** packages written before 2026-12-08 in the old, long format are frozen until they are triaged
  (kept, shortened, moved to the backlog or dropped). Do not start a package whose front matter has `touches:` and
  `base:` fields.

## Writing a package

- Write it only when it is next, against the current `main`. Use [workpackage.template.md](workpackage.template.md);
  work ID: `openssl rand -hex 4`, unique in `work/` and `work/archive/`.
- **At most one page.** If it does not fit, the task is too big: split it.
- **No open decisions.** Settle them with the owner first and write them down with their reason.
- **Prose, not code.** Describe what to build and which constraints apply; the worker writes the code. Allowed
  snippets: signatures, routes, configuration keys, exact strings, commands with their expected result.
- **Scope** lists the folders and files the package may change. It decides whether packages can run in parallel
  (docs/GUIDELINES.md, section 7).
- Verify every fact the package relies on (file names, current code, versions) before writing it.
- A new package goes to `main` by PR like any other change, on its own or together with related work.

## Doing a package

1. **Start** only if `status: open`, every package in `depends_on` is in `archive/` on `main`, no branch
   `wp/<id>-*` exists yet, and the parallel rule in docs/GUIDELINES.md section 7 allows it.
2. **Claim:** `git switch -c wp/<id>-<short-name>`, set `status: in-progress` and `assignee` (a neutral label such as
   `agent`), commit (`WP <id>: claimed`), push. Only the pushed branch counts.
3. **Work** through the steps in order and run each step's check; a check that could not run is reported as "not run"
   with the reason, never as passed. Commit per step (`WP <id> step <n>: <what>`), always with sign-off (`-s`).
4. **Never:** change files outside the scope, add dependencies or tools the package does not name, suppress findings
   (`#pragma`, `.editorconfig`, `nosemgrep`, `shellcheck disable`, scanner ignores, `--no-verify`), disable commit
   signing or sign-off, force-push, or rewrite pushed history.
5. **Stop** in the cases listed in docs/GUIDELINES.md section 7 and in the package: set `status: blocked`, write the
   question in the log, commit, push, and ask the owner.
6. **Finish:** run the checks of the package and `scripts/security-gate.sh`, fill in the log, set `status: done`,
   `git mv` the package to `archive/`, commit (`WP <id>: done`), push, and open a PR (below). Never merge it yourself.

## The pull request

- Title: the package title followed by `(WP <id>)`. Fill in `.github/pull_request_template.md`; link the package.
- Mark it security-relevant if the package says so.
- Section **"Testing by the owner"** starts with exactly one of "Before merging: needed", "optional", "not needed" or
  "not possible", followed by commands with their expected output and what is due after merging (rebuild the
  DevContainer, recreate the dev database, next release). Run every check you can run yourself and report the result
  instead of handing it over.
- No attribution: commit messages, PR texts and the log never name an AI provider, model or tool.

The owner either squash-merges the PR (this is the acceptance), asks for changes (new commits on the same branch), or
closes it (on `main` the package is still `open`).
