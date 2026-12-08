---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/1536555c-stage1-new-passkey, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [0ad3e711, 225cf580]
requires: []
touches:
  - src/FamilyHome.Server/Auth/PasskeyService.cs
  - src/FamilyHome.Server/Auth/StepUp.cs
  - src/FamilyHome.Client/ViewModels/TabViewModels.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: M
security_relevant: true  # adding a passkey to an account without the old one
---

# Recovery stage 1: new passkey on an enrolled device (server and app)

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Someone who still has an enrolled, unlocked device but lost their passkey (deleted, password manager gone) creates a new
one on that device. It works at once for signing in elsewhere, but counts for step-up only after the policy delay
(24 h in "Balanced"). Other devices of the account and the audit log are informed (`docs/SPEZIFIKATION.md` Kap. 5.4
stage 1, Kap. 9 `POST /api/v1/passkeys`).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 5.4 (stage 1), 5.5 (row "Step-up mit neuem Passkey nach Stufe 1"), 6 (`Passkey.NotForStepUpBefore`).
- `src/FamilyHome.Server/Auth/PasskeyService.cs` (2cf5ed3c: registration for existing accounts), `StepUp.cs` (749e9d04).
- `src/FamilyHome.Server/Sync/HubConnectionRegistry.cs` (`SendToAccountAsync`), `ISecurityPolicyStore`.
- `src/FamilyHome.Client/Api/StepUpClient.cs`, `IPasskeyAuthenticator` (225cf580).

## Background and decisions
- **Routes** (default policy, approved device; rate limit `auth`):
  - `POST /api/v1/passkeys/begin` → creation options for the caller's account (`excludeCredentials` = the account's
    non-revoked passkeys).
  - `POST /api/v1/passkeys` with `AddPasskeyRequest(ChallengeId, AttestationResponseJson, Name)` → stores the passkey
    with `NotForStepUpBefore = now + NewPasskeyStepUpDelay` (policy) — **unless** the request carries a valid step-up
    with an existing passkey (`passkey.add`), then no delay (adding a second passkey while you still have one).
  - `GET /api/v1/passkeys` (own, without key material: id, name, created, last used, backup eligible, step-up usable
    from), `DELETE /api/v1/passkeys/{id}` (own; step-up `passkey.delete`; the last passkey of a `PasskeyRequired`
    account cannot be deleted: `409`).
- **No step-up possible** for the stage-1 path itself — that is the point (the passkey is lost). Protection: the
  device certificate (the device is enrolled and not blocked), the app lock on the device (b6a48355) and the delay.
- **Step-up check:** `VerifyStepUp` rejects a passkey whose `NotForStepUpBefore` lies in the future (reason code
  `passkey-too-new`).
- **Information:** audit `passkey.added` (with `ViaStage1 = true/false`), `SecurityActionsChanged`-style signal
  `AccountSecurityChanged` (new hub constant) to the other devices of the account; the app shows a banner "A new
  passkey was added to your account on *Device* at *time*. If this was not you, block that device." on every other
  device of the account (until dismissed).
- **App:** "More" → "Passkeys": list, "Add passkey" (with the note about synced passkeys and shared password manager
  accounts, Kap. 5.4), delete; and the banner. Raw views.

## Out of scope
- Policy "device-bound passkeys only" (Phase 2); stages 0, 2, 3.

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (`TabViewModels.cs`: only the "Passkeys" entry and the banner; docs: only Kap. 5.4
  stage 1 and Kap. 9 passkeys lines)
- `src/FamilyHome.Server/Api/PasskeyEndpoints.cs`, `src/FamilyHome.Shared/Api/PasskeyContracts.cs` (new),
  `src/FamilyHome.Shared/Sync/SyncContracts.cs` (only the hub constant), `src/FamilyHome.Server/Program.cs` (only mapping)
- `src/FamilyHome.Client/Account/Passkey*.cs`, `src/FamilyHome.Client/Views/Account/Passkey*` (new),
  `src/FamilyHome.Client/Sync/SyncEngine.cs` (only forwarding the hub message)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Passkeys…`)
- `tests/FamilyHome.Server.Tests/StageOnePasskeyTests.cs`, `tests/FamilyHome.Client.Tests/PasskeysViewModelTests.cs` (new),
  `EndpointSecurityTests.cs` (inventory only)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (0ad3e711, 225cf580 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'NotForStepUpBefore' src/FamilyHome.Server/Data/FamilyHomeDbContext.cs` → at least `1`
      (if `0`, add the field — it is in Kap. 6 — and note it).

## Steps

### Step 1: Server
- Do: routes, delay, `passkey-too-new`, signal, audit.
- Check: `StageOnePasskeyTests` pass.

### Step 2: App
- Do: passkeys screen, banner.
- Check: `PasskeysViewModelTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Specification
- Do: Kap. 5.4 stage 1 (routes, delay skipped with an existing passkey's step-up, banner); Kap. 9. English text.
- Check: `grep -c 'passkey-too-new' docs/SPEZIFIKATION.md` → at least `1`.

## Tests
`StageOnePasskeyTests`: add without step-up → stored, step-up with it → `403` (`passkey-too-new`) until 24 h later
(fake time), then ok; add with step-up of an existing passkey → usable at once; delete the last passkey of a parent →
`409`; another account's passkey id → `404`; the account's other devices get `AccountSecurityChanged`, other accounts do
not; a waiting device → `403`.
`PasskeysViewModelTests`: list, add, delete with step-up, banner once.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 5.4, 9: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant.

### Owner verification
On your phone: More → Passkeys → Add passkey (e.g. in a second password manager). Expected: it appears with "usable
for confirmations from <tomorrow>"; your second phone shows the banner. **UI design needed** for the passkeys screen and
the banner.

## Stop conditions (in addition to `work/README.md`)
- None beyond `work/README.md`.

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
