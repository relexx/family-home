# Proposal

## Why

Every rebuild of the DevContainer loses the dev server's Data Protection key ring (`~/.aspnet/DataProtection-Keys`), while the database volume keeps the family CA that the key ring encrypted. After a rebuild the dev server can no longer decrypt the CA and does not start; the only workaround is deleting the CA row by hand. This blocks the walking skeleton (S4–S7), which needs a dev server that keeps running across rebuilds.

The DevContainer is part of the project, but its behaviour is so far only described in prose in `docs/SICHERHEIT.md` ch. 8. Before changing it, the current behaviour becomes a spec, so that this and later changes to the DevContainer have a baseline to write deltas against.

## What Changes

- New capability `dev-environment`. It records the current behaviour of the DevContainer from `docs/SICHERHEIT.md` ch. 8:
  - the egress firewall;
  - no way out to the host;
  - the named volumes for the Claude configuration, the commit signing key and the GitHub CLI login;
  - the OpenSpec CLI;
  - Claude Code without telemetry;
  - the rules for AI agents.
- The dev server's Data Protection key ring moves to a new named volume `dataprotection`, mounted on `/home/vscode/.aspnet/DataProtection-Keys`, the same path as in `deploy/docker-compose.yml`. The image creates the mount point owned by `vscode` with mode 700.
- The CI workflow `devcontainer.yml` checks that every mount point under `/home/vscode` named in `.devcontainer/docker-compose.yml` exists in the image and belongs to `vscode`, so that a new volume can never be owned by root.
- `docs/SICHERHEIT.md` ch. 8 is replaced by a link to the spec. Its outdated bullet "Ist-Stand (bis PR #23 gemergt ist)" is dropped; PR #23 is merged.
- The backlog line for this item is removed from `docs/BACKLOG.md`.

## Capabilities

### New Capabilities
- `dev-environment`: the development container (isolation, egress firewall, persistent volumes, installed tools) and the rules for AI agents working in it.

### Modified Capabilities
None (`openspec/specs/` is empty).

## Out of scope

- Encrypting the key ring at rest. Production does not do this either (`docs/SICHERHEIT.md` ch. 4); the dev CA protects only development data.
- Repairing a dev database whose CA was encrypted with a key ring that is already lost. The one-time workaround is documented and is not automated.
- Specs for the contribution workflow (OpenSpec flow, Conventional Commits, Security Gate, PR rules). That is a separate change.
- Data Protection in production (`deploy/`); it already uses a volume.

## Impact

- Allowed files:
  - `.devcontainer/docker-compose.yml`
  - `.devcontainer/Dockerfile`
  - `.devcontainer/setup-signing.sh` (comment and message reference only)
  - `.github/workflows/devcontainer.yml`
  - `docs/SICHERHEIT.md` (ch. 8)
  - `docs/THREAT-MODEL.md` (references to ch. 8)
  - `docs/SPEZIFIKATION.md` (only the reference to SICHERHEIT ch. 8)
  - `.devcontainer/init-firewall.sh` (only the reference to SICHERHEIT ch. 8)
  - `docs/BACKLOG.md`
  - `README.md` (container overview)
  - `openspec/changes/devcontainer-dataprotection-volume/`
  - `openspec/specs/dev-environment/` (by archiving)
- Touches the shared zone (`.devcontainer/`, `.github/`, `docs/`, `openspec/specs/`), so it runs alone.
- No application code, no API, no new dependencies.
- After merging, the owner rebuilds the DevContainer. If the dev server then does not start, the owner deletes the dev CA once (design.md, "Migration").
- Security-relevant: yes. It touches the pipeline (`devcontainer.yml`) and where the key material of the dev family CA is stored.
