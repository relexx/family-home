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

# Install next to the old version and switch only after a successful install, so that a failed npm ci (for example
# while the firewall blocks the registry) leaves the working CLI in place
mkdir -p "$(dirname "$dest")" "$bin"
tmp="$(mktemp -d "$dest.new.XXXXXX")"
trap 'rm -rf "$tmp" "$dest.old"' EXIT
cp "$src/package.json" "$src/package-lock.json" "$tmp/"
(cd "$tmp" && npm ci --ignore-scripts --no-audit --no-fund --loglevel=error)
"$tmp/node_modules/.bin/openspec" --version >/dev/null
rm -rf "$dest.old"
if [[ -e "$dest" ]]; then mv "$dest" "$dest.old"; fi
mv "$tmp" "$dest"
ln -sfn "$dest/node_modules/.bin/openspec" "$bin/openspec"
echo "OpenSpec $("$bin/openspec" --version) installed"
