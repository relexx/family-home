#!/usr/bin/env bash
# Tests the backup part of deploy/update.sh without Docker: permissions (directory 700, dumps 600) and rotation (the 7
# newest dumps stay). A copy of update.sh runs 9 times in a temporary directory with stubbed docker, cosign and date;
# the real deploy/ directory is never touched.
#
#   bash scripts/test-update-backup.sh   exits non-zero on the first failed assertion
set -euo pipefail
cd "$(dirname "$0")/.."

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
bin="$tmp/bin" work="$tmp/deploy"
mkdir -p "$bin" "$work"
cp deploy/update.sh "$work/"
printf 'FAMILYHOME_REPO=example/familyhome\nFAMILYHOME_IMAGE_NAME=ghcr.io/example/familyhome\nFAMILYHOME_IMAGE=\n' >"$work/.env"

# docker: FAKE_DIGEST for "image inspect", some bytes for "compose exec" (the dump), "healthy" for "inspect"
cat >"$bin/docker" <<'STUB'
#!/bin/bash
case "$1 ${2:-}" in
  "image inspect") echo "$FAKE_DIGEST" ;;
  "compose exec") printf 'fake dump\n' ;;
  "compose ps") echo fake-container-id ;;
  inspect*) echo healthy ;;
esac
exit 0
STUB
printf '#!/bin/bash\nexit 0\n' >"$bin/cosign"
real_date="$(command -v date)"
cat >"$bin/date" <<STUB
#!/bin/bash
if [[ "\$*" == "+%Y%m%d-%H%M%S" ]]; then echo "\$FAKE_TS"; else exec "$real_date" "\$@"; fi
STUB
chmod +x "$bin"/*

fail() { echo "FAIL: $*" >&2; exit 1; }
mode() { stat -c '%a' "$1"; }

# Negative precondition: a backup directory and a dump from an older version, readable by everyone
mkdir -m 755 "$work/backups"
old="$work/backups/familyhome-20250101-000000.dump"
echo old >"$old"; chmod 644 "$old"

for i in 1 2 3 4 5 6 7 8 9; do
  PATH="$bin:$PATH" FAKE_DIGEST="ghcr.io/example/familyhome@sha256:$i" FAKE_TS="20260101-00000$i" \
    bash "$work/update.sh" >/dev/null || fail "update.sh run $i exited non-zero"
  if [[ "$i" == 1 ]]; then
    [[ "$(mode "$work/backups")" == 700 ]] || fail "existing backups/ not tightened to 700 (is $(mode "$work/backups"))"
    [[ "$(mode "$old")" == 600 ]] || fail "existing dump not tightened to 600 (is $(mode "$old"))"
    echo "ok - existing directory and dump tightened on the first run"
  fi
done

[[ "$(mode "$work/backups")" == 700 ]] || fail "backups/ has mode $(mode "$work/backups"), expected 700"
shopt -s nullglob
dumps=("$work"/backups/familyhome-*.dump)
for d in "${dumps[@]}"; do [[ "$(mode "$d")" == 600 ]] || fail "$(basename "$d") has mode $(mode "$d"), expected 600"; done
echo "ok - backups/ is 700, every dump is 600"

expected=()
for i in 3 4 5 6 7 8 9; do expected+=("$work/backups/familyhome-20260101-00000$i.dump"); done
[[ "${dumps[*]}" == "${expected[*]}" ]] || fail "expected the dumps …000003 to …000009, found: ${dumps[*]##*/}"
echo "ok - exactly the 7 newest dumps remain"

echo "All update backup tests passed."
