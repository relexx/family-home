---
status: open             # open | in-progress | blocked | in-review | done (only the owner sets done)
branch:                  # wp/65feb02f-firewall-refresh, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: []
security_relevant: true  # DevContainer egress firewall (docs/SICHERHEIT.md ch. 8), threat model TB12
---

# DevContainer: refresh the firewall allow list periodically, make Claude Code Remote Control available

> File name: `work/wp-65feb02f-firewall-refresh.md`.

## Language
Everything written into the repo is English: code, string literals, comments, documentation, commit messages, PR texts
and the log below. This also applies where surrounding files are still German. The app UI supports English and German;
user-facing texts go only into `Resources/Strings*.resx` (German neutral, English), never hard-coded.

## Goal
1. The egress firewall resolves its allow list again every 15 minutes, so that a CDN address change (as happened with
   `api.nuget.org` and `semgrep.dev` on 2026-12-05) no longer blocks NuGet restores and the Security Gate until the
   container is restarted.
2. Claude Code Remote Control works in the DevContainer. It is unavailable today because
   `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC=1` also turns off feature-flag fetching, which Remote Control needs.

## Background and decisions
- **Diagnosis (2026-12-05, Claude Code 2.1.336):** `claude doctor` reports "Remote Control requires feature-flag
  evaluation, which is disabled because CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC is set". With the variable unset and
  `DISABLE_TELEMETRY=1`, `DISABLE_ERROR_REPORTING=1`, `DISABLE_AUTOUPDATER=1` set instead, `claude doctor` reports
  Remote Control as available, `api.anthropic.com` and `platform.claude.com` answer with HTTP 200. The firewall is
  **not** the cause; no domain is added to the allow list.
- **Decision (owner, 2026-12-05):** telemetry stays off. Consequence: Trusted Devices (claude.ai setting that requires
  a verified device to steer Remote Control sessions) cannot be used, because it does not work with
  `DISABLE_TELEMETRY`. Protection of the remote steering channel rests on the owner's claude.ai login. This is
  recorded as a residual risk in the threat model (step 4).
- **Refresh design (decided, do not change):**
  - The same script (`.devcontainer/init-firewall.sh`, installed as `/usr/local/bin/familyhome-firewall.sh`) gets two
    modes: `--refresh` and `--refresh-loop`. There is no second script and no second domain list.
  - `--refresh-loop` replaces `sleep infinity` as the container's main process (Compose `command`) and runs `--refresh`
    every 900 s as root. It traps SIGTERM so that `docker stop` does not wait 10 s. If the loop dies, the container
    stops; nothing runs on without it.
  - `--refresh` builds a complete new list in the ipset `allowed-new` and swaps it with `allowed` atomically
    (`ipset swap`). The iptables rules are never touched by a refresh, so a refresh can never widen anything except the
    addresses of the listed domains and GitHub's ranges. Addresses no longer returned by DNS are dropped.
  - A refresh is all or nothing: if `api.github.com/meta` is unusable, fewer than half of the domains resolve (DNS
    broken), or any command fails, the script exits before the swap and the current list stays active. If the self-test
    fails after the swap, the previous list is swapped back. A single domain that does not resolve is left out with a
    warning, as at start.
  - Exception: before building the new list, the fresh addresses of `api.github.com` are added to the active list;
    otherwise the request to `api.github.com/meta` fails after GitHub changed its addresses.
  - Start and refresh are serialised with `flock` on `/run/familyhome-firewall.lock`.
  - The container user cannot trigger a refresh (no sudo, no trigger file); a restart of the container remains the
    immediate way. This is intentional: no new interface from the user into a root process.
- The script below was checked by the owner's session with `shellcheck` and with stubbed `iptables`/`ipset`/`dig`/`curl`
  (start, refresh with changed addresses, unreachable `api.github.com/meta`, DNS down, one domain missing, failed
  self-test with rollback, loop with SIGTERM). A real run needs root and `NET_ADMIN`, which the worker does not have;
  the owner checks it after rebuilding (acceptance criteria).

## Out of scope
- Changing the domain list, `HOST_PORTS` or the iptables rules.
- A trigger for the user to refresh on demand.
- Logging of blocked connections, log rotation.
- Changes to `.github/workflows/devcontainer.yml`, `post-start.sh`, `devcontainer.json`, `README.md`.
- Settings in the owner's `~/.claude/settings.json` (e.g. `remoteControlAtStartup`) and claude.ai account settings.

## Allowed files
Only these files may be changed or created in the PR (plus this work package file itself):
- `.devcontainer/init-firewall.sh`
- `.devcontainer/docker-compose.yml`
- `docs/SICHERHEIT.md`
- `docs/THREAT-MODEL.md`

If anything else has to change → **stop** (see below).

## Preconditions
- [ ] All packages listed in `depends_on` are in `work/archive/` (none).
- [ ] Work happens in the DevContainer, `main` is up to date (`git switch main && git pull --ff-only`).
- [ ] `grep -c 'IPs are resolved once at start' .devcontainer/init-firewall.sh` → `1` and
      `grep -c 'CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC: "1"' .devcontainer/docker-compose.yml` → `1`.
      Otherwise someone has changed these files in the meantime → stop.
- [ ] `diff <(sed -n '/^# adb server/,/^)/p' .devcontainer/init-firewall.sh) <(sed -n '/^# adb server/,/^)/p' work/wp-65feb02f-firewall-refresh.md)`
      → no output (the domain list in the script equals the one in step 1). Otherwise → stop.

## Claiming
1. `git fetch origin --prune`
2. Check whether the branch already exists: `git branch -a --list "*wp/65feb02f*"`, and also `gh pr list --state all --head wp/65feb02f-firewall-refresh`.
   (Do not search for the work ID in PR texts: the PR that created the package mentions it too.)
   If either finds something, or `status` is not `open` → **do not start**, tell the owner.
3. `git switch -c wp/65feb02f-firewall-refresh`
4. In the front matter, set `status: in-progress` and fill in `branch` and `assignee`.
5. `git commit -s -am "WP 65feb02f: claimed"` and `git push -u origin HEAD`. Only the pushed branch counts as a claim.

## Steps
Code blocks are written exactly as they go into the file or terminal, including leading spaces; copy the raw text unchanged.

### Step 1: Firewall script with refresh modes
- Do: replace the whole content of `.devcontainer/init-firewall.sh` with the following. The file mode stays as it is (0644 in git; the Dockerfile installs it with 0755):

```bash
#!/bin/bash
# Egress firewall of the DevContainer (docs/SICHERHEIT.md ch. 8), modelled on Anthropic's reference DevContainer.
# Runs as root (docker-compose.yml, `command`); the container user cannot run it (no sudo).
# Outbound traffic is denied by default. Allowed: loopback (incl. Docker's DNS on 127.0.0.11), the Compose network
# (db, radicale), the host only on HOST_PORTS, and the IPs of ALLOWED_DOMAINS plus GitHub's ranges.
# Modes:
#   (none)          set up the rules; writes READY_FILE when they are active (.devcontainer/post-start.sh waits for it)
#   --refresh       resolve the same domains again and swap the allow list atomically; the rules stay untouched
#   --refresh-loop  run --refresh every REFRESH_INTERVAL seconds; Compose runs this as the container's main process
# The refresh follows CDN address changes without a restart. If it fails, the current allow list stays active.
set -euo pipefail
IFS=$'\n\t'
# Runs as root: never take commands from a directory the user can write to
PATH=/usr/sbin:/usr/bin:/sbin:/bin

# adb server (README, "Auf dem Handy testen") and the local model server of the AI workers
HOST_PORTS="5037,47831"
ALLOWED_DOMAINS=(
  # Anthropic (Claude Code, login)
  api.anthropic.com claude.ai console.anthropic.com platform.claude.com
  # NuGet, .NET downloads
  api.nuget.org builds.dotnet.microsoft.com download.visualstudio.microsoft.com
  # Android SDK, Google Maven
  dl.google.com maven.google.com
  # npm, PyPI
  registry.npmjs.org pypi.org files.pythonhosted.org
  # GitHub content outside the ranges of api.github.com/meta
  objects.githubusercontent.com raw.githubusercontent.com release-assets.githubusercontent.com codeload.github.com
  # Semgrep rule registry (p/csharp etc.), used by scripts/security-gate.sh
  semgrep.dev
  # VS Code server and extensions (devcontainer.json)
  update.code.visualstudio.com vscode.download.prss.microsoft.com marketplace.visualstudio.com
  ms-dotnettools.gallerycdn.vsassets.io avaloniateam.gallerycdn.vsassets.io
  editorconfig.gallerycdn.vsassets.io anthropic.gallerycdn.vsassets.io saoudrizwan.gallerycdn.vsassets.io
  kilocode.gallerycdn.vsassets.io
)
READY_FILE=/run/familyhome-firewall.ready
LOG_FILE=/var/log/familyhome-firewall.log
LOCK_FILE=/run/familyhome-firewall.lock
REFRESH_INTERVAL=900

# Adds the IPv4 addresses of domain $2 to the ipset $1; returns 1 if the domain does not resolve.
# Fail open would be wrong, but a missing domain only means less access; the self-test is the hard check.
add_domain() {
  local ips
  ips="$(dig +short +time=3 +tries=2 A "$2" | grep -E '^[0-9]+(\.[0-9]+){3}$' || true)"
  if [[ -z "$ips" ]]; then echo "WARNING: $2 does not resolve, not allowed"; return 1; fi
  while read -r ip; do ipset add -exist "$1" "$ip"; done <<<"$ips"
}

# Fills the ipset $1 with GitHub's ranges and the IPs of ALLOWED_DOMAINS. Fails if api.github.com/meta is unusable or
# fewer than half of the domains resolve: then DNS is broken, and the result would be a crippled list, not a fresh one.
fill_set() {
  local set="$1" meta domain resolved=0
  add_domain "$set" api.github.com || return 1
  meta="$(curl -fsS --connect-timeout 10 https://api.github.com/meta)" || { echo "ERROR: api.github.com/meta is not reachable"; return 1; }
  if ! jq -e '.web and .api and .git' >/dev/null <<<"$meta"; then echo "ERROR: unexpected answer from api.github.com/meta"; return 1; fi
  while read -r cidr; do
    ipset add -exist "$set" "$cidr"
  done < <(jq -r '(.web + .api + .git)[] | select(contains(":") | not)' <<<"$meta" | aggregate -q)
  for domain in "${ALLOWED_DOMAINS[@]}"; do
    if add_domain "$set" "$domain"; then resolved=$((resolved + 1)); fi
  done
  if (( resolved * 2 < ${#ALLOWED_DOMAINS[@]} )); then
    echo "ERROR: only $resolved of ${#ALLOWED_DOMAINS[@]} domains resolve"; return 1
  fi
}

# A domain outside the list must be blocked, an allowed one reachable
self_test() {
  if curl -fsS --connect-timeout 5 -o /dev/null https://example.com 2>/dev/null; then
    echo "ERROR: example.com is reachable, the firewall does not work"; return 1
  fi
  if ! curl -fsS --connect-timeout 10 -o /dev/null https://api.github.com/zen; then
    echo "ERROR: api.github.com is not reachable"; return 1
  fi
}

start() {
  echo "[$(date -Is)] Egress firewall: start"
  rm -f "$READY_FILE"

  # Deny first, then open step by step, so that nothing leaks while the allow list is being built.
  # Docker's nat rules for the embedded DNS are left untouched.
  iptables -F
  iptables -X
  ipset destroy allowed 2>/dev/null || true
  ipset destroy allowed-new 2>/dev/null || true
  ipset create allowed hash:net
  iptables -P INPUT DROP
  iptables -P FORWARD DROP
  iptables -P OUTPUT DROP
  iptables -A INPUT -i lo -j ACCEPT
  iptables -A OUTPUT -o lo -j ACCEPT
  iptables -A INPUT -m conntrack --ctstate ESTABLISHED,RELATED -j ACCEPT
  iptables -A OUTPUT -m conntrack --ctstate ESTABLISHED,RELATED -j ACCEPT

  # No IPv6 at all
  if ip6tables -L -n >/dev/null 2>&1; then
    ip6tables -F
    ip6tables -P INPUT DROP
    ip6tables -P FORWARD DROP
    ip6tables -P OUTPUT DROP
    ip6tables -A INPUT -i lo -j ACCEPT
    ip6tables -A OUTPUT -o lo -j ACCEPT
  fi

  # The host (Compose gateway and host.docker.internal) only on HOST_PORTS; this must come before the Compose network.
  local host_ips ip compose_net
  host_ips=("$(ip -4 route show default | awk '{print $3; exit}')")
  mapfile -t -O 1 host_ips < <(getent ahostsv4 host.docker.internal | awk '{print $1}' | sort -u)
  for ip in "${host_ips[@]}"; do
    [[ -n "$ip" ]] || continue
    iptables -A OUTPUT -d "$ip" -p tcp -m multiport --dports "$HOST_PORTS" -j ACCEPT
    iptables -A OUTPUT -d "$ip" -j REJECT --reject-with icmp-admin-prohibited
    echo "Host $ip: only tcp $HOST_PORTS"
  done

  compose_net="$(ip -4 -o addr show dev eth0 | awk '{print $4}')"
  compose_net="$(python3 -c 'import ipaddress, sys; print(ipaddress.ip_interface(sys.argv[1]).network)' "$compose_net")"
  iptables -A OUTPUT -d "$compose_net" -j ACCEPT
  echo "Compose network $compose_net: allowed"

  iptables -A OUTPUT -m set --match-set allowed dst -j ACCEPT
  iptables -A OUTPUT -p tcp -j REJECT --reject-with tcp-reset
  iptables -A OUTPUT -j REJECT --reject-with icmp-admin-prohibited

  fill_set allowed
  self_test

  touch "$READY_FILE"
  echo "[$(date -Is)] Egress firewall: active ($(ipset list allowed | grep -cE '^[0-9]') entries)"
}

# Builds a fresh list in "allowed-new" and swaps it in; the OUTPUT rule keeps referring to "allowed". Any failure exits
# before the swap (set -e), so the active list stays as it is.
refresh() {
  [[ -f "$READY_FILE" ]] || { echo "ERROR: the firewall is not set up, nothing to refresh"; exit 1; }
  echo "[$(date -Is)] Egress firewall: refresh"
  # Fresh IPs of api.github.com go into the active list first; otherwise api.github.com/meta is unreachable after
  # GitHub changed its addresses. This adds addresses of a listed domain only.
  add_domain allowed api.github.com || true
  ipset destroy allowed-new 2>/dev/null || true
  ipset create allowed-new hash:net
  fill_set allowed-new
  ipset swap allowed-new allowed
  if ! self_test; then
    ipset swap allowed-new allowed
    ipset destroy allowed-new
    echo "ERROR: self-test failed, previous allow list restored"; exit 1
  fi
  ipset destroy allowed-new
  echo "[$(date -Is)] Egress firewall: refreshed ($(ipset list allowed | grep -cE '^[0-9]') entries)"
}

# Main process of the container: bash ignores SIGTERM as PID 1 unless it is trapped, so `docker stop` would wait 10 s
refresh_loop() {
  local self
  self="$(readlink -f "${BASH_SOURCE[0]}")"
  trap 'exit 0' TERM INT
  echo "[$(date -Is)] Egress firewall: refreshing every $REFRESH_INTERVAL s" >>"$LOG_FILE"
  while true; do
    sleep "$REFRESH_INTERVAL" &
    wait $!
    if ! "$self" --refresh; then
      echo "[$(date -Is)] Egress firewall: refresh failed, the current allow list stays active" >>"$LOG_FILE"
    fi
  done
}

case "${1:-}" in
  "" | --refresh)
    exec > >(tee -a "$LOG_FILE") 2>&1
    # Start and refresh never run at the same time
    exec 9>"$LOCK_FILE"
    flock 9
    if [[ -z "${1:-}" ]]; then start; else refresh; fi
    ;;
  --refresh-loop) refresh_loop ;;
  *) echo "usage: $0 [--refresh | --refresh-loop]" >&2; exit 2 ;;
esac
```

- Check: `shellcheck .devcontainer/init-firewall.sh && bash -n .devcontainer/init-firewall.sh && echo OK` → `OK`.
- Check: `git diff origin/main --summary -- .devcontainer/init-firewall.sh` → no output (no mode change).
- Check: `bash .devcontainer/init-firewall.sh --foo; echo $?` → the usage line and `2` (only argument parsing runs).
- Check: `git diff -U0 origin/main -- .devcontainer/init-firewall.sh | grep -E '^[-+] *(iptables|ip6tables) ' | sed -E 's/^[-+] *//' | sort | uniq -u`
  → no output. The rules only moved into `start()` (indentation); no rule was added, removed or changed. Otherwise → stop.

### Step 2: Compose: refresh loop as main process, Claude Code variables
In `.devcontainer/docker-compose.yml`:
- Replace the line
```
    command: ["/bin/bash", "-c", "/usr/local/bin/familyhome-firewall.sh && exec sleep infinity"]
```
  with
```
    # Set up the firewall, then refresh its allow list every 15 minutes as the main process (init-firewall.sh)
    command: ["/bin/bash", "-c", "/usr/local/bin/familyhome-firewall.sh && exec /usr/local/bin/familyhome-firewall.sh --refresh-loop"]
```
- Replace the two lines
```
      # No telemetry, error reports or auto-updates (blocked by the firewall anyway); updates come with a rebuild
      CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC: "1"
```
  with
```
      # Claude Code: no telemetry, error reports or auto-updates; updates come with a rebuild. Not
      # CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC: it also turns off feature-flag fetching, which Remote Control needs.
      DISABLE_TELEMETRY: "1"
      DISABLE_ERROR_REPORTING: "1"
      DISABLE_AUTOUPDATER: "1"
```
- Check: `grep -c -- '--refresh-loop' .devcontainer/docker-compose.yml` → `1`;
  `grep -c 'NONESSENTIAL_TRAFFIC: "1"' .devcontainer/docker-compose.yml` → `0`.
  The indentation must match the surrounding lines exactly (`command` 4 spaces, `environment` entries 6 spaces); the
  owner's rebuild is the real YAML check.
- Check (simulates the new environment without rebuilding):
  `env -u CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC DISABLE_TELEMETRY=1 DISABLE_ERROR_REPORTING=1 DISABLE_AUTOUPDATER=1 claude doctor 2>&1 | sed -n '/Remote Control/,/^$/p'`
  → contains "Control this session from claude.ai/code" and no "requires feature-flag evaluation". If `claude` is not
  on the PATH, report it as not run.

### Step 3: docs/SICHERHEIT.md ch. 8
- In the bullet "**Egress firewall:**", replace the sentence
```
IPs are resolved at start (restart after CDN changes).
```
with
```
IPs are resolved at start and again every 15 minutes by the container's main process (root, `--refresh-loop`): a refresh builds a new list for the same domains and swaps it in atomically, never touches the rules, and keeps the current list if DNS, `api.github.com/meta` or the self-test fails. The user cannot trigger a refresh; restarting the container refreshes immediately.
```
- Replace the bullet
```
- Claude Code runs with `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC=1` (no telemetry, error reports or auto-updates); updates come with a rebuild of the container.
```
with
```
- Claude Code runs with `DISABLE_TELEMETRY`, `DISABLE_ERROR_REPORTING` and `DISABLE_AUTOUPDATER`; updates come with a rebuild of the container. Not `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC`, because it also turns off feature-flag fetching and with it Remote Control. Remote Control (steering a session from claude.ai or the Claude app) uses only the already allowed Anthropic endpoints; whoever controls the owner's claude.ai account can steer the AI session in the container, inside the same limits (firewall, no `sudo`). Trusted Devices cannot be used together with `DISABLE_TELEMETRY` (owner's decision: telemetry stays off).
```
- Check: `grep -c 'every 15 minutes' docs/SICHERHEIT.md` → `1`; `grep -c 'NONESSENTIAL_TRAFFIC=1' docs/SICHERHEIT.md` → `0`.

### Step 4: docs/THREAT-MODEL.md
- In row 55, replace
```
self-test at start, `post-start.sh` waits for it; Claude Code without non-essential traffic.
```
with
```
self-test at start and after every refresh (every 15 min, same domain list, rules untouched), `post-start.sh` waits for it; Claude Code without telemetry and error reports.
```
- In row 55, replace
```
exfiltration through allowed services (GitHub, npm, PyPI) |
```
with
```
exfiltration through allowed services (GitHub, npm, PyPI); the refresh trusts DNS as much as the start does |
```
- In row 56, replace
```
firewall script root-owned in the image;
```
with
```
firewall script root-owned in the image; the refresh loop runs as root and is the container's main process (if it dies, the container stops);
```
- After row 57, add:
```
| 58 | TB12 | S | Someone who controls the owner's claude.ai account steers an AI session in the DevContainer via Remote Control | Remote Control only through the owner's own account; the session stays inside the container's limits (egress firewall, no `sudo`, no Docker socket, permission prompts); merges still need the required checks and the owner. Trusted Devices not usable because telemetry stays off (owner's decision 2026-12-05). Remaining risk: a taken-over claude.ai account; the owner protects it with a passkey or second factor | accepted |
```
- Update the date in the line `Stand: …` at the top to the day of your commit (format `YYYY-MM-DD`).
- Check: `grep -c '^| 58 | TB12 | S |' docs/THREAT-MODEL.md` → `1`; `grep -c 'non-essential traffic' docs/THREAT-MODEL.md` → `0`;
  `grep -c 'trusts DNS as much' docs/THREAT-MODEL.md` → `1`.

## Checks (before the PR, all must pass)
- [ ] `scripts/security-gate.sh` is green (includes `shellcheck` over all `*.sh`).
- [ ] `git diff --name-only origin/main...HEAD` lists only allowed files.
- [ ] Every commit is signed: `for c in $(git rev-list origin/main..HEAD); do git cat-file -p "$c" | grep -q 'BEGIN SSH SIGNATURE' || echo "UNSIGNED $c"; done` → no output. After pushing, the PR shows every commit as "Verified".
- [ ] `grep -rn 'NONESSENTIAL_TRAFFIC\|resolved once at start' .devcontainer docs README.md CONTRIBUTING.md` → only the
      explanatory mentions added in steps 2 and 3 ("Not `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC`…").

## Acceptance criteria ("done")
- [ ] All checks passed.
- [ ] All required checks on the PR are green, including the DevContainer workflow.
- [ ] The PR is marked as security-relevant (DevContainer firewall) and its description states that the runtime
      behaviour was only tested with stubs and has to be checked by the owner after a rebuild.
- [ ] Owner, after rebuilding the DevContainer:
  - `tail -3 /var/log/familyhome-firewall.log` shows `Egress firewall: active (…)` and `refreshing every 900 s`;
    20 minutes later it also shows `Egress firewall: refreshed (… entries)`.
  - `curl -sS -o /dev/null -w '%{http_code}\n' https://api.nuget.org/v3/index.json` → `200`;
    `curl -sS --connect-timeout 5 https://example.com` fails.
  - `claude doctor` shows Remote Control as available, and `/remote-control` in the VS Code extension connects; the
    session can be opened on claude.ai/code.
  - Stopping the container (`docker stop`) takes clearly less than 10 s.

## Stop conditions
If any of the following happens, **stop immediately**: set `status: blocked`, write what you found into the log and ask the owner. Do not improvise, weaken or suppress anything:
- A commit cannot be signed. Never disable signing (`--no-gpg-sign`, `-c commit.gpgsign=false`).
- A check cannot really run in your environment (e.g. a Security Gate step fails for environmental reasons). Report it as "not run" with the reason; never report it as green.
- A change outside the allowed files would be needed.
- A command gives a different result than expected.
- The Security Gate or a CI check is red and the cause is not obviously a typo of your own.
- `shellcheck` reports anything for the script from step 1. Do not add `# shellcheck disable`.
- A preconditions check fails, or `.devcontainer/docker-compose.yml` has changed so that the lines in step 2 do not
  match exactly (e.g. after work package 628dba23 was merged: then only the lines quoted in step 2 change, the rest
  stays as it is; if they are not there verbatim → stop).
- The task would deviate from the specification or the security concept in `docs/`.

## Completion by the worker
1. Fill in the log, set `status: in-review`.
2. Commit with `git commit -s`, push, open a PR against `main` that references this file. Mark the PR as security-relevant.
   Fill in the PR template (`.github/pull_request_template.md`) completely; a list of commits is not a description.
3. Do not merge it yourself.

## Acceptance by the owner
Rebuild the DevContainer from the PR branch and check the owner criteria above. Then, on the PR branch: set
`status: done`, `git mv work/wp-65feb02f-firewall-refresh.md work/archive/`, squash-merge.

## Log (filled in by the worker)
- Date/assignee:
- PR:
- Output of the checks (shortened):
- Deviations/observations:
