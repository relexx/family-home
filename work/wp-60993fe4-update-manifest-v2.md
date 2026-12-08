---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/60993fe4-update-manifest-v2, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [44921f73, 96309dea]
requires: [owner-secret-update-manifest-p256]
touches:
  - .github/workflows/release-android.yml
  - src/FamilyHome.Server/Program.cs
  - docs/SICHERHEIT.md
  - docs/SPEZIFIKATION.md
  - docs/THREAT-MODEL.md
base: e3c69a4
size: M
security_relevant: true  # update integrity, release pipeline
---

# Signed update manifest v2 (ECDSA P-256, issue and expiry dates) and server relay

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The release pipeline publishes an update manifest with version, APK hash, issue and expiry date, signed with a key that
the app can verify with built-in .NET crypto on Android. The family server fetches it, verifies it and serves it at
`GET /api/v1/app/latest`, so the app never contacts GitHub (`docs/SICHERHEIT.md` Kap. 5.1 "GitHub Releases",
`docs/SPEZIFIKATION.md` Kap. 9 `/app/latest`).

## Read first
- `.github/workflows/release-android.yml` (step "Update-Manifest erzeugen und signieren": Ed25519 via `openssl pkeyutl`).
- `docs/SICHERHEIT.md` Kap. 5.1, 6.2; `docs/SPEZIFIKATION.md` Kap. 8 "Varianten", 9.
- `src/FamilyHome.Server/Net/OutboundHttp.cs` (44921f73).

## Background and decisions
- **Algorithm change Ed25519 → ECDSA P-256 with SHA-256** (decision of the night session 2026-12-08, recorded in the
  notes): .NET 10 has no Ed25519 API (dotnet/runtime#63174 is still open), so verifying Ed25519 in the app would need a
  third-party crypto library (BouncyCastle or libsodium bindings). ECDSA P-256 is built into .NET on Android, Linux and
  Windows and is a sound choice for signatures. No release has been published yet, so there is nothing to migrate.
- **Manifest v2** (`src/FamilyHome.Shared/Updates/UpdateManifest.cs`): `{ "format": "familyhome.update.v2",
  "version", "versionCode", "sha256", "url", "channel", "issuedAt", "expiresAt", "minAndroidSdk" }`; `expiresAt` =
  `issuedAt + 30 days` (an attacker who replays an old manifest can suppress updates for at most 30 days; the weekly
  rebuild — or a scheduled re-sign workflow — keeps a fresh one available: add a monthly scheduled job in the same
  workflow file that re-signs the latest release's manifest with new dates).
  Signature: DER-encoded ECDSA over the exact UTF-8 bytes of `update-manifest.json`, base64 in
  `update-manifest.json.sig`. `UpdateManifest.Verify(ReadOnlySpan<byte> json, ReadOnlySpan<byte> signature, ECDsa publicKey, DateTimeOffset now, out UpdateManifest? manifest, out string? error)`:
  signature first, then parse, then dates (`issuedAt` not more than 1 day in the future; not expired).
- **Public keys** in `src/FamilyHome.Shared/Updates/UpdateKeys.cs` as SubjectPublicKeyInfo PEM constants: the
  **primary** and a **backup** key (`docs/SICHERHEIT.md` Kap. 6: "die App kennt deshalb einen Ersatzschlüssel für die
  Rotation"). A manifest is valid if either key verifies it. The primary private key lives only in the GitHub
  environment `release` (secret `UPDATE_MANIFEST_P256_PEM`); the backup private key lives **only offline** with the owner
  (never in GitHub) and is used only after the primary was rotated out. The worker generates **no**
  key; the owner does (script below) and puts the public key into the PR branch as a separate commit, or gives it to
  the worker.
- **Pipeline:** `openssl pkeyutl` is replaced by `openssl dgst -sha256 -sign` with the P-256 key; the old Ed25519 secret
  name is removed from the workflow. The monthly re-sign job: `schedule` trigger, checks out nothing but downloads the
  latest release's manifest, updates dates, signs, uploads with `gh release upload --clobber`; same environment,
  minimal permissions (`contents: write` only).
- **Server relay:** hosted service fetches `https://github.com/<repo>/releases/latest/download/update-manifest.json`
  (+ `.sig`) daily through the `"external"` client, verifies with `UpdateManifest.Verify`, keeps the last valid pair in
  memory and on disk (data protection not needed: public data). `GET /api/v1/app/latest` (approved devices) returns
  both as `{ manifest: "<base64>", signature: "<base64>" }`; `404` if none. The repo slug comes from configuration
  `Updates:Repository` (default `relexx/family-home`).
- **Owner script** for the keys (in the PR description and in `docs/SICHERHEIT.md` Kap. 5.1 as a short block), run
  twice (primary, backup): `openssl ecparam -name prime256v1 -genkey -noout -out manifest-<name>.pem`,
  `openssl pkey -in manifest-<name>.pem -pubout -out manifest-<name>.pub.pem`; the primary private PEM becomes the
  environment secret; both private keys get an offline copy (password manager or hardware); delete the local files.

## Out of scope
- The app-side updater (c287d9ed); advisory manifest for security releases (later).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`Program.cs`: only mapping and the hosted service; docs: only the passages in step 4)
- `src/FamilyHome.Shared/Updates/*.cs`, `src/FamilyHome.Server/Updates/*.cs` (new)
- `src/FamilyHome.Server/appsettings.json` (only `Updates:Repository`)
- `tests/FamilyHome.Shared.Tests/UpdateManifestTests.cs`, `tests/FamilyHome.Server.Tests/AppLatestEndpointTests.cs` (new),
  `EndpointSecurityTests.cs` (inventory only)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (44921f73, 96309dea archived).
- [ ] `requires: owner-secret-update-manifest-p256`: the owner has created the secret and handed over the public key. If not yet: do steps 1–3 with a test
      key generated in the test code (never committed as a file), leave the constant as a placeholder that fails the
      build in Release, and set `blocked` before the PR until the key arrives.
- [ ] Anchor checks: `grep -c 'UPDATE_MANIFEST_ED25519_PEM' .github/workflows/release-android.yml` → `1`.

## Steps

### Step 1: Manifest format and verification
- Do: `UpdateManifest`, `Verify`.
- Check: `UpdateManifestTests` pass.

### Step 2: Pipeline
- Do: signing step, scheduled re-sign job; `zizmor` and `actionlint` via the security gate.
- Check: `scripts/security-gate.sh` → green.

### Step 3: Server relay
- Do: hosted service, endpoint.
- Check: `AppLatestEndpointTests` pass (stub handler for GitHub).

### Step 4: Documentation
- Do: `docs/SICHERHEIT.md` Kap. 5.1: ECDSA P-256 with the reason, v2 fields, 30-day expiry, monthly re-sign, relay via
  the family server (the app never contacts GitHub); `docs/SPEZIFIKATION.md` Kap. 8, 9; threat model row "replayed old
  manifest". English text.
- Check: `grep -c 'Ed25519' docs/SICHERHEIT.md docs/SPEZIFIKATION.md` → only in the sentence explaining the change.

## Tests
`UpdateManifestTests`: valid with the primary → ok; valid with the backup → ok; one byte changed → `signature`; expired → `expired`; `issuedAt` 2 days in the future →
`not-yet-valid`; wrong key → `signature`; unknown `format` → `format`.
`AppLatestEndpointTests`: approved device gets the pair; waiting device `403`; invalid signature from upstream → not
served, previous valid one kept.

## Documentation to update
- `docs/SICHERHEIT.md`, `docs/SPEZIFIKATION.md`, `docs/THREAT-MODEL.md`: step 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant (pipeline, update integrity) and contains the owner's key script.

### Owner verification
Before merging: create the key and secret with the script. After the first release tag: the release has
`update-manifest.json` and `.sig`; `openssl dgst -sha256 -verify manifest-p256.pub.pem -signature <(base64 -d update-manifest.json.sig) update-manifest.json` → `Verified OK`.

## Stop conditions (in addition to `work/README.md`)
- The owner prefers to keep Ed25519 (then a crypto library decision is needed; ask).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
