---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/628dba23-mtls-client, filled in when claiming
assignee:                # name/model of the worker, filled in when claiming
depends_on: [225cf580, 04bffcf2, d9c32f8d, d8d53bfc]   # client test project + Android 14; renew endpoint + contracts; dev mTLS proxy; debug-only network config
requires: [android-device]
touches:
  - src/FamilyHome.Client/Platform/IPlatformServices.cs
  - src/FamilyHome.Client/Platform/DesktopPlatformServices.cs
  - src/FamilyHome.Client/Sync/SyncEngine.cs
  - src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs
  - src/FamilyHome.Client.Android/DebugResources/xml/network_security_config.xml
  - tests/FamilyHome.Client.Tests/FamilyHome.Client.Tests.csproj
  - tests/FamilyHome.Client.Tests/packages.lock.json
base: c4aac23
size: L
security_relevant: true  # authentication, cryptography, certificates
---

# mTLS client with a device key in the Android Keystore

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
The device has a non-exportable key in the Android Keystore, creates a CSR with it, talks to the server via mTLS (HTTP
and SignalR over Server-Sent Events) and renews its 7-day certificate by itself. This is the **Phase 0 spike** from
`docs/SICHERHEIT.md` Kap. 2.1: it proves on a real device that mTLS with Keystore keys works under .NET Android.

Specification: `docs/SPEZIFIKATION.md` Kap. 5.1, 8, 9.

## Read first
- `docs/SICHERHEIT.md` Kap. 2.1 (device key, mTLS, the fallback if the spike fails).
- `src/FamilyHome.Client/Platform/IPlatformServices.cs` and both implementations (incl. `Passkeys` from 225cf580).
- `src/FamilyHome.Client/Sync/SyncEngine.cs`: the `TODO Phase 0` about the handler.
- `src/FamilyHome.Shared/Api/DeviceContracts.cs` (from 04bffcf2) and `FamilyCertificateAuthority.IssueDeviceCertificate`.
- README, section "Auf dem Handy testen" (from d9c32f8d): the dev Caddy and `adb reverse`.
- Android documentation: `KeyGenParameterSpec`, StrongBox, `X509KeyManager`, `SSLContext`; .NET `CertificateRequest`
  and `X509SignatureGenerator`.

## Background and decisions
All decisions are settled with the owner; do not decide anything differently.
- **Device key:** EC P-256 in the Android Keystore under the alias `familyhome.device`, StrongBox if available (otherwise
  TEE; log which one, never key material), purpose `SIGN`, digest SHA-256, not exportable. **No user authentication and
  no "device unlocked" requirement**: the background sync must work while the screen is locked; the person is confirmed
  by passkey and app lock, not by this key. An optional attestation challenge is passed to key generation
  (`setAttestationChallenge`) and the attestation chain is returned; verifying it is the join package's job.
- **CSR:** .NET `CertificateRequest` with a custom `X509SignatureGenerator` (`KeystoreSignatureGenerator`) that signs
  through the Keystore (`java.security.Signature`, `SHA256withECDSA`). Subject `CN=device`. No additional library.
- **mTLS:** an `AndroidMessageHandler` subclass whose SSL socket factory uses an `SSLContext` with a custom
  `X509KeyManager` offering the Keystore key and the stored chain; the trust manager stays the system default. SignalR
  uses the same handler (`HttpMessageHandlerFactory`) and transport `ServerSentEvents` only. The issued chain is stored in
  the Keystore entry of the key (`setKeyEntry` with the existing private key).
- **Platform interface** (in `IPlatformServices.cs`; `IPlatformServices` gets `IDeviceIdentity DeviceIdentity { get; }`):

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

  `EnsureKeyAsync` creates the key only if it does not exist.
- **Renewal** (`src/FamilyHome.Client/Api/CertificateRenewal.cs`,
  `Task<bool> RenewIfNeededAsync(HttpClient http, IDeviceIdentity identity, TimeProvider time, CancellationToken ct)`):
  renews when less than 3 days are left (CSR → `POST api/v1/device/renew` → `StoreCertificateChainAsync`); never throws
  on network errors, `429` or `400`, returns `false` and tries again next time. Called at app start and at the start of
  every `SyncNowAsync`.
- **SyncEngine:** builds its `HttpClient` and the SignalR connection with `platform.DeviceIdentity.CreateHttpHandler()`;
  close the `TODO Phase 0` about the handler; leave the push/pull TODOs.
- **Desktop (development only):** `DesktopDeviceIdentity`, wrapped completely in `#if DEBUG`: ECDSA P-256 in
  `LocalApplicationData/FamilyHome/device-key.pem` (file mode 600 on Unix), chain next to it, `SocketsHttpHandler` with
  the client certificate. In Release, `DesktopPlatformServices.DeviceIdentity.IsSupported` is `false` and every method
  throws `PlatformNotSupportedException`.
- **Development trust on Android:** Debug builds may trust user-installed CAs, **only** inside `<debug-overrides>` of
  the debug-only `DebugResources/xml/network_security_config.xml` from d8d53bfc (comment: debug builds only, local
  development root for the mTLS device test, see README). The release file does not change.

## Out of scope
- First issuance on join and attestation verification (enrollment); pinning the server key from the QR code (Phase 1);
  wiping local data on `DeviceRevoked` (Phase 1); any UI; any change to the release file `Resources/xml/network_security_config.xml`.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`SyncEngine.cs`: only the handler and the renewal call; the debug
  `network_security_config.xml`: only the `<debug-overrides>` block; test project file and lock: only a project reference to `FamilyHome.Server` for
  the CSR test)
- `src/FamilyHome.Client/Platform/DesktopDeviceIdentity.cs` (new), `src/FamilyHome.Client/Api/CertificateRenewal.cs` (new)
- `src/FamilyHome.Client.Android/Platform/AndroidDeviceIdentity.cs` (new), `src/FamilyHome.Client.Android/Platform/KeystoreSignatureGenerator.cs` (new)
- `tests/FamilyHome.Client.Tests/CertificateRenewalTests.cs` (new), `tests/FamilyHome.Client.Tests/CsrTests.cs` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (225cf580, 04bffcf2, d9c32f8d archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] `requires: android-device`: an Android 14+ device is connected (`adb devices` lists it). Without one, work through
      step 5, then set `status: blocked` and tell the owner.
- [ ] Anchor checks: `grep -c 'TODO Phase 0: HttpMessageHandlerFactory' src/FamilyHome.Client/Sync/SyncEngine.cs` → `1`;
      `grep -c 'record RenewResponse' src/FamilyHome.Shared/Api/DeviceContracts.cs` → `1`;
      `grep -c 'debug-overrides' src/FamilyHome.Client.Android/DebugResources/xml/network_security_config.xml` → `0`.

## Steps

### Step 1: Interface and renewal
- Do: `IDeviceIdentity`, `DeviceKeyInfo`, `CertificateRenewal`, the `SyncEngine` changes.
- Check: `dotnet build FamilyHome.slnx -warnaserror` succeeds (Android excluded if the solution build does not include it).

### Step 2: Android implementation
- Do: `AndroidDeviceIdentity`, `KeystoreSignatureGenerator`, `AndroidPlatformServices.DeviceIdentity`, the debug override.
- Check: `dotnet build src/FamilyHome.Client.Android` succeeds.

### Step 3: Desktop development identity
- Do: as decided.
- Check: `dotnet build src/FamilyHome.Client.Desktop -c Release`, then `grep -rl 'device-key.pem' src/FamilyHome.Client.Desktop/bin/Release`
  → no output.

### Step 4: Tests
- Do: the tests below.
- Check: all test projects green.

### Step 5: Release config check
- Check: build Debug and Release; `grep -c 'src="user"'` on
  `obj/Release/net10.0-android/res/xml/network_security_config.xml` → `0`, on the Debug counterpart → `1`.

### Step 6: Device test (spike), manual
- Do: start the server and the dev Caddy, install Caddy's local root on the phone, `adb reverse tcp:8443 tcp:8443`
  (README). With a temporary debug path that is **not** committed: create the key; get a certificate for a test device
  row created directly in the development database (join does not exist yet); `GET https://localhost:8443/api/v1/info`
  → `200`; open the SignalR connection over SSE; call `/device/renew` and `/info` again with the new certificate.
- Check: every step succeeded; record device model, Android version, StrongBox or TEE and each result in the log.

## Tests
- `tests/FamilyHome.Client.Tests/CertificateRenewalTests.cs` (fake `IDeviceIdentity` and HTTP handler, `FakeTimeProvider`):
  positive: renews at less than 3 days and stores the returned chain; negative: no renewal at 3 days or more; returns
  `false` without throwing on a network error, `429` and `400`.
- `tests/FamilyHome.Client.Tests/CsrTests.cs`: positive: a CSR built with `CertificateRequest` and a software signature
  generator wrapping an `ECDsa` (the same code path as `KeystoreSignatureGenerator`, minus Android) is accepted by
  `FamilyCertificateAuthority.IssueDeviceCertificate`; negative: a CSR whose signature was tampered with is rejected.

## Documentation to update
- none: README got the setup in d9c32f8d; `docs/SICHERHEIT.md` Kap. 2.1 describes the design. If the spike shows a
  deviation, that goes to the owner (stop condition), not into the docs.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] No debug path or test code from step 6 is committed (`git diff origin/main...HEAD` reviewed).
- [ ] The release config check from step 5 passed.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The device test succeeded and is documented in the log.
- [ ] The PR is marked security-relevant and mentions the debug-only trust of user CAs.

### Owner verification
- Repeat step 6 on the owner's own device, or confirm the worker's device log.

## Stop conditions (in addition to `work/README.md`)
- mTLS with the Keystore key, or SignalR over SSE with that handler, does not work reliably on the device (the owner
  decides about the fallback from `docs/SICHERHEIT.md` Kap. 2.1).
- The key would have to be exportable, or user authentication would have to be switched on, to make it work.
- The egress firewall blocks the local setup and would have to be loosened.

## Log (filled in by the worker)
- Status history:
- Assignee and model:
- PR:
- Time spent:
- Output of the checks (shortened):
- Device test (model, Android version, StrongBox/TEE, result of each step):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
