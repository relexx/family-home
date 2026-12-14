# Tasks

## 1. Key ring volume

- [x] 1.1 In `.devcontainer/docker-compose.yml`, mount the new named volume `dataprotection` on `/home/vscode/.aspnet/DataProtection-Keys` for the service `workspace`, with a comment that points to the spec, and declare it under `volumes:`.
- [x] 1.2 In `.devcontainer/Dockerfile`, create `/home/vscode/.aspnet` (owner `vscode`) and `/home/vscode/.aspnet/DataProtection-Keys` (owner `vscode`, mode 700) in the existing `install -d` step.
- [x] 1.3 Check: `hadolint .devcontainer/Dockerfile` reports no warnings or errors (DL3066 info only, as before). `grep -n dataprotection .devcontainer/docker-compose.yml` shows the mount in the service and the entry under `volumes:`.

## 2. CI check for volume mount points

- [x] 2.1 Add a step "Volume mount points belong to vscode" to `.github/workflows/devcontainer.yml`, after "Werkzeuge im Image prüfen":
  - It extracts every `<volume>:/home/vscode/...` target from `.devcontainer/docker-compose.yml`.
  - It fails if the list is empty.
  - In the built image, it fails for each target that is missing or whose owner is not `vscode`.
  - The data goes in via an env var, as in the root PATH step, never inlined into the script.
- [x] 2.2 Negative test, run locally: run the step's script in the current container, which was built before task 1.2. It must fail and name `/home/vscode/.aspnet/DataProtection-Keys`. Then run it with that target removed from the list; it passes.
  - **Deviation:** the expected failure could not occur. `/home/vscode/.aspnet/DataProtection-Keys` already exists in this
    container (owner `vscode`, mode 755, three key files from 10 Dec, created at runtime by the dev server; `mount` shows it
    is in the container layer, not a volume). The real list therefore passes. The container also has no Docker, so the step
    cannot run against a freshly built image. Verified instead with two controls on the same script body: a target missing in
    the image fails and is named, and a target owned by root fails and is named. The second half of 2.2 (list without the
    target passes) ran as written.
- [x] 2.3 Check: `actionlint .github/workflows/devcontainer.yml` and `zizmor .github/workflows/devcontainer.yml` are clean. On the PR, the CI job "DevContainer-Image bauen" is green, including the new step.
  - Local part run and green: `actionlint` exit 0, `zizmor` exit 0 with "No findings to report" (the single suppressed
    finding is pre-existing on `origin/main`, not introduced here). The image rebuild itself cannot run in this container
    (no Docker), so it was verified on the pull request instead: the CI job "DevContainer-Image bauen" is green (4m30s),
    and the new step printed `volume mount points ok` with the five mount points under `/home/vscode` — `.nuget`,
    `.claude`, `.signing`, `.config/gh` and `.aspnet/DataProtection-Keys` — all owned by `vscode`.

## 3. Spec instead of SICHERHEIT.md chapter 8

- [x] 3.1 Replace the body of `docs/SICHERHEIT.md` ch. 8 with a short paragraph that links to `openspec/specs/dev-environment/spec.md`. Drop the outdated bullet "Ist-Stand (bis PR #23 gemergt ist)".
- [x] 3.2 Move the setup details that are not behaviour to `README.md`, section "Entwicklung im DevContainer":
  - the named volumes and what they hold, including `dataprotection`;
  - how to rotate the signing key;
  - how to revoke the gh login, and that gh must not stay git's credential helper;
  - the Wayland setting.
  Translate the German text you touch in that section to English.
- [x] 3.3 Point the references to ch. 8 at the spec:
  - `docs/THREAT-MODEL.md` rows 55–56;
  - the comment in `.devcontainer/docker-compose.yml`;
  - the comment and the message in `.devcontainer/setup-signing.sh`.
- [x] 3.4 Remove the DataProtection line from `docs/BACKLOG.md`.
- [x] 3.5 Check: `grep -rnE "SICHERHEIT(\.md)?,? (ch\.|Kap\.) ?8" --include=*.md --include=*.sh --include=*.yml --include=*.cs . | grep -v openspec/changes` finds nothing. `openspec validate --all --strict` passes.
  - The pattern matches the *reference*, not a bare chapter number, so the "Kap. 8" of `docs/SPEZIFIKATION.md` (its own
    chapter 8, Android-Spezifika) is not caught and stays unchanged. Owner decision 2026-12-14.

## 4. Finish

- [x] 4.1 `scripts/security-gate.sh` is green, with the full run in the DevContainer.
  - Full run (not `--quick`) inside the DevContainer, exit 0, all eleven steps green. The first attempt failed on a
    transient `NU1900` (NuGet service index unreachable); `api.nuget.org` answers 200 and the re-run is green. No .NET
    file is part of this change.
  - 7 `DatabaseRoleTests` are skipped because `FAMILYHOME_TEST_POSTGRES` is not set; CI runs them with
    `FAMILYHOME_TEST_POSTGRES_REQUIRED=1`. They are **not** run here on purpose: the fixture issues a cluster-wide
    `ALTER ROLE ... PASSWORD`, which would change the passwords of `familyhome_app` and `familyhome_migrator` on the
    shared dev database.
- [x] 4.2 Documentation per docs/GUIDELINES.md section 5: README and SICHERHEIT updated in group 3; no ADR (design.md, "Spec instead of chapter 8").
- [x] 4.3 Write the PR section "Testing by the owner":
  - Before merging: not possible (the volume exists only after a rebuild).
  - After merging, follow the steps from design.md "Migration Plan": rebuild, delete the dev CA once if needed, `dotnet run --project src/FamilyHome.Server`, rebuild again, and the server still starts with the same CA. To compare, run `openssl x509 -noout -fingerprint -sha256 -in /familyhome-ca/family-ca.crt` before and after; the fingerprint is the same.

## Workflow follow-up

- Archive as the last commit of the implementation PR: `docs(openspec): archive devcontainer-dataprotection-volume`. This creates `openspec/specs/dev-environment/spec.md`.
