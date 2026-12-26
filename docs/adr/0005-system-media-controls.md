# ADR 0005. Native System Media Transport Controls, Chromium's own session switched off

Status: proposed, 2026-12-26. Row 5.1 is the decision point that accepts it or
picks the fallback.

## Context

On macOS the app does not talk to the system "Now Playing" service. WebKit
publishes the playing page as the system media source, and the app only
steers it: a script at document start neutralises the page's own
`navigator.mediaSession`, and `nowplaying.js`, running in an isolated script
world the page cannot touch, sets the metadata, the playback state and the
action handlers. Media keys arrive as Media Session actions.

On Windows the counterpart of Control Centre is the **System Media Transport
Controls** (SMTC): the media flyout, the lock screen, keyboard and headset
media keys. Two things are different:

1. A desktop app can own an SMTC entry directly.
2. Chromium, and so WebView2, also publishes a playing page to SMTC by itself
   and takes the hardware media keys for it. Left alone, the hidden player
   would show up as its own entry, with the site's metadata and possibly the
   wrong app name, next to or instead of ours.

WebView2 has no public API for isolated script worlds, so the macOS trick of
keeping our Media Session code out of the page's reach does not carry over
directly.

## Decision

**The app owns one SMTC entry natively, and Chromium's media-session
integration is switched off for the player.**

- `SmtcNowPlaying` in `RutaWave.App/Platform` gets the
  `SystemMediaTransportControls` for the main window's handle through the
  desktop interop class, enables Play, Pause, Next and Previous, and fills
  the display updater: type Music, title, artist, album, thumbnail from the
  artwork URL.
- It reports the timeline (position, duration) and handles the
  position-change request as "seek to".
- Input is the ported `NowPlayingRules` reducer: it turns playback events into
  a now-playing state and emits only real changes, never time ticks. During
  an ad the state is "not playing", as on macOS.
- Button presses become `PlaybackEvent.remoteCommand`, the path the macOS app
  already uses for Media Session actions.
- The player's WebView2 environment is created with the browser argument that
  disables Chromium's hardware-media-key handling, so the page neither takes
  the keys nor publishes an entry **[verify, row 5.1]**.
- The process sets its Application User Model ID to `dev.kruhlyk.rutawave`
  before any window exists, and the installer's Start-menu shortcut carries
  the same ID, so the entry is labelled "RutaWave" with the app icon
  **[verify, row 5.1]**.
- `nowplaying.js` and the Media Session neutraliser are **not** ported in this
  design.

## Alternatives

| Option | Verdict |
|---|---|
| **A. The macOS way: let Chromium publish, steer the page's Media Session from script** | The fallback. The metadata would be set in the page's own script world, where the site can overwrite it; an isolated world is reachable only through the DevTools protocol. The entry's name and icon are whatever Chromium reports for the process. Used only if the native entry cannot be made to work alongside a silent Chromium |
| B. Both: native entry and Chromium's entry | Two entries, and media keys going to whichever was active last |
| C. A low-level keyboard hook for media keys, no SMTC | No flyout, no lock screen, no headset buttons; a global hook in a music app is a smell |
| D. A `MediaPlayer` object playing silence to obtain SMTC | A hack around an API that is available directly |

## Consequences

- The entry shows what the app decides (cleaned title, album from the
  InnerTube `next` response, "not playing" during an ad), with every window
  closed — the album requirement of macOS row 5.1a holds.
- Media keys work without the page being involved, so they keep working
  while the page is reloading after a crash.
- The decision point of row 5.1 must show, on x64 and ARM64: exactly one
  entry; the right name and icon; play, pause, next and previous from the
  keyboard, a Bluetooth headset and the flyout; seek from the flyout; nothing
  from the page leaking through while an ad plays.
- If the Chromium switch does not hold, or disables something playback needs,
  the row moves to alternative A and records it in a new ADR; `NowPlayingRules`
  is used either way.
- The browser argument is a Chromium feature flag, not a WebView2 API. It can
  change with a runtime update, so a start-up self-check is part of row 5.1:
  if a second media session for the app's process tree is detected, it is
  logged as a warning.
