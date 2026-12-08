---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/afef6b76-key-attestation-verification, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [14aab0cb, 861ffbbc, dc8b5fd5, 44921f73, 2be3b239]
requires: []
touches:
  - src/FamilyHome.Server/Enrollment/EnrollmentService.cs
  - src/FamilyHome.Server/Program.cs
  - docs/SICHERHEIT.md
  - docs/THREAT-MODEL.md
base: e3c69a4
size: L
security_relevant: true  # device key provenance
---

# Android key attestation verification at enrollment

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
At setup, join and sign-in the server verifies the Android key attestation chain the app sends, records the result per
device (`AttestationLevel`), and refuses software keys when the security policy demands hardware
(`docs/SICHERHEIT.md` Kap. 3 "Key Attestation").

## Read first
- `docs/SICHERHEIT.md` Kap. 3 (Key Attestation paragraph).
- 14aab0cb, 861ffbbc, dc8b5fd5: where `KeyAttestationChainPem` and `KeyAttestationChallenge` arrive and
  `Device.AttestationLevel = "Unverified"` is set (find the exact file with `grep -rn 'AttestationLevel' src`; adjust
  `touches` in the claim commit if it is not `EnrollmentService.cs`).
- Android documentation "Verify hardware-backed key pairs with key attestation" (developer.android.com): root
  certificates (including the rotated root), the `KeyDescription` extension (OID `1.3.6.1.4.1.11129.2.1.17`), the
  revocation status list.
- `SecurityOptions.AppSigningCertFingerprints`; the external HTTP client and SSRF guard (44921f73).

## Background and decisions
- **Chain:** build with `X509Chain` in custom-root-trust mode with the Google attestation roots as the only trust anchors
  (embedded PEM resources, with source URL and fetch date in a comment; current and rotated roots), no online revocation
  check by `X509Chain`; the leaf's public key must equal the CSR's public key.
- **KeyDescription:** parse with `System.Formats.Asn1` (built in, no new package). Checks: `attestationChallenge` equals
  the stored challenge; `attestationSecurityLevel` and `keymasterSecurityLevel` → `StrongBox`, `TrustedEnvironment` or
  `Software`; `rootOfTrust.verifiedBootState` must be `Verified` for a hardware level (otherwise level `Software`);
  `attestationApplicationId`: package name `app.familyhome` (the `ApplicationId` in the Android csproj) and
  one signature digest in `AppSigningCertFingerprints` (Development: also the debug keystore digest from configuration).
  Purpose sign, algorithm EC P-256 as requested by 628dba23.
- **Revocation list:** fetched daily from the public status URL through the external `IHttpClientFactory` client with
  the SSRF guard, cached in memory and on disk (`/data/attestation-status.json`); used for up to 7 days when the fetch
  fails; older → treat as unavailable. No device data is sent. Any revoked or suspended serial in the chain → refuse.
- **Results:** `Device.AttestationLevel` = `StrongBox | TrustedEnvironment | Software | Failed`. `Failed` (bad chain,
  wrong challenge, wrong app, revoked) refuses the enrollment with problem type `attestation-failed`. `Software` is
  accepted unless the policy requires hardware (`SecurityPolicyValues` flag from 2be3b239; Balanced: not required —
  check the table there). Revocation list unavailable: accept, but record level with suffix `-Unchecked` and log a
  warning; with "hardware required" refuse.
- Audit entry per enrollment with the level; the device list shows it (6f1c476f reads the field; no UI change here).

## Out of scope
- Re-attestation at renewal; Play Integrity (Google service, rejected).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`EnrollmentService.cs`: only the call into the verifier and the refusal; `Program.cs`:
  only registrations and the fetch job)
- `src/FamilyHome.Server/Security/Attestation/*` (new: verifier, KeyDescription parser, roots, status list),
  `src/FamilyHome.Server/Security/Attestation/Roots/*.pem` (new, embedded)
- `src/FamilyHome.Shared/Api/ProblemTypes.cs` (only `attestation-failed`)
- `tests/FamilyHome.Server.Tests/KeyAttestationTests.cs`, `tests/FamilyHome.Server.Tests/Fixtures/Attestation/*` (new)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (all `depends_on` archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -rn '"Unverified"' src/FamilyHome.Server` → at least one match.

## Steps

### Step 1: Fixtures
- Do: real attestation chains as test fixtures: from the connected device if available (`adb`, a small debug export
  from the app of 628dba23), otherwise public sample chains from the Android key attestation sample repository
  (Apache-2.0; note source and licence in a `README` next to the fixtures). Contain no private keys.
- Check: at least one hardware chain and one software (emulator) chain.

### Step 2: Verifier
- Do: chain, KeyDescription, status list, levels.
- Check: `KeyAttestationTests` pass.

### Step 3: Wiring and documentation
- Do: enrollment calls the verifier; `docs/SICHERHEIT.md` Kap. 3 "Ist"; threat model row "software key on a rooted
  device".
- Check: `scripts/security-gate.sh` → green; `grep -c 'attestation-failed' docs/SICHERHEIT.md` → at least `1`.

## Tests
`KeyAttestationTests`: valid hardware chain → level; emulator chain → `Software`; wrong challenge, wrong package,
unknown signing digest, foreign root, leaf key ≠ CSR key, revoked serial → `Failed`; hardware-required policy with
software chain → refused; stale status list → `-Unchecked`; malformed ASN.1 and oversized extension → `Failed` without
exception leaking.

## Documentation to update
- `docs/SICHERHEIT.md`, `docs/THREAT-MODEL.md`: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant with the `/security-review` result.

### Owner verification
Join with your phone on the dev stack; the device list (or the database row) shows `StrongBox` or
`TrustedEnvironment`.

## Stop conditions (in addition to `work/README.md`)
- No real hardware chain can be obtained as a fixture (ask).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
