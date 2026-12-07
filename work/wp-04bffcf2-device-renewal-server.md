---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/04bffcf2-device-renewal-server, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [20729c23, c3d5d6cb]   # claims and TestServerFactory helpers; AuditTrail
requires: []
touches:
  - src/FamilyHome.Server/Api/DeviceEndpoints.cs
  - src/FamilyHome.Server/Data/FamilyHomeDbContext.cs
  - src/FamilyHome.Server/Auth/DeviceAuthentication.cs
  - tests/FamilyHome.Server.Tests/TestServerFactory.cs
base: c4aac23
size: M
security_relevant: true  # authentication, certificates
---

# Device certificate renewal (server)

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
A device renews its 7-day certificate with the same key through `POST /api/v1/device/renew`, today a `501` stub. The
previous certificate stays valid until the new one is used, so a lost response does not lock the device out. The client
side follows in 628dba23.

Specification: `docs/SPEZIFIKATION.md` Kap. 5.1, 9; security concept: `docs/SICHERHEIT.md` Kap. 2.1.

## Read first
- `docs/SICHERHEIT.md` Kap. 2.1 (device certificates, renewal).
- `src/FamilyHome.Server/Api/DeviceEndpoints.cs` (the stub and `RenewRequest`), `src/FamilyHome.Server/Auth/DeviceAuthentication.cs`
  (`OnCertificateValidatedAsync`), `src/FamilyHome.Server/Security/FamilyCertificateAuthority.cs` (`IssueDeviceCertificate`).
- `src/FamilyHome.Server/Data/AuditTrail.cs` (from c3d5d6cb).
- `tests/FamilyHome.Server.Tests/TestServerFactory.cs` and `EndpointSecurityTests.cs`: how tests create devices and send
  requests with a certificate.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Contracts** in a new `src/FamilyHome.Shared/Api/DeviceContracts.cs` (shared with the client):
  `record RenewRequest(string CsrPem)` (summary: renewal with the same device key) and
  `record RenewResponse(string CertificateChainPem)` (summary: the new device certificate followed by the family CA
  certificate, PEM). `RenewRequest` is removed from `DeviceEndpoints.cs`.
- **Device model:** `Device` gets `string? PreviousCertThumbprint` (indexed), `DateTimeOffset? PreviousCertNotAfter`,
  `DateTimeOffset? LastRenewedAt`.
- **Authentication:** `OnCertificateValidatedAsync` finds the active device by `CertThumbprint == thumbprint` **or**
  (`PreviousCertThumbprint == thumbprint` and `PreviousCertNotAfter` in the future, by `TimeProvider`). If the request
  used the current thumbprint and the previous fields are set, it clears them (one update, no extra query on the normal
  path). The middleware order does not change.
- **`POST /api/v1/device/renew`** (existing protected group):
  1. `CsrPem` longer than 4096 characters → `400`.
  2. The caller's device (claim `fh_device`); `LastRenewedAt` less than one hour ago → `429`.
  3. Load the CSR with signature validation (`CertificateRequest.LoadSigningRequestPem`, default options); invalid →
     `400` and audit `device.renew-rejected` with reason `invalid-csr`. Its public key (SubjectPublicKeyInfo bytes) must
     equal that of the client certificate of **this** request; otherwise `400` and audit `device.renew-rejected` with
     reason `key-mismatch`.
  4. Issue via `FamilyCertificateAuthority.IssueDeviceCertificate(csrPem, device.Id)`.
  5. Move the current thumbprint and expiry into the `Previous…` fields, store the new ones, set `LastRenewedAt`, audit
     `device.renewed`.
  6. Return `RenewResponse` (device certificate PEM, then CA certificate PEM).
- **Same key only:** a key change means a new join (recovery stage 0), not a renewal.
- **Audit** only through `AuditTrail`; details never contain certificates or keys.
- **Database:** `EnsureCreated`, no migrations; development databases must be recreated.

## Out of scope
- The client (628dba23); join and first issuance (enrollment packages); a renewal for waiting devices (enrollment).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`DeviceEndpoints.cs`: only `/device/renew` and the removed record;
  `TestServerFactory.cs`: helpers for devices with a real key and for requests with a chosen certificate)
- `src/FamilyHome.Shared/Api/DeviceContracts.cs` (new)
- `tests/FamilyHome.Server.Tests/DeviceRenewalTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (20729c23 and c3d5d6cb archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh --quick` is green on `main`.
- [ ] Anchor checks: `grep -c 'public sealed record RenewRequest(string CsrPem);' src/FamilyHome.Server/Api/DeviceEndpoints.cs` → `1`;
      `grep -c 'device.MapPost("/device/renew"' src/FamilyHome.Server/Api/DeviceEndpoints.cs` → `1`;
      `grep -c 'd.CertThumbprint == thumbprint' src/FamilyHome.Server/Auth/DeviceAuthentication.cs` → `1`.

## Steps

### Step 1: Contracts and device model
- Do: as decided.
- Check: `dotnet build FamilyHome.slnx -warnaserror` succeeds.

### Step 2: Authentication with the previous certificate
- Do: as decided.
- Check: all existing server tests green.

### Step 3: The endpoint
- Do: as decided.
- Check: `dotnet build src/FamilyHome.Server -warnaserror` succeeds.

### Step 4: Tests
- Do: the `TestServerFactory` helpers and the tests below.
- Check: `dotnet test --project tests/FamilyHome.Server.Tests` → all green.

## Tests
`tests/FamilyHome.Server.Tests/DeviceRenewalTests.cs`:
- positive: renewal with the same key → `200`, the new chain is valid and its CN is the device ID, audit `device.renewed`;
  after one hour (`FakeTimeProvider`) a second renewal → `200`; the old certificate still works after renewal.
- negative: a different key → `400` and audit `key-mismatch`; a broken CSR → `400` and audit `invalid-csr`; a CSR longer
  than 4096 characters → `400`; a blocked device → rejected by authentication; a second renewal within one hour → `429`;
  after the first request with the new certificate, the old one is rejected; without such a request, the old one is
  rejected after its expiry.

## Documentation to update
- none: `docs/SICHERHEIT.md` Kap. 2.1 describes renewal with overlap.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `git diff origin/main...HEAD -- src | grep -n "Migrations"` → no output.
- [ ] `DeviceEndpoints.PublicRoutes` unchanged; endpoint inventory test green.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant and says that development databases must be recreated.

### Owner verification
None (the device test is part of 628dba23).

## Stop conditions (in addition to `work/README.md`)
- The previous-certificate lookup needs an extra query on every normal request.

## Log (filled in by the worker)
- Status history:
- Assignee and model:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
