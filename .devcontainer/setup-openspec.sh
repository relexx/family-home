#!/usr/bin/env bash
# Installs the OpenSpec CLI (openspec/, AGENTS.md) from .devcontainer/openspec: exact version and a lock file with
# integrity hashes, without install scripts. Called by post-start.sh after the egress firewall is up. Installs outside
# the workspace, so that no file of a checked-out branch ends up on PATH; only the lock file decides what is installed.
# Idempotent: reinstalls only when the lock file changed (e.g. a Dependabot update). Telemetry is off via the
# Dockerfile (OPENSPEC_TELEMETRY=0, DO_NOT_TRACK=1).
set -euo pipefail

src="$(cd "$(dirname "${BASH_SOURCE[0]}")/openspec" && pwd)"
dest="$HOME/.local/share/familyhome-openspec"
bin="$HOME/.local/bin"

if [[ -x "$dest/node_modules/.bin/openspec" ]] && cmp -s "$src/package-lock.json" "$dest/package-lock.json"; then
  exit 0
fi

rm -rf "$dest"
mkdir -p "$dest" "$bin"
cp "$src/package.json" "$src/package-lock.json" "$dest/"
(cd "$dest" && npm ci --ignore-scripts --no-audit --no-fund --loglevel=error)
ln -sfn "$dest/node_modules/.bin/openspec" "$bin/openspec"
echo "OpenSpec $("$bin/openspec" --version) installed"
