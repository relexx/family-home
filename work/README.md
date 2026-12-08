# Work packages – guide for workers and authors

A work package (`work/wp-<work-id>-<short-name>.md`) is a self-contained task for one worker (an AI or a person)
and leads to exactly one PR. This guide holds the rules that apply to **every** package. A package only contains what
is specific to it and refers to this guide for the rest. If a package and this guide contradict each other, stop and
ask the owner (see "Stop conditions").

Contents: [Rules for workers](#rules-for-workers) · [Rules for authors](#rules-for-authors) ·
[Packages and dependencies](#packages-and-dependencies)

## Rules for workers

### Language
Everything written into the repo is English: code, string literals, comments, documentation, commit messages, PR texts
and the log of the package. This also applies where surrounding files are still German. The app UI supports English
and German; user-facing texts go only into `Resources/Strings*.resx` (German neutral, English), never hard-coded.

### Before you start: can the package be claimed?
A package can be claimed only if **all** of the following hold. Run the commands from the repository root on an
up-to-date `main` (`git switch main && git pull --ff-only && git fetch origin --prune`); replace `<id>` and `<name>`.

1. `status: open` in the front matter.
2. Every ID in `depends_on` is archived:
   `for id in <ids from depends_on>; do ls work/archive/wp-$id-*.md >/dev/null 2>&1 || echo "NOT DONE $id"; done` → no output.
3. Every entry in `requires` is fulfilled; the package's "Preconditions" give a check command for each.
4. Nobody has claimed it: `git branch -a --list "*wp/<id>*"` and `gh pr list --state all --head wp/<id>-<name>` → both empty.
   Do not search for the work ID in PR texts; the PR that created the package mentions it too.
5. No package in progress touches the same files. This prints files that appear in `touches` of the package **and** of
   a package with `status: in-progress`:

```bash
touches() { awk '/^touches:/{t=1;next} t&&/^  - /{print $2;next} t{exit}' "$1"; }
mine=work/wp-<id>-<name>.md
for f in $(grep -l '^status: in-progress' work/wp-*.md); do comm -12 <(touches "$mine" | sort) <(touches "$f" | sort) | sed "s|^|$f: |"; done
```

   → no output. Otherwise wait, or tell the owner.
6. `main` has not moved in a way that breaks the package: if `git rev-list --count <base>..origin/main` is not `0`,
   run the anchor checks in the package's "Preconditions". They must all pass.

If any of these fails: **do not start**, tell the owner.

### Claiming
1. `git switch -c wp/<id>-<name>`
2. In the front matter, set `status: in-progress` and fill in `branch` and `assignee`. Add a line to "Status history" in the log.
3. `git commit -s -m "WP <id>: claimed" work/wp-<id>-<name>.md` and `git push -u origin HEAD`. Only the pushed branch counts as a claim.

### While working
- **The package is the assignment.** Change only the files in "Allowed files", work through the steps in order, and
  build what the package describes. How you implement it is up to you, within the decisions and limits of the package.
- **Read first.** Read the files and chapters listed under "Read first" before step 1, and follow the patterns of the
  existing code (naming, structure, test style). Do not invent a second way of doing something that already exists.
- **Commits:** one commit per step, `git commit -s -m "WP <id> step <n>: <what>"`. Fix-ups of a step get their own
  commit with the same prefix. Every commit is signed (the DevContainer does this automatically).
- **Checks:** run every check of a step before you go on. A check counts as passed only if you saw the expected result.
  A check that cannot run in your environment is reported as "not run" with the reason, never as passed.
- **Tests:** write the cases listed under "Tests" of the package, positive **and** negative. Every new piece of
  security logic needs at least one negative test.
- **Documentation:** update exactly what "Documentation to update" lists, in the same PR.
- **Not allowed, ever:**
  - destructive git commands: `git reset --hard`, `git push --force` (also `--force-with-lease`), `git clean -fdx`,
    `git checkout -- .`, rewriting history that is already pushed;
  - changing any other `work/wp-*.md` than your own, or anything in `work/archive/` (the only exception: moving your
    own package there at completion);
  - adding packages, actions, images or tools that the package does not name;
  - suppressing findings: `#pragma warning disable`, `[SuppressMessage]`, `.editorconfig` severities, `// nosemgrep`,
    `# shellcheck disable`, zizmor or gitleaks ignores, `--no-verify`;
  - disabling commit signing (`--no-gpg-sign`, `-c commit.gpgsign=false`) or the DCO sign-off.

### Stop conditions (general)
**Stop immediately** if any of the following happens: set `status: blocked`, add a line to "Status history", write what
you found under "Questions to the owner", commit, push, and ask the owner. Do not improvise, weaken or suppress anything.
- The same check is still red after **two** attempts to fix it.
- A check gives a different result than the package expects.
- A change outside the allowed files would be needed.
- The task would deviate from the package's decisions, from `docs/SPEZIFIKATION.md` or from `docs/SICHERHEIT.md`.
- The package contradicts this guide or itself, or leaves a decision open that you would have to make.
- A commit cannot be signed.
- A check cannot really run in your environment, and the package names no fallback for it.
- The Security Gate or a CI check is red and the cause is not obviously a typo of your own.
- Each package adds its own stop conditions.

### Completion
1. Run all checks under "Checks" of the package. They include, for every package:
   - `scripts/security-gate.sh` is green;
   - `git diff --name-only origin/main...HEAD` lists only allowed files and this package file;
   - every commit is signed: `for c in $(git rev-list origin/main..HEAD); do git cat-file -p "$c" | grep -q 'BEGIN SSH SIGNATURE' || echo "UNSIGNED $c"; done` → no output;
   - every commit is signed off: `for c in $(git rev-list --no-merges origin/main..HEAD); do git log -1 --format=%B "$c" | grep -q '^Signed-off-by: ' || echo "NO SIGN-OFF $c"; done` → no output.
2. Fill in the log completely, set `status: done`, add a line to "Status history", move the file with
   `git mv work/wp-<id>-<name>.md work/archive/`, commit (`WP <id>: done`), push. `done` on the branch is the worker's
   claim; it only counts once the owner merges the PR (see "Acceptance by the owner"). Never edit the overview in
   this file.
3. Open a PR against `main`. Title: the package title followed by `(WP <id>)`.
   - Fill in the PR template (`.github/pull_request_template.md`) completely; a list of commits is not a description.
   - Reference the package file. If `security_relevant: true`, mark the PR as security-relevant.
   - Say what was **not** tested for real: checks reported as "not run", things only tested with stubs, and everything
     under "Owner verification".
   - Add a section `## Testing by the owner` that starts with exactly one of "Before merging: needed", "optional",
     "not needed" or "not possible", followed by the steps from "Owner verification" as commands with their expected
     output, and what is due after merging (e.g. rebuild the DevContainer, recreate the dev database). Give full
     links, not only `#<number>`. Run every check you can run yourself and report its result instead of handing it over.
   - No attribution: commit messages, the PR title and text and the log never name an AI provider, model or tool. No
     `Co-Authored-By` trailer for an agent, no "Generated with …" line; the assignee is a neutral label (see "Log format").
4. Do not merge it yourself. After review comments, fix them in new commits on the same branch; the status stays
   `done`. If a stop condition comes up during review, move the file back to `work/`, set `status: blocked`, and ask.

### Log format
Every package ends with this log, filled in by the worker:

```markdown
## Log (filled in by the worker)
- Status history: <date> <status> <who>, one line per change
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
```

A package may add lines (e.g. "Device test").

### Acceptance by the owner
The owner reviews the PR, including "Testing by the owner", and then either
- squash-merges it: this is the acceptance, and the package arrives on `main` as `done` in `work/archive/`; or
- asks for changes in the PR: the worker makes them in new commits (see "Completion", step 4); or
- closes it unmerged: on `main` the package is still `open`, so nothing has to be undone there.

The owner does not edit the package file for acceptance.

## Rules for authors
Packages are written (by the owner or by an AI agent for the owner) only on the long-lived branch `work-package-management`
and reach `main` by PR. Bring the branch up to date first:
`git switch work-package-management && git pull --ff-only && git merge origin/main`.

- **Template:** start from `work/workpackage.template.md`. Work ID: `openssl rand -hex 4`; check that it exists neither
  in `work/` nor in `work/archive/`.
- **No open decisions.** Settle every decision with the owner before writing; record it with its reason under
  "Background and decisions".
- **Prose, not code.** Steps describe in prose *what* to build and *which constraints* apply; the worker writes the code.
  - Allowed snippets: interfaces and signatures, routes, status codes, configuration keys, exact strings (log and error
    messages, resx keys, anchor texts that must be found or replaced), commands with their expected result, and single
    lines where one exact form matters (e.g. a pinned digest, a SQL privilege).
  - Not allowed: method bodies, complete files or scripts, patches, "replace the file content with the following".
  - Make the result checkable instead: concrete checks with expected output, and a list of test cases.
- **Verify before writing.** Check every fact the package relies on in the repo (file names, current code, versions).
  Try non-trivial approaches yourself in a throwaway location, but keep that code out of the package; write down what
  was verified under "Background and decisions".
- **Front matter:**
  - `depends_on`: packages whose result this one needs functionally. Check that the dependency is real and complete:
    a package that uses something another package creates depends on it.
  - `requires`: prerequisites outside work packages (a merged PR, a rebuilt DevContainer, a device), each with a check
    command under "Preconditions".
  - `touches`: every file the package changes that exists when the package starts, one per line: files on `main` at
    `base` and files created by packages in `depends_on`. Files the package creates itself are not listed. Workers use
    it to avoid parallel work on the same files (see "Before you start").
  - `base`: the commit of `main` the package was written and checked against. "Preconditions" list anchor checks
    (e.g. `grep -c '<exact text>' <file>` → `1`) for every text the steps rely on.
  - `size`: S (≤ 3 steps, ≤ 5 files), M (≤ 6 steps, ≤ 10 files), L (≤ 8 steps, ≤ 15 files). Anything larger is split
    into packages that depend on each other, each with its own PR. Exception: a text-only change across the repo (the
    translation packages) cannot be cut below 15 files in a useful way. Such a package is L, lists the files it knows
    under `touches`, and requires as a precondition that **no other package is in progress**.
- **Sections:** every section of the template is filled in. "Tests" and "Documentation to update" are never left out;
  if nothing is needed, write "none" and why.
- **Things the worker cannot do** (rebuild the DevContainer, root, a phone, a passkey, a real release) go under
  "Owner verification", with exact steps and expected results.
- **Formatting:** never indent code blocks under list items; exclude `work/` from checks that grep the diff (the log
  mentions the checks themselves).
- **Keep this overview current:** add, change or remove the package in "Packages and dependencies" below in the same
  commit.

## Packages and dependencies
Packages and their functional dependencies (`depends_on`). What counts is `work/archive/`: a package is done once it
is there on `main`. Archived packages are removed from this table in batches on `work-package-management` (workers
never edit it, so that parallel PRs do not conflict here). Status on `main`: `grep -H '^status:' work/wp-*.md`.
A package can start once everything it depends on is archived; packages without a path between them can run in
parallel, as long as their `touches` do not overlap.

| ID | Package | Size | Depends on |
|---|---|---|---|
| 0267980f | Visibility `Family \| ParentsOnly \| Private` | M | 20729c23 |
| c3d5d6cb | Tamper-evident audit log (`AuditTrail`) | M | 0953631b |
| 2cf5ed3c | Passkey service (WebAuthn registration and assertion) | L | 20729c23, c3d5d6cb |
| 749e9d04 | Step-up endpoint and filter | M | 2cf5ed3c |
| 3399485c | Commit the Android lock file, pin the .NET SDK | L | – |
| 225cf580 | Passkeys and step-up (Android client) | L | 749e9d04, 3399485c |
| 04bffcf2 | Device certificate renewal (server) | M | 20729c23, c3d5d6cb |
| 628dba23 | mTLS client with a Keystore key | L | 225cf580, 04bffcf2, d9c32f8d, d8d53bfc |
| 674503b1 | Enrollment foundation (data model, codes, approval policy) | L | 20729c23, 04bffcf2 |
| 14aab0cb | Enrollment: first setup | L | 674503b1, 2cf5ed3c, c3d5d6cb, d9c32f8d |
| 861ffbbc | Enrollment: invitations and join | L | 14aab0cb, 749e9d04 |
| fd8c42ce | Enrollment: approval, rejection, expiry | M | 861ffbbc |
| d8d53bfc | Small hardening from the security audit (incl. no cleartext in release) | L | – |
| 96309dea | Release pipeline guard | S | – |
| e25acec2 | No AI attribution in commits and PRs | L | 62b65119 |
| 68fe7805 | Behaviour test of both Caddyfiles in CI | S | – (requires PR #80) |
| bd2b179e | Translate the repository to English: documents | L | 3399485c, d188095c, 74a8edc6 |
| 3c247e78 | Translate the repository to English: configuration and pipeline | L | bd2b179e |
| 65c15bb6 | Translate the repository to English: code | L | 3c247e78 |
| 760084d4 | Secure storage: Android Keystore (AES-GCM), desktop dev store | S | – |
| 8b943d5b | Encrypted local database (SQLite3 Multiple Ciphers), client test project | L | 760084d4, 3399485c |
| 63a65391 | Recurrence expansion and RRULE validation in Shared | M | – |
| 44921f73 | Outbound HTTP of the server: SSRF guard | M | – |
| 56ec4108 | Sync entity registry: client-writable fields, validation, patches | L | 0267980f, 63a65391 |
| 89f4d69d | Permission rules for every synchronized entity type | M | 0267980f |
| 04c66a07 | Sync push on the server | L | 56ec4108, 89f4d69d, 674503b1, c3d5d6cb |
| 24cda07e | Sync pull on the server: filtered changes, revocations, resync, retention | L | 04c66a07 |
| ede82fc9 | SyncHub: groups, SSE only, disconnect on revocation, connection lifetime | M | 04c66a07 |
| 32f39afd | Client local store: outbox, server shadow, rebase | L | 8b943d5b, 56ec4108, 24cda07e |
| b5e9a2ed | Client sync loop: push, pull, live signal, status | L | 32f39afd, 628dba23, ede82fc9 |
| 2be3b239 | Security policy: values, presets, fixed "Balanced" store | S | – |
| eb633273 | Version negotiation between app and server | M | 674503b1 |
| 0547cf32 | Reminder planner (next 14 days, catch-up, lock-screen flag) | M | 32f39afd, b5e9a2ed, 63a65391 |
| 2d5cf086 | Android reminders: exact alarms, notifications, actions | M | 0547cf32 |
| c8a015c5 | Background sync (WorkManager) and app lifecycle | M | b5e9a2ed |
| 5e6c1507 | Device management: list, block, unblock; explicit "revoked" signal | L | fd8c42ce, ede82fc9 |
| 15c7bae5 | Local wipe when the device is blocked or revoked | M | b5e9a2ed, c8a015c5, 5e6c1507, c8a3d987 |
| c8a3d987 | App enrollment state, /me, start screen routing | M | 628dba23, 861ffbbc, 32f39afd |
| 92ed3b38 | ICS subscriptions on the server (school holidays) | L | 44921f73, 04c66a07, 63a65391, 2be3b239 |
| 3e2cd614 | Family settings through the sync | M | 24cda07e, 32f39afd |
| 63eda24d | App: set up a new family server | L | c8a3d987, 14aab0cb, 225cf580, 3e2cd614 |
| 3d934f9b | App: join with a typed invitation code | M | c8a3d987, 225cf580, fd8c42ce |
| 5be04f05 | App: invite members and approve waiting devices | L | c8a3d987, fd8c42ce, 225cf580, b5e9a2ed |
| 6f1c476f | App: device list, block and unblock | S | 5e6c1507, 5be04f05 |
| 0ad3e711 | Security actions engine: kinds, decisions, waiting periods, objections | L | fd8c42ce, 5e6c1507, 2be3b239 |
| dc8b5fd5 | Recovery stage 0: new device signs in with an existing passkey (server) | L | 0ad3e711, 861ffbbc |
| b58f64ee | App: sign in with an existing passkey; expired certificate | M | dc8b5fd5, 3d934f9b, 5be04f05 |
| 1536555c | Recovery stage 1: new passkey on an enrolled device | M | 0ad3e711, 225cf580 |
| c6e2c588 | Recovery stage 2b: recovery code with R1, R2, R4, R7 (server) | L | 0ad3e711, dc8b5fd5 |
| a29a88cf | Recovery stage 2a: admin reset by presence ceremony (server) | M | c6e2c588 |
| 9077508f | Recovery stage 3: host console issues a new recovery code | S | c6e2c588, 14aab0cb |
| 56cc0580 | App: recovery screens, security actions, reset banner | L | c6e2c588, a29a88cf, b58f64ee |
| acbb0333 | Lists: overview and list management (raw UI) | M | 32f39afd, 3e2cd614, c8a3d987 |
| f68270c8 | Lists: items, quick add, detail view, item reminders | L | acbb0333 |
| 8c4ea6e1 | Shopping: store order, merged duplicates, server-derived suggestions | L | f68270c8, 24cda07e |
| c05024bc | Lists: templates and "reset all ticks" | S | f68270c8 |
| 9ba2be17 | Lists: trash (30 days) and server cleanup of done items | M | acbb0333, 24cda07e |
| d631cbed | Lists: export as JSON with step-up and audit | M | f68270c8, 225cf580, 2be3b239 |
| 61bacd9b | Local full-text search (FTS5) | M | 32f39afd, f68270c8 |
| a2c1f97d | Calendar: occurrence queries and event editing incl. series | L | 32f39afd, 63a65391, 3e2cd614, c8a3d987 |
| 3b118a4b | Calendar: month, week, 3 days, day, agenda; filters | L | a2c1f97d |
| 6bb903ea | Today tab: agenda plus due items | S | a2c1f97d, f68270c8 |
| 4110a2ca | Public holidays and birthdays as virtual calendars | S | a2c1f97d, 3e2cd614 |
| 472a499a | Linking lists and items with events | M | 3b118a4b, f68270c8 |
| b6a48355 | App lock with biometrics; strong biometrics for private content | M | c8a3d987, 2be3b239, c8a015c5 |
| 4924b273 | Sync status in the top bar and rejected changes | S | b5e9a2ed |
| c37e2454 | Account management: roles and admin right with "equal parents" | L | 0ad3e711, 24cda07e, 56cc0580 |
| 4edddacd | Members leave: deactivation, private export, deletion after 30 days | M | c37e2454, d631cbed, 5e6c1507 |
| 4420b0dc | Android UI hardening: secure screens, keyboard learning, overlays | M | 63eda24d, 3d934f9b, 5be04f05, f68270c8, a2c1f97d |
| 984998b2 | CalDAV protocol client | L | 44921f73 |
| bdaac85e | CalDAV sources: bidirectional family calendars | L | 984998b2, 92ed3b38, 2be3b239, 0ad3e711 |
| 1d87ccc8 | Test server on Hetzner: cloud-init and installation guide | M | – |
| 60993fe4 | Signed update manifest v2 (ECDSA P-256, expiry) and server relay | M | 44921f73, 96309dea (requires owner key) |
| c287d9ed | Self-updater for the Direct variant | M | 60993fe4, eb633273, c8a015c5 |
| 1dea44df | Encrypted off-site backups with restic, tested restore | M | 1d87ccc8 |
| 26e5d124 | Staged rollout (48 h, security releases at once), migrate step | M | 1dea44df |
| 74a8edc6 | Initial EF Core migration (last in Phase 1, nothing else in progress) | M | bdaac85e, 4edddacd, 9ba2be17, 8c4ea6e1, 1536555c, a29a88cf, 9077508f, d631cbed, 60993fe4 |
| af61dc79 | Theme: Android dynamic color and dark mode wiring | S | – (requires device) |
| edf330b1 | Spike: QR display and in-app scanning without Google libraries | S | – (requires device) |
| 330923cb | TLS key pinning of the family server (SPKI, backup pin, rotation) | L | c8a3d987, eb633273, 1d87ccc8 (requires device) |
| 8a7b2193 | Family CA rotation without re-enrollment | M | 04bffcf2, 749e9d04, c3d5d6cb, 2be3b239 |
| afef6b76 | Android key attestation verification at enrollment | L | 14aab0cb, 861ffbbc, dc8b5fd5, 44921f73, 2be3b239 |
| a1de36ff | Audit log: admin endpoint with chain check, raw screen | M | c3d5d6cb, 749e9d04, 56cc0580 |
| 0a99a07c | Weekly security runs: ZAP API scan, MobSF, parser fuzzing | L | 92ed3b38, 984998b2 |

Chains of the security core (a package needs all of its predecessors from the table, not only the one shown here):
- 0953631b → c3d5d6cb → 2cf5ed3c → 749e9d04 → 225cf580 → 628dba23
- 20729c23 → 04bffcf2 → 674503b1 → 14aab0cb → 861ffbbc → fd8c42ce
- d9c32f8d → 14aab0cb and d9c32f8d → 628dba23 (the dev proxy is needed for setup tests on Caddy and for the device test)
- d8d53bfc → 628dba23 (debug-only network config file)
- 3399485c, d188095c → bd2b179e → 3c247e78 → 65c15bb6 (translation last, it touches almost every file; each needs
  that no other package is in progress)
- 74a8edc6 → bd2b179e (the translation waits for the end of Phase 1: the open Phase 1 packages quote the German
  documents by name, chapter and text)
