# dev-environment Specification

## Purpose

The development container in which the owner and AI agents build FamilyHome: what it isolates, what it may reach, what survives a rebuild, and which tools it provides.

## Requirements

### Requirement: No way out to the host
The DevContainer SHALL give code running inside it no control over the host: no Docker socket or Docker CLI, no `sudo` for the user `vscode`, not privileged, no host secrets and no SSH agent forwarding. Processes started as root SHALL find commands only in root-owned directories.

#### Scenario: User tries to gain root
- **WHEN** the user `vscode` runs `sudo -n true` in the container
- **THEN** the command fails

#### Scenario: Docker is not available
- **WHEN** the image is built
- **THEN** no `docker` command is on its PATH and no Docker socket is mounted

#### Scenario: Root PATH without user-writable directories
- **WHEN** a directory in the PATH of the processes started as root is writable by `vscode`
- **THEN** the CI check of the DevContainer image fails

### Requirement: Egress firewall denies by default
Outbound traffic from the DevContainer SHALL be denied unless the target is on the allow list. The allow list contains loopback with Docker's DNS, the Compose network, the host only on ports 5037 (adb) and 47831 (local model server), GitHub's published ranges and a fixed domain list. IPv6 and the LAN SHALL NOT be reachable.

#### Scenario: Allowed destination
- **WHEN** code in the container connects to `api.github.com`
- **THEN** the connection succeeds

#### Scenario: Destination not on the allow list
- **WHEN** code in the container connects to `example.com`
- **THEN** the connection is refused

#### Scenario: Host port not on the allow list
- **WHEN** code in the container connects to the host on a port other than 5037 or 47831
- **THEN** the connection is refused

### Requirement: Firewall before project code
The firewall SHALL pass a self-test before any project code runs: the blocked domain `example.com` is unreachable and `api.github.com` is reachable. If the self-test fails, the container SHALL stop. The user SHALL NOT be able to switch the firewall off or change its rules.

#### Scenario: Self-test passes
- **WHEN** the container starts and the self-test passes
- **THEN** the post-start step continues with the project setup

#### Scenario: Self-test fails
- **WHEN** the container starts and `example.com` is reachable
- **THEN** the container stops before any project code runs

### Requirement: Firewall refresh keeps the rules
The firewall SHALL resolve the allowed domains again every 15 minutes and replace the address list atomically, without changing its rules. If DNS, the GitHub range list or the self-test fails during a refresh, the current list SHALL stay active. Only a container restart triggers an immediate refresh.

#### Scenario: Refresh succeeds
- **WHEN** the 15-minute refresh resolves every domain and the self-test passes
- **THEN** the new address list replaces the old one and the rules stay unchanged

#### Scenario: Refresh fails
- **WHEN** the GitHub range list cannot be fetched during a refresh
- **THEN** the current address list stays active

### Requirement: Persistent state outside the workspace
State that must survive a rebuild SHALL live in named volumes outside the workspace, so that git never sees it: the NuGet cache, the Claude configuration, the commit signing key, the GitHub CLI login and the dev server's Data Protection key ring. Every such volume SHALL belong to the user `vscode` when it is created.

#### Scenario: Rebuild keeps the state
- **WHEN** the owner rebuilds the DevContainer
- **THEN** the Claude login, the commit signing key and the GitHub CLI login are still present

#### Scenario: New volume is owned by the user
- **WHEN** a mount point under `/home/vscode` named in the Compose file does not exist in the image or does not belong to `vscode`
- **THEN** the CI check of the DevContainer image fails

### Requirement: Dev server key ring survives a rebuild
The dev server's Data Protection key ring SHALL be kept in a named volume, readable only by `vscode`. A dev server that encrypted its family CA before a rebuild SHALL decrypt it after the rebuild.

#### Scenario: Server starts after a rebuild
- **WHEN** the dev server created its family CA, and the owner rebuilds the DevContainer and starts the dev server again
- **THEN** the dev server loads the existing family CA and starts

#### Scenario: Key ring missing
- **WHEN** the key ring volume was deleted while the dev database still holds the family CA
- **THEN** the dev server does not start and does not create a new CA silently

### Requirement: Commit signing key stays in the container
The DevContainer SHALL create a dedicated SSH signing key once, keep it in its own volume and sign every commit with it. The container SHALL NOT register keys on GitHub; the owner registers it by hand as a signing key.

#### Scenario: First start
- **WHEN** the container starts and no signing key exists
- **THEN** a new key is created and the owner is told to register it on GitHub

#### Scenario: Volume owned by someone else
- **WHEN** the signing key directory does not belong to `vscode`
- **THEN** commit signing is not set up and a message names the volume to recreate

### Requirement: GitHub CLI login is not git's credential helper
The GitHub CLI login SHALL be kept in its own volume. Git pushes SHALL go through the editor's credential helper, not through the GitHub CLI, whose token has no `workflow` scope. The login SHALL be revocable by logging out, deleting the volume, or on GitHub.

#### Scenario: Login survives a rebuild
- **WHEN** the owner logged in with `gh auth login` and rebuilds the DevContainer
- **THEN** `gh auth status` still shows the owner as logged in

#### Scenario: Login revoked
- **WHEN** the owner deletes the volume and rebuilds
- **THEN** `gh auth status` reports that no one is logged in

### Requirement: Tools without telemetry
Claude Code SHALL run without telemetry, error reports and auto-updates; updates come with a rebuild. The OpenSpec CLI SHALL run without usage statistics.

#### Scenario: Environment of a session
- **WHEN** a shell starts in the container
- **THEN** `DISABLE_TELEMETRY`, `DISABLE_ERROR_REPORTING`, `DISABLE_AUTOUPDATER`, `OPENSPEC_TELEMETRY=0` and `DO_NOT_TRACK=1` are set

### Requirement: Pinned OpenSpec CLI outside the workspace
The OpenSpec CLI SHALL be installed from the lock file in `.devcontainer/openspec`, with integrity hashes and without install scripts, into a directory outside the workspace. A checked-out branch SHALL NOT be able to put files on PATH.

#### Scenario: Lock file unchanged
- **WHEN** the container starts and the installed lock file equals the one in the repository
- **THEN** nothing is reinstalled

#### Scenario: Lock file changed
- **WHEN** the lock file in the repository differs from the installed one
- **THEN** the CLI is reinstalled from the new lock file

### Requirement: Security Gate scanners match the CI
The Security Gate scanners SHALL be installed in the image in the same versions the CI uses, so that a green local gate means the same as a green CI gate.

#### Scenario: Versions differ
- **WHEN** a scanner version in the Dockerfile differs from the one in `security-lint.yml`
- **THEN** the CI check of the DevContainer image fails

### Requirement: AI agents work through pull requests
AI agents in the DevContainer SHALL work on feature branches and SHALL reach `main` only through a pull request with the required checks and the owner's merge. Release signing keys SHALL never be in the DevContainer.

#### Scenario: Agent finishes a change
- **WHEN** an agent has finished a change
- **THEN** it pushes a feature branch and opens a pull request, and the owner merges it

#### Scenario: Direct push to main
- **WHEN** anyone pushes directly to `main`
- **THEN** the repository ruleset rejects the push
