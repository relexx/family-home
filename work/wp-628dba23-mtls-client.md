---
status: open             # open | in-progress | blocked | in-review | done (only the owner sets done)
branch:                  # wp/628dba23-mtls-client, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [225cf580]   # Android 14, client test project, Android lock file
security_relevant: true  # authentication, cryptography, certificates, development environment
---

# mTLS client (device key in the Android Keystore) and certificate renewal

## Language
Everything written into the repo is English: code, string literals, comments, documentation, commit messages, PR texts
and the log below. This also applies where surrounding files are still German. This package adds no UI texts.

## Goal
- The device has a non-exportable key in the Android Keystore, creates a CSR with it, and talks to the server via mTLS (HTTP and SignalR over Server-Sent Events).
- It renews its 7-day certificate by itself; the server offers `POST /api/v1/device/renew`, today a `501` stub.
- This is the **Phase 0 spike** from `docs/SICHERHEIT.md` Kap. 2.1: it proves on a real device that mTLS with Keystore keys works under .NET Android.

Specification: `docs/SPEZIFIKATION.md` Kap. 5.1, 8, 9.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Audit entries:** write every audit entry through `AuditTrail.AppendAsync` (work package 0953631b), never with `db.AuditLog.Add`; a test enforces this. Action names follow `[a-z0-9.-]{1,64}`, details stay at most 1024 characters and never contain content or secrets.
- **Device key:**
  - EC P-256 in the Android Keystore, StrongBox if available (otherwise TEE), purpose `SIGN`, digest SHA-256, not exportable.
  - **No user authentication and no "device unlocked" requirement.** The background sync must work while the screen is locked. The person is confirmed by passkey and app lock, not by this key.
  - An optional attestation challenge is passed to the key generation (`setAttestationChallenge`); the attestation chain is returned to the caller. Verifying it on the server belongs to the join package, not here.
- **CSR:**
  - Built with .NET `CertificateRequest` and a custom `X509SignatureGenerator` that signs through the Keystore (`java.security.Signature` `SHA256withECDSA`). No additional library.
  - Subject `CN=device`; the server ignores everything except the public key anyway.
- **mTLS:**
  - `AndroidMessageHandler` with a custom `X509KeyManager` that offers the Keystore key and the stored certificate chain.
  - SignalR uses the same handler (`HttpMessageHandlerFactory`) and transport `ServerSentEvents` only.
  - The issued chain is stored in the Keystore entry of the key (`setKeyEntry` with the existing private key).
- **Renewal:**
  - Only with the **same key**. A key change means a new join (recovery stage 0).
  - The client renews when less than 3 days are left, checked at app start and on every background sync.
  - The server allows at most one renewal per device and hour; otherwise `429`.
- **Overlap:** the server keeps the previous certificate valid until the new one is used for the first time, or until the previous one expires. Without this, a device locks itself out if the response to `renew` is lost.
- **Desktop (development only):** Debug builds of the desktop head get a software key, stored as a PKCS#8 file in the app data folder with file mode 600, so that the UI can be developed against a real server. Release builds never contain it (`#if DEBUG`), and a test proves that.
- **Development trust on Android:**
  - Debug builds may trust user-installed CAs, **only** inside `<debug-overrides>` of `network_security_config.xml`. The developer installs the local development root on the phone.
  - The release configuration stays unchanged: system CAs only.
  - A check proves that the release APK's merged config has no user trust anchors.
- **Local mTLS setup for the device test:**
  - The DevContainer gets a `caddy` service with the same pinned image as `deploy/docker-compose.yml` (`caddy:2.11.9@sha256:4851e54a46b206517c574821bb5cc67f170d2156041e9fbc4c9193b45e84a75b`).
  - It uses `network_mode: service:workspace`, so it listens on `localhost:8443` of the workspace container.
  - It uses a development Caddyfile with `tls internal`, the same `client_auth` and header handling as `deploy/Caddyfile`, and `reverse_proxy localhost:5080`.
  - The family CA reaches Caddy through a shared volume and `Security:CaExportPath`.
  - `Security:TrustedProxyNetworks` in Development is `127.0.0.1/32`.
  - The phone reaches it with `adb reverse tcp:8443 tcp:8443`. Since PR #23 the container uses the adb server on the host (README, "Auf dem Handy testen"), so `adb reverse` points to `localhost:8443` **of the host**. VS Code forwards port 8443 there: `devcontainer.json` gets `8443` in `forwardPorts` and `"8443": { "label": "Caddy (mTLS, dev)" }` in `portsAttributes`. Caddy needs no outbound connection (`tls internal`), so the egress firewall stays unchanged.
- **Out of scope here:**
  - first issuance on join and attestation verification (join package);
  - pinning the server key from the QR code (Phase 1);
  - wiping local data on `DeviceRevoked` (Phase 1).

## Out of scope
- Join, setup, first certificate issuance, attestation verification, server key pinning, local wipe, any UI.

## Allowed files
Only these files may be changed or created in the PR (plus this work package file itself):
- Server:
  - `src/FamilyHome.Server/Api/DeviceEndpoints.cs` (only `/device/renew`; move `RenewRequest` to `Shared`)
  - `src/FamilyHome.Server/Data/FamilyHomeDbContext.cs` (`Device`)
  - `src/FamilyHome.Server/Auth/DeviceAuthentication.cs` (lookup of current or previous thumbprint)
  - `src/FamilyHome.Server/appsettings.Development.json`
- Shared: `src/FamilyHome.Shared/Api/DeviceContracts.cs` (new: `RenewRequest`, `RenewResponse`)
- Client:
  - `src/FamilyHome.Client/Platform/IPlatformServices.cs`
  - `src/FamilyHome.Client/Platform/DesktopPlatformServices.cs`
  - `src/FamilyHome.Client/Platform/DesktopDeviceIdentity.cs` (new, Debug only)
  - `src/FamilyHome.Client/Api/CertificateRenewal.cs` (new)
  - `src/FamilyHome.Client/Sync/SyncEngine.cs` (handler for HTTP and SignalR only; do not implement push/pull)
- Android:
  - `src/FamilyHome.Client.Android/Platform/AndroidDeviceIdentity.cs` (new)
  - `src/FamilyHome.Client.Android/Platform/KeystoreSignatureGenerator.cs` (new)
  - `src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs`
  - `src/FamilyHome.Client.Android/Resources/xml/network_security_config.xml` (only a `<debug-overrides>` block)
- Development environment: `.devcontainer/docker-compose.yml` (`caddy` service and one shared volume), `.devcontainer/Caddyfile.dev` (new), `.devcontainer/devcontainer.json` (only port 8443 in `forwardPorts` and `portsAttributes`)
- Tests:
  - `tests/FamilyHome.Server.Tests/DeviceRenewalTests.cs` (new)
  - `tests/FamilyHome.Server.Tests/TestServerFactory.cs`
  - `tests/FamilyHome.Client.Tests/CertificateRenewalTests.cs` (new)
  - `tests/FamilyHome.Client.Tests/CsrTests.cs` (new)
  - `tests/FamilyHome.Client.Tests/FamilyHome.Client.Tests.csproj` and its lock file (only a project reference to `FamilyHome.Server` for the CSR acceptance test)
- Documentation: `README.md`, only the developer section "Auf dem Handy testen": how to start Caddy, install the dev root on the phone and run `adb reverse`

If anything else has to change → **stop** (see below).

## Preconditions
- [ ] All packages listed in `depends_on` are in `work/archive/`.
- [ ] Work happens in the DevContainer, `main` is up to date (`git switch main && git pull --ff-only`).
- [ ] `scripts/security-gate.sh` is green on `main` before you start.
- [ ] An Android 14+ device is available for the device test (step 8). Without one, set `status: blocked` after step 7 and tell the owner.

## Claiming
1. `git fetch origin --prune`
2. Check whether the branch already exists: `git branch -a --list "*wp/628dba23*"`, and also `gh pr list --state all --head wp/628dba23-mtls-client`.
   (Do not search for the work ID in PR texts: the PR that created the package mentions it too.)
   If either finds something, or `status` is not `open` → **do not start**, tell the owner.
3. `git switch -c wp/628dba23-mtls-client`
4. In the front matter, set `status: in-progress` and fill in `branch` and `assignee`.
5. `git commit -s -am "WP 628dba23: claimed"` and `git push -u origin HEAD`. Only the pushed branch counts as a claim.

## Steps
Code blocks are written exactly as they go into the file, including leading spaces; copy the raw text unchanged.

### Step 1: Contracts
- Do: create `src/FamilyHome.Shared/Api/DeviceContracts.cs`:

```csharp
namespace FamilyHome.Shared.Api;

/// <summary>Certificate renewal with the same device key (docs/SPEZIFIKATION.md Kap. 9).</summary>
public sealed record RenewRequest(string CsrPem);

/// <summary>PEM chain: the new device certificate followed by the family CA certificate.</summary>
public sealed record RenewResponse(string CertificateChainPem);
```

- Do: remove `RenewRequest` from `DeviceEndpoints.cs` and use the shared one.
- Check: build succeeds.

### Step 2: Server – device model and authentication
- Do: extend `Device` with `string? PreviousCertThumbprint`, `DateTimeOffset? PreviousCertNotAfter` and `DateTimeOffset? LastRenewedAt`, and add an index on `PreviousCertThumbprint`.
- Do: in `DeviceAuthentication.OnCertificateValidatedAsync`, find the active device by `CertThumbprint == thumbprint` **or** (`PreviousCertThumbprint == thumbprint` and `PreviousCertNotAfter` is in the future, using `TimeProvider`).
  - If the request used the current thumbprint and `PreviousCertThumbprint` is set, clear both previous fields (one update, no extra query on the normal path).
  - Everything else stays as it is; do not touch the middleware order.
- Check: all existing server tests are green.

### Step 3: Server – `/device/renew`
- Do: implement `POST /api/v1/device/renew` in the existing protected group:
  1. `RenewRequest.CsrPem` is at most 4096 characters; otherwise `400`.
  2. Load the device of the caller (claim `fh_device`). If `LastRenewedAt` is less than one hour ago → `429`.
  3. Load the CSR with signature validation (`CertificateRequest.LoadSigningRequestPem`, default options). Its public key (SubjectPublicKeyInfo bytes) must equal that of the client certificate of **this** request; otherwise `400` and an audit entry `device.renew-rejected` with reason `key-mismatch`. An invalid CSR is `400` with reason `invalid-csr`.
  4. Issue via `FamilyCertificateAuthority.IssueDeviceCertificate(csrPem, device.Id)`.
  5. Move the current thumbprint and expiry into the `Previous…` fields, store the new ones, set `LastRenewedAt`, and write the audit entry `device.renewed`.
  6. Return `RenewResponse` with the chain (device certificate PEM, then CA certificate PEM).
- Check: `dotnet build src/FamilyHome.Server -warnaserror`.

### Step 4: Client – platform interface and renewal
- Do: add to `IPlatformServices.cs`:

```csharp
public sealed record DeviceKeyInfo(byte[] SubjectPublicKeyInfo, IReadOnlyList<byte[]> AttestationChain);

/// <summary>Device key and certificate for mTLS (docs/SICHERHEIT.md Kap. 2.1). The private key never leaves the platform store.</summary>
public interface IDeviceIdentity
{
    bool IsSupported { get; }
    Task<DeviceKeyInfo> EnsureKeyAsync(byte[]? attestationChallenge, CancellationToken ct);
    Task<string> CreateCsrPemAsync(CancellationToken ct);
    Task StoreCertificateChainAsync(string chainPem, CancellationToken ct);
    DateTimeOffset? CertificateNotAfter { get; }
    HttpMessageHandler CreateHttpHandler();
}
```

  and the property `IDeviceIdentity DeviceIdentity { get; }` in `IPlatformServices`.
- Do: `src/FamilyHome.Client/Api/CertificateRenewal.cs`: `Task<bool> RenewIfNeededAsync(HttpClient http, IDeviceIdentity identity, TimeProvider time, CancellationToken ct)`.
  - It renews if `CertificateNotAfter` is less than 3 days away: CSR → `POST api/v1/device/renew` → `StoreCertificateChainAsync`.
  - It never throws on network errors; it returns `false` and tries again next time.
- Do: `SyncEngine` builds its `HttpClient` and the SignalR connection (`HttpMessageHandlerFactory`, transport `ServerSentEvents`) with `platform.DeviceIdentity.CreateHttpHandler()`, and calls `RenewIfNeededAsync` at the start of `SyncNowAsync`. Close the `TODO Phase 0` about the handler; leave the push/pull TODOs.
- Check: build succeeds.

### Step 5: Android implementation
- Do: `AndroidDeviceIdentity` and `KeystoreSignatureGenerator` as described in "Background and decisions". Alias `familyhome.device`.
  - `EnsureKeyAsync` creates the key only if it does not exist. Try StrongBox first; if it is unavailable, fall back to TEE and log which one was used (no key material).
  - `CreateHttpHandler` returns an `AndroidMessageHandler` subclass whose SSL socket factory uses an `SSLContext` with the custom `X509KeyManager`; the trust manager stays the system default.
- Do: `AndroidPlatformServices` exposes it.
- Do: add to `network_security_config.xml`:

```xml
  <!-- Debug builds only: trust user-installed CAs (local development root for the mTLS device test, see README) -->
  <debug-overrides>
    <trust-anchors>
      <certificates src="user" />
    </trust-anchors>
  </debug-overrides>
```

- Check: `dotnet build src/FamilyHome.Client.Android` succeeds.

### Step 6: Desktop development identity
- Do: `DesktopDeviceIdentity`:
  - wrapped completely in `#if DEBUG`;
  - ECDSA P-256 in `Environment.SpecialFolder.LocalApplicationData/FamilyHome/device-key.pem` (file mode 600 on Unix);
  - certificate chain next to it;
  - handler: `SocketsHttpHandler` with the client certificate.
- Do: `DesktopPlatformServices` uses it in Debug; in Release `IsSupported` is `false` and every method throws `PlatformNotSupportedException`.
- Check: `dotnet build src/FamilyHome.Client.Desktop -c Release` and `strings` on the Release output contains no `device-key.pem`.

### Step 7: Tests
- Do: `DeviceRenewalTests.cs`, using `TestServerFactory` helpers to create a device with a real key and to send requests with a chosen certificate:
  - Renewal with the same key → `200`, new chain valid, CN is the device ID.
  - A different key → `400` + audit `key-mismatch`.
  - A broken CSR → `400`. A CSR longer than 4096 characters → `400`.
  - A blocked device → rejected by authentication.
  - A second renewal within one hour → `429`; after one hour (`FakeTimeProvider`) → `200`.
  - Overlap:
    - The old certificate still works after renewal.
    - After the first request with the new certificate, the old one is rejected.
    - Without that, the old one is rejected after its expiry.
- Do: `CertificateRenewalTests.cs`, with a fake `IDeviceIdentity` and HTTP handler:
  - renews at less than 3 days, not at 3 days or more;
  - stores the returned chain;
  - returns `false` and does not throw on network error, `429` and `400`.
- Do: `CsrTests.cs`: a CSR built with `CertificateRequest` and a software signature generator wrapping an `ECDsa` (the same code path as `KeystoreSignatureGenerator`, minus Android) is accepted by `FamilyCertificateAuthority.IssueDeviceCertificate`.
- Check: all test projects green.

### Step 8: Device test (spike) – manual
- Do: add the `caddy` service, `Caddyfile.dev` and port 8443 in `devcontainer.json` as described; rebuild the container. Start the server (`dotnet run --project src/FamilyHome.Server`) and Caddy, install Caddy's local root on the phone, and run `adb reverse tcp:8443 tcp:8443`.
- Do: with a temporary debug button or a debug-only code path that is **not** committed, on the phone:
  1. create the key;
  2. get a certificate for a test device row created directly in the development database (join does not exist yet);
  3. call `GET https://localhost:8443/api/v1/info` → `200`;
  4. open the SignalR connection over SSE;
  5. call `/device/renew` and call `/info` again with the new certificate.
- Record in the log: device model, Android version, StrongBox or TEE, result of each step.
- If mTLS with the Keystore key does not work reliably → **stop** (the owner decides about the fallback from `docs/SICHERHEIT.md` Kap. 2.1).
- Do: document the setup in the README developer section.
  - Replace the paragraph that starts with "The phone reaches the development server only through adb" (added by PR #23) with this rule (security audit 2026-12-03, finding N11):
    - VS Code forwards ports only to `localhost`, never to the LAN;
    - the phone reaches the server only through the dev Caddy (mTLS) via `adb reverse tcp:8443 tcp:8443`;
    - port 5080 (plain HTTP, no client certificate) is never reachable from the phone or the network.

## Checks (before the PR, all must pass)
- [ ] `scripts/security-gate.sh` is green.
- [ ] `dotnet build src/FamilyHome.Client.Android -c Release`, then check the merged network security config in the build output: no `src="user"` outside `debug-overrides`.
- [ ] `git diff --name-only origin/main...HEAD` lists only allowed files; no debug button or test code from step 8 is committed.
- [ ] `git diff origin/main...HEAD -- src | grep -n "Migrations"` → no output.
- [ ] `DeviceEndpoints.PublicRoutes` unchanged; endpoint inventory test green.
- [ ] Every commit is signed: `for c in $(git rev-list origin/main..HEAD); do git cat-file -p "$c" | grep -q 'BEGIN SSH SIGNATURE' || echo "UNSIGNED $c"; done` → no output. After pushing, the PR shows every commit as "Verified".

## Acceptance criteria ("done")
- [ ] All checks passed.
- [ ] All required checks on the PR are green.
- [ ] The device test in step 8 succeeded and is documented in the log.
- [ ] The PR is marked security-relevant and mentions the DevContainer change, the debug-only trust of user CAs and that development databases must be recreated.

## Stop conditions
If any of the following happens, **stop immediately**: set `status: blocked`, write what you found into the log and ask the owner. Do not improvise, weaken or suppress anything:
- A commit cannot be signed. Never disable signing (`--no-gpg-sign`, `-c commit.gpgsign=false`).
- A check cannot really run in your environment. Report it as "not run" with the reason; never report it as green.
- A change outside the allowed files would be needed.
- mTLS with the Keystore key, or SignalR over SSE with that handler, does not work reliably on the device.
- The Keystore key would have to be exportable, or user authentication would have to be switched on, to make it work.
- The DevContainer egress firewall blocks the local setup and would have to be loosened.
- A command gives a different result than expected.
- The Security Gate or a CI check is red and the cause is not obviously a typo of your own.
- The task would deviate from the specification or the security concept in `docs/`.

## Completion by the worker
1. Fill in the log, set `status: in-review`.
2. Commit with `git commit -s`, push, open a PR against `main` that references this file. Mark the PR as security-relevant.
   Fill in the PR template (`.github/pull_request_template.md`) completely; a list of commits is not a description.
3. Do not merge it yourself.

## Acceptance by the owner
On the PR branch: set `status: done`, `git mv work/wp-628dba23-mtls-client.md work/archive/`, then squash-merge.

## Log (filled in by the worker)
- Date/assignee:
- PR:
- Output of the checks (shortened):
- Device test (model, Android version, StrongBox/TEE, results of steps 1–5):
- Deviations/observations:
