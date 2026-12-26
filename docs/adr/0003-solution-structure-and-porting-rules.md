# ADR 0003. Separate repository, the macOS module map, platform-neutral libraries

Status: accepted, 2026-12-26.

## Context

The macOS app is about 23,500 lines of Swift source and 20,800 lines of tests:

| macOS target | Source lines | Test lines | Bound to Apple APIs? |
|---|---|---|---|
| `Packages/Music` (SharedKernel, Catalog, Playback, Library, Lyrics) | 2,439 | 2,185 | no |
| `Packages/InnerTube` | 1,901 | 3,430 + 73 JSON fixtures | only `URLSession`, SHA-1 |
| `Packages/PlayerEngine` | 1,157 + 340 JS | 1,494 | the web view; the state machine is pure |
| `Packages/Auth` | 634 | 809 | Keychain, the sign-in web view; the state machine is pure |
| `Packages/SystemKit` | 788 | 762 | CoreAudio, notifications; the rules are pure |
| `Packages/AppSettings` | 312 | 284 | `UserDefaults` |
| `Packages/Plugins` | 176 | 353 | no |
| `App/` | 16,078 | 10,582 unit + 940 UI | SwiftUI views; the screen models are plain classes |

Two facts shape the structure:

1. Most of the logic and nearly all of the tests do not depend on the
   platform. The 73 InnerTube fixtures and the parser tests are the project's
   real protection against YouTube changes.
2. The owner and the AI agents work on **macOS**, where a WinUI app cannot be
   built. Whatever does not need Windows should build and test there.

## Decision

### 1. A separate repository, a port, no shared build

`ruta-wave-win` holds C# only. Nothing is compiled from the macOS repository.
What is **copied** from it, with the source commit recorded, is data: the
InnerTube fixtures, `bridge.js`, the string catalog (as input to a generator),
the icon vectors.

### 2. The same modules, the same names

```
RutaWave.slnx
src/
  RutaWave.Music/         net10.0   SharedKernel, Catalog, Playback, Library, Lyrics (namespaces)
  RutaWave.InnerTube/     net10.0   API client and parsers
  RutaWave.Auth/          net10.0   AuthSession, cookie serialisation, sign-in rules; ISessionStore port
  RutaWave.PlayerEngine/  net10.0   bridge messages, rules, load / recovery state machine; IPlayerWebView port; bridge.js
  RutaWave.AppSettings/   net10.0   Preferences over an ISettingsStore port
  RutaWave.SystemKit/     net10.0   now-playing and notification rules, CallMonitor; ports for each system service
  RutaWave.Plugins/       net10.0   plugin registry, notifications plugin
  RutaWave.Presentation/  net10.0   screen view models, navigation, links, toasts, update policy
  RutaWave.App/           net10.0-windows10.0.22621.0   WinUI 3: views, theme, Windows adapters, composition root
tests/
  RutaWave.<Library>.Tests/   xUnit, one per library
  RutaWave.App.Tests/         Windows only: adapters and UI smoke tests
```

Dependencies between the libraries are the ones of the macOS packages
(`docs/02-architecture.md` §1 of the macOS repository): `InnerTube` and
`PlayerEngine` do not know each other; only `RutaWave.App` references the
adapters.

Differences from the macOS layout, each on purpose:

- **`RutaWave.Music` is one assembly** with five namespaces, where Swift has
  five targets. One project is less to maintain; the dependency direction
  between the namespaces is kept by review.
- **`RutaWave.Presentation` is new.** On macOS the screen models live in the
  app target and are compiled into the test bundle. Here they are a library,
  so the 750 app tests can be ported and run on any OS.
- **Windows adapters live in `RutaWave.App`**, in a `Platform/` folder, not in
  a project of their own. They are thin and are exercised through the app.

### 3. Platform-neutral first

Everything in `src/` except `RutaWave.App` targets plain `net10.0` and must not
reference a Windows API. Each macOS type that mixes logic with a platform call
is split at that call:

| macOS type | Neutral part | Windows adapter in `RutaWave.App/Platform` |
|---|---|---|
| `PlayerEngine` | state machine, rules, message decoding | `WebView2PlayerHost : IPlayerWebView` |
| `AuthSession` + `KeychainItem` | state machine, restore rules | `DpapiSessionStore : ISessionStore` |
| `SignInView` | `SignInRules`, host allow-list | sign-in dialog with WebView2 |
| `Preferences` | typed keys, defaults, validation | `JsonFileSettingsStore : ISettingsStore` |
| `SystemNowPlaying` | `NowPlayingRules` reducer | `SmtcNowPlaying` |
| `TrackNotifier` | `TrackNotificationRules` | `AppNotificationPoster : INotificationPosting` |
| `CallMonitor` + `CoreAudioCallInput` | debounce, exceptions, fallback logic | `WasapiCallInput : ICallInputSource` |
| `NetworkMonitor` | — | `NetworkStatus` |

The seams the macOS code already has (injected clock, transport, keychain,
notification poster, artwork loader, call-input source) are kept; they are
what makes the tests portable.

### 4. Porting rules

1. **Port the tests with the code.** A ported type arrives with its ported
   tests, same names, same cases. The fixtures are copied byte for byte.
2. **Same names, C# conventions.** `PlaybackService` stays `PlaybackService`;
   members are PascalCase; files are one public type each.
3. **Idiomatic replacements, not transliteration:**

   | Swift | C# |
   |---|---|
   | `struct` / `enum` value types | `readonly record struct` / `record` / `enum`; enums with payloads become a small record hierarchy |
   | `actor InnerTubeClient` | a class whose mutable state is guarded; calls are `async Task` with a `CancellationToken` |
   | `@MainActor @Observable` model | `ObservableObject` (CommunityToolkit.Mvvm) created and used on the UI thread |
   | `AsyncStream<PlaybackEvent>` | `IAsyncEnumerable<PlaybackEvent>` over a bounded `Channel` (newest 64, as on macOS) |
   | `JSONValue` tree | `System.Text.Json.Nodes.JsonNode` — no custom tree |
   | `Result` / `throws` | exceptions for failures the caller cannot continue from; the macOS error enums become exception types with the same cases |
   | `Duration`, `ContinuousClock` | `TimeSpan`, `TimeProvider` (injected, fake in tests) |
   | `Logger` with privacy | `ILogger`; the same rule: ids hashed, titles and cookies never logged |
   | Swift `Regex` | `Regex` source generators |

4. **Behaviour comes from the Swift code, not from the macOS docs**, which are
   older in places (the macOS inventory lists the differences).
5. **Nothing is "improved" during the port.** A bug found in the macOS logic
   is reported in the macOS repository and ported as it is, with a note, so
   the two apps stay comparable.

### 5. Conventions

- Central package management (`Directory.Packages.props`), nullable reference
  types on, warnings as errors, analysers at the recommended level.
- Tests: xUnit. Neutral tests run on Linux in CI and on the developer's Mac
  with `dotnet test`; Windows tests run on x64 and ARM64 runners.
- No dependency-injection container: one hand-written composition root in
  `RutaWave.App`, as `RutawaveApp.swift` is on macOS.
- Git flow as in the macOS repository: `feature/<name>` from `develop`, pull
  request into `develop`; releases through `release/<version>` into `main`.

## Alternatives

| Option | Why not |
|---|---|
| One repository for both apps | Two toolchains, two CI setups and two release trains in one place, for no shared code |
| Sharing the Swift packages (Swift on Windows) | See [ADR 0001](0001-ui-stack-csharp-winui3.md) |
| A shared core in a third language (Rust, Kotlin Multiplatform) | Would mean rewriting the working macOS core too |
| Everything in one WinUI project | Nothing would build or test on macOS; the agents would work blind |
| One project per macOS Swift target (five for `Music`) | More projects, no behaviour gained |
| A separate `RutaWave.Windows` adapters library | A project boundary with nothing on the other side to protect |

## Consequences

- An agent on macOS can implement and fully test every row of stages 1–3
  except the three decision points, and the model half of every UI row.
- The Windows-only part (views, adapters) is checked by CI builds and by hand
  on a Windows machine; each backlog issue says which kind of check it needs.
- The two apps can drift. The guards are: shared fixtures, generated strings,
  one `bridge.js`, the same test names, and the parity checklist of release
  1.0.0. A fix for a YouTube change is made once per repository, with the
  same fixture.
- The macOS commit a port was made from is recorded in each pull request, so a
  later diff of the macOS repository shows what is left to carry over.
