#!/usr/bin/env bash
# Behaviour test of both Caddyfiles (deploy/Caddyfile and .devcontainer/Caddyfile.dev) with the pinned Caddy image:
# without a device certificate only the public path answers, a device certificate of the family CA reaches the server
# with its own DER in X-Client-Cert, a forged X-Client-Cert never reaches the server, and a certificate of another CA
# is refused. Both files are mounted read-only and unchanged; the "server" is a stub (the same Caddy image) that answers
# every request with "cert=[<X-Client-Cert it received>]". Test certificates are made in a temporary directory.
#
# Needs Docker, so it runs in CI (ci.yml, job "Caddy mTLS behaviour") and on a host, not in the DevContainer.
#
#   bash scripts/test-caddy.sh   runs every row, prints ok/FAIL per row, exits non-zero if any row failed
set -euo pipefail
cd "$(dirname "$0")/.."

command -v docker >/dev/null || { echo "test-caddy.sh needs Docker (CI or a host; the DevContainer has none)" >&2; exit 2; }

# The image comes only from deploy/docker-compose.yml (Dependabot updates it there); the dev proxy must use the same one
image_of() { sed -n 's/^[[:space:]]*image:[[:space:]]*\(caddy:[^[:space:]]*\).*/\1/p' "$1"; }
image="$(image_of deploy/docker-compose.yml)"
dev_image="$(image_of .devcontainer/docker-compose.yml)"
[[ "$image" =~ ^caddy:[^@]+@sha256:[0-9a-f]{64}$ ]] || { echo "No pinned Caddy image in deploy/docker-compose.yml: '$image'" >&2; exit 1; }
[ "$image" = "$dev_image" ] || { echo "Caddy images differ: deploy '$image', DevContainer '$dev_image'" >&2; exit 1; }

suffix="$(openssl rand -hex 4)"
net="caddy-test-$suffix" stub="caddy-test-stub-$suffix" prod="caddy-test-prod-$suffix" dev="caddy-test-dev-$suffix"
tmp="$(mktemp -d)"
# Containers, network and certificates go away on every exit, also after a failure
trap 'docker rm -f "$prod" "$dev" "$stub" >/dev/null 2>&1 || true; docker network rm "$net" >/dev/null 2>&1 || true; rm -rf "$tmp"' EXIT

# Certificates: a test family CA, a device certificate from it, and a client certificate from a foreign CA
cd "$tmp"
make_ca() {
  openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:P-256 -nodes -days 2 -subj "/CN=$2" \
    -addext "basicConstraints=critical,CA:TRUE" -addext "keyUsage=critical,keyCertSign,cRLSign" \
    -keyout "$1.key" -out "$1.crt" 2>/dev/null
}
make_client() {
  openssl req -newkey ec -pkeyopt ec_paramgen_curve:P-256 -nodes -subj "/CN=$3" -keyout "$1.key" -out "$1.csr" 2>/dev/null
  printf 'basicConstraints=critical,CA:FALSE\nkeyUsage=critical,digitalSignature\nextendedKeyUsage=clientAuth\n' >"$1.ext"
  openssl x509 -req -in "$1.csr" -CA "$2.crt" -CAkey "$2.key" -CAcreateserial -days 2 -extfile "$1.ext" -out "$1.crt" 2>/dev/null
}
make_ca family "Test Family CA"
make_ca foreign "Foreign CA"
make_client device family "01a2b880-9bf3-7800-8524-06d1dd1623d4"
make_client stranger foreign "01a2b880-9bf3-7800-8524-000000000000"
device_der="$(openssl x509 -in device.crt -outform DER | base64 | tr -d '\n')"
mkdir ca && cp family.crt ca/family-ca.crt
chmod 644 ./*.crt ca/family-ca.crt

# Stub server: port 8080 as "server" for the production file, port 5080 on localhost for the dev file
cat >Caddyfile.stub <<'EOF'
{
	admin off
	auto_https off
}
:8080, :5080 {
	respond "cert=[{http.request.header.X-Client-Cert}]" 200
}
EOF
chmod 644 Caddyfile.stub
cd - >/dev/null

docker network create "$net" >/dev/null
# The dev proxy shares the stub's network namespace (like the DevContainer's workspace), so its port is published here
docker run -d --name "$stub" --network "$net" --network-alias server -p 127.0.0.1::8443 \
  -v "$tmp/Caddyfile.stub:/etc/caddy/Caddyfile:ro" "$image" >/dev/null
docker run -d --name "$prod" --network "$net" -p 127.0.0.1::443 \
  -e FAMILYHOME_DOMAIN=localhost -e ACME_EMAIL=ci@example.invalid \
  -v "$PWD/deploy/Caddyfile:/etc/caddy/Caddyfile:ro" -v "$tmp/ca:/ca:ro" "$image" >/dev/null
docker run -d --name "$dev" --network "container:$stub" \
  -v "$PWD/.devcontainer/Caddyfile.dev:/etc/caddy/Caddyfile:ro" -v "$tmp/ca:/ca:ro" "$image" >/dev/null

port_of() { docker port "$1" "$2/tcp" | head -n 1 | sed 's/.*://'; }
declare -A base=(
  [deploy/Caddyfile]="https://localhost:$(port_of "$prod" 443)"
  [.devcontainer/Caddyfile.dev]="https://localhost:$(port_of "$stub" 8443)"
)
declare -A container=([deploy/Caddyfile]="$prod" [.devcontainer/Caddyfile.dev]="$dev")
declare -A root=([deploy/Caddyfile]="$tmp/root-prod.crt" [.devcontainer/Caddyfile.dev]="$tmp/root-dev.crt")

# Readiness (at most 30 attempts of up to 5 s each): each Caddy has created its local CA, whose root the requests trust (no -k), and the public path
# answers
for file in "${!base[@]}"; do
  for _ in $(seq 1 30); do
    if docker exec "${container[$file]}" cat /data/caddy/pki/authorities/local/root.crt >"${root[$file]}" 2>/dev/null &&
      [ "$(curl -s --cacert "${root[$file]}" -o /dev/null -w '%{http_code}' --max-time 5 "${base[$file]}/.well-known/assetlinks.json" || true)" = 200 ]; then
      continue 2
    fi
    sleep 1
  done
  echo "Caddy with $file did not get ready in 30 attempts" >&2
  for c in "$stub" "$prod" "$dev"; do echo "--- docker logs $c" >&2; docker logs "$c" >&2 || true; done
  exit 1
done

# One row: file, description, expected outcome, path, then curl arguments. Outcomes: "<code> <body>" for an answer,
# "aborted" when Caddy aborts the request (curl 92 with an HTTP/2 INTERNAL_ERROR, or 52 "empty reply"), "rejected"
# when the TLS handshake refuses the client certificate (alert "unknown ca"). Any other curl error, a timeout or a
# refused connection included, is a failure with curl's message.
failed=0
attempt() {
  local file="$1" path="$2"
  shift 2
  local code rc=0
  code="$(curl -sS --cacert "${root[$file]}" -o "$tmp/body" -w '%{http_code}' --max-time 10 "$@" "${base[$file]}$path" 2>"$tmp/err")" || rc=$?
  local body err
  body="$(cat "$tmp/body" 2>/dev/null || true)"
  err="$(tr '\n' ' ' <"$tmp/err")"
  rm -f "$tmp/body" "$tmp/err"
  if [ "$rc" = 0 ]; then
    echo "$code $body"
  elif { [ "$rc" = 92 ] && [[ "$err" == *INTERNAL_ERROR* ]]; } || [ "$rc" = 52 ]; then
    echo "aborted"
  elif [[ "$err" == *"alert unknown ca"* ]]; then
    echo "rejected"
  else
    echo "curl error $rc: $err"
  fi
}
row() {
  local file="$1" what="$2" expected="$3"
  shift 3
  local got
  got="$(attempt "$file" "$@")"
  # A refused client certificate sometimes closes the connection before curl reads the alert ("curl error 55")
  for _ in 1 2; do
    [ "$expected" = rejected ] && [[ "$got" == "curl error 55:"* ]] || break
    got="$(attempt "$file" "$@")"
  done
  if [ "$got" = "$expected" ]; then
    echo "ok    $file: $what"
  else
    echo "FAIL  $file: $what: expected '$expected', got '$got'"
    failed=1
  fi
}

device=(--cert "$tmp/device.crt" --key "$tmp/device.key")
stranger=(--cert "$tmp/stranger.crt" --key "$tmp/stranger.key")
forged=(-H "X-Client-Cert: FORGED")
for file in deploy/Caddyfile .devcontainer/Caddyfile.dev; do
  row "$file" "API without a client certificate is aborted" "aborted" /api/v1/info
  row "$file" "health without a client certificate is aborted" "aborted" /health
  row "$file" "forged X-Client-Cert without a client certificate is aborted" "aborted" /api/v1/info "${forged[@]}"
  row "$file" "public path drops a forged X-Client-Cert" "200 cert=[]" /.well-known/assetlinks.json "${forged[@]}"
  row "$file" "public path drops the header with a device certificate" "200 cert=[]" /.well-known/assetlinks.json "${device[@]}" "${forged[@]}"
  row "$file" "device certificate reaches the server with its DER" "200 cert=[$device_der]" /api/v1/info "${device[@]}"
  row "$file" "device certificate overwrites a forged X-Client-Cert" "200 cert=[$device_der]" /api/v1/info "${device[@]}" "${forged[@]}"
  row "$file" "certificate of a foreign CA is rejected in the handshake" "rejected" /api/v1/info "${stranger[@]}"
done

exit "$failed"
