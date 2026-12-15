# Tasks

## 1. Firewall script

- [ ] 1.1 `.devcontainer/init-firewall.sh`: create the set `allowed` with a default timeout of 86400 seconds; every
  `ipset add` uses `-exist` so that a repeated address renews its lifetime. Update the header comment of the modes.
  Check: `bash -n .devcontainer/init-firewall.sh` and `shellcheck .devcontainer/init-firewall.sh` pass.
- [ ] 1.2 Resolve each domain three times per run (start and refresh) and add every address found; a domain counts as
  resolved when at least one lookup answered. Keep the warning for a domain that never resolves.
- [ ] 1.3 `--refresh`: add to `allowed` directly instead of building `allowed-new` and swapping. Keep the checks that
  stop a refresh (no ready file, `api.github.com/meta` unreachable or unexpected, fewer than half of the domains
  resolve) and the self-test after the refresh; a failed self-test is logged as an error. Remove the swap and the
  cleanup of `allowed-new`. Check: the script contains no `allowed-new` any more.

## 2. Tests

- [ ] 2.1 `scripts/test-firewall-refresh.sh`: teach the ipset stub `create … timeout N`, `add -exist` (renew) and
  expiry (an entry older than its timeout is not listed). Use a test lifetime of a few seconds.
- [ ] 2.2 Assertions, positive and negative: an address resolved at start and a different one at the refresh are both
  in the set afterwards; an address not resolved again is gone after the lifetime; a refresh whose `/meta` request
  fails leaves the existing entries in place; `example.com` is still refused (self-test). Check:
  `bash scripts/test-firewall-refresh.sh` exits 0.

## 3. Documentation

- [ ] 3.1 `docs/THREAT-MODEL.md` row 55: "self-test at start and after every refresh (every 15 min, same domain list,
  rules untouched)" gains "addresses stay allowed for 24 h after they were last resolved"; the remaining risk names the
  24-hour window. Check: the row reads as described.

## 4. Finish

- [ ] 4.1 `scripts/security-gate.sh` is green (ShellCheck covers both scripts); `openspec validate --all --strict`
  passes.
- [ ] 4.2 Documentation per docs/GUIDELINES.md section 5: group 3; no ADR (design.md records the decision).
- [ ] 4.3 Write the PR section "Testing by the owner": before merging not possible (needs the rebuilt container);
  after merging rebuild the DevContainer, then run `sudo`-free checks: `curl -4 -sS -o /dev/null -w '%{http_code}\n'
  https://api.nuget.org/v3/index.json` → `200`; `curl -sS --connect-timeout 5 https://example.com` → fails;
  `tail -3 /var/log/familyhome-firewall.log` shows "refreshed" lines. Mark the PR `[security]`.

## Workflow follow-up

- Archive as the last commit of the implementation PR: `docs(openspec): archive devcontainer-firewall-address-grace`.
- Implementation branch: `chore/devcontainer-firewall-address-grace`; PR title e.g.
  `chore(devcontainer): keep firewall addresses for 24 hours [security]`.
