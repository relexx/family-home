#!/usr/bin/env bash
# Verified server update with rollback (docs/SECURITY-CONCEPT.md ch. 5.2).
# Meant for a daily systemd timer on the host. Needs: docker, cosign, curl.
#
#  1. Find the newest digest of :latest
#  2. Verify the cosign signature: it must come from EXACTLY this repo and the container workflow on main
#  3. Back up the database, roll out, health check
#  4. On failure: back to the previous digest
set -euo pipefail
# The backups contain all family data unencrypted: everything this script creates is readable only by its owner (root)
umask 077
cd "$(dirname "$0")"

# shellcheck disable=SC1091
source .env
: "${FAMILYHOME_REPO:?}" "${FAMILYHOME_IMAGE_NAME:?}"

IDENTITY="https://github.com/${FAMILYHOME_REPO}/.github/workflows/container.yml@refs/heads/main"
ISSUER="https://token.actions.githubusercontent.com"

previous="${FAMILYHOME_IMAGE:-}"
docker pull --quiet "${FAMILYHOME_IMAGE_NAME}:latest" > /dev/null
digest=$(docker image inspect --format '{{index .RepoDigests 0}}' "${FAMILYHOME_IMAGE_NAME}:latest")

if [[ "$digest" == "$previous" ]]; then
  echo "Already up to date: $digest"
  exit 0
fi

echo "Verifying the signature of $digest …"
cosign verify --certificate-identity "$IDENTITY" --certificate-oidc-issuer "$ISSUER" "$digest" > /dev/null
echo "Signature valid."

echo "Backup …"
install -d -m 700 backups
# An existing directory from older versions keeps its mode
chmod 700 backups
shopt -s nullglob
# Dumps from older versions may still be readable by everyone
old_dumps=(backups/familyhome-*.dump)
if (( ${#old_dumps[@]} > 0 )); then chmod 600 -- "${old_dumps[@]}"; fi
docker compose exec -T db pg_dump -U familyhome_owner -Fc familyhome > "backups/familyhome-$(date +%Y%m%d-%H%M%S).dump"
# TODO Phase 1: encrypt backups with restic and copy them off-site

# Keep the 7 newest dumps, only after the new one was written. The names contain YYYYmmdd-HHMMSS, so name order is time order.
dumps=(backups/familyhome-*.dump)
mapfile -t dumps < <(printf '%s\n' "${dumps[@]}" | LC_ALL=C sort)
if (( ${#dumps[@]} > 7 )); then rm -- "${dumps[@]:0:${#dumps[@]}-7}"; fi

set_image() { sed -i "s#^FAMILYHOME_IMAGE=.*#FAMILYHOME_IMAGE=$1#" .env; }

set_image "$digest"
docker compose up -d server

echo "Waiting for the health check …"
for _ in $(seq 1 30); do
  status=$(docker inspect --format '{{.State.Health.Status}}' "$(docker compose ps -q server)" 2>/dev/null || echo starting)
  if [[ "$status" == "healthy" ]]; then
    echo "Update succeeded: $digest"
    exit 0
  fi
  sleep 5
done

echo "Health check failed, rolling back to $previous" >&2
if [[ -n "$previous" ]]; then
  set_image "$previous"
  docker compose up -d server
fi
exit 1
