# Formline Hub 1.0.0 — Windows source build

The replacement for the disposable Formline unified installer. Install the hub once, then choose your applications, find new releases, update existing installations, or launch your apps. The hub includes bundled installers for Steam 0.9.0, Discord 1.8.0 (Customer-role access unchanged), and Rich Presence 0.1.0 (development preview). The first two are recovered from the existing 0.9 unified builder; this does not rewrite their features.

## Build on Windows
Double-click the provided `Build-Formline-Hub.cmd` (or run `BUILD.cmd` from this source folder). The builder checks for Python, Inno Setup, Node.js and prompts before installing missing development dependencies via winget. It builds all three app installers, runs their existing tests, hashes the packages, embeds them in the hub, and produces `Formline-Setup.exe`. This EXE is what ordinary users should receive; it needs no Python, Node, or separate app downloads. It installs and opens the hub. Select any apps and confirm installation. Do not distribute the development builder as the final release executable.

## Automatic release discovery
The hub polls the public `vexascriptz/formline` GitHub Releases API at launch and every 30 minutes while open. Stable releases matching the protocol below become discoverable automatically. The hub also detects its own updates and offers an explicit install action. The program does not execute remote packages unattended. Cached release metadata and local packages are available offline; remote packages still need internet.

Release convention: `formline-<app-id>-v<major.minor.patch>`, with a Windows x64 installer named `Formline-<app-id>-Setup-<major.minor.patch>.exe`. GitHub must supply the asset SHA-256 digest and byte count. Drafts, prereleases, mismatched names, invalid hashes and foreign download URLs are ignored. Use `steam`, `discord`, `rich-presence`, or `hub` for existing products. New apps require a line in the release body:

```
FORMLINE-META: {"name":"Notes","description":"Simple notes.","category":"Utilities","access":"Free","kind":"nsis","exe":"Formline/Notes/Notes.exe"}
```

`exe` is relative to `%LOCALAPPDATA%\Programs`; new Inno applications can also specify a per-user uninstall registry `key` (e.g. `Formline.Notes.Desktop_is1`). Use NSIS `/S` or Inno `/VERYSILENT` compatible packages. New apps must install to the declared path or supply the registry metadata. The hub checks the executable after installation. Never publish untested installers or secrets; the repo is public. The GitHub account/release publication is the trust root; hash checks are integrity verification, not independent Authenticode signing. Signed installers are recommended before distribution.

## Validation and limits
- 9 hub catalog unit tests and 9 Rich Presence engine tests pass in the Linux development environment.
- Rich Presence now defaults to the existing public Formline application ID recovered from Steam's config, not an account token; actual Discord behavior and concurrent Steam/RPC use still require live testing. Permanent image hosting and deeper integrations remain release dependencies.
- Windows EXE compilation, install/uninstall, actual release-feed download, and self-update execution have not been tested in this environment. No released Windows binary or new GitHub release is included.
- Native window rounding depends on Windows/Electron support. The HTML preview shows the real renderer in a simulated, disconnected state; installing from the preview is disabled.
- Source contains recovered app code intended for your development use; keep paid app code private unless you intend to publish it.
