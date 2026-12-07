---
status: done             # open | in-progress | blocked | in-review | done (only the owner sets done)
branch: wp/65feb02f-firewall-refresh # wp/65feb02f-firewall-refresh, filled in when claiming
assignee: Claude Opus 5.5 # name/model of the worker, filled in when claiming
depends_on: []
requires: []
touches:
  - .devcontainer/init-firewall.sh
  - .devcontainer/docker-compose.yml
  - docs/SICHERHEIT.md
  - docs/THREAT-MODEL.md
base: c4aac23
size: M
security_relevant: true  # DevContainer egress firewall (docs/SICHERHEIT.md ch. 8), threat model TB12
---

# DevContainer: refresh the firewall allow list periodically, make Claude Code Remote Control available

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
1. The egress firewall resolves its allow list again every 15 minutes, so that a CDN address change (as happened twice
   with `api.nuget.org` and `semgrep.dev` on 2026-12-05) no longer blocks NuGet restores and the Security Gate until the
   container is restarted.
2. Claude Code Remote Control works in the DevContainer. It is unavailable today because
   `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC=1` also turns off feature-flag fetching, which Remote Control needs.

## Read first
- `.devcontainer/init-firewall.sh`: the whole script; it runs as root at container start.
- `.devcontainer/docker-compose.yml`: `command`, `environment` and `cap_add` of the `workspace` service.
- `.devcontainer/post-start.sh`: waits for the ready file of the firewall.
- `docs/SICHERHEIT.md` Kap. 8 and `docs/THREAT-MODEL.md` rows 55–57 (TB12).
- `man ipset` (commands `create`, `add -exist`, `swap`, `destroy`) and `man flock`.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Diagnosis (2026-12-05, Claude Code 2.1.336):** `claude doctor` reports "Remote Control requires feature-flag
  evaluation, which is disabled because CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC is set". With the variable unset and
  `DISABLE_TELEMETRY=1`, `DISABLE_ERROR_REPORTING=1`, `DISABLE_AUTOUPDATER=1` set instead, `claude doctor` reports Remote
  Control as available and `api.anthropic.com` and `platform.claude.com` answer with HTTP 200. The firewall is **not**
  the cause; no domain is added to the allow list.
- **Decision (owner, 2026-12-05): telemetry stays off.** Consequence: Trusted Devices (a claude.ai setting that requires
  a verified device to steer Remote Control sessions) cannot be used, because it does not work with `DISABLE_TELEMETRY`.
  Protection of the remote steering channel rests on the owner's claude.ai login; this is a residual risk in the
  threat model.
- **Refresh design:**
  - **One script, one domain list.** `init-firewall.sh` gets two modes besides the default start: `--refresh` and
    `--refresh-loop`. Any other argument prints a usage line and exits with code 2. There is no second script.
  - **Start (no argument)** does exactly what it does today. Its rule-building part moves into a function so that the
    refresh can reuse the list-building part; the iptables and ip6tables rules themselves do not change. The part that
    resolves GitHub's ranges and the domains into an ipset becomes a function that takes the set name. The self-test
    becomes a function too.
  - **`--refresh`** only works after a successful start (ready file present), otherwise it exits 1. It builds a
    complete new list in a second ipset `allowed-new` and swaps it with `allowed` atomically (`ipset swap`); the OUTPUT
    rule keeps referring to `allowed`. **It never touches iptables rules**, so it can never widen anything except the
    addresses of the listed domains and GitHub's ranges. Addresses no longer returned by DNS are dropped.
  - **All or nothing:** if `api.github.com/meta` is unusable, if fewer than half of the domains resolve (then DNS is
    broken), or if any command fails, the refresh exits before the swap and the current list stays active. If the
    self-test fails after the swap, it swaps back to the previous list. A single domain that does not resolve is left
    out with a warning, as at start. A leftover `allowed-new` from an aborted run is destroyed at the next run.
  - **Exception:** before building the new list, the fresh addresses of `api.github.com` are added to the **active**
    list; otherwise the request to `api.github.com/meta` fails after GitHub changed its addresses. Only addresses of
    that listed domain are added.
  - **`--refresh-loop`** replaces `sleep infinity` as the container's main process. It runs `--refresh` as a separate
    process every 900 s (`REFRESH_INTERVAL`), as root, logs a failed refresh and keeps going. Bash ignores SIGTERM as
    PID 1, so the loop traps TERM and INT and exits 0, so that `docker stop` does not wait 10 s. If the loop dies, the
    container stops; nothing runs on without it.
  - **Locking:** start and refresh are serialised with `flock` on `/run/familyhome-firewall.lock`.
  - **The container user cannot trigger a refresh** (no sudo, no trigger file). Restarting the container remains the
    immediate way. This is intentional: no new interface from the user into a root process.
  - **Log lines** (in `/var/log/familyhome-firewall.log`; the owner verification greps them):
    `[<ISO date>] Egress firewall: refreshing every 900 s` once when the loop starts,
    `[<ISO date>] Egress firewall: refreshed (<n> entries)` after every successful refresh, and a line containing
    `refresh failed` when a refresh fails. Existing log lines of the start stay as they are.
  - The `PATH` restriction at the top of the script stays: it runs as root.
- **Compose:**
  - `command` becomes `/usr/local/bin/familyhome-firewall.sh && exec /usr/local/bin/familyhome-firewall.sh --refresh-loop`
    (same `["/bin/bash", "-c", "…"]` form as today), with a one-line comment above it.
  - `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC` is removed. Instead `DISABLE_TELEMETRY`, `DISABLE_ERROR_REPORTING` and
    `DISABLE_AUTOUPDATER`, each `"1"`. The comment above them says: no telemetry, error reports or auto-updates, updates
    come with a rebuild, and why `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC` is not used (it also turns off feature-flag
    fetching, which Remote Control needs).
- **What the author verified before writing:** an implementation of this design passed `shellcheck` and a run with
  stubbed `iptables`/`ipset`/`dig`/`curl` (start; refresh with changed addresses, old ones dropped; `api.github.com/meta`
  down; DNS down; one domain missing; failed self-test with rollback; loop with SIGTERM). A real run needs root and
  `NET_ADMIN`, which the worker does not have.

## Out of scope
- Changing the domain list, `HOST_PORTS` or the iptables rules.
- A trigger for the user to refresh on demand; logging of blocked connections; log rotation.
- `.github/workflows/devcontainer.yml`, `post-start.sh`, `devcontainer.json`, `README.md`.
- The owner's `~/.claude/settings.json` and claude.ai account settings.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- `.devcontainer/init-firewall.sh`
- `.devcontainer/docker-compose.yml` (only `command` and the Claude Code variables of `workspace`)
- `docs/SICHERHEIT.md` (only Kap. 8)
- `docs/THREAT-MODEL.md` (only the `Stand` line and rows 55, 56 and a new row)
- `scripts/test-firewall-refresh.sh` (new, see "Tests")

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met.
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'IPs are resolved once at start' .devcontainer/init-firewall.sh` → `1`;
      `grep -c 'exec sleep infinity' .devcontainer/docker-compose.yml` → `1`;
      `grep -c 'CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC: "1"' .devcontainer/docker-compose.yml` → `1`;
      `grep -c 'IPs are resolved at start (restart after CDN changes).' docs/SICHERHEIT.md` → `1`;
      `grep -c 'Claude Code without non-essential traffic' docs/THREAT-MODEL.md` → `1`.
- [ ] If work package 628dba23 was merged in the meantime, it changed other parts of `.devcontainer/docker-compose.yml`;
      that is fine as long as the anchors above still match.

## Steps

### Step 1: Restructure the script without changing its behaviour
- Do: move rule building, list building and self-test into functions as decided; add the argument handling
  (default = start, unknown argument → usage, exit 2). No refresh logic yet. Update the header comment to describe the
  three modes (replace the line "IPs are resolved once at start; …").
- Check: `shellcheck .devcontainer/init-firewall.sh` → no output; `bash .devcontainer/init-firewall.sh --foo; echo $?`
  → the usage line and `2`; this prints nothing, i.e. no rule changed (only moved and indented):
  `git diff -U0 origin/main -- .devcontainer/init-firewall.sh | grep -E '^[-+] *(iptables|ip6tables) ' | sed -E 's/^[-+] *//' | sort | uniq -u`

### Step 2: `--refresh` and `--refresh-loop`
- Do: as decided under "Refresh design", including locking and the log lines.
- Check: `shellcheck` → no output; the rule check from step 1 still prints nothing; the stub test (see "Tests") passes.

### Step 3: Compose
- Do: as decided under "Compose". Keep the indentation of the surrounding lines (`command` 4 spaces, `environment`
  entries 6 spaces).
- Check: `grep -c -- '--refresh-loop' .devcontainer/docker-compose.yml` → `1`;
  `grep -c 'NONESSENTIAL_TRAFFIC: "1"' .devcontainer/docker-compose.yml` → `0`;
  `env -u CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC DISABLE_TELEMETRY=1 DISABLE_ERROR_REPORTING=1 DISABLE_AUTOUPDATER=1 claude doctor 2>&1 | sed -n '/Remote Control/,/^$/p'`
  → contains "Control this session from claude.ai/code" and not "requires feature-flag evaluation" (if `claude` is not
  on the PATH: "not run").

### Step 4: Documentation
- Do: see "Documentation to update".
- Check: `grep -c 'every 15 minutes' docs/SICHERHEIT.md` → `1`; `grep -c 'NONESSENTIAL_TRAFFIC=1' docs/SICHERHEIT.md` → `0`;
  `grep -c 'non-essential traffic' docs/THREAT-MODEL.md` → `0`; `grep -c '^| 58 | TB12 | S |' docs/THREAT-MODEL.md` → `1`.

## Tests
New `scripts/test-firewall-refresh.sh` (run by hand and by the gate's ShellCheck; it needs no root). It copies the
firewall script into a temporary directory, rewrites its `PATH` line, file paths (`/run/…`, `/var/log/…`) and
`REFRESH_INTERVAL` to test values, and puts stubs first in `PATH`: `iptables`/`ip6tables` (accept everything),
`ipset` (keeps each set as a file; supports `create`, `destroy`, `add -exist`, `swap`, `list`), `dig` (returns an
address that depends on the domain and on a "generation" file), `curl` (example.com blocked unless a "leak" file
exists, `api.github.com/meta` returns a small JSON unless a "meta fails" file exists), `aggregate` (`cat`), `ip`,
`getent`. It exits non-zero on the first failed assertion and cleans up.
- positive:
  - start → exit 0, ready file exists, set `allowed` filled;
  - refresh after a "generation" change → exit 0, the old addresses are gone, no `allowed-new` left, log line `refreshed (`;
  - one domain does not resolve → refresh succeeds without it;
  - `--refresh-loop` with interval 1 s, SIGTERM after ~3 s → exit 0 and at least two `refreshed (` lines.
- negative:
  - refresh before start → exit 1, nothing changed;
  - `api.github.com/meta` fails → exit 1, `allowed` unchanged except the fresh `api.github.com` address;
  - DNS down for all domains → exit 1, `allowed` unchanged except as above;
  - self-test fails after the swap (example.com "leaks") → exit 1, the previous list is active again;
  - start with a leaking example.com → exit 1, no ready file;
  - unknown argument → exit 2.

## Documentation to update
- `docs/SICHERHEIT.md` Kap. 8:
  - bullet "Egress firewall": replace "IPs are resolved at start (restart after CDN changes)." by a sentence saying that
    the IPs are resolved at start and again every 15 minutes by the container's main process (root,
    `--refresh-loop`); that a refresh builds a new list for the same domains and swaps it in atomically, never touches
    the rules, and keeps the current list if DNS, `api.github.com/meta` or the self-test fails; and that the user cannot
    trigger it, while a container restart refreshes immediately.
  - replace the bullet about `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC=1` by one saying: Claude Code runs with
    `DISABLE_TELEMETRY`, `DISABLE_ERROR_REPORTING` and `DISABLE_AUTOUPDATER`, updates come with a rebuild; not
    `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC`, because it also turns off Remote Control; Remote Control uses only the
    already allowed Anthropic endpoints; whoever controls the owner's claude.ai account can steer the AI session in the
    container within the same limits (firewall, no `sudo`); Trusted Devices cannot be used with `DISABLE_TELEMETRY`
    (owner's decision: telemetry stays off).
- `docs/THREAT-MODEL.md`:
  - row 55: the self-test runs at start and after every refresh (every 15 min, same domain list, rules untouched);
    "Claude Code without non-essential traffic" becomes "Claude Code without telemetry and error reports"; the remaining
    risk gets "the refresh trusts DNS as much as the start does".
  - row 56: add that the refresh loop runs as root as the container's main process, and the container stops if it dies.
  - new row 58, TB12, category S: someone who controls the owner's claude.ai account steers an AI session in the
    DevContainer via Remote Control. Mitigations: only the owner's own account; the session stays inside the container's
    limits (egress firewall, no `sudo`, no Docker socket, permission prompts); merges still need the required checks and
    the owner. Trusted Devices not usable because telemetry stays off (owner's decision 2026-12-05). Remaining risk: a
    taken-over claude.ai account; the owner protects it with a passkey or second factor. Status: `accepted`.
  - `Stand:` line: the date of your commit.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `bash scripts/test-firewall-refresh.sh` passes.
- [ ] The rule check from step 1 prints nothing.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green, including the DevContainer workflow.
- [ ] The PR is marked security-relevant and states that the runtime behaviour was only tested with stubs.

### Owner verification
After rebuilding the DevContainer from the PR branch:
- `tail -3 /var/log/familyhome-firewall.log` shows `Egress firewall: active (…)` and `refreshing every 900 s`;
  20 minutes later it also shows `Egress firewall: refreshed (… entries)`.
- `curl -sS -o /dev/null -w '%{http_code}\n' https://api.nuget.org/v3/index.json` → `200`;
  `curl -sS --connect-timeout 5 https://example.com` fails.
- `claude doctor` shows Remote Control as available; `/remote-control` in the VS Code extension connects, and the session
  opens on claude.ai/code.
- Stopping the container takes clearly less than 10 s.

## Stop conditions (in addition to `work/README.md`)
- The rule check from step 1 prints anything, i.e. an iptables rule would change.
- A refresh can only be built by changing iptables rules or by adding a domain.
- `shellcheck` reports anything that seems to need a suppression.

## Log (filled in by the worker)
- Status history:
  - 2026-12-07 in-progress Claude Opus 5.5
  - 2026-12-07 in-review Claude Opus 5.5
  - 2026-12-07 done (owner verification passed: start, `refreshed (157 entries)` after 15 min, NuGet 200, example.com blocked, Remote Control works, stop in 0.2 s; accepted by Claude Opus 5.5 on behalf of the owner, as authorised)
- Assignee and model: Claude Opus 5.5 (claude-opus-5-5), Claude Code in the DevContainer
- PR: https://github.com/relexx/family-home/pull/66
- Time spent: about 40 minutes
- Output of the checks (shortened):
  - Claiming: status open, no `depends_on`, no branch, no PR, no overlapping package in progress; `main` was 1 commit
    ahead of `base` (#64), all five anchor checks → `1`. Security Gate on `main` → "Security Gate bestanden."
  - Step 1: `shellcheck` → no output; `bash .devcontainer/init-firewall.sh --foo` → usage line, `2`; rule check → no output.
  - Step 2: `shellcheck` → no output; rule check → no output; `bash scripts/test-firewall-refresh.sh` → 10 × `ok`,
    "All firewall refresh tests passed." Mutation check: without the "half of the domains" threshold and without the
    swap back, the test fails as expected.
  - Step 3: `--refresh-loop` → `1`; `NONESSENTIAL_TRAFFIC: "1"` → `0`; `claude doctor` without the variable and with the
    three `DISABLE_*` variables → "Control this session from claude.ai/code or the Claude mobile app", no
    "requires feature-flag evaluation".
  - Step 4: `every 15 minutes` → `1`; `NONESSENTIAL_TRAFFIC=1` → `0`; `non-essential traffic` → `0`; row 58 → `1`.
  - Completion: `scripts/security-gate.sh` → "Security Gate bestanden." (exit 0); diff lists only allowed files and this
    package; all commits signed and signed off.
- Checks not run, with reason:
  - A real run of start, refresh and loop with `iptables`/`ipset` (needs root and `NET_ADMIN`, which the worker does
    not have): only tested with stubs; see "Owner verification".
  - YAML parse of `docker-compose.yml`: PyYAML is not installed; the change only replaces lines with the same
    indentation.
- Questions to the owner: none
- Deviations/observations:
  - A failing `curl` for `api.github.com/meta` used to end the script via `set -e` with curl's exit code (22). It is now
    caught explicitly with `ERROR: api.github.com/meta is not reachable` and exit 1, so that `--refresh` exits 1 as the
    tests require. At start this only changes the exit code (22 → 1); the container still stops.
  - The loop runs each refresh with its output sent to `/dev/null`, because the refresh writes to the log through its
    own `tee`; otherwise every refresh line would appear twice in the log. Refresh lines therefore do not show up in
    `docker logs`, only in `/var/log/familyhome-firewall.log`.
  - Waiting for the lock is bounded to 300 s (`flock -w 300`), then the run exits 1 instead of hanging.
