---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/edf330b1-qr-spike, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: []
requires: [android-device]
touches:
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: S
security_relevant: true  # library choice for parsing camera input; invitation secrets
---

# Spike: QR code display and in-app scanning without Google libraries

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Decide how the app shows QR codes (invitation, admin-reset ceremony) and scans them **in the app** (Kap. 5.1: only the
in-app scanner reads invitation QR codes), without Google Play Services or ML Kit, and with a licence compatible with
Apache-2.0. Result: a short decision record and a throwaway prototype on a branch; **no merge of code**.

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.1 ("Einladung"), 5.4 (stage 2a), 8.

## Background and decisions
- Candidates to evaluate (licence, maintenance, size, Android camera API used, offline):
  - display: `QRCoder` (MIT) or a minimal own encoder — compare size and maintenance;
  - scanning: ZXing.Net (Apache-2.0) with CameraX (`Xamarin.AndroidX.Camera.*`) frames; zxing-cpp via a binding
    (Apache-2.0); **not** ML Kit (Google, closed) and no Play Services barcode API.
- Criteria: no network, no Google dependency, works on Android 14 with CameraX, decode within 1 s at arm's length,
  APK size increase, last release within 12 months, CVE history.
- Camera permission requested only when the user taps "Scan".
- The QR payload format is fixed by 861ffbbc (`<LookupId>-<26 characters>` plus server address — check the exact
  format there); the prototype only decodes and displays.

## Out of scope
- Production integration (a follow-up package written from the spike's result).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (docs: only a short "decided: …" sentence in Kap. 5.1 or Kap. 8)
- `docs/decisions/qr-codes.md` (new; the decision record)
The prototype lives on the branch `spike/edf330b1-qr` and is **not** part of the PR.

## Preconditions
- [ ] `requires: android-device`: an Android 14+ device with a camera is connected (`adb devices` lists it).
- [ ] Claiming conditions in `work/README.md` are met.

## Steps

### Step 1: Research
- Do: compare candidates by the criteria; check licences on nuget.org and the upstream repositories.
- Check: a table in the decision record.

### Step 2: Prototype
- Do: on the spike branch: display a QR code with the chosen encoder; scan it from a second device with the chosen
  decoder in a CameraX preview.
- Check: decode time and APK size increase measured and recorded.

### Step 3: Decision record
- Do: `docs/decisions/qr-codes.md` with the choice, reasons, measurements and the outline of the follow-up package.
- Check: the PR contains only the record, this package file and the spec sentence.

## Tests
None (spike).

## Documentation to update
- `docs/decisions/qr-codes.md`, one sentence in the spec.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] The decision record is complete; the owner agrees with the choice in the PR review.

### Owner verification
Read the decision record; on request the worker installs the prototype APK on your phone.

## Stop conditions (in addition to `work/README.md`)
- No candidate works without Google libraries (record it and ask).

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
