# ADR 0004. Session in a DPAPI-protected file, settings in a JSON file

Status: accepted, 2026-12-26. The user-agent point is confirmed by the
decision point of row 1.3.

## Context

On macOS the app stores three kinds of state:

| What | Where on macOS |
|---|---|
| The session: the `youtube.com` and `music.youtube.com` cookies captured after sign-in | One Keychain generic-password item, a binary property list of cookie dictionaries |
| The Google web session used by the player and the sign-in page | The WebKit default website data store |
| Every setting and small state (about 30 keys) | `UserDefaults` |

There is no database, no disk cache and no token refresh: any HTTP 401 on a
signed request signs the user out. Sign-in is Google's page in a visible web
view with a Safari user agent, because Google refuses some embedded browsers;
the Safari version is read from the installed Safari. Sign-out wipes the web
data first and the Keychain item second, so a crash in between cannot leave
live Google cookies behind an app that looks signed out.

The app is **unpackaged** ([ADR 0006](0006-packaging-updates-and-targets.md)),
so the packaged-app stores (`ApplicationData`, `PasswordVault` scoped to a
package) are not the natural choice.

## Decision

### Session

- **File:** `%LOCALAPPDATA%\RutaWave\session.bin`.
- **Content:** the cookies serialised as JSON (name, value, domain, path,
  expiry, secure, http-only), then encrypted with **DPAPI for the current
  user** (`ProtectedData.Protect`, `DataProtectionScope.CurrentUser`).
- **Restore rule** (unchanged): signed in only if non-expired `SAPISID`,
  `__Secure-3PAPISID`, `SID`, `HSID` and `SSID` are all present; unreadable or
  undecryptable data is treated as corrupt, the file is deleted, the user is
  signed out.
- **Unavailable store:** a failure to read the file for a reason other than
  corruption maps to the macOS `.keychainUnavailable` state, with "Try again"
  and "Continue without signing in".
- The neutral `AuthSession` sees only an `ISessionStore` (read, write, delete)
  and never the file or DPAPI.

### Web session

- One WebView2 user data folder, `%LOCALAPPDATA%\RutaWave\WebView2`, shared by
  the sign-in page and the signed-in player (default profile). A guest player
  uses an InPrivate profile ([ADR 0002](0002-playback-in-hidden-webview2.md)).
- **Capture:** after each navigation of the sign-in page, if the page is on
  `music.youtube.com` and the cookie manager holds `SAPISID` for
  `youtube.com`, take only the cookies of `youtube.com` and
  `music.youtube.com` and complete the sign-in. WebView2 has no cookie-change
  observer, so the check runs on navigation events.
- **Seeding:** a signed-in player start copies the session cookies into the
  profile only if it holds no `SAPISID` yet, as on macOS.
- **Sign-out order** (unchanged): clear the profile's browsing data
  (`CoreWebView2Profile.ClearBrowsingDataAsync`), then delete `session.bin`,
  then switch to the signed-out state.
- **Navigation allow-list** for the sign-in page: the list of
  `SignInRules.swift` and the snapshot of Google's supported domains, ported
  as data.

### User agent

- The web views keep **the WebView2 Runtime's own user agent** (an Edge
  string). The InnerTube HTTP client sends the same string, built from the
  runtime version the environment reports, so the API and the page agree —
  the role the installed Safari version plays on macOS.
- **[verify, row 1.3]** Google must accept sign-in with that agent. If it
  refuses, the first fallback is the same string without the Edge token (a
  plain Chrome agent); the choice is recorded in a follow-up record.

### Settings

- **File:** `%LOCALAPPDATA%\RutaWave\settings.json`, one flat JSON object with
  the macOS key names (`volume`, `repeatMode`, `startingPage`,
  `plugins.notifications.enabled`, …).
- The ported `Preferences` type owns keys, defaults and validation; it reads
  and writes through `ISettingsStore`.
- Writes are atomic (write to a temporary file, then replace) and debounced;
  a change event stands in for `UserDefaults.didChangeNotification`.
- A missing or unreadable file means defaults; the broken file is kept beside
  as `settings.json.bad` for diagnosis.
- Window placement, the one-time tip flag and the update channel live in the
  same file.
- Nothing secret is ever written to it.

### Uninstall

The uninstaller removes `%LOCALAPPDATA%\RutaWave` (session, WebView2 profile,
settings, logs) and the per-user registrations (URL scheme, start-up value).

## Alternatives

| Option | Why not |
|---|---|
| Windows Credential Manager (`CredWrite`) | A credential blob is limited to 2,560 bytes; a Google cookie set is larger |
| `PasswordVault` | Meant for a user name and password pair; same size problem; its scope is clearest for packaged apps |
| Keeping the session only in the WebView2 profile and reading cookies from it on start | The API client would have to wait for a web view on every launch, and guest mode would need a second profile dance; the macOS design has the session file as the source of truth |
| A plain JSON session file | Cookies readable by any tool that can read the user's files, and by backup software |
| Registry for settings | Harder to inspect, reset and test than a file |
| `ApplicationData.Current.LocalSettings` | Needs package identity |
| SQLite or LiteDB | There is nothing relational to store |

## Consequences

- DPAPI ties the session to the Windows user account on that PC; a copied
  file is useless elsewhere. Malware running as the same user can decrypt it —
  the same residual risk as the Keychain item on macOS, and the same as the
  WebView2 profile itself, which holds the wider Google session on disk. This
  stays accepted for personal-use distribution, as in the macOS docs/05.
- DPAPI is a Windows API, so `DpapiSessionStore` lives in `RutaWave.App` and
  the neutral tests use an in-memory store.
- Sign-out is local only; it does not revoke the session at Google
  (unchanged).
- If the user-agent check fails, both the sign-in page and the API client
  change agent together; nothing else depends on it.
