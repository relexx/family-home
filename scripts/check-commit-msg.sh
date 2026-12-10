#!/usr/bin/env bash
# Checks that a commit message header follows Conventional Commits 1.0.0 (AGENTS.md "Commits and branches",
# CONTRIBUTING.md):
#   <type>[(<scope>)][!]: <description>
# Used by .githooks/commit-msg (every local commit) and .github/workflows/commit-messages.yml (the PR title, which
# becomes the squash commit on main).
#
#   scripts/check-commit-msg.sh --file <commit message file>
#   scripts/check-commit-msg.sh --title "<PR title>"
#
# Headers that git writes itself (merge, revert, fixup!/squash!/amend! for autosquash) are accepted.
set -euo pipefail

types='feat|fix|docs|style|refactor|perf|test|build|ci|chore|revert'
max_length=100

case "${1:-}" in
  --file)
    [[ $# -eq 2 && -f "$2" ]] || { echo "usage: $0 --file <path> | --title <text>" >&2; exit 2; }
    # First line that is not a comment (git strips "#" lines unless commit.cleanup says otherwise)
    header="$(grep -v -m1 '^#' "$2" || true)"
    ;;
  --title)
    [[ $# -eq 2 ]] || { echo "usage: $0 --file <path> | --title <text>" >&2; exit 2; }
    header="$2"
    ;;
  *)
    echo "usage: $0 --file <path> | --title <text>" >&2
    exit 2
    ;;
esac

if [[ "$header" =~ ^(Merge\ |Revert\ \"|fixup!\ |squash!\ |amend!\ ) ]]; then
  exit 0
fi

pattern="^(${types})(\([a-z0-9][a-z0-9._/-]*\))?!?: [^ ].*$"
if [[ ! "$header" =~ $pattern ]]; then
  cat >&2 <<EOF
Not a Conventional Commit: "$header"
Expected "<type>[(<scope>)][!]: <description>", for example "feat(sync): push todo lists" or "fix(auth)!: ...".
Types: ${types//|/, }. Scope in lower case. Rules: AGENTS.md, section "Commits and branches".
EOF
  exit 1
fi

if (( ${#header} > max_length )); then
  echo "Header is ${#header} characters long, at most $max_length: \"$header\"" >&2
  exit 1
fi
