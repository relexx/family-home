# Backlog

Planned work that is not next. One line per item, grouped by priority and topic. An item becomes an OpenSpec change
(`openspec/changes/<name>/`) only when it is next, written against the current code (see AGENTS.md, "Requirements and
changes").

Items with an ID were work packages, which OpenSpec replaced on 2026-12-10. Their old text can still help when the
change is written: `git show e9807a6:work/wp-<id>-<name>.md` for the long packages before the triage of 2026-12-09
(`git show e9807a6 --name-only -- work/` lists the names). Finished packages are in the history of `work/archive/`
(`git log --diff-filter=D --name-only -- work/archive/`).

## Now: walking skeleton

One shopping list syncs live between Android and Desktop. Devices use development certificates issued by a script;
mTLS and `PermissionRules` are active. No enrollment, passkeys, encrypted local database or audit yet.

- S1 Clean-up: template leftovers, honest stubs, client feature folders – done (work package 5ec53668)
- S2 Development device by script: account, person, device and a family-CA certificate as PKCS#12 – done (work package
  23141fbf)
- S3 Sync push on the server for `todoList` and `todoItem` – done (work package 0ace571a)
- S4 Sync pull on the server, filtered by permissions (core of 24cda07e, without revocations, resync and retention) –
  done (sync-pull-lists)
- S5 Client local store with outbox; unencrypted SQLite for the skeleton (core of 32f39afd) – done (client-local-store)
- S6 Client sync loop: push, pull, live signal over SignalR (SSE), mTLS with the development certificate; on Android
  the certificate is a file copied by adb into app-private storage, and this code path exists only in debug builds
  (core of b5e9a2ed, handler part of 628dba23) – done (client-sync-loop, client-dev-connection)
- S7 Shopping list in the app: one list, add, tick off, delete, on Desktop and Android (core of acbb0333, f68270c8) –
  done (shopping-list-ui)
- APK start check if CI ever gets an emulator: Dependabot restores without the Android workload, skipped
  `Avalonia.Android` and the app crashed at start (fixed in #139). The version and lock-file check is done
  (`scripts/check-avalonia-versions.py`, in CI and the Security Gate)

## Before the family uses it (security tier T2)

Must be done before real family data is on a real server.

- Enrollment
  - 674503b1 Enrollment foundation: data model, codes, approval rule, rate limit key
  - 14aab0cb First setup with a one-time setup code (server)
  - 861ffbbc Invitations and join (server)
  - fd8c42ce Approval with comparison code, rejection, expiry (server)
  - c8a3d987 App enrollment state, "who am I", start screen routing
  - 63eda24d App: set up a new family server
  - 3d934f9b App: join with a typed invitation code
  - 5be04f05 App: invite members and approve waiting devices
- Passkeys and step-up
  - 2cf5ed3c Passkey service (WebAuthn registration and assertion)
  - 749e9d04 Step-up endpoint and filter
  - 225cf580 Passkeys and step-up in the Android client
- Device keys and certificates
  - 628dba23 mTLS client with a non-exportable key in the Android Keystore
  - 04bffcf2 Device certificate renewal (server)
- Local data protection
  - 760084d4 Secure storage: Android Keystore (AES-GCM), desktop development store
  - 8b943d5b Encrypted local database (SQLite3 Multiple Ciphers)
- Lost devices
  - 5e6c1507 Device management: list, block, unblock; explicit "revoked" signal
  - ede82fc9 SyncHub: groups, SSE only, disconnect on revocation
  - 15c7bae5 Local wipe when the device is blocked or revoked
  - 6f1c476f App: device list, block and unblock
- New phone with an existing passkey
  - dc8b5fd5 Recovery stage 0 (server)
  - b58f64ee App: sign in on a new device; expired certificate
- 0267980f Visibility `Family | ParentsOnly | Private` for events and lists (also fixes a permission bug for private
  events); needs revocations in pull first (sync-pull-lists, design decision 5)
- Operation
  - 74a8edc6 Initial EF Core migration; migrations from then on
  - 1dea44df Encrypted off-site backups with a tested restore
  - 82c9f74c Data Protection key ring: encrypt it at rest (certificate or Docker secret) and include its volume in the
    backup; losing it loses the family CA, and every device has to enroll again
  - 1d87ccc8 Test server on Hetzner: cloud-init and installation guide
  - eb633273 Version negotiation between app and server
  - 6da79dce Start the server image once in CI with the compose volumes and a throwaway database, until `/health`
    answers: a missing mount point or wrong file owner fails the build instead of the first deployment (as in #150)

## Later or when needed (security tier T3)

- Recovery
  - 1536555c Stage 1: new passkey on an enrolled device
  - c6e2c588 Stage 2b: recovery code (server)
  - a29a88cf Stage 2a: admin reset by presence ceremony (server)
  - 9077508f Stage 3: host console issues a new recovery code
  - 56cc0580 App screens for recovery
- Accounts
  - c37e2454 Account management: roles and admin right, "equal parents" protection
  - 4edddacd Members leave the family: deactivation, private export, deletion
- Audit
  - c3d5d6cb Audit log; build it simpler than planned, without the HMAC chain
  - a1de36ff Audit log screen for admins
- Hardening
  - 330923cb TLS key pinning of the family server
  - 8a7b2193 Family CA rotation without re-enrolling devices
  - afef6b76 Android key attestation verification at enrollment
  - b6a48355 App lock with biometrics
  - 4420b0dc Android UI hardening: secure screens, keyboard learning, overlays
  - Scanner provenance: install Semgrep and zizmor from hash-locked requirements (DevContainer and CI alike) and pin
    the Semgrep rule packs, which change upstream under the same name (`p/csharp` etc.); review of #166
  - Unsigned Android release build on every PR, so that a release-only break (JDK, trimming) shows up before a tag
    and not in `release-android.yml`; review of #166
- Updates
  - 26e5d124 Staged rollout of server images
  - 60993fe4 Signed update manifest v2 and server relay (needed for the GitHub variant)
  - c287d9ed Self-updater for the GitHub variant
  - f666c2d8 Android version code: a prerelease tag gets the code of its release (`v1.2.3-rc1` and `v1.2.3`), and MINOR
    and PATCH must stay below 100 (`release-android.yml`); decide before the first release tag
- 2be3b239 Security policy store; build it when the first package needs a policy value
- 44921f73 SSRF guard for outbound HTTP; build it together with ICS or CalDAV
- e25acec2 No AI attribution: shrink to one required check (size S)
- Documentation in English (the rest of the translation series after #148, #153, #156 and #158; skip what a
  change has done by then)
  - 79e2a99d Translate `docs/SECURITY-CONCEPT.md`; repoint the links to its German heading anchors (e.g. `#4-daten`)
  - bdf8abb7 Translate `docs/THREAT-MODEL.md`
  - 7673fe10 `docs/SPECIFICATION.md`: translate the chapters that are still German, unless a change has moved them into
    `openspec/specs/` by then
  - The README follows with `restructure-documentation` and its follow-up `move-user-guide`

## Later: features

- Calendar
  - 63a65391 Recurrence expansion and RRULE validation
  - a2c1f97d Occurrence queries and event editing incl. series
  - 3b118a4b Calendar views: month, week, 3 days, day, agenda; filters
  - 4110a2ca Public holidays and birthdays as virtual calendars
  - 6bb903ea Today tab: agenda for today and tomorrow plus due items
  - 472a499a Linking lists and items with events
  - 3e2cd614 Family settings through the sync
- Lists
  - 8c4ea6e1 Shopping: store order, merged duplicates, "recently bought"
  - c05024bc Templates and "reset all ticks"
  - 9ba2be17 Trash (30 days) and cleanup of done items
  - 61bacd9b Local full-text search
  - d631cbed Export as JSON with step-up and audit
  - 4924b273 Sync status in the top bar, rejected changes; today the "More" tab shows "Not connected" until "Sync now"
    is pressed, although the sync runs in the background
- Reminders and background
  - 0547cf32 Reminder planner (next 14 days)
  - 2d5cf086 Android reminders: exact alarms, notifications, actions
  - c8a015c5 Background sync (WorkManager) and app lifecycle
- External calendars
  - 92ed3b38 ICS subscriptions (school holidays)
  - 984998b2 CalDAV protocol client
  - bdaac85e CalDAV sources: bidirectional sync
- Polish from the device tests of 2026-12-24 (Galaxy S23 Ultra and Desktop)
  - Sync status: a server that is down behind the reverse proxy (502, 503, 504) shows "Sync failed" instead of "Offline"
  - Large display size: the Today heading and the "Calendar" tab label are cut off; wrap them or end them in "…"
  - The app ignores the Android font size; text stays at 100 %
  - Rotation, font size or app language recreate the activity and jump back to the "Today" tab; a new app language
    shows only after a restart
  - Deleting has no undo: a slow double tap on the trash icon also deletes the item that moved up (see 9ba2be17)
  - Titles made only of invisible characters (zero-width space) are accepted and show as empty rows; reject them on
    client and server
  - Desktop keyboard: after ticking an item with Space the focus is lost, and the next Tab starts at the top of the page
  - Phone keyboard: a new item can end up hidden under the open keyboard, and some keyboards (SwiftKey) ignore the
    "Done" action
  - Two devices that create the shopping list at the same moment both show the older list; the newer one stays empty
    and invisible in the database (specified behaviour today); remove or merge it
- Other
  - af61dc79 Android dynamic color and dark mode
  - edf330b1 Spike: QR code display and scanning without Google libraries (with enrollment)

## Dropped on 2026-12-09

- 0ad3e711 Generic security actions engine: approvals are solved one by one when a flow needs them.
- 0a99a07c Weekly ZAP, MobSF and fuzzing runs: out of proportion; at most a manual run before a release.
- bd2b179e, 3c247e78, 65c15bb6 Translation series: replaced by translating files when they are touched.
