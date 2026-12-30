#!/usr/bin/env bash
# Tests steps of scripts/security-gate.sh that decide on their own whether a check passed. A step must fail when its
# tool fails: run() calls the steps inside `if`, where set -e does not apply, so a lost exit code reads as "clean".
# Run by the gate itself and by ci.yml.
set -euo pipefail

# shellcheck source=scripts/security-gate.sh
source "$(dirname "${BASH_SOURCE[0]}")/security-gate.sh"

stubs="$(mktemp -d)"
trap 'rm -rf "$stubs"' EXIT
PROJECTS=(src/FamilyHome.Shared)
errors=0

# A dotnet stub for `dotnet list … package --vulnerable`: prints $STUB_OUT and exits with $STUB_EXIT
cat >"$stubs/dotnet" <<'STUB'
#!/usr/bin/env bash
printf '%s\n' "$STUB_OUT"
exit "$STUB_EXIT"
STUB
chmod +x "$stubs/dotnet"

expect() {
  local want="$1" name="$2" got=pass
  PATH="$stubs:$PATH" dotnet_vulnerable >/dev/null 2>&1 || got=fail
  if [[ "$got" == "$want" ]]; then echo "ok   $name"; else echo "FAIL $name (expected $want, got $got)"; errors=$((errors + 1)); fi
}

STUB_EXIT=0 STUB_OUT="The given project \`FamilyHome.Shared\` has no vulnerable packages given the current sources." \
  expect pass "NuGet audit: no vulnerable packages"
STUB_EXIT=0 STUB_OUT="Project \`FamilyHome.Shared\` has the following vulnerable packages" \
  expect fail "NuGet audit: vulnerable package reported"
STUB_EXIT=1 STUB_OUT="error: Unable to load the service index for source https://api.nuget.org/v3/index.json." \
  expect fail "NuGet audit: the audit itself fails (source unreachable)"

if ((errors)); then echo "$errors case(s) failed"; exit 1; fi
echo "all cases passed"
