---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/330923cb-tls-pinning, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [c8a3d987, eb633273, 1d87ccc8]
requires: [android-device]
touches:
  - deploy/Caddyfile
  - deploy/docker-compose.yml
  - deploy/.env.example
  - src/FamilyHome.Shared/Api/ServerInfo.cs
  - src/FamilyHome.Server/Api/DeviceEndpoints.cs
  - src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs
  - docs/SICHERHEIT.md
  - docs/INSTALL.md
  - docs/THREAT-MODEL.md
base: e3c69a4
size: L
security_relevant: true  # server identity on the device
---

# TLS key pinning of the family server (SPKI, backup pin, rotation)

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
After enrollment the app accepts the server only with a pinned TLS key (current or backup), so a mis-issued public
certificate cannot intercept the family's traffic. Caddy keeps its key across renewals; a planned key change is
announced over the pinned channel first (`docs/SICHERHEIT.md` Kap. 3.2 "Pinning beim Beitritt").

## Read first
- `docs/SICHERHEIT.md` Kap. 3.2; `docs/SPEZIFIKATION.md` Kap. 5.1 (join).
- `deploy/Caddyfile`, `deploy/docker-compose.yml`, `docs/INSTALL.md` (1d87ccc8).
- The mTLS handler of 628dba23 (`AndroidMessageHandler` with custom SSL socket factory), the enrollment state (c8a3d987),
  `ServerInfo` (eb633273).
- Caddy documentation on `reuse_private_keys` (verify where the option goes in Caddy 2.11; global `tls`/issuer options).

## Background and decisions
- **Pins:** SHA-256 of the SubjectPublicKeyInfo of the server's leaf certificate key. The server knows its pin set from
  configuration `Security:TlsPins` (comma-separated base64 values: current and backup), set in `.env` by the install
  steps; `ServerInfo` gets `IReadOnlyList<string> TlsPins`.
- **Keys on the host:** the guide and a helper script `deploy/tls-keys.sh` create the backup key pair once
  (`/opt/familyhome/tls-backup-key.pem`, root 600) and print both pins (the current from Caddy's stored key, the backup
  from the file) for `.env`. Caddy keeps the current key across ACME renewals with `reuse_private_keys`.
- **Learning the pins (TOFU):** right after the user confirmed the host (setup, join, sign-in), the app connects, reads
  the presented leaf SPKI and stores it as the first pin; after enrollment it fetches `/api/v1/info` over the mTLS
  channel and stores the server's pin set, **only if it contains the observed pin**. With the QR code (edf330b1 follow-up)
  the pin comes from the QR payload instead of TOFU.
- **Enforcement on Android:** the custom trust manager wraps the system trust manager: system chain validation first,
  then the leaf SPKI must be in the stored set; otherwise the handshake fails. No fallback to "unpinned". Desktop DEBUG:
  pinning off.
- **Updates of the pin set:** after each successful sync the app compares `TlsPins` from `/info` with its set and
  replaces it if the new set contains the pin of the current connection (so a planned rotation works: the operator adds
  the new backup, devices learn it, then the operator switches Caddy to the backup key).
- **Rotation procedure** in the guide: (1) generate a new backup, (2) put `current, old backup, new backup` into
  `TlsPins`, wait 14 days (devices sync), (3) switch Caddy to the old backup key, (4) remove the old current pin.
- **Wrong pin:** the app shows "The server's identity changed. Ask your admin." with the observed and expected pin
  prefixes; the only way out is "Start over" (re-enrollment = new TOFU), which wipes local data (15c7bae5 path).

## Out of scope
- Pinning on public routes before the user confirmed the host (impossible without prior knowledge).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`DeviceEndpoints.cs`: only `/info`; Android platform: only the trust manager)
- `deploy/tls-keys.sh`, `src/FamilyHome.Client/Security/PinStore.cs`, `src/FamilyHome.Client.Android/Platform/PinningTrustManager.cs` (new)
- the enrollment wizards (only the TOFU step), `scripts/test-caddy.sh` (a case that the key survives a renewal, if the
  Caddy test harness can force one; otherwise documented manual check)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Pinning…`)
- `tests/FamilyHome.Client.Tests/PinStoreTests.cs` (new)

## Preconditions
- [ ] `requires: android-device`: an Android 14+ device is connected (`adb devices` lists it).
- [ ] Claiming conditions in `work/README.md` are met (c8a3d987, eb633273, 1d87ccc8 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: Server side and host scripts
- Do: config, `ServerInfo.TlsPins`, `tls-keys.sh`, Caddyfile option.
- Check: shellcheck green; the dev Caddy still passes `scripts/test-caddy.sh`.

### Step 2: Pin store and trust manager
- Do: `PinStore` (TOFU, set update rule), Android trust manager.
- Check: `PinStoreTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Device test
- Do: dev stack with the dev CA (debug trust from 628dba23): enroll, then swap the dev Caddy's key.
- Check: the app refuses the connection with the message; after restoring the key it works again.

### Step 4: Documentation
- Do: `docs/SICHERHEIT.md` Kap. 3.2 (implemented: how pins are learned, updated, rotated; no fallback), `docs/INSTALL.md`
  (keys, rotation), threat model rows "mis-issued certificate" and "TOFU at enrollment" (residual risk until QR).
- Check: `grep -c 'TlsPins' docs/SICHERHEIT.md docs/INSTALL.md` → at least `1` each.

## Tests
`PinStoreTests`: first pin stored at TOFU; a set without the observed pin is ignored; a set with it replaces the old set;
empty set from the server → ignored and logged; persistence round trip.

## Documentation to update
- `docs/SICHERHEIT.md`, `docs/INSTALL.md`, `docs/THREAT-MODEL.md`: step 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant with the `/security-review` result and the device test.

### Owner verification
Test server: run `sudo ./tls-keys.sh`, put the pins into `.env`, restart; the phone keeps working. Then follow the
guide's rotation steps on a test basis (or skip until needed).

## Stop conditions (in addition to `work/README.md`)
- Caddy 2.11 cannot keep the key across renewals (ask; pinning without it would lock users out every 60 days).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
