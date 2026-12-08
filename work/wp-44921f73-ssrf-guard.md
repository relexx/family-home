---
status: open             # open | in-progress | blocked | done (the worker sets done at completion; it counts once the owner merges the PR)
branch:                  # wp/44921f73-ssrf-guard, filled in when claiming
assignee:                # neutral label of the worker (e.g. agent, or a GitHub handle), never a provider, model or tool name
depends_on: []
requires: []
touches:
  - src/FamilyHome.Server/Program.cs
  - docs/SICHERHEIT.md
  - docs/THREAT-MODEL.md
base: e3c69a4
size: M
security_relevant: true  # outbound network access of the server (SSRF)
---

# Outbound HTTP of the server: SSRF guard

**Worker:** read `work/README.md` ("Rules for workers") first. It defines claiming, language, commits, the general
stop conditions, completion and the log format. This package only adds what is specific to it.

## Goal
Every outbound HTTP request of the server (CalDAV, ICS subscriptions, later the attestation revocation list) goes
through one named `HttpClient` that only connects to public addresses over `https`, checks the **resolved IP address of
every connection and every redirect**, and limits time and size. A family member cannot use a DAV or ICS URL to make
the server talk to the database, the Docker host, the home network or cloud metadata services
(`docs/SPEZIFIKATION.md` Kap. 4.5 "Erreichbare Ziele", `docs/SICHERHEIT.md` Kap. 3.1).

## Read first
- `docs/SPEZIFIKATION.md` Kap. 4.5 (SSRF paragraph), Kap. 5.5 (policy row "Ziele im Heimnetz").
- `docs/SICHERHEIT.md` Kap. 3.1 ("Ausgehende Verbindungen des Servers").
- `src/FamilyHome.Server/BannedSymbols.Server.txt` (no `new HttpClient`, no `DateTime.UtcNow`) and `BannedSymbols.txt`
  (no certificate validation callbacks).
- `src/FamilyHome.Server/Program.cs` (service registration) and `src/FamilyHome.Server/Security/SecurityExtensions.cs`
  (pattern of an `Add…` extension).

## Background and decisions
- **One named client** `"external"`, registered by a new extension `AddOutboundHttp(this IServiceCollection)` in
  `src/FamilyHome.Server/Net/OutboundHttp.cs`, called from `Program.cs`. Consumers get it via
  `IHttpClientFactory.CreateClient(OutboundHttp.ClientName)`. No other outbound client may exist (the CalDAV and ICS
  packages use this one).
- **Primary handler:** `SocketsHttpHandler` with
  - `UseProxy = false` (an environment proxy would bypass the IP check), `UseCookies = false`,
    `AllowAutoRedirect = false` (redirects are followed by the guard, see below), `AutomaticDecompression = All`,
    `ConnectTimeout` 10 s, `PooledConnectionLifetime` 5 min;
  - `ConnectCallback`: resolve the host with `Dns.GetHostAddressesAsync`, check **every** address with
    `OutboundAddressPolicy` (below); if any address is blocked, fail with `OutboundRequestBlockedException`; otherwise
    connect a `Socket` to the first allowed address (so DNS rebinding between check and connect is impossible: the
    checked address is the one used).
  - TLS: the system defaults; no custom certificate validation (banned anyway).
- **Delegating handler `OutboundGuardHandler`** (outermost), per request:
  - scheme must be `https`; otherwise `OutboundRequestBlockedException` before any connection;
  - follows redirects itself: at most 3; only `https` targets; on a change of host it removes the `Authorization`
    header; every hop goes through the `ConnectCallback` again;
  - response body limit 10 MiB (`MaxResponseContentBufferSize` on the client and a length check when streaming:
    the guard wraps the content so reading more than the limit throws);
  - overall timeout 60 s per request (client `Timeout`).
- **`OutboundAddressPolicy.IsBlocked(IPAddress address)`** — blocked (deny list, all prefixes from the IANA special
  purpose registries):
  - IPv4: `0.0.0.0/8`, `10.0.0.0/8`, `100.64.0.0/10`, `127.0.0.0/8`, `169.254.0.0/16`, `172.16.0.0/12`, `192.0.0.0/24`,
    `192.0.2.0/24`, `192.88.99.0/24`, `192.168.0.0/16`, `198.18.0.0/15`, `198.51.100.0/24`, `203.0.113.0/24`,
    `224.0.0.0/4`, `240.0.0.0/4` (includes `255.255.255.255`);
  - IPv6: `::/128`, `::1/128`, `64:ff9b::/96` and `64:ff9b:1::/48` (NAT64: check the embedded IPv4 too), `100::/64`,
    `2001::/23`, `2001:db8::/32`, `2002::/16` (6to4: check the embedded IPv4 too), `fc00::/7`, `fe80::/10`, `ff00::/8`;
  - IPv4-mapped IPv6 (`::ffff:0:0/96`) is converted to IPv4 first and checked as such.
  The Docker host and the Docker networks are always in these private ranges, so no Docker-specific lookup is needed.
- **Exception for the home network** (policy "einzeln freigegeben", Kap. 5.5): a caller may put
  `OutboundHttp.AllowPrivateHostOption` (an `HttpRequestOptionsKey<string>`) on the request with one host name that an
  admin released for this source. Then private addresses (RFC 1918, `fc00::/7`, `100.64.0.0/10`) are allowed **only**
  for that exact host (case-insensitive) and **never** loopback, link-local (incl. `169.254.169.254`), multicast,
  `0.0.0.0/8` or the documentation ranges. The option does not survive a redirect to another host. Storing and
  releasing such hosts (with step-up) is the sources package's job; here only the mechanism exists.
- **Logging:** blocked requests are logged at Warning with host and the blocked address, never with credentials or the
  full URL query.
- **Time:** use `TimeProvider` where time is needed (banned symbols).

## Out of scope
- Any consumer (CalDAV, ICS, attestation list); configuration UI and persistence of released hosts.
- An egress firewall for the production container (deployment).

## Allowed files
Only these files may be changed or created in the PR (plus this package file):
- `src/FamilyHome.Server/Net/*.cs` (new)
- `src/FamilyHome.Server/Program.cs` (only: one line `builder.Services.AddOutboundHttp();`)
- `tests/FamilyHome.Server.Tests/OutboundAddressPolicyTests.cs`, `tests/FamilyHome.Server.Tests/OutboundHttpTests.cs` (new)
- `docs/SICHERHEIT.md` (only: Kap. 3.1, the bullet "Ausgehende Verbindungen des Servers")
- `docs/THREAT-MODEL.md` (only: the row about SSRF / outbound connections, or a new row if none exists)

## Preconditions
- [ ] Claiming conditions in `work/README.md` are met (status, `depends_on`, nobody else, `touches`).
- [ ] Work happens in the DevContainer; `scripts/security-gate.sh` is green on `main`.
- [ ] Anchor checks: `grep -c 'builder.Services.AddHealthChecks();' src/FamilyHome.Server/Program.cs` → `1`;
      `grep -c 'Ausgehende Verbindungen des Servers' docs/SICHERHEIT.md` → `1`;
      `grep -rn 'AddHttpClient' src --include=*.cs` → no output.

## Steps

### Step 1: Address policy
- Do: `OutboundAddressPolicy` with its tests.
- Check: `dotnet test --project tests/FamilyHome.Server.Tests --filter-class '*OutboundAddressPolicyTests'` → all pass.
  (If the filter option differs in this xUnit v3 version, run the whole project.)

### Step 2: Client, handlers and registration
- Do: `OutboundHttp`, `OutboundGuardHandler`, the `ConnectCallback`, `OutboundRequestBlockedException`, the registration.
- Check: `dotnet test --project tests/FamilyHome.Server.Tests` → all pass; `scripts/security-gate.sh --quick` → green.

### Step 3: Documentation
- Do: `docs/SICHERHEIT.md` Kap. 3.1: extend the bullet with how it is enforced (one named client, IP check of every
  connection in the connect callback, no proxy, manual redirects ≤ 3, https only, 10 MiB, 60 s, single released host
  for the home network, never loopback/link-local). `docs/THREAT-MODEL.md`: the SSRF row names the guard as mitigation.
- Check: `grep -c 'OutboundHttp\|connect callback' docs/SICHERHEIT.md` → at least `1`.

## Tests
`OutboundAddressPolicyTests`:
- blocked (negative): `127.0.0.1`, `10.1.2.3`, `172.17.0.1` (Docker bridge), `192.168.178.1`, `169.254.169.254`,
  `100.64.0.1`, `0.0.0.0`, `224.0.0.251`, `255.255.255.255`, `::1`, `fe80::1`, `fd00::1`, `::ffff:127.0.0.1`,
  `64:ff9b::7f00:1` (NAT64 of 127.0.0.1), `2002:7f00:1::` (6to4 of 127.0.0.1), `2001:db8::1`.
- allowed (positive): `1.1.1.1`, `93.184.216.34`, `2a00:1450:4001:80b::200e`.
- with a released private host: `192.168.178.10` allowed for that host, still blocked for another host;
  `127.0.0.1` and `169.254.169.254` blocked even for the released host.

`OutboundHttpTests` (through `IHttpClientFactory` from a `ServiceCollection` with `AddOutboundHttp`; inject a fake
resolver if needed, so no test touches the internet):
- negative: `http://example.org` → blocked before connecting; `https://127.0.0.1/` → blocked; a host that resolves to
  `10.0.0.1` → blocked; a host that resolves to one public and one private address → blocked.
- negative: a redirect chain longer than 3 → fails; a redirect from `https` to `http` → blocked.
- positive: the `Authorization` header is not sent after a redirect to another host (test the guard handler with a
  stub inner handler that records requests and returns redirects).
- negative: a response larger than 10 MiB → fails while reading (stub inner handler).

## Documentation to update
- `docs/SICHERHEIT.md` Kap. 3.1 and `docs/THREAT-MODEL.md`: step 3.

## Checks (before the PR, all must pass)
The general checks from `work/README.md` ("Completion") apply. In addition:
- [ ] `grep -rn 'UseProxy = false' src/FamilyHome.Server/Net` → at least one line.
- [ ] `grep -rn 'AllowAutoRedirect = true' src/FamilyHome.Server` → no output.

## Acceptance criteria ("done")
- [ ] All checks passed; all required checks on the PR are green.
- [ ] The PR is marked security-relevant (SSRF) and lists the blocked ranges.

### Owner verification
None (no consumer yet; the CalDAV and ICS packages verify end to end).

## Stop conditions (in addition to `work/README.md`)
- `SocketsHttpHandler.ConnectCallback` cannot see the request options (then the home-network exception needs another
  design: ask).
- A test would need a real network connection to the internet.

## Log (filled in by the worker)
- Status history:
- Assignee:
- PR:
- Time spent:
- Output of the checks (shortened):
- Checks not run, with reason:
- Questions to the owner:
- Deviations/observations:
