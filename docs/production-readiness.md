# Formline — production readiness
Audit date: 2026-11-30. This is a living release gate, not a declaration that the suite is production ready.

## Current evidence
- Setup 1.2.0, Steam 0.9.0, Discord 1.8.0 and Rich Presence 0.5.0 have compiled, uploaded Windows assets with SHA-256 metadata. All are prereleases. Drop is separately versioned; do not silently add it to the Formline catalog.
- Rich Presence 0.6.0: 37 passing local Node tests, actual renderer interactions exercised with a simulated desktop API in Chromium. Windows Electron smoke test and packaging are required by CI. Live Discord, executable icon extraction, foreground tracking and browser extension tests remain outstanding.
- Steam and Discord recovered client source passes Python syntax compilation; Steam JavaScript passes node --check. These checks do not validate native Steam, licensing or installation.
- DevHub 0.6 is a reported separate executable in the Formline lineup. Current source/build recipe has not been recovered and verified; do not publish or bundle a stale version. No credentials or local .env files belong in the repository.
- Website, Pip, role access and OAuth are shared services. Current live customer-role grants, revocations and uptime have not been proven by this audit.

## P0 — release blockers
1. Rich Presence: clean Windows install, actual Discord acknowledgement and visible profile, foreground switching and true process times, Roblox Studio icon, image expiry recovery, browser install/pair/reload, private/hidden-domain behavior, resume after Discord restart, clear/pause, no default disclosure of browser activity. Retain constants and presets across upgrade.
2. Setup: clean install as ordinary user, select all / subset / none, interrupted downloads, SHA-256 mismatch rejection, actual app launch, version detection, upgrade without duplicate app, self-update, uninstall detection, rollback/retry, no compile step for end users. Define a stable vs preview channel and never advertise an unavailable app as installable.
3. Steam: full owned library vs installed-only coverage and honest offline fallback, accurate cover/reviews/completion metadata with sources, account-switch isolation, read-only achievement validation and deliberate confirmation for supported write operations, native client error handling, no interference with a running game or anti-cheat, backup of user-local settings and artwork, avoid achievement automation that bypasses rules.
4. Discord: existing Customer-role entitlement path, new account and revoked-role flow, role verification on backend, secure local session storage, OAuth cancel/expiry/reconnect, loss of backend or internet, existing customers retain access according to explicit policy. Audit local session security; do not send Discord account tokens to clients.
5. DevHub: recover current source and repeatable build; use GitHub-only credential configuration from user's existing external local environment file. Never copy credentials into setup, release assets, logs or source. Test real desktop notifications, tool launch, command execution with confirmation, clipboard behavior, and no broken placeholders.
6. Shared services: verify website downloads, Pip status/commands, support and customer roles, callback configuration, health check, data backups, incident runbook. Make server-side changes separately from desktop release code.

## P1 — suite experience
- Use exact shared Formline artwork, consistent type/spacing, clear active navigation and one primary action per view.
- Prefer activity/task-first workspaces, grouped tabs and progressively disclosed advanced controls. No feature grids, decorative cards, empty Coming Soon sections or fake integrations in stable builds.
- Use one release catalog with version, channel, digest, supported Windows versions, release notes and install contract. Retain older verified packages for recovery.
- Common backup/import, per-app reset with confirmation, privacy controls, local diagnostic export with explicit redaction, keyboard shortcuts and accessibility checks.
- Keep new features on preview until the core workflow passes. Sign Windows executables before stable public release; use a legitimate signing identity and verified provenance, never bypass SmartScreen.

## Update ideas after the P0 fixes
Rich Presence: first-class follow profiles per app and site; cached artwork library with permanent managed hosting and user deletion; global/conditional constants; privacy preview; optional native Discord integrations that coexist with Formline; authenticated browser pairing and signed extension distribution; update history and genuine game-specific integrations. No claim of unlimited simultaneous custom RPC cards without live evidence.
Steam: library-first dashboard, forgotten games and near-completion filters, offline cache health, reliable artwork manager, session history, real completion metadata, optional Rich Presence integration with clear conflict resolution.
Discord: task-first creation studio, saved workspaces, reusable templates, native visual preview, reliable exports, accessibility, simpler entitlement/onboarding.
DevHub: Workmode, focused notifications, project launcher, terminal/Claude session visibility and GitHub workflows. Hide niche tools behind search rather than permanent navigation.
Setup: one compact wizard, new app discovery, installed/update states, signed verified packages, recovery and stable/preview choice.
Pip and site: support shortcuts, release announcements and status page linked to the real catalog; no spam or redundant channels.

## Required release evidence
For each app: exact commit and version, locked dependency inventory, clean build, automated functional/regression checks, real Windows install/upgrade/uninstall check, manual core workflow on a test account, verified screenshots at normal and high DPI, offline/error-path check, data migration/backup, no secrets in artifacts, checksum, documented known limitations, explicit stable promotion. A successful compile is not a production pass. Do not mark the checklist complete without evidence.
