#!/usr/bin/env bash
# Installs the OpenSpec CLI (openspec/, AGENTS.md) from .devcontainer/openspec: exact version and a lock file with
# integrity hashes, without install scripts. Called by post-start.sh after the egress firewall is up. Installs outside
# the workspace, so that no file of a checked-out branch ends up on PATH; only the lock file decides what is installed.
# Idempotent: reinstalls only when package.json or the lock file changed (e.g. a Dependabot update). Telemetry is off
# via the Dockerfile (OPENSPEC_TELEMETRY=0, DO_NOT_TRACK=1).
set -euo pipefail

src="$(cd "$(dirname "${BASH_SOURCE[0]}")/openspec" && pwd)"
dest="$HOME/.local/share/familyhome-openspec"
bin="$HOME/.local/bin"

if [[ -x "$dest/node_modules/.bin/openspec" ]] && cmp -s "$src/package-lock.json" "$dest/package-lock.json" &&
  cmp -s "$src/package.json" "$dest/package.json"; then
  exit 0
fi

# OpenSpec 2.5.0 needs Node 22.20 or later; the DevContainer feature installs the current LTS, so check rather than trust it
if ! node -e 'const [a,b]=process.versions.node.split(".").map(Number); process.exit(a>22||(a===22&&b>=20)?0:1)'; then
  echo "OpenSpec needs Node >= 22.20.0, found $(node --version)" >&2
  exit 1
fi

# Install next to the old version and switch only after a successful install and a smoke test, so that a failed npm ci
# (for example while the firewall blocks the registry) leaves the working CLI in place. If the switch itself fails, the
# old version is moved back.
mkdir -p "$(dirname "$dest")" "$bin"
tmp="$(mktemp -d "$dest.new.XXXXXX")"
trap 'rm -rf "$tmp"' EXIT
cp "$src/package.json" "$src/package-lock.json" "$tmp/"
(cd "$tmp" && npm ci --ignore-scripts --no-audit --no-fund --loglevel=error)
"$tmp/node_modules/.bin/openspec" --version >/dev/null
rm -rf "$dest.old"
if [[ -e "$dest" ]]; then mv "$dest" "$dest.old"; fi
if ! mv "$tmp" "$dest"; then
  if [[ -e "$dest.old" ]]; then mv "$dest.old" "$dest"; fi
  echo "Switching to the new OpenSpec install failed; kept the old one" >&2
  exit 1
fi
rm -rf "$dest.old"
ln -sfn "$dest/node_modules/.bin/openspec" "$bin/openspec"
echo "OpenSpec $("$bin/openspec" --version) installed"
