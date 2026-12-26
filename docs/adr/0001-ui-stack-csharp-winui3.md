# ADR 0001. C# and WinUI 3 for the interface

Status: accepted, 2026-12-26.

## Context

RutaWave for macOS is a SwiftUI app. Its whole pitch is "a native app, no
Electron": native window chrome, materials, keyboard model and assistive-tech
support, with the only web content being a hidden player. The Windows version
has to keep that pitch and reproduce the macOS interface as closely as Windows
allows ([PRD](../00-prd.md) G2, G3, G5).

What the stack has to provide, from the inventory in
[01](../01-porting-map.md):

- Windows 11 materials (Desktop Acrylic behind the window, in-app Acrylic on
  floating bars) and a custom title bar with snap layouts;
- WebView2, used twice: a hidden player and a sign-in page;
- native builds for **x64 and ARM64**;
- virtualised lists and grids with built-in multi-selection, reorder and drag
  and drop;
- UI Automation (Narrator), contrast themes, text scaling;
- access to Win32 and WinRT for media controls, the notification area, the
  taskbar, notifications, audio sessions;
- a language that AI coding agents write reliably, since the backlog is built
  for them.

The owner proposed C# with WinUI 3.

## Decision

**C# on .NET 10 (LTS) with WinUI 3 from the Windows App SDK 2.x.**

- UI in XAML, view models with `CommunityToolkit.Mvvm`.
- Controls the framework lacks come from the Windows Community Toolkit
  (`Segmented`, `SettingsCard`), nothing else.
- Win32 and COM calls through source-generated P/Invoke (`CsWin32`).
- Trimming and ReadyToRun from the first release; Native AOT is tried once the
  app works, not planned around.

Versions at the time of writing: Windows App SDK 2.7.0 (stable, 2026-11-18),
.NET SDK 10.0. Row 0.2 pins the exact versions and confirms that this Windows
App SDK release supports .NET 10.

## Alternatives

| Option | Why not |
|---|---|
| **C# + WPF** (.NET 10, Fluent theme) | Mature and fast to build, but the Windows 11 materials, the title bar control and composition animations are bolted on, not native. The result would look like a themed WPF app, which fails G2 |
| **C++/WinRT + WinUI 3** | The same UI framework with the best start-up time and memory, but much slower to write, and AI agents make more mistakes in it. The app is I/O-bound (JSON and a web view); C++ buys nothing the user would notice |
| **Avalonia** | Draws its own controls. Good performance and a future Linux port, but no real Windows materials, system flyouts or system text rendering, and "cross-platform" is not a goal: the Mac already has a native app |
| **.NET MAUI / Uno Platform** | Abstractions over WinUI for platforms we do not target; they add a layer and remove nothing |
| **Tauri, Electron, React Native for Windows** | A web or JavaScript UI is exactly what the product exists to avoid (G5) |
| **Swift on Windows with WinRT bindings** | Would let the Swift domain and InnerTube packages (about 4,300 lines) compile as they are. But the UI, which is two thirds of the code, still has to be rewritten; the Swift-for-Windows tooling for WinUI is immature; and debugging two unfamiliar layers at once is the opposite of a low-risk port |
| **Rust with `windows-rs`** | No XAML tooling worth the name; UI work would dominate |

## Consequences

**What we get**

- Each macOS UI technique has a direct counterpart; the full table is 01.
- `ListView` gives extended selection, keyboard handling, reorder and
  virtualisation that the macOS app had to write by hand
  (`TrackSelection.swift`, 300 lines).
- One code base builds for x64 and ARM64.
- Everything except the views and the Windows adapters is plain .NET and
  builds and tests on macOS and Linux
  ([ADR 0003](0003-solution-structure-and-porting-rules.md)).

**What it costs**

- **The app builds and runs only on Windows.** The owner works on a Mac, so a
  Windows 11 ARM64 virtual machine and Windows CI runners are part of the
  setup (row 0.3).
- No visual designer and slow XAML compile; UI work is edit, build, look.
- WinUI 3 has no notification-area icon and no taskbar thumbnail API. Both are
  Win32 calls (row 5.2).
- Start-up time and memory of a .NET WinUI app are worse than a SwiftUI app's.
  The budgets in PRD §7.1 are provisional until measured (row 3.3).
- The Windows App SDK is shipped inside the app (self-contained), which adds
  to the installer size ([ADR 0006](0006-packaging-updates-and-targets.md)).
- WinUI 3 has rough edges (focus handling in flyouts, title bar input
  regions). Where a system control fights the design, the rule of 01 §1
  applies: restyle first, replace only when restyling cannot do it.
