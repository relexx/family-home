# Tasks

## 1. Trust and device id (always compiled)

- [x] 1.1 `src/FamilyHome.Client/Sync/ServerTrust.cs`: `IsTrusted(X509Certificate2 root, string host,
  X509Certificate? certificate, X509Chain? presentedChain)` per design.md decision 2 (custom root trust, revocation
  not checked, intermediate certificates from the presented chain as extra store, `MatchesHostname`).
  `src/FamilyHome.Client/Sync/DeviceCertificate.cs`: `TryGetDeviceId(X509Certificate2, out Guid)` (private key present,
  `CN` parses as a GUID).
- [x] 1.2 `tests/FamilyHome.Client.Tests/DevConnectionTests.cs` with certificates generated in the test
  (`CertificateRequest`): positive: server certificate for `localhost` issued by the root → trusted; device certificate
  with key and a GUID `CN` → id. Negative: other root → not trusted; host `example.org` → not trusted; no certificate →
  not trusted; certificate without key → no id; `CN=pixel` → no id. Check:
  `dotnet test --project tests/FamilyHome.Client.Tests` passes.

## 2. Development connection (debug only)

- [x] 2.1 `src/FamilyHome.Client/Sync/DevSyncConnection.cs`, whole file in `#if DEBUG`: static paths (Desktop default,
  set by Android), `TryLoad()` (decision 5), `ServerAddress` `https://localhost:8443/`, `DeviceId`, `CreateHandler()`
  (decision 3).
- [x] 2.2 `App.axaml.cs`: in `#if DEBUG` register the loaded connection as `ISyncConnection` when there is one; after
  the main view is set, start `SyncEngine.StartAsync` without awaiting when a connection is registered (decision 6).
  `Application.cs` (Android): in `#if DEBUG` set the two paths to `FilesDir`.
- [x] 2.3 Release check: `dotnet build src/FamilyHome.Client -c Release` then
  `strings -el src/FamilyHome.Client/bin/Release/net10.0/FamilyHome.Client.dll | grep -c "caddy-root.crt\|desktop.p12"` → `0`
  (.NET stores string literals as UTF-16, hence `strings -el`); the same on the Debug build → at least `1`.
  `dotnet build src/FamilyHome.Client.Android -c Debug` succeeds.

## 3. End-to-end on Desktop

- [x] 3.1 In the DevContainer: start the server, run `dev-device --name desktop --account "Parent A"`, copy Caddy's
  root into `~/.familyhome/dev-devices/caddy-root.crt` (README step), start the Desktop app; in another shell push a
  list with a second dev device's certificate (`curl --cert … https://localhost:8443/api/v1/sync/push` or the Desktop
  app's own data) and check that the server's change log has the entries and the Desktop status is "Synced". If the
  Caddy root cannot be copied from inside the container, record this check as "not run" with the reason; the owner
  runs it.

## 4. Documentation

- [x] 4.1 README, section on testing on the phone: replace "install it as a CA certificate" with copying
  `caddy-root.crt` and the device's `.p12` into the app with `adb exec-in run-as app.familyhome` (decision 4), and
  say that a previously installed user CA can be removed; the "development device" paragraph names the Desktop files.
  `docs/THREAT-MODEL.md`: the new row and the note on row 1 (design.md, "Threat model"). Check: `grep -n "exec-in"
  README.md` finds the steps.

## 5. Finish

- [x] 5.1 `scripts/security-gate.sh` is green (full run); `openspec validate --all --strict` passes.
- [x] 5.2 Documentation per docs/GUIDELINES.md section 5: group 4; no ADR (temporary development path, replaced by
  enrollment). Mark S6 as done in `docs/BACKLOG.md` when archiving.
- [x] 5.3 PR section "Testing by the owner": Desktop end-to-end (if not run in 3.1) and the phone test with the README
  steps: app shows "Synced" on the "More" tab, and a list pushed from the Desktop appears in the server's change log and
  on the phone after a sync. Title with `[security]`.

## Workflow follow-up

- Apply after `client-sync-loop` is merged. Branch `feat/client-dev-connection`; PR title e.g.
  `feat(client): development connection with the dev certificate [security]`.
- Archive as the last commit: `docs(openspec): archive client-dev-connection`.
