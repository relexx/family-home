# Contributing to FamilyHome

Thank you for your interest! FamilyHome is licensed under the [Apache License 2.0](LICENSE).

## Developer Certificate of Origin (DCO)

Instead of a CLA we use the [DCO](https://developercertificate.org/). Every commit needs a sign-off line:

```bash
git commit -s -m "Description"
```

In the DevContainer, the hook `.githooks/prepare-commit-msg` adds the sign-off automatically (enabled by
`.devcontainer/setup-signing.sh`). With the sign-off you confirm that you may submit the contribution under the
project license.

The required check **DCO** verifies every commit in the PR. The sign-off address must match the author e-mail. A
missing sign-off can be added afterwards:

```bash
git rebase --signoff origin/main
```

PRs are merged only by **squash merge**.

## How to contribute

1. Open an issue or join an existing one. **Never report security vulnerabilities publicly**; follow
   [SECURITY.md](SECURITY.md).
2. Read [docs/GUIDELINES.md](docs/GUIDELINES.md): structure, code rules and the Definition of Done.
3. Create a feature branch; every commit gets a sign-off. Signed commits (GPG/SSH) are recommended; `main` gets a
   squash commit signed by GitHub anyway.
4. **Run the Security Gate locally**; it must be green:

   ```bash
   scripts/security-gate.sh
   ```

   The full gate runs only in the DevContainer, where the scanners are installed (see README). Outside it,
   `scripts/security-gate.sh --quick` runs the .NET checks; the CI then runs the full gate.

5. Open a PR and fill in the PR template. Architecture changes include an update of
   [docs/THREAT-MODEL.md](docs/THREAT-MODEL.md).

## Ground rules

- [docs/SPEZIFIKATION.md](docs/SPEZIFIKATION.md) and [docs/SICHERHEIT.md](docs/SICHERHEIT.md) are authoritative.
- No tracking, advertising or analytics SDKs.
- New dependencies need a reason and an Apache-2.0-compatible license.
