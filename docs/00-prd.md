# 00. Product requirements — RutaWave for Windows

Status: draft 1, 2026-12-26. Owner: Oleksii Kruhlyk.

This document says **what** the Windows version is, **for whom** and **why**, and
what "done" means for each release. The other documents say **how**:
[01](01-porting-map.md) the map from every macOS technique to its Windows
counterpart, [02](02-roadmap.md) stages and backlog rows, [adr/](adr/README.md)
the decisions. When this file and one of them disagree on scope, this file
wins; on implementation detail, they win.

Labels: **[decision]** — a product choice made for the Windows version;
**[same]** — unchanged from RutaWave for macOS; **[adapted]** — the macOS
behaviour translated to a Windows convention; **[verify]** — a claim that a
spike in the roadmap has to confirm on a real Windows machine.

---

## 1. What this is

RutaWave for Windows is a **port of RutaWave for macOS 1.0.0**, not a new
product. The reference is the macOS repository
[`AratKruglik/ruta-wave`](https://github.com/AratKruglik/ruta-wave) at commit
`d267d5cfb6a0cdecd87904efbd2851ae6d127832` (2026-12-26). Its
[PRD](https://github.com/AratKruglik/ruta-wave/blob/d267d5c/docs/00-prd.md)
stays the source of product intent; this file records only what is the same,
what changes on Windows, and why.

| | |
|---|---|
| Name | **RutaWave** **[same]**. The name, the logo and the app icon are the ones of the macOS app (owner's decision, 2026-12-26). Identifiers stay lower case (`rutawave`). |
| Subtitle (installer, README, About, GitHub description) | *A native YouTube Music client for Windows* |
| One-liner | YouTube Music as a real Windows app: a native WinUI interface, media keys, a notification-area player — no Electron. |
| Disclaimer (README, About) | *RutaWave is an independent project and is not affiliated with, endorsed or sponsored by Google or YouTube.* **[same]** |
| Repository | `git@github.com:AratKruglik/ruta-wave-win.git` |

**Identifiers** **[decision]**:

| What | Value |
|---|---|
| Product and executable | `RutaWave` / `RutaWave.exe` |
| Application User Model ID | `dev.kruhlyk.rutawave` |
| .NET root namespace | `RutaWave` |
| Per-user data folder | `%LOCALAPPDATA%\RutaWave` |
| URL scheme | `rutawave://` **[same]** |
| Installer | `RutaWave-<version>-win-x64-Setup.exe`, `RutaWave-<version>-win-arm64-Setup.exe` |

"YouTube", "YT" and "YouTube Music" are Google trademarks. They appear only in
the descriptive subtitle, never in the name, icon or identifiers **[same]**.

---

## 2. Problem

YouTube Music has no native Windows app either. People listen in a browser
tab, an installed web app (PWA) or an Electron wrapper. All of them:

- feel like a web page: no native window chrome, keyboard model, Narrator
  support or system look;
- are lost among browser tabs, so media keys and the system media flyout work
  unreliably;
- with the wrapper, add extras as page injections that break when the site
  changes.

The macOS app already solved this for the Mac. Windows users of the same
circle have nothing equivalent.

## 3. Product goal

Everything RutaWave 1.0.0 does on a Mac, on Windows 11, **looking and behaving
as close to the macOS app as Windows allows** — the same layout, colours,
sizes, motion and flows — while every place where the platform has its own
convention (window chrome, notification area, system media controls, keyboard
modifiers, installer) follows Windows.

### 3.1. Goals

| # | Goal | How we know |
|---|---|---|
| G1 | Feature parity with macOS 1.0.0 | Every requirement of §5 marked **P0**/**P1** ships; the parity checklist of release 1.0.0 passes |
| G2 | Visual parity | Side-by-side screenshots of each screen of [01 §9](01-porting-map.md#9-screens) differ only where 01 lists a deliberate adaptation |
| G3 | Native Windows feel | Title bar, snap layouts, system media flyout, media keys, notification area, taskbar, Narrator and high contrast work as in a first-party app |
| G4 | x64 and ARM64 from the first beta | Both installers are built, tested in CI and smoke-tested by hand for every release |
| G5 | No bundled browser, no web UI | The only web content is the hidden player and the sign-in page, both in the system WebView2 Runtime |
| G6 | Works with or without an account | Guest mode covers browse, search and play **[same]** |

### 3.2. Non-goals

Inherited from the macOS product **[same]**: downloading tracks or caching
audio; ad or analytics blocking; direct audio streams (audio stays in the
site's player); third-party plugins; user themes; a light theme (dark only);
several Google accounts at once; user uploads and profiles; music video mode;
equaliser, crossfade, visualiser, output-device picker.

Specific to Windows **[decision]**:

- **Windows 10** and Windows 11 before 22H2. Windows 10 is out of support and
  lacks the materials the design depends on ([ADR 0006](adr/0006-packaging-updates-and-targets.md)).
- **Microsoft Store** distribution, for the reason the Mac App Store was ruled
  out: the store's policies and the terms of the service the app is a client
  for.
- **Sharing code with the macOS app.** The two apps share documents, fixtures,
  `bridge.js` and behaviour, not a build ([ADR 0003](adr/0003-solution-structure-and-porting-rules.md)).
- **32-bit x86.**
- Opening `.webloc` files (a macOS file type).
- Features the macOS app plans after 1.0.0 (scrobbling, global hotkeys,
  playback tweaks, Discord). They are ported after they ship on macOS.

---

## 4. Users

| Persona | Who | What matters to them |
|---|---|---|
| **P1. Premium listener** (primary) | Windows 11 user with YouTube Music Premium, listens while working | No ads, media keys, system media flyout, low memory, library at hand |
| **P2. Free listener** | Signed in, no Premium | Same as P1; accepts the ads YouTube serves |
| **P3. Guest** | Not signed in, or trying the app | Browse, search and play without giving the app a Google account |
| **P4. Mixed-platform listener** | Uses RutaWave on a Mac and has a Windows PC | The same app, in the same place, with the same shortcuts where possible |

Primary platform: Windows 11 22H2 or later, x64 and ARM64. Distribution is an
installer from GitHub Releases for personal use and a small circle **[same
intent as the DMG]**.

---

## 5. Functional requirements

Priority: **P0** — the first Windows beta (0.1.0) cannot ship without it;
**P1** — required for parity (1.0.0); **P2** — after parity.
"macOS" is the requirement ID in the macOS PRD §5; "Map" points to the section
of [01](01-porting-map.md) that says how it is done on Windows; "Row" is the
backlog row of [02](02-roadmap.md).

### 5.1. Session and accounts

| ID | Requirement | Pri | macOS | Row |
|---|---|---|---|---|
| W-AUTH-1 | The app starts in guest mode with no sign-in step; browse, search and playback work without an account | P0 | F-AUTH-1 | 1.4 |
| W-AUTH-2 | Sign in on Google's own page inside the app (WebView2); the password never passes through app code | P0 | F-AUTH-2 | 1.3 |
| W-AUTH-3 | The session survives a relaunch; it is stored encrypted for the current Windows user | P0 | F-AUTH-3 | 1.3 |
| W-AUTH-4 | One Google account; brand accounts (channels) of that account can be selected | P1 | (code) | 4.4 |
| W-AUTH-5 | Sign out clears the session on this PC (session file and WebView2 profile data) and returns to guest mode | P0 | F-AUTH-5 | 1.3 |
| W-AUTH-6 | Account-only actions stay visible for guests and explain "Sign in to …" with a Sign in button | P0 | F-AUTH-6 | 4.4, 4.11 |
| W-AUTH-7 | An expired session leads to a clear re-sign-in, not empty screens | P0 | F-AUTH-7 | 1.4, 4.4 |

### 5.2. Browse and discovery

| ID | Requirement | Pri | macOS | Row |
|---|---|---|---|---|
| W-BRW-1 | Home: mood chips and horizontal shelves, paged | P0 | F-BRW-1 | 4.7 |
| W-BRW-2 | Explore: New releases, Charts with a country picker, Moods & genres | P1 | F-BRW-2 | 4.7 |
| W-BRW-3 | Album, artist (Subscribe, Radio), playlist pages; long playlists paged; in-page filter | P0 | F-BRW-3 | 4.9 |
| W-BRW-4 | "More" lists for every shelf | P1 | F-BRW-4 | 4.7 |
| W-BRW-5 | Podcasts: sidebar page (saved shows, Episodes for Later, channels), show page, channel page, search filters, podcast cards | P1 | F-BRW-5 | 4.14 |

### 5.3. Search

| ID | Requirement | Pri | macOS | Row |
|---|---|---|---|---|
| W-SRC-1 | Search field in the title bar, Ctrl+F / Ctrl+L, suggestions while typing | P0 | F-SRC-1 | 4.8 |
| W-SRC-2 | Results page with filters, a top result and per-type sections | P0 | F-SRC-2 | 4.8 |
| W-SRC-3 | Search history in the dropdown with delete (signed in) | P1 | F-SRC-3 | 4.8 |

### 5.4. Library (signed in)

| ID | Requirement | Pri | macOS | Row |
|---|---|---|---|---|
| W-LIB-1 | Playlists, songs, albums, artists, subscriptions, liked music; filter and sort | P0 | F-LIB-1 | 4.10 |
| W-LIB-2 | Sidebar list of own and saved playlists; New playlist (Ctrl+N) | P0 | F-LIB-2 | 4.10 |
| W-LIB-3 | Like / dislike, save to library, add to playlist, edit own playlist | P0 | F-LIB-3 | 4.11 |
| W-LIB-4 | History page with removal from history | P1 | F-LIB-4 | 4.10 |

### 5.5. Playback

| ID | Requirement | Pri | macOS | Row |
|---|---|---|---|---|
| W-PLY-1 | Everything the site plays plays here, including Premium quality and, for free accounts and guests, the ads YouTube serves | P0 | F-PLY-1 | 3.3 |
| W-PLY-2 | Player bar: artwork, title, artist, play/pause, previous/next, seek, volume, like/dislike, shuffle, repeat | P0 | F-PLY-2 | 4.5 |
| W-PLY-3 | Audio continues with the window minimized, hidden in the notification area, on another virtual desktop, and with the PC locked | P0 | F-PLY-3 | 3.3 |
| W-PLY-4 | Up next queue: view, jump, reorder by drag, remove, play next / add to queue, radio chips, save queue as playlist | P0 | F-PLY-4 | 4.12 |
| W-PLY-5 | Player page with Up next, Lyrics (plain, timed, karaoke) and Related tabs | P1 | F-PLY-5 | 4.12, 4.13 |
| W-PLY-6 | A WebView2 process crash or a stalled player recovers by itself and returns to the same track and position | P0 | F-PLY-7 | 3.2, 3.3 |
| W-PLY-7 | Pause during calls, resume after the call, with an exception list of apps | P1 | (docs/13) | 5.5 |

### 5.6. Windows integration

This section replaces "macOS integration". Each row names the macOS feature it
stands for.

| ID | Requirement | Pri | Stands for (macOS) | Row |
|---|---|---|---|---|
| W-WIN-1 | The track shows in the **system media flyout** and on the lock screen; hardware **media keys** and headset buttons control it | P0 | F-MAC-1 Now Playing, media keys | 5.1 |
| W-WIN-2 | Every command of the macOS menu bar is reachable by a **keyboard shortcut** and from a menu in the window; the map is [01 §7](01-porting-map.md#7-keyboard) | P0 | F-MAC-2 app menu | 4.16 |
| W-WIN-3 | Optional **notification-area icon** with the current track, playback commands and click-to-play | P1 | F-MAC-3 menu bar item | 5.2 |
| W-WIN-4 | **Taskbar thumbnail buttons**: previous, play/pause, next | P1 | F-MAC-4 Dock menu | 5.2 |
| W-WIN-5 | With the notification-area icon on, closing the window keeps the app playing there; with it off, closing the window quits | P1 | "Hide the Dock icon", playing with the window closed | 5.2 |
| W-WIN-6 | Track-change **notifications** (can be turned off), not shown while the app is in front | P1 | F-MAC-4 notifications | 6.1 |
| W-WIN-7 | Settings: General (incl. app language), Playback, Extras, Updates, Shortcuts, Account | P0 | F-MAC-5 | 5.3 |
| W-WIN-8 | Resume on start: last track and position, paused | P1 | F-MAC-6 | 5.3 |
| W-WIN-9 | Start with Windows, keep the window on top, start page | P1 | F-MAC-7 | 5.3 |
| W-WIN-10 | Mini player window, always on top | P1 | F-MAC-8 | 5.4 |
| W-WIN-11 | Full Screen Player (F11) | P1 | View ▸ Full Screen Player | 5.4 |
| W-WIN-12 | Opening `rutawave://` links, and `music.youtube.com/…` links passed on the command line | P1 | F-MAC-9 | 5.4 |
| W-WIN-13 | One running instance; a second launch brings the first to the front and passes its link | P0 | (implicit on macOS) | 5.2 |
| W-WIN-14 | The window supports snap layouts, per-monitor DPI and remembers its size and position | P0 | (system window restoration) | 4.4 |

### 5.7. Cross-cutting UX

| ID | Requirement | Pri | macOS | Row |
|---|---|---|---|---|
| W-UX-1 | Loading skeletons, empty states, page / inline / action errors with Retry | P0 | F-UX-1 | 4.6, 4.16 |
| W-UX-2 | Offline banner; retries resume when the network returns | P1 | F-UX-2 | 4.16 |
| W-UX-3 | Toasts with Undo for reversible changes; Ctrl+Z undoes the last one | P1 | F-UX-3 | 4.11 |
| W-UX-4 | Context menus with one shared action set; multi-select; drag and drop to playlists and the queue | P1 | F-UX-4 | 4.11 |
| W-UX-5 | Navigation state, sidebar, volume, repeat, shuffle remembered between launches | P1 | F-UX-5 | 4.4, 5.3 |
| W-UX-6 | The interface takes its colours from the artwork of the current track (can be turned off) | P1 | (README) | 4.15 |

### 5.8. Distribution

| ID | Requirement | Pri | macOS | Row |
|---|---|---|---|---|
| W-DST-1 | One command builds the x64 and ARM64 installers | P0 | F-DST-1 | 7.1 |
| W-DST-2 | README: install, SmartScreen note while builds are unsigned, disclaimer, limitations | P0 | F-DST-2 | 7.3 |
| W-DST-3 | Auto-update with stable and beta channels | P1 | F-DST-3 | 7.2 |
| W-DST-4 | Signed installers and binaries | P1 | Developer ID + notarisation | 7.3 |
| W-DST-5 | `winget` package | P2 | Homebrew (#193) | later |

### 5.9. Plugins

Built in, switched on and off in Settings without a relaunch **[same]**.

| ID | Requirement | Pri | Row |
|---|---|---|---|
| W-PLG-1 | Plugin infrastructure, toggles in Settings ▸ Extras | P1 | 6.1 |
| W-PLG-2 | Notifications plugin (W-WIN-6) | P1 | 6.1 |
| W-PLG-3 | Karaoke lyrics toggle (a preference, as in the macOS code) | P1 | 4.13 |

---

## 6. Key user flows

The six flows of the macOS PRD §6, restated for Windows. They are the manual
acceptance script of every release.

1. **First launch as a guest.** Run the installer → the app opens on Home with
   no sign-in → search a song → play → media keys and the media flyout work.
2. **Sign in.** Sign in button → Google's page in a dialog → back on Home with
   the account's recommendations, library in the sidebar, playback not
   interrupted.
3. **Daily listening.** Start with Windows → resume the last track paused →
   Space or a media key to play → control from the notification area, the
   taskbar thumbnail or the media flyout while the window is closed.
4. **Build a playlist.** Search → select several rows → drag to a sidebar
   playlist → toast with Undo.
5. **Queue work.** Play an album → open the player page → reorder Up next,
   remove a track, "Play next" from a context menu elsewhere, save the queue
   as a playlist.
6. **Recover.** Network drops → offline banner → network returns → pages and
   the player continue without a relaunch.

---

## 7. Non-functional requirements

### 7.1. Performance and resources

Targets are **provisional**: WebView2 runs more processes than WKWebView, so
the numbers are fixed after the playback spike (row 3.3) measures them.
Reference hardware: a mid-range x64 laptop and a Snapdragon X laptop.

| Metric | Provisional target | How measured |
|---|---|---|
| Cold start to interactive Home (signed in) | ≤ 3 s | stopwatch log from process start to first page render |
| Track start after click | ≤ 1.5 s on a normal connection | log timestamps `load` → `songChanged` |
| Memory while playing, main window open | ≤ 500 MB total (app + WebView2 processes) | Task Manager, 30 min session |
| Memory, window closed, playing from the notification area | ≤ 350 MB | same |
| CPU while playing audio, window hidden | ≤ 3 % average | same |
| Scrolling shelves and long playlists | no visible stutter at 60 fps | by eye and the frame-rate overlay |
| Installer size | ≤ 80 MB per architecture | release artefact |

Measured on 2 January 2027 on hosted 4-core virtual machines without a GPU, as
a guest, one track on repeat. It was a Debug build with the player debug window
open. Memory is the working set of the app and its WebView2 processes (9 in
all) at the end of the run; CPU is the average share of all cores.

| State | Time | x64 memory | x64 CPU | ARM64 memory | ARM64 CPU |
|---|---|---|---|---|---|
| Main window open | 30 min | 452 MB | 3.35 % | 499 MB | 3.29 % |
| Main window hidden | 30 min | 496 MB | 2.56 % | 439 MB | 4.34 % |
| Main window minimised | 10 min | 435 MB | 3.13 % | 505 MB | 3.18 % |
| PC locked | 11 min | 419 MB | 3.86 % | not proven | not proven |

With the window open, memory is within its target. With it hidden, memory is
above 350 MB on both machines, and CPU is above 3 % on ARM64. The targets stay
provisional until a Release build is measured on the reference hardware.

The player's position kept moving through each run in the table; nobody
listened to the sound. After a killed renderer the same track was playing again
after 1.4 s (x64) and 1.5 s (ARM64), at the same position. Still to be checked:
another virtual desktop, the next track starting by itself, a signed-in account.

### 7.2. Reliability **[same]**

- Unknown blocks in InnerTube responses are skipped and logged; a screen never
  fails completely because of one unknown shelf.
- A WebView2 crash or a stalled player recovers within 10 s to the same track
  and position.
- One hour of continuous playback with the window hidden has no stops caused
  by the app.

### 7.3. Security and privacy

- The Google password never touches app code; sign-in happens on Google's page.
- Session cookies live only in the DPAPI-protected session file and the
  WebView2 profile; never in logs, fixtures, crash reports or the settings
  file ([ADR 0004](adr/0004-session-and-settings-storage.md)).
- The app sends data only to Google (YouTube Music) and to the update feed. No
  analytics or telemetry of our own.
- The player and sign-in web views navigate only to an allow-list of hosts;
  messages from the page are accepted only from `https://music.youtube.com`.
- Links (`rutawave://`, command-line URLs) are untrusted input.
- Release binaries and installers are signed once the signing decision is made
  (row 7.3).

### 7.4. Accessibility

Narrator names for every control, keyboard-only use of every flow in §6,
correct focus order, hover-only actions reachable from menus. The app honours
the Windows settings **Animation effects**, **Transparency effects**,
**Contrast themes** and **Text size** as the macOS app honours Reduce Motion,
Reduce Transparency, Increase Contrast and the text size
([01 §8](01-porting-map.md#8-accessibility-and-localisation)).

### 7.5. Localisation **[same]**

English and Ukrainian, generated from the macOS String Catalog so the two apps
never drift. By default the app follows the Windows display language;
Settings ▸ General lets the user pick System, English or Українська; the
choice applies after a relaunch, and the app offers to relaunch. Content from
YouTube is requested in the same language.

### 7.6. Compatibility **[decision]**

Windows 11 22H2 (build 22621) or later; x64 and ARM64, each with a native
build. The WebView2 Evergreen Runtime, which Windows 11 includes, is required.

---

## 8. Releases

| Release | Content | Exit criteria |
|---|---|---|
| **0.1.0-beta** — first Windows beta | Stages 0–5 and 7 of [02](02-roadmap.md): all P0 | Flows 1–6 of §6 pass by hand on x64 and ARM64; the installer works on a clean user account |
| **0.1.x** | Remaining P1, fixes from daily use | — |
| **1.0.0** — parity | Everything macOS 1.0.0 does | The parity checklist issue passes; a beta-to-stable update is proven; §7.1 budgets are fixed and met |
| **Later** | `winget`; whatever macOS ships after 1.0.0 | by decision |

Versions are independent of the macOS app's versions; the Windows README
states which macOS version each release matches.

---

## 9. Success measures

| Measure | Target |
|---|---|
| The browser tab with music.youtube.com is no longer opened on the Windows PC | after 0.1.0, for two weeks of daily use |
| Crashes and stuck playback | none in a week of daily use |
| A parser fix made in the macOS app reaches Windows | within one release, by porting the same fixture and test |
| Visual differences from the macOS app that 01 does not list | none |

---

## 10. Risks and open questions

| # | Risk or question | Why it matters | Where it is settled |
|---|---|---|---|
| R1 | Google refuses sign-in inside WebView2 ("this browser or app may not be secure") | Without a session there is no library; it was the first go/no-go on macOS too | Row 1.3, decision point |
| R2 | A hidden WebView2 gets throttled or stops audio when the window is hidden or the PC is locked | W-PLY-3 is P0 | Row 3.3, decision point |
| R3 | Chromium publishes its own media session to Windows, so the track shows twice or under the wrong app name | W-WIN-1 | Row 5.1, decision point; [ADR 0005](adr/0005-system-media-controls.md) |
| R4 | Development needs a Windows machine; the owner works on a Mac | The WinUI app builds only on Windows | [ADR 0003](adr/0003-solution-structure-and-porting-rules.md): platform-neutral libraries build and test on macOS; CI builds the app; a Windows 11 ARM64 virtual machine is the test device |
| R5 | No code-signing certificate | SmartScreen warns on every unsigned download | Row 7.3, owner's decision |
| R6 | YouTube changes InnerTube or the site player | Same as macOS; now two apps to fix | Shared fixtures and one `bridge.js` keep the fix identical in both |
| R7 | Detecting "another app is recording from the microphone" without opening the microphone | W-PLY-7 | Row 5.5, decision point |
| R8 | WinUI 3 cannot reproduce Liquid Glass | G2 | [ADR 0007](adr/0007-visual-language-on-windows.md) names the substitute per surface |
| Q1 | Does the Windows app get its own page on `rutawave.kruhlyk.pro`? | Download link, update feed host | Open; the first beta uses GitHub Releases |
| Q2 | Trademark and terms-of-service position | Same as macOS: personal use, own name and icon, disclaimer | Inherited from the macOS docs/05 |

---

## 11. Change log

| Date | Change |
|---|---|
| 2026-12-26 | Draft 1. Port of RutaWave for macOS 1.0.0 (`d267d5c`). Name and logo unchanged. Stack: C# and WinUI 3. Targets: Windows 11 22H2+, x64 and ARM64 |
