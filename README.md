<p align="center">
  <img src="docs/assets/banner.png" alt="RutaWave — a native YouTube Music client for Windows" width="100%">
</p>

<p align="center">
  <img src="https://img.shields.io/badge/status-planning-E8253F" alt="Status: planning">
  <img src="https://img.shields.io/badge/Windows-11%2022H2%2B-111" alt="Windows 11 22H2+">
  <img src="https://img.shields.io/badge/x64%20%C2%B7%20ARM64-111" alt="x64 and ARM64">
  <img src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white" alt=".NET 10">
  <img src="https://img.shields.io/badge/WinUI-3-0078D4" alt="WinUI 3">
</p>

<p align="center">
  <b>YouTube Music as a real Windows app: a native WinUI interface, media keys, a notification-area player and no Electron.</b>
</p>

---

This is the Windows version of [RutaWave](https://github.com/AratKruglik/ruta-wave), the native YouTube Music client for macOS. Same name, same icon, same interface — on Windows 11, for x64 and ARM64.

> **Status: planning.** There is nothing to install yet. The repository holds the product requirements, the porting map, the decision records and the backlog. Development follows the [roadmap](docs/02-roadmap.md).

---

## What it will be

Everything RutaWave 1.0.0 does on a Mac:

- **Listening.** Player bar with seek, volume, like, shuffle and repeat; a player page with the *Up next* queue, lyrics and *Related*; queue editing, radio chips, *Save queue as playlist*.
- **Discovery.** Home with mood chips and shelves; Explore with new releases, charts and moods; artist, album and playlist pages; search with suggestions and filters.
- **Library.** Playlists, songs, albums, artists, subscriptions, liked music and listening history.
- **Podcasts.** Saved shows, *Episodes for Later* and the channels you follow.
- **Built for Windows.** The track in the system media flyout and on the lock screen; media keys and headset buttons; an optional notification-area icon; taskbar thumbnail buttons; a mini player; start with Windows; `rutawave://` links.
- **The look of the macOS app.** Dark, with colours taken from the artwork of the current track, floating translucent bars and the same layout, down to the spacing.
- **Guest mode.** Browse, search and play without signing in.
- **English and Ukrainian.**

What it will not do is the same list as on macOS: no downloads or offline audio, no ad blocking, no store distribution.

## How it works

The design is the macOS app's, on Windows parts:

```
┌──────────────────────── RutaWave.exe (WinUI 3) ────────────────────────────┐
│  Shell · Home · Explore · Search · Library · Podcasts · Player · Settings  │
│        │                          │                          │              │
│   InnerTube  ◄── cookies ──  Auth (DPAPI file)         PlayerEngine         │
│   (browse, search, library,                            hidden WebView2      │
│    likes, queue — JSON API)                            + JS bridge          │
│        │                                                     │              │
│   SystemKit: media controls · notifications · calls · network               │
│   Plugins:   notifications                                                  │
└─────────────────────────────────────────────────────────────────────────────┘
```

- **No bundled browser.** Playback runs in one hidden WebView2 — the runtime Windows 11 already has — holding the site's own player, so your account, Premium quality and the full catalogue work as on the website.
- **Native interface.** Every screen is WinUI 3; no web UI.
- **Sign-in on Google's own page.** Your password never passes through RutaWave's code.

| Module | Role |
|---|---|
| `RutaWave.App` | The WinUI 3 interface, the Windows adapters and the composition root |
| `RutaWave.Presentation` | Screen view models, navigation, links, toasts |
| `RutaWave.Music` | The domain: catalogue, playback rules, library, lyrics |
| `RutaWave.InnerTube` | Client for the `music.youtube.com` InnerTube API and its parsers |
| `RutaWave.Auth` | Session state and sign-in rules |
| `RutaWave.PlayerEngine` | The player's command and event bridge, crash recovery |
| `RutaWave.SystemKit` | Now-playing and notification rules, call detection |
| `RutaWave.Plugins` | Plugin registry and the built-in plugins |
| `RutaWave.AppSettings` | User preferences |

Everything except `RutaWave.App` is platform-neutral .NET, so it builds and its tests run on macOS and Linux too.

## Stack

C# on .NET 10, WinUI 3 (Windows App SDK), WebView2, Velopack for the installer and updates. Windows 11 22H2 or later, x64 and ARM64. The reasons are in the [decision records](docs/adr/README.md).

## Documents

| | |
|---|---|
| [Product requirements](docs/00-prd.md) | What the Windows version is and what each release contains |
| [Porting map](docs/01-porting-map.md) | Every macOS interface decision and platform service, and its Windows counterpart |
| [Roadmap and backlog](docs/02-roadmap.md) | Stages, rows, order |
| [Decision records](docs/adr/README.md) | Stack, playback, storage, media controls, packaging, visual language |
| [Working on an issue](docs/README.md#working-on-an-issue) | How the backlog issues are meant to be carried out, by people and by AI agents |

The backlog is in the [issues](https://github.com/AratKruglik/ruta-wave-win/issues); the ordered list is [#44](https://github.com/AratKruglik/ruta-wave-win/issues/44).

## License

MIT, as for the macOS app; the `LICENSE` file arrives with the project skeleton. RutaWave is provided as is, without warranty of any kind.

## Disclaimer

*RutaWave is an independent project and is not affiliated with, endorsed or sponsored by Google or YouTube.* "YouTube" and "YouTube Music" are trademarks of Google LLC and appear here only to describe what the app works with.

<p align="center"><sub>Made in Ukraine 🇺🇦</sub></p>
