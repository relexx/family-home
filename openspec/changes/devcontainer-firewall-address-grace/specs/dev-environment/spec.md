# Spec Delta

## MODIFIED Requirements

### Requirement: Firewall refresh keeps the rules
The firewall SHALL resolve the allowed domains again every 15 minutes, each domain three times, and add the resolved
addresses and GitHub's published ranges to the allow list without changing its rules. If DNS, the GitHub range list or
the self-test fails during a refresh, the entries on the list SHALL stay until they expire. Only a container restart
triggers an immediate refresh.

#### Scenario: Refresh succeeds
- **WHEN** the 15-minute refresh resolves every domain and the self-test passes
- **THEN** the resolved addresses are on the list and the rules stay unchanged

#### Scenario: Refresh fails
- **WHEN** the GitHub range list cannot be fetched during a refresh
- **THEN** the entries already on the list stay until their lifetime ends

## ADDED Requirements

### Requirement: Firewall addresses expire after 24 hours
Every entry of the allow list SHALL stay on it for 24 hours after it was last resolved or published, and SHALL then
drop out by itself.

#### Scenario: CDN answers with another address
- **WHEN** an allowed domain resolved to address A at one refresh and to address B at the next
- **THEN** both A and B are allowed until 24 hours after each was last resolved

#### Scenario: Address no longer resolved
- **WHEN** no refresh has resolved an address for 24 hours
- **THEN** the address is no longer on the list and connections to it are refused
