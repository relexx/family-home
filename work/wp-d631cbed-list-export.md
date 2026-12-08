---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/d631cbed-list-export, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: [f68270c8, 225cf580, 2be3b239]
requires: []
touches:
  - src/FamilyHome.Client/Platform/IPlatformServices.cs
  - src/FamilyHome.Client/Platform/DesktopPlatformServices.cs
  - src/FamilyHome.Client.Android/Platform/AndroidPlatformServices.cs
  - docs/SPEZIFIKATION.md
base: e3c69a4
size: M
security_relevant: true  # data leaves the encrypted store; step-up; audit
---

# Lists: export as JSON with step-up and audit

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Whoever may see a list (policy "Balanced": all with view right) exports it as a JSON file through the system "save as"
dialog, after a passkey step-up and a warning that the file is not encrypted. The export is recorded in the audit log
without content (`docs/SPEZIFIKATION.md` Kap. 2.2 "Export", 5.5 row "Export einer Liste", 8 "Export").

## Read first
- `docs/SPEZIFIKATION.md` Kap. 2.2, 5.5, 8.
- `src/FamilyHome.Client/Api/StepUpClient.cs` (225cf580), `src/FamilyHome.Server/Auth/StepUp.cs`, `AuditTrail`.

## Background and decisions
- **The server confirms the step-up:** the device has the data locally, so the server cannot stop an export; the
  step-up makes the decision deliberate and the audit entry trustworthy. Route `POST /api/v1/exports` with
  `ExportRecordRequest(EntityType = "todoList", EntityId)` (step-up `list.export`, resource = list id): the server checks
  `CanSeeList` and the policy's `ListExport` (`ParentsOnly` → parents only), writes audit `list.exported` (list id, no
  name), returns `204`. Only then the app writes the file.
- **File format** (`ListExportFormat.Create`, pure): `{ "format": "familyhome.list.v1", "exportedAt": …, "list": {
  name, description, kind, visibility }, "items": [ { title, quantity, unit, category (name), note, isDone, doneAt,
  dueAt } ] }`, UTF-8, indented. No ids, no account or person ids (assignee as display name only), no reminders.
- **Save dialog:** new platform method `Task<bool> SaveFileAsync(string suggestedName, string mimeType, ReadOnlyMemory<byte> content)`:
  Android `ACTION_CREATE_DOCUMENT` (no storage permission), desktop Avalonia storage provider. The file name is
  "<list name>.json" with characters outside `[A-Za-z0-9 _-]` replaced.
- **Warning dialog** before the step-up: "The file is not encrypted. Anyone with the file can read the list."

## Out of scope
- Import; export of events or the whole account (members leaving: 4edddacd uses this format for lists).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- the files listed under `touches` (platform files: only `SaveFileAsync`; docs: only Kap. 2.2 "Export" and Kap. 9 line)
- `src/FamilyHome.Server/Api/ExportEndpoints.cs`, `src/FamilyHome.Shared/Api/ExportContracts.cs`,
  `src/FamilyHome.Client/Lists/Export*.cs` (new); `src/FamilyHome.Server/Program.cs` (only mapping)
- `src/FamilyHome.Client/Resources/Strings.resx`, `Strings.en.resx` (only new keys `Export…`), the step-up text table
- `tests/FamilyHome.Server.Tests/ExportEndpointTests.cs`, `tests/FamilyHome.Client.Tests/ListExportFormatTests.cs` (new),
  `EndpointSecurityTests.cs` (inventory only)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (f68270c8, 225cf580, 2be3b239 archived).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.

## Steps

### Step 1: Server route
- Do: `/exports`, rules, audit.
- Check: `ExportEndpointTests` pass.

### Step 2: Client
- Do: format, warning, step-up, save dialog.
- Check: `ListExportFormatTests` pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Specification
- Do: Kap. 2.2 "Export": the server records the export after step-up; format name and fields; Kap. 9 `/exports`.
  English text.
- Check: `grep -c 'familyhome.list.v1' docs/SPEZIFIKATION.md` → `1`.

## Tests
- `ExportEndpointTests`: without step-up → `428`; child exporting a family list → `204` (Balanced); a list the caller
  cannot see → `404`; admin-only → `403`; audit entry without the list name.
- `ListExportFormatTests`: no GUIDs anywhere in the output (regex); assignee as name; file name sanitising.

## Documentation to update
- `docs/SPEZIFIKATION.md` Kap. 2.2, 9: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant.

### Owner verification
Phone: list menu → Export → warning → passkey → save to Downloads; open the file: readable JSON without ids.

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
