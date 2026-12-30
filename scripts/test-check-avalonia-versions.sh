#!/usr/bin/env bash
# Tests scripts/check-avalonia-versions.py against copies of the real Directory.Packages.props, project files and lock
# files in a temporary directory: the current state passes, and each broken copy fails with the expected message. The
# real files are never touched. Runs in CI (job "Build …") and in the Security Gate.
#
#   bash scripts/test-check-avalonia-versions.sh   exits non-zero on the first failed assertion
set -euo pipefail
cd "$(dirname "$0")/.."

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
check=scripts/check-avalonia-versions.py
android=src/FamilyHome.Client.Android
client=src/FamilyHome.Client
desktop=src/FamilyHome.Client.Desktop

fresh() { # a new copy of the inputs in $tmp/case
  rm -rf "$tmp/case"
  mkdir -p "$tmp/case"
  cp Directory.Packages.props "$tmp/case/"
  while IFS= read -r f; do
    mkdir -p "$tmp/case/$(dirname "$f")"
    cp "$f" "$tmp/case/$f"
    cp "$(dirname "$f")/packages.lock.json" "$tmp/case/$(dirname "$f")/"
  done < <(find src tests -name '*.csproj' -not -path '*/bin/*' -not -path '*/obj/*')
}
# Edits a JSON file of the copy with a Python expression on "d" (the parsed file)
edit_json() { python3 -I -c 'import json,sys; p=sys.argv[1]; d=json.load(open(p)); exec(sys.argv[2]); json.dump(d, open(p,"w"))' "$tmp/case/$1" "$2"; }
# Replaces text in a file of the copy; fails if the text is not there exactly once
replace() { python3 -I -c 'import sys; p,a,b=sys.argv[1:]; t=open(p).read(); assert t.count(a)==1, a; open(p,"w").write(t.replace(a,b))' "$tmp/case/$1" "$2" "$3"; }

pass=0
expect_ok() {
  local name="$1" out
  if ! out=$(python3 -I "$check" --root "$tmp/case" 2>&1); then echo "FAIL $name: expected success, got:"; echo "$out"; exit 1; fi
  echo "ok   $name"; pass=$((pass + 1))
}
expect_fail() { # name, text the output must contain
  local name="$1" text="$2" out rc=0
  out=$(python3 -I "$check" --root "$tmp/case" 2>&1) || rc=$?
  if [[ $rc -ne 1 ]] || ! grep -qF -- "$text" <<<"$out"; then
    echo "FAIL $name: expected exit 1 with '$text', got exit $rc:"; echo "$out"; exit 1
  fi
  echo "ok   $name"; pass=$((pass + 1))
}

fresh; expect_ok "current state"

fresh; replace Directory.Packages.props 'Include="Avalonia.Android" Version="12.2.2"' 'Include="Avalonia.Android" Version="12.2.1"'
expect_fail "props: Avalonia.Android differs (#139)" "Avalonia.Android is 12.2.1, expected 12.2.2"

fresh; replace Directory.Packages.props '<PackageVersion Include="Avalonia.Android" Version="12.2.2" />' \
  $'<PackageVersion\n      Version=\'12.2.1\'\n      Include=\'Avalonia.Android\' />'
expect_fail "props: other quoting, order and line breaks" "Avalonia.Android is 12.2.1, expected 12.2.2"

fresh; replace Directory.Packages.props '<PackageVersion Include="AvaloniaUI.DiagnosticsSupport"' \
  '<PackageVersion Include="AvaloniaUI.NewThing" Version="1.0.0" /><PackageVersion Include="AvaloniaUI.DiagnosticsSupport"'
expect_fail "props: unlisted AvaloniaUI.* package" "AvaloniaUI.NewThing is 1.0.0, expected 12.2.2"

fresh; replace Directory.Packages.props '<PackageVersion Include="Avalonia.Desktop" Version="12.2.2" />' \
  '<PackageVersion Include="Avalonia.Desktop" Version="12.2.2" /><PackageVersion Include="avalonia.desktop" Version="12.2.2" />'
expect_fail "props: duplicate ID in other case" "is declared more than once"

fresh; replace Directory.Packages.props '<Project>' '<!DOCTYPE p [<!ENTITY x "y">]><Project>'
expect_fail "props: DOCTYPE refused" "DOCTYPE or ENTITY"

fresh; edit_json $desktop/packages.lock.json 'd["dependencies"]["net10.0"]["Avalonia.Skia"]["resolved"]="12.2.1"'
expect_fail "lock: transitive Avalonia.Skia differs" "Avalonia.Skia is 12.2.1, expected 12.2.2"

fresh; edit_json $desktop/packages.lock.json 't=d["dependencies"]["net10.0"]; t["avalonia.skia"]=t.pop("Avalonia.Skia"); t["avalonia.skia"]["resolved"]="12.2.1"'
expect_fail "lock: lower-case ID differs" "avalonia.skia is 12.2.1, expected 12.2.2"

fresh; edit_json $android/packages.lock.json 'del d["dependencies"]["net10.0-android36.0"]["Avalonia.Android"]'
expect_fail "lock: Avalonia.Android missing" "Avalonia.Android is referenced by the project but not a direct dependency"

fresh; edit_json $android/packages.lock.json 'd["dependencies"]={k:v for k,v in d["dependencies"].items() if not k.startswith("net10.0-android")} or {"net10.0":{}}'
expect_fail "lock: Android target dropped" "has no target for net10.0-android"

# What a restore without the Android workload writes (Dependabot in #157 and #162): "net10.0-android1.0", no RID targets
fresh; edit_json $android/packages.lock.json 'd["dependencies"]={"net10.0-android1.0": d["dependencies"]["net10.0-android36.0"]}'
expect_fail "lock: restored without the Android workload (platform version)" "platform version is below SupportedOSPlatformVersion 34"
expect_fail "lock: restored without the Android workload (RID targets)" "no runtime-specific targets"

fresh; edit_json $client/packages.lock.json 'd["dependencies"]={}'
expect_fail "lock: no targets" "has no targets"

fresh; printf '{ "version": 2, "dependencies": ' > "$tmp/case/$client/packages.lock.json"
expect_fail "lock: malformed JSON" "cannot read as JSON"

fresh; rm "$tmp/case/$desktop/packages.lock.json"
expect_fail "lock: file missing" "has no packages.lock.json next to it"

fresh; replace $client/FamilyHome.Client.csproj '<PackageReference Include="Avalonia" />' '<PackageReference Include="Avalonia" VersionOverride="12.2.1" />'
expect_fail "project: own version" "only Include without a version"

fresh; rm "$tmp/case/Directory.Packages.props"
expect_fail "props missing" "cannot read"

echo "$pass cases passed."
