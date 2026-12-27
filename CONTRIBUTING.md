# Contributing to FamilyHome

Thank you for your interest! FamilyHome is licensed under the [Apache License 2.0](LICENSE).

## Developer Certificate of Origin (DCO)

Instead of a CLA we use the [DCO](https://developercertificate.org/). Every commit needs a sign-off line:

```bash
git commit -s -m "fix(sync): keep the outbox order on retry"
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

## Commit messages

Commit messages and PR titles follow [Conventional Commits 1.0.0](https://www.conventionalcommits.org/en/v1.0.0/):
`<type>[(<scope>)][!]: <description>`, for example `feat(client): tick off shopping items`. Types, scopes and the
`[security]` marker are listed in [AGENTS.md](AGENTS.md) ("Commits and branches"). The hook `.githooks/commit-msg`
checks every local commit; the required check **Conventional Commits** checks the PR title, which becomes the squash
commit on `main`.

## How to contribute

1. Open an issue or join an existing one. **Never report security vulnerabilities publicly**; follow
   [SECURITY.md](SECURITY.md).
2. Read [docs/GUIDELINES.md](docs/GUIDELINES.md): structure, code rules and the Definition of Done. How a change
   reaches `main` (commits, pull requests, the protection of `main` and merging) is specified in
   [openspec/specs/contribution-workflow/spec.md](openspec/specs/contribution-workflow/spec.md). New features
   and changes in behaviour start as an [OpenSpec](https://github.com/Fission-AI/OpenSpec) change in `openspec/changes/`
   ([AGENTS.md](AGENTS.md), "Requirements and changes").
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

- [docs/SPECIFICATION.md](docs/SPECIFICATION.md) and [docs/SECURITY-CONCEPT.md](docs/SECURITY-CONCEPT.md) are authoritative.
- No tracking, advertising or analytics SDKs.
- New dependencies need a reason and an Apache-2.0-compatible license.
