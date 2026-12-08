---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/<work-id>-<short-name>, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: []           # work IDs whose result this package needs; they must be in work/archive/ first
requires: []             # prerequisites outside work packages; each has a check under "Preconditions"
touches:                 # every file this package changes that exists at start (on main or created by depends_on), one per line; own new files are not listed
  - path/to/existing/file
base:                    # commit of main the package was written and checked against
size: S                  # S (≤ 3 steps, ≤ 5 files) | M (≤ 6 steps, ≤ 10 files) | L (≤ 8 steps, ≤ 15 files); larger → split
security_relevant: false # true if auth, permissions, crypto, pipeline or deployment are touched
---

# <Title of the work package>

> For authors: file name `work/wp-<work-id>-<short-name>.md`; rules in `work/README.md` ("Rules for authors").
> Steps are prose plus at most a few targeted snippets; never complete files, scripts or patches. Delete this note.

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
What is different once this is done, in 1–3 sentences, and why it is needed.

## Read first
- `docs/…` ch. …: why it matters for this package
- `src/…`: the existing pattern to follow

## Background and decisions
Only what the worker needs so that they don't have to decide anything themselves. Every decision with its reason.
What the author verified in the repo or tried out before writing the package.

## Out of scope
- …

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- `…` (new)
- `…` (only: …)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (status, `depends_on`, nobody else, `touches`).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks (the texts the steps rely on still exist): `grep -c '<exact text>' <file>` → `1`
- [ ] For each entry in `requires`: `<check command>` → `<expected result>`

## Steps
Each step: what to build, in prose, with the decisions that apply; then how to check it.

### Step 1: …
- Do: …
- Check: `…` → expected: …

## Tests
Test cases the worker must write; the implementation is up to the worker. Positive **and** negative cases.
- File `tests/…`:
  - positive: …
  - negative: …

If no tests are needed, write "none" and why.

## Documentation to update
- `docs/…` ch. …: what changes, in a few words
- or "none", and why

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] …

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR says …

### Owner verification
What the worker cannot check (rebuild, root, device, passkey, real release), with exact steps and expected results.
"None" if there is nothing.

## Stop conditions (in addition to `work/README.md`)
- …

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
