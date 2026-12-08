---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/8a7b2193-family-ca-rotation, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [04bffcf2, 749e9d04, c3d5d6cb, 2be3b239]
requires: []
touches:
  - src/FamilyHome.Server/Security/CertificateAuthorityProvider.cs
  - src/FamilyHome.Server/Security/FamilyCertificateAuthority.cs
  - src/FamilyHome.Server/Data/FamilyHomeDbContext.cs
  - src/FamilyHome.Server/Program.cs
  - deploy/Caddyfile
  - .devcontainer/Caddyfile.dev
  - docs/SICHERHEIT.md
base: e3c69a4
size: M
security_relevant: true  # trust anchor of all device certificates
---

# Family CA rotation without re-enrolling the devices

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
An admin can replace the family CA (suspected key exposure, algorithm change, end of life). Devices move to the new CA
through their normal weekly renewal, without re-enrollment, and the old CA disappears from the trust store afterwards.

## Read first
- `src/FamilyHome.Server/Security/CertificateAuthorityProvider.cs`, `FamilyCertificateAuthority.cs` (CA lifetime 10
  years, device certificates 7 days).
- `src/FamilyHome.Server/Auth/DeviceAuthentication.cs` (the device is found by `CertThumbprint`; a certificate minted
  with a stolen CA key alone therefore does not authenticate).
- The renewal endpoint (04bffcf2), step-up (749e9d04), audit (c3d5d6cb), policy store (2be3b239).
- `deploy/Caddyfile`, `.devcontainer/Caddyfile.dev` (`trust_pool file /ca/family-ca.crt`).

## Background and decisions
- **Data:** `CertificateAuthorityRecord` gets `Id`, `State` (`Active | Retiring | Retired`), `CreatedAt`, `RetireAfter?`.
  Exactly one `Active`; at most one `Retiring`. `CertificateAuthorityProvider` exposes `Current` (active, signs) and
  `Trusted` (active plus retiring, for validation).
- **Export for Caddy:** the export file becomes a PEM bundle of all trusted CAs (active first). Verify that Caddy 2.11's
  `trust_pool file` reads every certificate of a bundle (test with two CAs in `scripts/test-caddy.sh` or the dev stack);
  if not, export one file per CA and list both in the Caddyfile (`pem_file` accepts several files). Caddy reloads the file
  only on config reload: the server writes the file, and the documented step is `docker compose exec caddy caddy reload`
  (owner action in the guide; automating it is out of scope).
- **The server's own re-check** of the presented certificate validates against `Trusted`, not only `Current`.
- **Rotation:** `POST /api/v1/admin/ca/rotate` (admin, step-up, audit `ca.rotated`) creates a new CA (same subject
  pattern, new key), sets it `Active`, the old one `Retiring` with `RetireAfter = now + 2 × device certificate lifetime`
  (14 days; covers devices that were offline for up to a week). The renewal endpoint always issues from `Current`.
- **Retirement job** (daily): a `Retiring` CA past `RetireAfter` becomes `Retired` (private key deleted, certificate
  kept for the audit trail), the bundle is rewritten. Devices that still hold a certificate of the old CA cannot connect
  any more and sign in again (stage 0); the device list shows "certificate from retired CA" for them beforehand.
- **Not done here:** an "immediate" rotation that drops the old CA at once. Because of the thumbprint binding, the
  graceful rotation is enough even after a key exposure; this is the decision, recorded in `docs/SICHERHEIT.md`.
- No app UI in this package: the admin console (9077508f) gets a button in a follow-up; until then the endpoint is
  tested and documented.

## Out of scope
- App UI; automatic Caddy reload; changing the CA algorithm.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`Program.cs`: only mapping and the job; Caddyfiles: only the trust pool line(s);
  docs: only Kap. 3 CA paragraph)
- `src/FamilyHome.Server/Api/CaAdminEndpoints.cs`, `src/FamilyHome.Server/Security/CaRetirementService.cs` (new)
- the device-authentication re-check (only the validation against `Trusted`)
- `tests/FamilyHome.Server.Tests/CaRotationTests.cs` (new), `EndpointSecurityTests.cs` (inventory only)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (all `depends_on` archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: Data and provider
- Do: states, `Current`/`Trusted`, bundle export.
- Check: existing CA tests still pass.

### Step 2: Rotation endpoint, renewal, retirement job
- Do: as decided.
- Check: `CaRotationTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Caddy bundle
- Do: verify the bundle behaviour, adapt the Caddyfiles if needed.
- Check: in the dev stack, a device certificate of each CA passes the TLS handshake during the overlap; after retirement
  and reload, the old one is refused.

### Step 4: Documentation
- Do: `docs/SICHERHEIT.md` Kap. 3: rotation, overlap, retirement, why no immediate mode, the reload step.
- Check: `grep -c 'Retiring' docs/SICHERHEIT.md` → at least `1`.

## Tests
`CaRotationTests`: non-admin `403`; without step-up `428`; after rotation the renewal issues from the new CA; a
certificate of the retiring CA still authenticates; after `RetireAfter` it does not; a certificate signed by a foreign CA
never authenticates; a certificate from the new CA with an unknown thumbprint → `401`; audit entry written; the private
key of a retired CA is gone from the database.

## Documentation to update
- `docs/SICHERHEIT.md` Kap. 3: step 4.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant with the `/security-review` result.

### Owner verification
Dev stack: run the rotation with the test script from the PR, reload Caddy, the phone keeps syncing; after its next
renewal the device list shows the new CA.

## Stop conditions (in addition to `work/README.md`)
- The device authentication does not bind devices to their certificate thumbprint (the decision above would not hold; ask).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
