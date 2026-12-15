# Proposal

## Why

On 2026-12-15 `api.nuget.org` was unreachable from the DevContainer for about 25 minutes: `dotnet restore` and
`dotnet workload install` failed, and only the next 15-minute refresh of the egress firewall made NuGet reachable
again. NuGet, the .NET downloads and the VS Code marketplace sit behind CDNs (Azure Front Door, Akamai) whose answers
rotate between edge addresses. The firewall allows only the addresses it resolved at its last refresh and replaces
the whole list on every refresh, so whenever DNS hands the container an address that the refresh did not see, the
connection is refused until a later refresh happens to resolve it. The container user cannot trigger a refresh.

## What Changes

- A refresh **adds** the addresses it resolves to the allow list instead of replacing the list. Each domain address
  stays allowed for 24 hours after it was last resolved, then drops out by itself. GitHub's ranges from
  `api.github.com/meta` are handled the same way.
- Each domain is resolved three times per refresh (start included), to collect more of the rotating addresses.
- The rules, the domain list, the self-test, the 15-minute interval and the behaviour when DNS or the GitHub range
  list fails stay as they are.
- `docs/THREAT-MODEL.md` row 55 notes the 24-hour window.

## Capabilities

### New Capabilities
None.

### Modified Capabilities
- `dev-environment`: requirement "Firewall refresh keeps the rules" adds addresses instead of replacing the list, and
  the new requirement "Firewall addresses expire after 24 hours" bounds how long they stay.

## Out of scope

- A DNS-based allow list (a local resolver that adds every answer for an allowed domain to the set). It would remove
  the problem completely but adds a resolver daemon running as root and changes the container's DNS setup
  (design.md, decision 1). It can follow if the grace period is not enough.
- New domains on the allow list; IPv6.
- Running `scripts/test-firewall-refresh.sh` in the CI.

## Impact

- Allowed files:
  - `.devcontainer/init-firewall.sh`
  - `scripts/test-firewall-refresh.sh` (stubs and assertions for the lifetime)
  - `docs/THREAT-MODEL.md` (row 55)
  - `openspec/changes/devcontainer-firewall-address-grace/`, `openspec/specs/dev-environment/spec.md` (by archiving)
- Touches the shared zone (`.devcontainer/`, `scripts/`, `docs/`), so it runs alone.
- After merging, the owner rebuilds the DevContainer.
- Security-relevant: yes. It changes the egress firewall: the allow list keeps addresses of allowed domains for up to
  24 hours after they stopped resolving to them.
