# ADR 0002. Playback in a hidden WebView2 that runs the site's own player

Status: accepted, 2026-12-26. Two points are confirmed by the decision points
of rows 1.3 and 3.3.

## Context

The macOS app never touches audio. One hidden `WKWebView` loads the real
`music.youtube.com/watch` page and the site's own player plays; Swift drives
it through `bridge.js` and mirrors its state. That is why Premium quality,
ads, DRM and play counts work with no code of ours, and why the app does not
extract stream URLs (which would need signature and token work and would
break the terms of the service). The macOS architecture document
(`docs/02-architecture.md` §3) holds the full reasoning; none of it is
specific to macOS.

The consequences are accepted as they are on macOS: no equaliser, crossfade,
normalisation, gapless control or output-device picker; every "play" is a
page navigation; the queue, shuffle and repeat belong to the page.

## Decision

**The same design on WebView2.**

| Part | macOS | Windows |
|---|---|---|
| Host | 1 × 1 transparent window with a `WKWebView` | A `CoreWebView2Controller` created on a message-only window (`HWND_MESSAGE`), which the WebView2 documentation gives as the way to make an invisible WebView |
| Environment | — | One `CoreWebView2Environment`, user data folder `%LOCALAPPDATA%\RutaWave\WebView2`, shared by the player and the sign-in page |
| Guest / signed in | `nonPersistent()` / `default()` data store | An InPrivate profile for a guest (`CoreWebView2ControllerOptions.IsInPrivateModeEnabled`), the default profile when signed in |
| Identity change | The web view is recreated | The controller is closed and recreated |
| Scripts | Three user scripts | `AddScriptToExecuteOnDocumentCreatedAsync`: the idle-timer neutraliser and `bridge.js` |
| Page → app | `window.webkit.messageHandlers.player.postMessage(json)` | `window.chrome.webview.postMessage(json)` → `WebMessageReceived` |
| App → page | `callAsyncJavaScript("return window.__bridge.run(action, args)")` | `CallDevToolsProtocolMethodAsync("Runtime.evaluate")` of `window.__bridge.run(action, args)` with `awaitPromise`; `ExecuteScriptAsync` does not await the promise that `run` returns |
| Trust | Messages only from the main frame at `https://music.youtube.com`; main-frame navigation only to that host; no popups | The same checks on `WebMessageReceived` (source URI), `NavigationStarting` (cancel others) and `NewWindowRequested` (handled, nothing opened) |
| Crash | `webViewWebContentProcessDidTerminate` | `ProcessFailed`: the host only reports the crash and the engine navigates again; a browser-process exit also recreates the controller, with up to two retries 5 s apart before the failure message |
| Autoplay | `mediaTypesRequiringUserActionForPlayback = []` | `AdditionalBrowserArguments = "--autoplay-policy=no-user-gesture-required"` **[verify, row 3.3]** |
| No throttling while hidden | `inactiveSchedulingPolicy = .none` | To be found in the spike: Chromium does not throttle a page that is playing audio, but the page starts silent **[verify, row 3.3]** |
| Idle pause | `window._lact` getter returning `Date.now()` | The same script |
| Keep-alive | `disableAutomaticTermination` | Not needed: the process lives while it has a window or the notification-area icon |

`bridge.js` is copied from the macOS repository and differs only in the post
call. The Swift state machine around it (load target, document wait, resume
position, queue tail, reload attempts, watchdog) is ported to a
platform-neutral library behind a small interface, so it is tested without a
web view ([ADR 0003](0003-solution-structure-and-porting-rules.md)).

The WebView2 **Evergreen Runtime** that Windows 11 ships is used; no fixed
version is bundled.

## Alternatives

| Option | Why not |
|---|---|
| Native audio (`MediaPlayer`, NAudio) from extracted stream URLs | Needs signature deciphering and proof-of-origin tokens that change often; breaks the terms; loses ads and play counts. Rejected on macOS for the same reasons |
| A WebView2 placed off-screen in the main window | The player would die with the window. The app must play with the main window closed |
| A hidden top-level window as the host instead of a message-only window | Fallback if the message-only host proves to throttle or suspend media (row 3.3) |
| A fixed-version WebView2 Runtime bundled with the app | About 180 MB more per architecture and our own security updates; the runtime is already on every Windows 11 PC |
| Chromium Embedded Framework | A second bundled browser: the thing the product avoids |

## Consequences

- A controller on a message-only window **cannot be re-parented** later
  (WebView2 documentation). Music video mode, which on macOS needs the web
  view moved into a visible container, is out of scope; if it is ever
  ported, this record is replaced.
- WebView2 runs a browser, a GPU, a utility and a renderer process. Memory is
  higher than WKWebView's; the budgets are fixed after measurement (row 3.3).
- Chromium publishes a playing page to the Windows media controls by itself.
  That collides with the app's own entry; see
  [ADR 0005](0005-system-media-controls.md).
- The page's own volume, repeat and shuffle state lives in the WebView2
  profile, as it lives in the WebKit store on macOS; the app re-applies its
  saved values after every page `ready`, as the macOS app does.
- If the player cannot start, the app shows a full-window message instead of a
  blank player, with a link to the runtime installer only when the Evergreen
  Runtime is not found.
- Two decision points decide whether this record stands: Google accepting
  sign-in in WebView2 (row 1.3) and audio surviving a hidden host, a minimised
  window and a locked PC (row 3.3).
