# Design

## Context

- The dev server calls `AddDataProtection()` without its own storage, so on Linux ASP.NET Core writes the key ring to `~/.aspnet/DataProtection-Keys`. In the DevContainer this directory is in the container layer and is lost on every rebuild.
- `CertificateAuthorityProvider` keeps the private key of the family CA in the database, encrypted with this key ring. The database lives in the volume `pg-data` and survives the rebuild.
- `deploy/docker-compose.yml` already solves the same problem in production with the volume `dataprotection` on `/home/app/.aspnet/DataProtection-Keys`.
- The Dockerfile creates the mount points of the existing volumes owned by `vscode`. A new named volume takes the owner and mode of its mount point in the image. Without such a mount point the volume belongs to root and the dev server cannot write to it.

## Goals / Non-Goals

**Goals:**
- The dev server keeps its key ring across rebuilds, with no change to application code.
- The CI notices when a future volume's mount point is missing in the image.
- The current behaviour of the DevContainer is in `openspec/specs/dev-environment/`, and `docs/SICHERHEIT.md` ch. 8 points there.

**Non-Goals:**
- Changing the firewall, the scanners or any other DevContainer behaviour. The spec only records what exists today.

## Decisions

### Volume on the default path, not a configured path
The volume `dataprotection` is mounted on `/home/vscode/.aspnet/DataProtection-Keys`, where ASP.NET Core looks by default. The dev and production setups then behave the same.
- **Rejected:** `PersistKeysToFileSystem` with a configured path. It changes server code for a problem that only exists in the dev setup.

### Mount point created in the image, mode 700
The Dockerfile creates `~/.aspnet` and `~/.aspnet/DataProtection-Keys` owned by `vscode`, the key directory with mode 700. This follows the pattern of `.signing` and `.config/gh`.
- **Rejected:** `chown` at container start. The user has no `sudo`, and a root step in `post-start.sh` would widen what runs as root.

### CI check derived from the Compose file
A step in `devcontainer.yml` reads the mount points under `/home/vscode` from `.devcontainer/docker-compose.yml`. It fails if one is missing in the image or does not belong to `vscode`. The check then covers every future volume without being edited.
- **Rejected:** a fixed list of directories in the workflow. It would be one more place to keep in sync.

### No automatic repair of a lost key ring
If the key ring is gone but the CA is still in the database, the dev server keeps failing at start, as it does today.
- **Rejected:** creating a new CA in Development when decryption fails. Silently replacing a CA is the wrong habit for code that also runs in production. It would also make every device certificate invalid without anyone noticing.

### Spec instead of chapter 8
`docs/SICHERHEIT.md` ch. 8 is replaced by a short link to `openspec/specs/dev-environment/spec.md`, as `openspec/config.yaml` asks. Details that are setup instructions rather than behaviour go into `README.md`: the volume names, how to revoke the gh login, and the Wayland setting in the VS Code user settings. `docs/THREAT-MODEL.md` rows 55–58 refer to the spec instead of ch. 8; their threats and mitigations do not change.

Every remaining reference to ch. 8 is repointed at the spec, so that no text still sends the reader to a chapter that no longer holds the behaviour. That also covers the two references outside the original Impact list, `docs/SPEZIFIKATION.md` and `.devcontainer/init-firewall.sh`; the owner approved widening the Impact for them (only that one reference each). Their own "Kap. 8" in `docs/SPEZIFIKATION.md` means chapter 8 of that file (Android-Spezifika) and stays as it is. The check of task 3.5 therefore matches the reference, not a bare chapter number.

No ADR: the decisions only apply an existing pattern (the production volume, the existing DevContainer volumes).

## Risks / Trade-offs

- [The key ring lies unencrypted in a Docker volume on the host] → Production stores it the same way. It protects only the dev CA, whose certificates are trusted only by the dev Caddy.
- [The first rebuild after the merge still loses the key ring once, because it was not in a volume before] → One-time manual step (see "Migration").
- [The CI step's parsing of the Compose file may miss an unusual volume syntax] → It parses only the short syntax `name:/home/vscode/...` used today. A negative test (task 2) shows that it fails for a mount point missing in the image.

## Migration Plan

1. The owner merges and rebuilds the DevContainer.
2. If the dev server does not start (it cannot decrypt the CA from before this change), delete the dev CA once:

   ```bash
   PGPASSWORD=familyhome psql -h db -U familyhome familyhome -c 'DELETE FROM "CertificateAuthority"'
   ```

   Then start the server again, which creates a new CA. Recreate the dev devices (`dev-device`).
3. From then on, rebuilds keep the CA.

Rollback: revert the PR. The volume stays unused until `docker volume rm familyhome-dev_dataprotection`.
