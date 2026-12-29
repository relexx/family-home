#!/usr/bin/env bash
# All Avalonia packages must have the version of "Avalonia": in Directory.Packages.props and, resolved, in every
# packages.lock.json (transitive packages such as Avalonia.Skia included). Dependabot once updated the Avalonia group
# without Avalonia.Android, because it restores without the Android workload, and the app crashed at start (#139).
#
# Exceptions are listed by name, so that a new package with its own versioning fails the check until someone decides:
# AvaloniaUI.* is not matched at all (other prefix), and the two below are versioned independently of Avalonia.
#
#   scripts/check-avalonia-versions.sh   prints every mismatch, exits non-zero if there is one
set -euo pipefail
cd "$(dirname "$0")/.."

own_versioning='^(Avalonia\.Angle\.Windows\.Natives|Avalonia\.BuildServices)$'
props=Directory.Packages.props

# <PackageVersion Include="Avalonia..." Version="..." /> on one line, as Directory.Packages.props writes them
declared=$(sed -n 's/.*<PackageVersion Include="\(Avalonia\(\.[^"]*\)\{0,1\}\)" Version="\([^"]*\)".*/\1 \3/p' "$props")
expected=$(awk '$1 == "Avalonia" { print $2 }' <<<"$declared")
[[ -n "$expected" ]] || { echo "No version for Avalonia in $props" >&2; exit 1; }

mismatches=0
report() { echo "$1: $2 is $3, expected $expected (the version of Avalonia)"; mismatches=$((mismatches + 1)); }

while read -r name version; do
  [[ "$name" =~ $own_versioning ]] && continue
  [[ "$version" == "$expected" ]] || report "$props" "$name" "$version"
done <<<"$declared"

lock_files=()
while IFS= read -r f; do lock_files+=("$f"); done < <(git ls-files '*packages.lock.json')
[[ ${#lock_files[@]} -gt 0 ]] || { echo "No packages.lock.json found" >&2; exit 1; }

for f in "${lock_files[@]}"; do
  while read -r name version; do
    [[ "$name" =~ $own_versioning ]] && continue
    [[ "$version" == "$expected" ]] || report "$f" "$name" "$version"
  done < <(jq -r '.dependencies[] | to_entries[] | select(.key | test("^Avalonia(\\.|$)")) | "\(.key) \(.value.resolved)"' "$f")
done

if (( mismatches > 0 )); then
  echo "$mismatches Avalonia package(s) differ from Avalonia $expected. Update them together (Directory.Packages.props, then"
  echo "dotnet restore with --force-evaluate, the Android project with the Android workload)."
  exit 1
fi
echo "All Avalonia packages are on $expected (${#lock_files[@]} lock files checked)."
