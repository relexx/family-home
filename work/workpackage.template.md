---
status: open             # open | in-progress | blocked | done
assignee:                # neutral label (e.g. agent), never a provider, model or tool name
depends_on: []           # work IDs that must be in work/archive/ first
scope:                   # folders and files this package may change (decides parallel work, docs/GUIDELINES.md §7)
  - src/FamilyHome.Server/Features/<Feature>/
size: S                  # S (≤ 3 steps) | M (≤ 6 steps); anything larger is split
security_relevant: false # true if auth, permissions, crypto, pipeline or deployment are touched
---

# <Title>

> For authors: at most one page; rules in work/README.md. Delete this note.

**Worker:** read `CLAUDE.md`, `docs/GUIDELINES.md` and `work/README.md` first.

## Goal
What works once this is done, in 1–3 sentences, and why it is needed now.

## Context and decisions
What the worker needs so that it does not have to decide anything: the decisions with their reason, the existing
code to follow, preconditions with a check command.

## Steps
### 1. <What>
What to build, in prose. Check: `<command>` → `<expected result>`

## Tests
Cases to write (positive and negative), or "none" and why.

## Done when
- [ ] <observable result>
- [ ] Owner testing: what the worker cannot check itself (device, rebuild, release), with steps, or "none".

## Stop if
Package-specific stop conditions in addition to docs/GUIDELINES.md §7, or "nothing specific".

## Log
- Status history: <date> <status> <who>
- Checks not run, with reason:
- Questions and deviations:
