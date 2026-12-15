# Design

## Context

- `.devcontainer/init-firewall.sh` builds an ipset `allowed` (`hash:net`) at start; `--refresh` builds a complete
  `allowed-new` and swaps it in, so every address that the refresh did not resolve is gone at once.
- `/var/log/familyhome-firewall.log` shows the list size changing between 181 and 185 entries over a few hours, and on
  2026-12-15 the address that `api.nuget.org` resolved to in the container was missing from the list for about 25
  minutes, until the next refresh.
- `scripts/test-firewall-refresh.sh` tests the modes without root, with stubs that keep each ipset as a file. It is not
  run in the CI.

## Goals / Non-Goals

**Goals:**
- Rotating CDN addresses of allowed domains stay reachable between refreshes.
- Still deny by default: the list holds only addresses that an allowed domain resolved to, and only for a bounded time.

**Non-Goals:**
- Exact per-lookup allowing (decision 1); new domains.

## Decisions

### 1. Lifetime per entry instead of a DNS-based allow list

ipset sets support a timeout per entry (`create … timeout 86400`; `add -exist` renews it). The refresh adds what it
resolves; entries that are not resolved again expire after 24 hours. No new daemon and no change to DNS.

Rejected: a local resolver (for example dnsmasq with its ipset option) that adds every DNS answer for an allowed domain
at lookup time. It closes the gap completely, but runs another root daemon in the container, replaces Docker's DNS in
`/etc/resolv.conf` and needs its own self-test. Kept as the next step if the grace period does not suffice.

Rejected: a shorter refresh interval. It narrows the window but does not close it, and multiplies DNS and
`api.github.com/meta` requests.

### 2. 24 hours, three lookups

A day covers the rotation pools seen so far, and three lookups per refresh (each `dig` gets a fresh answer from the
CDN's DNS) collect more of them. The list grows by a few dozen addresses at most; all of them served an allowed domain
within the last day.

### 3. No swap any more; failures fail closed over time

Because entries are only added, a refresh no longer needs an all-or-nothing swap: a refresh that stops halfway has
added only valid addresses. If refreshes keep failing (DNS broken, GitHub unreachable), entries expire after 24 hours
and access shrinks; the firewall never opens wider than what was resolved. The self-test still runs after every
refresh, and the start still builds a fresh list (an empty set before the first lookups). `api.github.com` keeps its
special case: its fresh addresses are added before `/meta` is fetched.

## Risks / Trade-offs

- [An address that an allowed CDN reassigns to another customer within 24 hours stays allowed] → the same is already
  true for shared CDN edges today (one address serves many customers); the window grows from 15 minutes to 24 hours.
  Recorded in `docs/THREAT-MODEL.md` row 55 as part of "exfiltration through allowed services".
- [ipset with timeouts behaves differently from the stubs] → the stubs model the lifetime with a timestamp per entry;
  the owner checks the real kernel behaviour after the rebuild (`ipset list allowed | head` shows `timeout` values).

## Migration Plan

Rebuild the DevContainer after merging. Rollback: revert and rebuild.
