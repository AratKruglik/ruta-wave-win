# ADR 0006. Windows 11 22H2+, x64 and ARM64, unpackaged app, Velopack installer and updates

Status: accepted, 2026-12-26. Code signing is open (row 7.3).

## Context

The macOS app ships as a signed and notarised DMG from GitHub Releases, for
Apple Silicon and macOS 14 or later, and updates itself with Sparkle: a stable
and a beta channel, automatic checks on, automatic install off, installing on
quit, with a system notification when an update is found in the background.
The Mac App Store was ruled out because of the store's policies and the terms
of the service the app is a client for.

Decisions needed for Windows: which Windows versions and CPU architectures;
packaged (MSIX) or unpackaged; installer; updater; signing.

Constraints:

- the owner asked for **x64 and ARM64**;
- the design depends on Windows 11 materials, the tall title bar and Segoe UI
  Variable / Segoe Fluent Icons, which Windows 10 does not ship;
- Windows 10 left support in October 2025;
- distribution stays outside a store, for the macOS reasons;
- the update experience should match Sparkle's, including channels.

## Decision

### Targets

- **Windows 11 22H2 (build 22621) or later.** Target framework
  `net10.0-windows10.0.22621.0`, the same minimum platform version.
- **x64 and ARM64**, each a native build. No x86, no "Any CPU" launcher.
- Each architecture is its own artefact and its own update channel; an ARM64
  PC never gets the x64 build.

### Packaging

- **Unpackaged** (`WindowsPackageType = None`) and **self-contained**: the
  .NET runtime and the Windows App SDK ship inside the app folder
  (`WindowsAppSDKSelfContained = true`). The user needs nothing but
  Windows 11 and its WebView2 Runtime.
- Features that packaged apps get from the manifest are registered in code,
  per user: the `rutawave://` scheme and notifications through the Windows App
  SDK registration APIs; start with Windows through the `Run` registry value;
  the Application User Model ID set in code and on the shortcut.

### Installer and updates: Velopack

- **Installer:** a per-user `Setup.exe` (no administrator rights, installs
  under `%LOCALAPPDATA%`), a Start-menu shortcut, an entry in Installed apps.
  Names: `RutaWave-<version>-win-x64-Setup.exe` and
  `RutaWave-<version>-win-arm64-Setup.exe`.
- **Feed:** GitHub Releases of this repository. A release carries the
  installers, the full and delta packages and the `releases.<channel>.json`
  files.
- **Channels:** `win-x64-stable`, `win-x64-beta`, `win-arm64-stable`,
  `win-arm64-beta`. A pre-release tag (`v0.1.0-beta.1`) is packed for the beta
  channels; a plain tag for stable.
- **Policy, ported from `UpdatePolicy.swift`:** a build with a pre-release
  version starts on beta; the user can switch in Settings; switching from beta
  to stable never installs an older version; automatic check on by default;
  automatic download and install off by default; an update is applied when
  the app exits; a notification announces an update found while the app is in
  the background.
- **Entry points:** "Check for Updates…" in the account flyout and the
  notification-area menu; Settings ▸ Updates.
- Debug builds and builds run outside an installed location have no updater,
  as Debug builds on macOS have no Sparkle feed.

### Signing

- **Target:** Authenticode-signed binaries and installers, through Velopack's
  signing options in the release workflow.
- **Open, owner's decision (row 7.3):** which certificate. Azure Artifact
  Signing is the cheapest route that builds SmartScreen reputation without a
  hardware token, but depends on identity validation being available to the
  owner.
- **Until then** betas are unsigned; the README explains the SmartScreen
  prompt, as the early macOS betas explained Gatekeeper.

### Versions

`<major>.<minor>.<patch>[-beta.<n>]` from the git tag; the Windows version
numbers are independent of the macOS app's.

## Alternatives

| Option | Why not |
|---|---|
| **MSIX + App Installer** (sideloaded) | A sideloaded MSIX must be signed with a certificate the PC trusts, so unsigned betas are impossible; App Installer has no beta channel switch or "never downgrade" rule; the update experience is the system's, not Sparkle-like |
| **Microsoft Store** | Ruled out for the reason the Mac App Store was |
| **WinSparkle** | The closest relative of Sparkle (appcast feed), but it only downloads and runs an installer: no delta updates, no installer of its own, and the appcast pipeline of the macOS repository would have to be extended for Windows |
| **Squirrel.Windows / ClickOnce** | Unmaintained / dated; Velopack is Squirrel's successor |
| **A portable zip, no updater** | Fails PRD W-DST-3 |
| **Framework-dependent build** | The user would have to install the .NET runtime and the Windows App Runtime first |
| **Windows 10 support** | No Mica or tall title bar, no Segoe UI Variable or Segoe Fluent Icons out of the box, different caption buttons: a second look to design and test, for an operating system that is out of support |
| **x64 only, run under emulation on ARM** | Works, but slower and heavier on battery, and the owner asked for ARM; the ARM64 virtual machine on the owner's Mac makes ARM64 the best-tested build anyway |

## Consequences

- Two builds of everything: CI builds and tests both; releases publish both;
  the manual smoke test of a release runs on both (ARM64 natively in the
  virtual machine, x64 on CI and on any x64 PC, or under emulation).
- Self-contained packaging makes the installer larger (budget: 80 MB per
  architecture, PRD §7.1) and means a .NET or Windows App SDK security fix
  needs an app release.
- Per-user install: each Windows user installs their own copy; no machine-wide
  deployment. Fine for personal use.
- Unpackaged means no package identity: any future API that requires it
  (widgets, share target, some background tasks) is unavailable without a
  packaging change. None is in scope.
- The update feed lives on GitHub Releases, so a release must not be published
  until all four channel files and both installers are attached; the release
  workflow creates a draft, as on macOS.
- `winget` (PRD W-DST-5) can point at the same installers later.
