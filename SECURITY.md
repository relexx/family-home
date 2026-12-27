# Security policy

FamilyHome manages data of families and children, so security reports come first.

## Reporting a vulnerability

Please **do not use public issues, discussions or pull requests** for security problems.

**Report here:** <https://github.com/relexx/family-home/security/advisories/new>
(GitHub → tab **Security** → **Report a vulnerability**, "Private vulnerability reporting").

Helpful details:
- the affected component (app, server, deployment, pipeline) and the version or commit;
- steps to reproduce, or a proof of concept;
- the expected impact (for example which data or rights are affected).

## Process and timelines

| Step | Target |
|---|---|
| Acknowledgement | within **3 working days** |
| First assessment (severity by CVSS) | within **7 days** |
| Fix for critical and high vulnerabilities | aimed for within **30 days** |
| Disclosure | coordinated, after the fix is available, as a [GitHub Security Advisory](https://github.com/relexx/family-home/security/advisories) with a CVE where it makes sense |

On request we credit reporters in the advisory. There is no bug bounty.

## Supported versions

Only the **latest version** of each is supported: the latest app and the latest server image.
- Older apps are updated through the minimum version that the server enforces.
- Self-hosters get security updates of the server image automatically through `deploy/update.sh` and are also told in
  the app.

## Scope

In scope: the code in this repository, the official releases (APK, Play Store app) and the official image
`ghcr.io/relexx/familyhome-server`.

Out of scope:
- misconfigurations of individual self-hosters;
- access to an unlocked device **within an app session of the same account that is already unlocked**. But whoever can
  use someone else's device (for example a partner's or a child's) to get around the app lock, the step-up, the
  recovery waiting period or the visibility of private data has found a vulnerability: in families, shared access to
  devices is the normal case;
- social engineering.

## Security concept

See [docs/SECURITY-CONCEPT.md](docs/SECURITY-CONCEPT.md) and the threat model in
[docs/THREAT-MODEL.md](docs/THREAT-MODEL.md).
