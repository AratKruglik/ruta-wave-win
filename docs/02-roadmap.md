# 02. Roadmap and backlog

Eight stages. After each one the app, or a test window of it, launches and
does something useful. There are deliberately no day estimates: stages 1, 3
and 5 contain unknowns the rest depends on.

The order is by risk, as it was for the macOS app: first whatever could stop
the project (sign-in → data → audio), then the interface, then system
integration, and the installer last. Unlike the macOS project, the data layer
is not a risk here: it is a port of code that works, with its tests.

Every backlog row is one GitHub issue and one pull request:
`feature/<name>` from `develop`, pull request into `develop`. Releases go
through `release/<version>` into `main`, with a back-merge into `develop`.
How to work on a row: [README](README.md#working-on-an-issue).

Legend: ⛔ — decision point: a manual check on a real Windows machine, or a
decision by the owner, that can change the plan; **any OS** — the row is
platform-neutral and is built and tested with `dotnet test` on macOS, Linux or
Windows; **Windows** — the row needs a Windows machine to build or to check.

Milestones: [0.1.0 — first Windows beta](https://github.com/AratKruglik/ruta-wave-win/milestone/1),
[1.0.0 — parity with macOS 1.0.0](https://github.com/AratKruglik/ruta-wave-win/milestone/2),
[Later](https://github.com/AratKruglik/ruta-wave-win/milestone/3).
The ordered list of every row is the tracking issue
[#44](https://github.com/AratKruglik/ruta-wave-win/issues/44).

---

## Stage 0. Preparation

Goal: a repository where an agent on any OS can build and test the libraries,
and CI proves the Windows app builds for x64 and ARM64.

| ID | Issue | Branch | What | Depends on | Where |
|---|---|---|---|---|---|
| [x] 0.1 | — | `develop` | Repository, remote, documents (this folder), labels and milestones | — | done by hand |
| [ ] 0.2 | [#1](https://github.com/AratKruglik/ruta-wave-win/issues/1) | `feature/solution-skeleton` | `RutaWave.slnx`, the libraries of [ADR 0003](adr/0003-solution-structure-and-porting-rules.md) with empty test projects, a WinUI 3 app that opens an empty dark window, build conventions, `CLAUDE.md`, `LICENSE` | 0.1 | any OS + Windows |
| [ ] 0.3 ⛔ | [#2](https://github.com/AratKruglik/ruta-wave-win/issues/2) | `feature/ci` | GitHub Actions: neutral tests on Linux; build and tests on Windows x64 and Windows ARM64. Owner: a Windows 11 ARM64 virtual machine as the test device | 0.2 | Windows |
| [ ] 0.4 | [#3](https://github.com/AratKruglik/ruta-wave-win/issues/3) | `feature/app-icon` | The macOS icon as `.ico` and PNG assets; Application User Model ID; version from the tag | 0.2 | any OS + Windows |

**Done when:** `dotnet test` passes on a Mac for every neutral project; CI is
green on Linux, Windows x64 and Windows ARM64; the app opens a dark window
titled RutaWave with its icon on both architectures.

**Decision point 0.3:** if GitHub has no hosted Windows ARM64 runner for this
repository, ARM64 is cross-built on the x64 runner and tested by hand in the
virtual machine.

---

## Stage 1. Sign-in and session

Goal: prove that Google sign-in works in WebView2, and have the first signed
API call. If sign-in does not work, the plan is revised before more is built.

| ID | Issue | Branch | What | Depends on | Where |
|---|---|---|---|---|---|
| [ ] 1.1 | [#4](https://github.com/AratKruglik/ruta-wave-win/issues/4) | `feature/music-kernel-catalog` | `RutaWave.Music`: SharedKernel (ids, credentials, failures) and Catalog (value types, repository port) | 0.2 | any OS |
| [ ] 1.2 | [#5](https://github.com/AratKruglik/ruta-wave-win/issues/5) | `feature/auth-core` | `RutaWave.Auth`: `AuthSession` state machine, cookie serialisation, sign-in rules, supported-domains list, with the ported tests | 1.1 | any OS |
| [ ] 1.3 ⛔ | [#6](https://github.com/AratKruglik/ruta-wave-win/issues/6) | `feature/signin-webview2` | Sign-in dialog on WebView2, cookie capture, DPAPI session store, sign-out. **Go / no-go:** Google accepts WebView2 | 1.2, 0.3 | Windows |
| [ ] 1.4 | [#7](https://github.com/AratKruglik/ruta-wave-win/issues/7) | `feature/innertube-core` | `RutaWave.InnerTube` core: request building, `SAPISIDHASH`, transport, retries, errors, client version, guest visitor, account menu and switcher | 1.1, 1.2 | any OS |

**Done when:** after signing in and relaunching, a debug screen shows the
account name without signing in again; after "Sign out" the app is a guest; a
guest can fetch Home.

**Decision point 1.3:** if Google blocks sign-in in WebView2 with the runtime's
user agent, try the plain Chrome agent ([ADR 0004](adr/0004-session-and-settings-storage.md));
if that fails too, stop and choose a fallback before going further.

---

## Stage 2. InnerTube client

Goal: every API call and parser of the macOS app, passing the same tests on
the same fixtures.

| ID | Issue | Branch | What | Depends on | Where |
|---|---|---|---|---|---|
| [ ] 2.1 | [#8](https://github.com/AratKruglik/ruta-wave-win/issues/8) | `feature/innertube-browse-search` | Fixtures, renderer-walking helpers, item parser, continuations; home, explore, charts, search, suggestions | 1.4 | any OS |
| [ ] 2.2 | [#9](https://github.com/AratKruglik/ruta-wave-win/issues/9) | `feature/innertube-entities` | Album, artist, playlist, podcast, library sections, sidebar playlists, history, Episodes for Later, podcast channels | 2.1 | any OS |
| [ ] 2.3 | [#10](https://github.com/AratKruglik/ruta-wave-win/issues/10) | `feature/innertube-watch-lyrics` | `next` (queue, radio, tabs), plain lyrics, timed lyrics through the mobile client | 2.1 | any OS |
| [ ] 2.4 | [#11](https://github.com/AratKruglik/ruta-wave-win/issues/11) | `feature/innertube-mutations` | Likes, save to library, playlist create / delete / edit, subscriptions, feedback tokens | 1.4 | any OS |
| [ ] 2.5 | [#12](https://github.com/AratKruglik/ruta-wave-win/issues/12) | `feature/music-library-lyrics` | `RutaWave.Music`: Library (optimistic ratings, bulk rating, playlist edits and undo) and Lyrics (timed lyrics, word timing) | 1.1 | any OS |

**Done when:** all ported parser and client tests pass on Linux, macOS and
Windows; a console snippet or the debug screen fetches Home, search results
and a playlist as a guest.

---

## Stage 3. Playback engine

Goal: a track plays in a hidden WebView2 and every command works, with the
window minimised and the PC locked.

| ID | Issue | Branch | What | Depends on | Where |
|---|---|---|---|---|---|
| [ ] 3.1 | [#13](https://github.com/AratKruglik/ruta-wave-win/issues/13) | `feature/music-playback-settings` | `RutaWave.Music` Playback (`PlaybackService`, `PlaybackSession`, rules, ports) and `RutaWave.AppSettings` (`Preferences`) | 1.1 | any OS |
| [ ] 3.2 | [#14](https://github.com/AratKruglik/ruta-wave-win/issues/14) | `feature/player-engine-core` | `RutaWave.PlayerEngine`: bridge messages, rules, song info, queue entries, the load / recovery state machine behind `IPlayerWebView`; `bridge.js` | 3.1, 1.2 | any OS |
| [ ] 3.3 ⛔ | [#15](https://github.com/AratKruglik/ruta-wave-win/issues/15) | `feature/player-webview2-host` | Hidden WebView2 host, profiles, script injection, trust rules, crash recovery; debug player window; memory and CPU measured | 3.2, 1.3 | Windows |

**Done when:** from the debug window with a video id field and buttons, a
track plays, every command works, the log shows the event stream with a
correct `SongInfo`, and audio continues minimised, hidden and locked.

**Decision point 3.3:** if a WebView2 on a message-only window stops or
throttles audio, switch to a hidden top-level host window
([ADR 0002](adr/0002-playback-in-hidden-webview2.md)); the measurements fix
the budgets of [PRD §7.1](00-prd.md#71-performance-and-resources).

---

## Stage 4. Main interface

Goal: sign in, find a track through search or the library, start it, and
control playback and the queue — the macOS interface on Windows.

Each screen row has two halves: the view model, ported into
`RutaWave.Presentation` with its tests (any OS), and the XAML view (Windows).

| ID | Issue | Branch | What | Depends on | Where |
|---|---|---|---|---|---|
| [ ] 4.1 | [#16](https://github.com/AratKruglik/ruta-wave-win/issues/16) | `feature/ui-theme` | Tokens, brushes, text styles, button styles, list containers, icon glyphs, motion ([01 §3–§4](01-porting-map.md#3-materials-colour-and-effects)) | 0.2 | Windows |
| [ ] 4.2 | [#17](https://github.com/AratKruglik/ruta-wave-win/issues/17) | `feature/localisation` | `.resw` generated from the macOS String Catalog, plural selector, Windows wording overrides, completeness test | 0.2 | any OS |
| [ ] 4.3 | [#18](https://github.com/AratKruglik/ruta-wave-win/issues/18) | `feature/presentation-core` | `RutaWave.Presentation`: routes, navigation model, link parser, toast centre with undo | 1.1 | any OS |
| [ ] 4.4 | [#19](https://github.com/AratKruglik/ruta-wave-win/issues/19) | `feature/ui-shell` | Window, title bar, sidebar, section frames, account flyout, guest prompt, sign-in entry points, window placement | 4.1, 4.2, 4.3, 1.3, 1.4 | Windows |
| [ ] 4.5 | [#20](https://github.com/AratKruglik/ruta-wave-win/issues/20) | `feature/ui-player-bar` | Player bar: transport, progress line, time label, now playing, like, volume, tab buttons | 4.4, 3.3 | Windows |
| [ ] 4.6 | [#21](https://github.com/AratKruglik/ruta-wave-win/issues/21) | `feature/ui-components` | Artwork image, cards, track / artist / episode rows, shelves and carousels, chips, page states and skeletons | 4.1, 4.2, 2.1 | Windows |
| [ ] 4.7 | [#22](https://github.com/AratKruglik/ruta-wave-win/issues/22) | `feature/ui-home-explore` | Home, Explore, New releases, Charts, Moods & genres, "More" | 4.4, 4.6 | Windows |
| [ ] 4.8 | [#23](https://github.com/AratKruglik/ruta-wave-win/issues/23) | `feature/ui-search` | Search field with suggestions and history, results, top result | 4.4, 4.6, 2.4 | Windows |
| [ ] 4.9 | [#24](https://github.com/AratKruglik/ruta-wave-win/issues/24) | `feature/ui-entity-pages` | Album, artist and playlist pages | 4.4, 4.6, 2.2, 2.4 | Windows |
| [ ] 4.10 | [#25](https://github.com/AratKruglik/ruta-wave-win/issues/25) | `feature/ui-library` | Library, History, sidebar playlists, New / Edit playlist dialog | 4.9, 2.5 | Windows |
| [ ] 4.11 | [#26](https://github.com/AratKruglik/ruta-wave-win/issues/26) | `feature/ui-menus-selection-drag` | One menu builder, add to playlist, multi-select and selection bar, drag and drop, toasts with Undo | 4.9, 4.10 | Windows |
| [ ] 4.12 | [#27](https://github.com/AratKruglik/ruta-wave-win/issues/27) | `feature/ui-player-page` | Player page overlay, Up next, radio chips, save queue, Show current track | 4.5, 4.11, 2.3 | Windows |
| [ ] 4.13 | [#28](https://github.com/AratKruglik/ruta-wave-win/issues/28) | `feature/ui-lyrics-related` | Lyrics (plain, timed, karaoke) and Related tabs | 4.12, 2.5 | Windows |
| [ ] 4.14 | [#29](https://github.com/AratKruglik/ruta-wave-win/issues/29) | `feature/ui-podcasts` | Podcasts page, show page, channel page, cards, search filters | 4.9, 4.10 | Windows |
| [ ] 4.15 | [#30](https://github.com/AratKruglik/ruta-wave-win/issues/30) | `feature/ui-artwork-theme` | Artwork colour theme, tinted window backdrop and acrylic, opaque fallback | 4.4, 4.5 | Windows |
| [ ] 4.16 | [#31](https://github.com/AratKruglik/ruta-wave-win/issues/31) | `feature/ui-polish-a11y` | Offline banner and reconnect, the keyboard map, focus order, Narrator, contrast themes, text size, animations off | 4.7–4.14 | Windows |

**Done when:** flows 1, 2, 4, 5 and 6 of [PRD §6](00-prd.md#6-key-user-flows)
pass by hand, and each screen of [01 §9](01-porting-map.md#9-screens) matches
its macOS screenshot except for the differences of 01 §10.

---

## Stage 5. Windows integration

Goal: the app behaves like a Windows app when its window is not in front.

| ID | Issue | Branch | What | Depends on | Where |
|---|---|---|---|---|---|
| [ ] 5.1 ⛔ | [#32](https://github.com/AratKruglik/ruta-wave-win/issues/32) | `feature/system-media-controls` | System Media Transport Controls and media keys; Chromium's own session off | 4.5 | Windows |
| [ ] 5.2 | [#33](https://github.com/AratKruglik/ruta-wave-win/issues/33) | `feature/tray-taskbar-instance` | Notification-area icon and menu, taskbar thumbnail buttons, single instance, close behaviour | 4.5 | Windows |
| [ ] 5.3 | [#34](https://github.com/AratKruglik/ruta-wave-win/issues/34) | `feature/settings` | Settings window (six tabs), resume on start, start page, keep on top, start with Windows, app language | 4.4, 3.1 | Windows |
| [ ] 5.4 | [#35](https://github.com/AratKruglik/ruta-wave-win/issues/35) | `feature/mini-player-links` | Mini Player, Full Screen Player, `rutawave://` and command-line links | 5.2, 5.3 | Windows |
| [ ] 5.5 ⛔ | [#36](https://github.com/AratKruglik/ruta-wave-win/issues/36) | `feature/call-autopause` | Pause during calls: `CallMonitor` port, capture-session detection, exceptions list | 3.1, 5.3 | any OS + Windows |

**Done when:** flow 3 of PRD §6 passes by hand on x64 and ARM64.

**Decision point 5.1:** exactly one entry in the media flyout, named RutaWave;
otherwise the fallback of [ADR 0005](adr/0005-system-media-controls.md).
**Decision point 5.5:** another app's recording is detected without opening
the microphone; otherwise the feature ships later and the row records what
was tried.

---

## Stage 6. Plugins and extras

| ID | Issue | Branch | What | Depends on | Where |
|---|---|---|---|---|---|
| [ ] 6.1 | [#37](https://github.com/AratKruglik/ruta-wave-win/issues/37) | `feature/plugins-notifications` | `RutaWave.Plugins` port, notifications plugin, Windows notification poster, Extras tab | 5.3, 3.3 | any OS + Windows |

**Done when:** a track change posts one notification that replaces the
previous one, only while the app is not in front; the toggle works without a
relaunch.

Karaoke lyrics, which the macOS README lists as a plugin, is a preference in
the macOS code and ships with row 4.13.

---

## Stage 7. Installer, updates and releases

| ID | Issue | Branch | What | Depends on | Where |
|---|---|---|---|---|---|
| [ ] 7.1 ⛔ | [#38](https://github.com/AratKruglik/ruta-wave-win/issues/38) | `feature/installer` | Self-contained unpackaged builds for x64 and ARM64, Velopack packages and `Setup.exe`, one pack script, uninstall clean-up | 0.3 | Windows |
| [ ] 7.2 | [#39](https://github.com/AratKruglik/ruta-wave-win/issues/39) | `feature/updates` | In-app updates: channels, policy, Updates tab, update notification | 7.1, 5.3 | any OS + Windows |
| [ ] 7.3 ⛔ | [#40](https://github.com/AratKruglik/ruta-wave-win/issues/40) | `feature/release-workflow` | Release workflow on tags, draft GitHub release, signing (owner's decision), README for users | 7.1 | Windows |
| [ ] R1 | [#41](https://github.com/AratKruglik/ruta-wave-win/issues/41) | `release/0.1.0-beta.1` | First Windows beta: exit checks of PRD §8 | all P0 rows | Windows |
| [ ] R2 | [#42](https://github.com/AratKruglik/ruta-wave-win/issues/42) | `release/1.0.0` | Parity release: the parity checklist, budgets fixed and met, beta-to-stable update proven | all P1 rows | Windows |

**Done when:** both installers install on a clean Windows user account, the
app updates itself from one beta to the next, and uninstalling leaves nothing
behind.

**Decision point 7.1:** the installed app starts on a clean Windows 11 with no
developer tools. **Decision point 7.3:** the signing certificate.

---

## Later

| ID | Issue | What |
|---|---|---|
| [ ] L1 | [#43](https://github.com/AratKruglik/ruta-wave-win/issues/43) | `winget` package |
| — | — | A Windows download on the landing page of the macOS repository (an issue there) |
| — | — | Whatever macOS ships after 1.0.0: scrobbling, global hotkeys, playback tweaks, Discord |

---

## What can run in parallel

- Stages 1–3 "any OS" rows (1.1, 1.2, 1.4, 2.x, 3.1, 3.2) need no Windows
  machine and no decision; they can start as soon as 0.2 is merged, and
  several can run at once: 2.1–2.4 touch different files of one library, 2.5
  and 3.1 different namespaces of another.
- 4.1, 4.2 and 4.3 are independent of each other and of stages 1–3.
- The three early decision points (0.3, 1.3, 3.3) are the critical path:
  nothing in stage 4 after 4.3 is worth starting before 1.3 and 3.3 pass.
