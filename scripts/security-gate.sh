#!/usr/bin/env bash
# Security Gate (openspec/specs/contribution-workflow/spec.md) – must be green before every PR. The CI runs the same checks.
#
#   scripts/security-gate.sh          all checks
#   scripts/security-gate.sh --quick  .NET only (Avalonia versions, build with analyzers, format, tests, audit), no scanners;
#                                     needs the .NET SDK and python3
#
# The scanners are installed in the DevContainer image (.devcontainer/Dockerfile, versions pinned there and synced with
# .github/workflows/security-lint.yml). Outside the DevContainer, only --quick works; the full gate refuses to run.
# scripts/test-security-gate.sh sources this file to test the steps; main() runs only when the file is executed.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

PROJECTS=(
  src/FamilyHome.Shared
  src/FamilyHome.Server
  src/FamilyHome.Client
  src/FamilyHome.Client.Desktop
  tests/FamilyHome.Shared.Tests
  tests/FamilyHome.Server.Tests
  tests/FamilyHome.Client.Tests
)
TESTS=(tests/FamilyHome.Shared.Tests tests/FamilyHome.Server.Tests tests/FamilyHome.Client.Tests)

failed=()
step() { printf '\n\033[1;34m▶ %s\033[0m\n' "$1"; }
run() {
  local name="$1"; shift
  step "$name"
  if "$@"; then printf '\033[32m✔ %s\033[0m\n' "$name"; else printf '\033[31m✘ %s\033[0m\n' "$name"; failed+=("$name"); fi
}

avalonia_versions() { python3 -I scripts/check-avalonia-versions.py && bash scripts/test-check-avalonia-versions.sh; }
gate_self_test() { bash scripts/test-security-gate.sh; }
dotnet_build() {
  for p in "${PROJECTS[@]}"; do
    dotnet restore "$p" --locked-mode >/dev/null || return 1
    dotnet build "$p" -c Release --no-restore -warnaserror -nologo -clp:ErrorsOnly || return 1
  done
}
dotnet_format() { for p in "${PROJECTS[@]}"; do dotnet format "$p" --verify-no-changes --no-restore || return 1; done; }
dotnet_tests() {
  for t in "${TESTS[@]}"; do dotnet test --project "$t" -c Release --no-build || return 1; done
  # Debug as well: the development connection and its tests exist only in debug builds; analyzers as errors there too
  dotnet build tests/FamilyHome.Client.Tests -c Debug --no-restore -warnaserror -nologo -clp:ErrorsOnly || return 1
  dotnet test --project tests/FamilyHome.Client.Tests -c Debug --no-build || return 1
}
dotnet_vulnerable() {
  local out
  for p in "${PROJECTS[@]}"; do
    # run() calls this inside `if`, where set -e does not apply: a failing audit must not count as clean
    out=$(dotnet list "$p" package --vulnerable --include-transitive 2>&1) || { echo "$out"; return 1; }
    if grep -q "has the following vulnerable packages" <<<"$out"; then echo "$out"; return 1; fi
  done
}

# Fails loudly if a scanner is missing, so that a skipped check is never reported as green
need() {
  command -v "$1" >/dev/null && return 0
  echo "$1 is missing: run the full gate in the DevContainer (scripts/security-gate.sh --quick works everywhere)"
  return 1
}

gitleaks_scan() {
  need gitleaks || return 1
  gitleaks git --redact --no-banner --config .gitleaks.toml . &&
  gitleaks dir --redact --no-banner --config .gitleaks.toml .
}
hadolint_scan() { need hadolint && hadolint --failure-threshold warning src/FamilyHome.Server/Dockerfile .devcontainer/Dockerfile; }
actionlint_scan() { need actionlint && need shellcheck && actionlint -color; }
shellcheck_scan() {
  need shellcheck || return 1
  mapfile -t files < <(git ls-files --cached --others --exclude-standard '*.sh')
  shellcheck "${files[@]}"
}
semgrep_scan() {
  need semgrep || return 1
  SEMGREP_SEND_METRICS=off SEMGREP_ENABLE_VERSION_CHECK=0 semgrep scan --error --metrics=off --quiet \
    --config p/csharp --config p/secrets --config p/dockerfile --config p/github-actions --config .semgrep/
}
zizmor_scan() { need zizmor && zizmor --offline .github/workflows; }
# npm lock files (DevContainer tools, e.g. OpenSpec): the same threshold as dependency-review.yml (moderate)
npm_vulnerable() {
  need npm || return 1
  local lock
  while IFS= read -r lock; do
    (cd "$(dirname "$lock")" && npm audit --package-lock-only --audit-level=moderate) || return 1
  done < <(git ls-files '*package-lock.json')
}

main() {
  run "Gate self-test"                               gate_self_test
  run "Avalonia packages on one version"            avalonia_versions
  run ".NET build with analyzers (warnings as errors)" dotnet_build
  run "Formatting"                                   dotnet_format
  run "Tests incl. security tests"                   dotnet_tests
  run "Vulnerable packages (incl. transitive)"       dotnet_vulnerable

  if [[ "${1:-}" != "--quick" ]]; then
    run "Secrets (gitleaks: history and working copy)" gitleaks_scan
    run "Semgrep (C#, secrets, Docker, Actions)"     semgrep_scan
    run "Workflows (actionlint)"                     actionlint_scan
    run "Workflows (zizmor)"                         zizmor_scan
    run "Dockerfiles (hadolint)"                     hadolint_scan
    run "Shell scripts (ShellCheck)"                 shellcheck_scan
    run "npm packages (npm audit)"                   npm_vulnerable
  fi

  echo
  if ((${#failed[@]})); then
    printf '\033[31mSecurity Gate failed:\033[0m\n'; printf '  - %s\n' "${failed[@]}"; exit 1
  fi
  printf '\033[32mSecurity Gate passed.\033[0m\n'
}

if [[ "${BASH_SOURCE[0]}" == "$0" ]]; then main "$@"; fi
