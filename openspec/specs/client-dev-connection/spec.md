# client-dev-connection Specification

## Purpose

How a debug build of the app connects to the development server in the walking skeleton, before enrollment exists:
which files it reads, whom it trusts, and why release builds cannot do any of it.

## Requirements

### Requirement: Development connection only in debug builds
Only debug builds SHALL contain the development connection: its file paths, the loading of its files and its
registration. A release build SHALL have no connection and report "not connected".

#### Scenario: Release build
- **WHEN** the client library is built in Release
- **THEN** its assembly contains neither the file name `caddy-root.crt` nor `dev-device.p12`

### Requirement: Connection from two files
A debug build SHALL load the device certificate with its private key from a PKCS#12 file and the development root from
a certificate file: on Desktop `~/.familyhome/dev-devices/desktop.p12` and `caddy-root.crt` next to it, on Android
`dev-device.p12` and `caddy-root.crt` in the app's private files directory. If a file is missing or unreadable, or the
device certificate has no private key, there SHALL be no connection and the app SHALL keep running.

#### Scenario: No files
- **WHEN** a debug build starts without the two files
- **THEN** there is no connection, the sync status is "not connected" and the app works offline

#### Scenario: Certificate without private key
- **WHEN** the PKCS#12 file holds only the certificate
- **THEN** there is no connection

### Requirement: Device id from the certificate
The device id SHALL be the `CN` of the device certificate, which the family CA sets to the device id. A `CN` that is
not a GUID SHALL mean no connection.

#### Scenario: Certificate of the family CA
- **WHEN** the certificate's `CN` is a device id
- **THEN** the connection uses that id in push requests

#### Scenario: Foreign certificate
- **WHEN** the certificate's `CN` is `pixel`
- **THEN** there is no connection

### Requirement: Server trusted only through the development root
The connection SHALL use `https://localhost:8443`, present the device certificate in the TLS handshake, and accept the
server certificate only when it chains to the development root and matches the host name `localhost`. It SHALL not
fall back to the system trust store or accept any certificate.

#### Scenario: Development proxy
- **WHEN** the server certificate is issued by the development root for `localhost`
- **THEN** it is accepted

#### Scenario: Certificate of another CA
- **WHEN** the server certificate for `localhost` chains to another root
- **THEN** the connection is refused

#### Scenario: Wrong host name
- **WHEN** the server certificate is issued by the development root for `example.org`
- **THEN** the connection is refused

### Requirement: Sync starts with the app
When a connection exists, the app SHALL start the sync engine after startup: an initial sync and the live signal.

#### Scenario: Files present
- **WHEN** a debug build starts with valid files and the development server is running
- **THEN** the device pulls the family's lists and stays connected for live signals
