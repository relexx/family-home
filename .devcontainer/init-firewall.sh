#!/bin/bash
# Egress firewall of the DevContainer (openspec/specs/dev-environment/spec.md), modelled on Anthropic's reference DevContainer.
# Runs as root when the container starts (docker-compose.yml, `command`); the container user cannot run it (no sudo).
# Outbound traffic is denied by default. Allowed: loopback (incl. Docker's DNS on 127.0.0.11), the Compose network
# (db, radicale), the host only on HOST_PORTS, and the IPs of ALLOWED_DOMAINS plus GitHub's ranges.
# Modes:
# - no argument: start. Builds the rules and the allow list, runs the self-test, then writes READY_FILE, which
#   .devcontainer/post-start.sh waits for.
# - --refresh: resolves the same domains and GitHub's ranges again into the ipset "allowed-new" and swaps it with
#   "allowed" atomically; never touches the iptables rules. Keeps the current list if DNS, api.github.com/meta or the
#   self-test fails. Only after a successful start.
# - --refresh-loop: the container's main process; runs --refresh every REFRESH_INTERVAL seconds as a separate process.
# Start and refresh are serialised with flock on LOCK_FILE. The container user cannot trigger a refresh; restarting the
# container refreshes immediately.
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
SELF="$(readlink -f -- "${BASH_SOURCE[0]}")"

usage() { echo "Usage: $(basename "$0") [--refresh | --refresh-loop]" >&2; }

take_lock() {
  exec 9>"$LOCK_FILE"
  if ! flock -w 300 9; then echo "ERROR: $LOCK_FILE is held by another run"; exit 1; fi
}

# Builds the iptables and ip6tables rules; the OUTPUT rule refers to the ipset "allowed", which it (re)creates empty.
build_rules() {
  # Deny first, then open step by step, so that nothing leaks while the allow list is being built.
  # Docker's nat rules for the embedded DNS are left untouched.
  iptables -F
  iptables -X
  ipset destroy allowed 2>/dev/null || true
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
  local -a host_ips
  local ip compose_net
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
}

# Adds the IPv4 addresses of domain $2 to ipset $1. Returns 1 if the domain does not resolve.
add_domain() {
  local ips ip
  ips="$(dig +short +time=3 +tries=2 A "$2" | grep -E '^[0-9]+(\.[0-9]+){3}$' || true)"
  # Fail open would be wrong, but a missing domain only means less access; the self-test is the hard check
  if [[ -z "$ips" ]]; then echo "WARNING: $2 does not resolve, not allowed"; return 1; fi
  while read -r ip; do ipset add -exist "$1" "$ip"; done <<<"$ips"
}

# Fills ipset $1 with GitHub's ranges and the addresses of ALLOWED_DOMAINS; sets resolved_count to the number of
# ALLOWED_DOMAINS that resolved.
fill_set() {
  local meta cidr domain
  # GitHub first: its ranges come from api.github.com/meta
  add_domain "$1" api.github.com || true
  if ! meta="$(curl -fsS --connect-timeout 10 https://api.github.com/meta)"; then
    echo "ERROR: api.github.com/meta is not reachable"; exit 1
  fi
  if ! jq -e '.web and .api and .git' >/dev/null <<<"$meta"; then echo "ERROR: unexpected answer from api.github.com/meta"; exit 1; fi
  while read -r cidr; do
    ipset add -exist "$1" "$cidr"
  done < <(jq -r '(.web + .api + .git)[] | select(contains(":") | not)' <<<"$meta" | aggregate -q)

  resolved_count=0
  for domain in "${ALLOWED_DOMAINS[@]}"; do
    if add_domain "$1" "$domain"; then resolved_count=$((resolved_count + 1)); fi
  done
}

# Self-test: a domain outside the list must be blocked, an allowed one reachable. Returns 1 on failure.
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
  take_lock
  rm -f "$READY_FILE"
  build_rules
  fill_set allowed
  self_test || exit 1
  touch "$READY_FILE"
  echo "[$(date -Is)] Egress firewall: active ($(ipset list allowed | grep -cE '^[0-9]') entries)"
}

# Builds a complete new list and swaps it in; all or nothing. Never touches the iptables rules.
refresh() {
  take_lock
  if [[ ! -f "$READY_FILE" ]]; then echo "ERROR: no $READY_FILE, a refresh needs a successful start"; exit 1; fi
  # Exception: the fresh addresses of api.github.com go into the active list, otherwise the request to
  # api.github.com/meta fails after GitHub changed its addresses
  add_domain allowed api.github.com || true
  # A leftover from an aborted run
  ipset destroy allowed-new 2>/dev/null || true
  ipset create allowed-new hash:net
  fill_set allowed-new
  if (( resolved_count * 2 < ${#ALLOWED_DOMAINS[@]} )); then
    echo "ERROR: only $resolved_count of ${#ALLOWED_DOMAINS[@]} domains resolve, DNS looks broken"; exit 1
  fi
  ipset swap allowed-new allowed
  if ! self_test; then
    ipset swap allowed-new allowed
    ipset destroy allowed-new
    echo "ERROR: self-test failed after the swap, the previous list is active again"; exit 1
  fi
  ipset destroy allowed-new
  echo "[$(date -Is)] Egress firewall: refreshed ($(ipset list allowed | grep -cE '^[0-9]') entries)"
}

# The container's main process. Bash ignores SIGTERM as PID 1 without a trap, so docker stop would wait 10 s.
refresh_loop() {
  local child=""
  trap 'if [[ -n "$child" ]]; then kill "$child" 2>/dev/null || true; fi; echo "[$(date -Is)] Egress firewall: refresh loop stopped"; exit 0' TERM INT
  echo "[$(date -Is)] Egress firewall: refreshing every $REFRESH_INTERVAL s"
  while true; do
    # In the background, so that the trap runs at once instead of after the child
    sleep "$REFRESH_INTERVAL" & child=$!
    wait "$child"
    # A separate process, so that a failing refresh does not end the loop; it writes to the log itself
    bash "$SELF" --refresh >/dev/null 2>&1 & child=$!
    if ! wait "$child"; then echo "[$(date -Is)] Egress firewall: refresh failed, keeping the current list"; fi
    child=""
  done
}

case "$#:${1:-}" in
  0:) mode=start ;;
  1:--refresh) mode=refresh ;;
  1:--refresh-loop) mode=refresh_loop ;;
  *) usage; exit 2 ;;
esac

exec > >(tee -a "$LOG_FILE") 2>&1
"$mode"
