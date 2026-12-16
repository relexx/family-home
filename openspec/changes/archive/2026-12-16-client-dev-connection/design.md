# Design

## Context

- `dev-device` (S2) writes `~/.familyhome/dev-devices/<name>.p12` in the container: the device certificate (issued by
  the family CA, `CN` = device id, 7 days) with its EC private key, no password, mode 600.
- The development Caddy (`.devcontainer/Caddyfile.dev`) listens on `localhost:8443` of the workspace container with a
  certificate from its own local CA (`tls internal`, recreated with the Caddy container), asks for a client certificate
  from the family CA and forwards it to the server. The desktop app runs in the same container; the phone reaches the
  port through `adb reverse tcp:8443 tcp:8443`.
- Today the README has the phone install Caddy's local root as a user CA for the whole device; the Android debug network
  configuration trusts only system CAs, and nothing in the app uses the root yet.
- `client-sync-loop` defines `ISyncConnection` (`ServerAddress`, `DeviceId`, `CreateHandler()`) and
  `SyncEngine.StartAsync`; nothing registers a connection.
- The security gate and CI build and test in Release; code under `#if DEBUG` is not compiled there.

## Goals / Non-Goals

**Goals:**
- A developer gets Desktop and phone syncing with the dev server with two files per device and no change on the server.
- Nothing of this exists in a release build; the trust it adds is limited to this app and this host name.

**Non-Goals:** enrollment, Keystore, renewal, pinning, other server addresses (proposal, out of scope).

## Decisions

### 1. Split: testable rules always compiled, the file path only in debug

`ServerTrust.IsTrusted(root, host, certificate, chain)` (chain to the given root, host name match) and
`DeviceCertificate.TryGetDeviceId(certificate, out id)` (private key present, `CN` is a GUID) are compiled in every
build, carry no paths and trust nothing by themselves, and are tested by the gate in Release. `DevSyncConnection`
(the file paths, loading the files, the `SocketsHttpHandler`, the registration and start) is wrapped completely in
`#if DEBUG`. The handler itself (decision 3) is built by `ServerTrust.CreateHandler(root, host, certificate)`: the
banned-API rule RS0030 allows the validation callback only in one central implementation, so that is where it lives,
with the reason for the suppression next to it. Rejected: everything under `#if DEBUG`, which would leave the trust decision untested by the gate and CI;
and everything always compiled, which the backlog excludes ("exists only in debug builds").

### 2. Trust the development root in the app, not on the device

The handler's `RemoteCertificateValidationCallback` builds a chain with `X509ChainTrustMode.CustomRootTrust` and only
the development root in the custom trust store (revocation not checked: the local CA has none), and checks the host
name with `X509Certificate2.MatchesHostname("localhost")`. The platform's own verdict is not used, so the result is the
same on Desktop and Android. Rejected: installing Caddy's root as a user CA and allowing user CAs in the Android debug
network configuration (628dba23), which makes every app on the phone trust that CA for every host, and an
"accept any certificate" switch for debug builds.

### 3. `SocketsHttpHandler` on both platforms

The handler is a `SocketsHttpHandler` with `SslOptions.ClientCertificates` = the device certificate, a
`LocalCertificateSelectionCallback` that always returns it, TLS 1.3 only (as Caddy), and the callback of decision 2.
On Android .NET implements TLS on top of the platform's `SSLEngine` and still calls the managed callbacks. The Keystore
path for production (Android `X509KeyManager`, 628dba23) is separate and comes with enrollment. Rejected:
`AndroidMessageHandler`, which needs a Java key manager for a file key and honours only the network security
configuration for trust.

If the owner's phone test shows that the client certificate or the callback does not work on Android, the Android
part is reported as not working in the PR and a backlog line is added; the Desktop path stays.

### 4. Fixed files and address

Desktop: `~/.familyhome/dev-devices/desktop.p12` (created with `dev-device --name desktop`) and `caddy-root.crt` in the
same directory, copied out of the Caddy container once per container. Android: `dev-device.p12` and `caddy-root.crt` in
`FilesDir`, set by `Application.cs` in debug builds; the README copies them with `adb exec-in run-as app.familyhome`,
so the private key never lies in a world-readable place on the phone. The address is always `https://localhost:8443`.
Rejected: an address or path setting in the UI, which is a release feature (enrollment) and more code.

### 5. Missing or broken files mean "not connected"

Loading catches the documented exceptions of loading (`CryptographicException`, `IOException`,
`UnauthorizedAccessException`) and returns no connection; it never logs key material or file contents. An expired
certificate is still loaded: the proxy refuses it and the sync reports "offline", which tells the developer to run
`dev-device` again. Rejected: crashing at startup, which would block the UI work that does not need a server.

### 6. Start after the window exists

`App` resolves `ISyncConnection?`; if one exists it calls `SyncEngine.StartAsync` without awaiting it after the main
view is set, so the UI never waits for the network. Errors end up in the sync status.

## Risks / Trade-offs

- [A debug APK with a development key file ends up on a family phone] → debug builds are never published (releases are
  built in Release by CI), the key exists only after the developer copies it, and it is valid for 7 days.
- [Caddy's local CA key could issue a certificate for `localhost` to someone else] → only someone with access to the
  dev Caddy container; the trust is limited to `localhost` and to this app.
- [The Android TLS stack behaves differently] → decision 3 fallback; the owner's phone test is the check.

## Migration Plan

Developers who installed Caddy's root as a user CA on their phone may remove it; the README says so.

## Threat model

New row in `docs/THREAT-MODEL.md`: "Development trust or key (debug builds) reaches a release build or a family
phone": mitigated by `#if DEBUG` for the whole file path and its registration, the release check in tasks.md, trust
limited to the development root and `localhost`, and certificates valid for 7 days. Status: implemented. Row 1
(device impersonation) notes that until enrollment the development key is a file, not a Keystore key.
