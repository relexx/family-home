#!/usr/bin/env bash
# Tests the modes of .devcontainer/init-firewall.sh (start, --refresh, --refresh-loop) without root: the script is copied
# into a temporary directory, its paths are rewritten to test values, and stubs come first in PATH. The stubs only model
# what the script relies on (ipset keeps each set as a file); the real kernel behaviour is not tested here.
#
#   bash scripts/test-firewall-refresh.sh   exits non-zero on the first failed assertion
set -euo pipefail
cd "$(dirname "$0")/.."

tmp="$(mktemp -d)"
loop_pid=""
cleanup() {
  if [[ -n "$loop_pid" ]]; then kill "$loop_pid" 2>/dev/null || true; fi
  rm -rf "$tmp"
}
trap cleanup EXIT

bin="$tmp/bin" state="$tmp/state" fw="$tmp/fw.sh"
mkdir -p "$bin" "$state/sets"
echo 1 >"$state/generation"

# --- Firewall script with test paths -------------------------------------------------------------------------------
sed -e "s|^PATH=/usr/sbin:/usr/bin:/sbin:/bin$|PATH=$bin:/usr/sbin:/usr/bin:/sbin:/bin|" \
    -e "s|^READY_FILE=/run/familyhome-firewall.ready$|READY_FILE=$tmp/ready|" \
    -e "s|^LOG_FILE=/var/log/familyhome-firewall.log$|LOG_FILE=$tmp/log|" \
    -e "s|^LOCK_FILE=/run/familyhome-firewall.lock$|LOCK_FILE=$tmp/lock|" \
    -e "s|^REFRESH_INTERVAL=900$|REFRESH_INTERVAL=1|" \
    .devcontainer/init-firewall.sh >"$fw"
for line in "PATH=$bin:" "READY_FILE=$tmp/ready" "LOG_FILE=$tmp/log" "LOCK_FILE=$tmp/lock" "REFRESH_INTERVAL=1"; do
  grep -q "^$line" "$fw" || { echo "FAIL: could not rewrite $line in the copy of init-firewall.sh" >&2; exit 1; }
done

# --- Stubs (STATE is passed through the environment) -----------------------------------------------------------------
export STATE="$state"
for cmd in iptables ip6tables; do printf '#!/bin/bash\nexit 0\n' >"$bin/$cmd"; done
printf '#!/bin/bash\nexec cat\n' >"$bin/aggregate"
printf '#!/bin/bash\necho "172.17.0.1      STREAM host.docker.internal"\n' >"$bin/getent"
cat >"$bin/ip" <<'STUB'
#!/bin/bash
if [[ " $* " == *" route "* ]]; then echo "default via 172.18.0.1 dev eth0"
else echo "2: eth0    inet 172.18.0.5/16 brd 172.18.255.255 scope global eth0"; fi
STUB
# dig: an address that depends on the domain and the generation; nothing if DNS is down or the domain is "missing"
cat >"$bin/dig" <<'STUB'
#!/bin/bash
domain="${!#}"
[[ -e "$STATE/dns-down" || -e "$STATE/missing-$domain" ]] && exit 0
h="$(printf '%s' "$domain" | cksum | cut -d' ' -f1)"
echo "10.$(cat "$STATE/generation").$((h % 256)).$((h / 256 % 256))"
STUB
cat >"$bin/curl" <<'STUB'
#!/bin/bash
case "${!#}" in
  https://example.com) [[ -e "$STATE/leak" ]] ;;
  https://api.github.com/meta)
    [[ -e "$STATE/meta-fails" ]] && exit 22
    echo '{"web":["192.0.2.0/24","2001:db8::/32"],"api":["198.51.100.0/24"],"git":["203.0.113.0/24"]}' ;;
  https://api.github.com/zen) exit 0 ;;
  *) exit 7 ;;
esac
STUB
cat >"$bin/ipset" <<'STUB'
#!/bin/bash
sets="$STATE/sets"
case "$1" in
  create) [[ ! -e "$sets/$2" ]] || { echo "ipset: set $2 exists" >&2; exit 1; }; : >"$sets/$2" ;;
  destroy) [[ -e "$sets/$2" ]] || { echo "ipset: no set $2" >&2; exit 1; }; rm "$sets/$2" ;;
  add)
    [[ "$2" == -exist ]] && shift
    [[ -e "$sets/$2" ]] || { echo "ipset: no set $2" >&2; exit 1; }
    grep -qxF "$3" "$sets/$2" || echo "$3" >>"$sets/$2" ;;
  swap)
    [[ -e "$sets/$2" && -e "$sets/$3" ]] || { echo "ipset: swap needs two sets" >&2; exit 1; }
    mv "$sets/$2" "$sets/.swap" && mv "$sets/$3" "$sets/$2" && mv "$sets/.swap" "$sets/$3" ;;
  list)
    [[ -e "$sets/$2" ]] || { echo "ipset: no set $2" >&2; exit 1; }
    printf 'Name: %s\nType: hash:net\nMembers:\n' "$2"; cat "$sets/$2" ;;
  *) echo "ipset stub: unsupported $*" >&2; exit 1 ;;
esac
STUB
chmod +x "$bin"/*

# --- Helpers ---------------------------------------------------------------------------------------------------------
fail() { echo "FAIL: $*" >&2; echo "--- log:" >&2; cat "$tmp/log" >&2 2>/dev/null || true; exit 1; }
pass() { echo "ok - $*"; }
# Runs the firewall script and checks its exit code; waits briefly for the tee of the script to flush the log
expect_exit() {
  local want="$1" got=0; shift
  bash "$fw" "$@" >>"$tmp/out" 2>&1 || got=$?
  sleep 0.2
  [[ "$got" == "$want" ]] || fail "init-firewall.sh $* exited $got, expected $want"
}
set_entries() { sort "$state/sets/$1"; }
addr_of() { STATE="$state" "$bin/dig" +short A "$1"; }
log_count() { grep -c "$1" "$tmp/log" 2>/dev/null || true; }
generation() { echo "$1" >"$state/generation"; }

# --- Negative: argument handling and refresh before start ------------------------------------------------------------
expect_exit 2 --foo
expect_exit 2 --refresh extra
pass "unknown argument -> usage, exit 2"

expect_exit 1 --refresh
[[ -z "$(ls -A "$state/sets")" && ! -e "$tmp/ready" ]] || fail "refresh before start changed something"
pass "refresh before start -> exit 1, nothing changed"

touch "$state/leak"
expect_exit 1
[[ ! -e "$tmp/ready" ]] || fail "ready file written although example.com leaks"
rm "$state/leak"
pass "start with a leaking example.com -> exit 1, no ready file"

# --- Positive: start and refresh -------------------------------------------------------------------------------------
expect_exit 0
[[ -e "$tmp/ready" ]] || fail "no ready file after start"
grep -qxF "$(addr_of api.nuget.org)" "$state/sets/allowed" || fail "allowed lacks api.nuget.org after start"
grep -qxF 192.0.2.0/24 "$state/sets/allowed" || fail "allowed lacks GitHub's ranges after start"
grep -q ':' "$state/sets/allowed" && fail "allowed contains an IPv6 range"
pass "start -> exit 0, ready file, allowed filled"

generation 2
expect_exit 0 --refresh
grep -q '^10\.1\.' "$state/sets/allowed" && fail "old addresses still in allowed after refresh"
grep -qxF "$(addr_of api.nuget.org)" "$state/sets/allowed" || fail "new address of api.nuget.org missing"
[[ ! -e "$state/sets/allowed-new" ]] || fail "allowed-new left after a successful refresh"
[[ "$(log_count 'Egress firewall: refreshed (')" == 1 ]] || fail "no log line 'refreshed (' after refresh"
pass "refresh after an address change -> exit 0, old addresses gone, no allowed-new, log line"

generation 3
semgrep="$(addr_of semgrep.dev)"
touch "$state/missing-semgrep.dev"
expect_exit 0 --refresh
grep -qxF "$semgrep" "$state/sets/allowed" && fail "unresolved semgrep.dev still allowed"
grep -qxF "$(addr_of api.nuget.org)" "$state/sets/allowed" || fail "refresh without semgrep.dev lost other domains"
rm "$state/missing-semgrep.dev"
pass "one domain does not resolve -> refresh succeeds without it"

# --- Negative: failures keep the current list ------------------------------------------------------------------------
# Expected afterwards: the current list plus the fresh address of api.github.com (the only allowed addition)
expect_unchanged_but_github() {
  local before="$1"
  diff <(sort -u <(printf '%s\n' "$before") <(addr_of api.github.com)) <(set_entries allowed) >/dev/null \
    || fail "allowed changed beyond the fresh api.github.com address ($2)"
}

before="$(set_entries allowed)"
generation 4
touch "$state/meta-fails"
expect_exit 1 --refresh
expect_unchanged_but_github "$before" "meta fails"
rm "$state/meta-fails"
pass "api.github.com/meta fails -> exit 1, allowed unchanged except api.github.com"

before="$(set_entries allowed)"
generation 5
touch "$state/dns-down"
expect_exit 1 --refresh
[[ "$(set_entries allowed)" == "$before" ]] || fail "allowed changed although DNS is down"
rm "$state/dns-down"
pass "DNS down for all domains -> exit 1, allowed unchanged"

before="$(set_entries allowed)"
generation 6
touch "$state/leak"
expect_exit 1 --refresh
expect_unchanged_but_github "$before" "self-test fails"
grep -q '^10\.6\.' <(grep -vxF "$(addr_of api.github.com)" "$state/sets/allowed") && fail "new list still active"
[[ ! -e "$state/sets/allowed-new" ]] || fail "allowed-new left after the rollback"
rm "$state/leak"
pass "self-test fails after the swap -> exit 1, previous list active again"

# --- Positive: the loop ----------------------------------------------------------------------------------------------
generation 7
refreshed_before="$(log_count 'Egress firewall: refreshed (')"
bash "$fw" --refresh-loop >>"$tmp/out" 2>&1 &
loop_pid=$!
sleep 3.5
kill -TERM "$loop_pid"
got=0; wait "$loop_pid" || got=$?
loop_pid=""
sleep 0.2
[[ "$got" == 0 ]] || fail "refresh loop exited $got after SIGTERM, expected 0"
[[ "$(log_count 'Egress firewall: refreshing every 1 s')" == 1 ]] || fail "no log line 'refreshing every'"
(( $(log_count 'Egress firewall: refreshed (') - refreshed_before >= 2 )) || fail "fewer than two refreshes in the loop"
grep -q '^10\.7\.' "$state/sets/allowed" || fail "the loop did not refresh the list"
pass "--refresh-loop with interval 1 s, SIGTERM -> exit 0, at least two refreshes"

echo "All firewall refresh tests passed."
