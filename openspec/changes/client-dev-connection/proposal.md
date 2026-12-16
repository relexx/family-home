# Proposal

## Why

After `client-sync-loop` the device can sync, but it has no connection: it needs the server address, a device
certificate for mTLS and a way to trust the development proxy. Enrollment and the Keystore key come only in tier T2.
The walking skeleton bridges this with the development certificate that `dev-device` already writes (S2). This is the
second half of S6 in `docs/BACKLOG.md`: "mTLS with the development certificate; on Android the certificate is a file
copied by adb into app-private storage, and this code path exists only in debug builds (… handler part of 628dba23)".

## What Changes

- Debug builds load a development connection at app start: the device certificate with its key (`.p12` from
  `dev-device`) and the development proxy's root certificate (Caddy's local root) from fixed files.
  - Desktop: `~/.familyhome/dev-devices/desktop.p12` and `~/.familyhome/dev-devices/caddy-root.crt`.
  - Android: `dev-device.p12` and `caddy-root.crt` in the app's private files directory, copied there with
    `adb` and `run-as` (debug builds only are debuggable).
- The connection talks to `https://localhost:8443` (the development Caddy; the phone reaches it through
  `adb reverse`), presents the device certificate, and accepts the server certificate only if it chains to the
  development root and matches the host name. The device id is read from the certificate (`CN`).
- When the files are missing or unusable, there is no connection and the app runs offline ("not connected").
- When a connection exists, the app starts the sync engine (`StartAsync`) after startup.
- Release builds contain none of this: no file paths, no loading, no registration. They stay "not connected" until
  enrollment exists.
- The phone no longer needs Caddy's root installed as a user CA for the whole device: the app trusts it only for
  its own development connection. The README steps change accordingly.

## Capabilities

### New Capabilities
- `client-dev-connection`: the development connection of debug builds: files, trust, device id, address, start, and
  its absence from release builds.

### Modified Capabilities
None.

## Out of scope

- Enrollment, the Keystore key, certificate renewal and server key pinning (tier T2, 628dba23 and later).
- Choosing another server address in the app; the skeleton always uses the development proxy.
- Changes to the server, Caddy or the network security configuration of the Android app.
- The shopping list screen (S7).

## Impact

- Allowed files:
  - `src/FamilyHome.Client/Sync/DevSyncConnection.cs` (new, debug only), `src/FamilyHome.Client/Sync/ServerTrust.cs`
    (new), `src/FamilyHome.Client/Sync/DeviceCertificate.cs` (new)
  - `src/FamilyHome.Client/App.axaml.cs` (registration and start, debug only)
  - `src/FamilyHome.Client.Android/Application.cs` (the file paths, debug only)
  - `tests/FamilyHome.Client.Tests/DevConnectionTests.cs` (new)
  - `README.md` ("testing on the phone" and "development device" paragraphs), `docs/THREAT-MODEL.md` (new row)
  - `openspec/changes/client-dev-connection/`, `openspec/specs/client-dev-connection/` (by archiving)
- Shared zone: yes (`App.axaml.cs`, client `Sync/`, `docs/`). Runs alone, after `client-sync-loop`.
- Packages: none new.
- Security-relevant: yes. Certificates, private keys and server trust.
