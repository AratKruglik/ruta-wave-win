# Architecture decision records

One file per decision. A record is never rewritten: a changed decision gets a
new record that names the one it replaces.

| # | Decision | Status |
|---|---|---|
| [0001](0001-ui-stack-csharp-winui3.md) | C# and WinUI 3 (Windows App SDK) for the interface | Accepted |
| [0002](0002-playback-in-hidden-webview2.md) | Playback in a hidden WebView2 that runs the site's own player | Accepted, two points to verify |
| [0003](0003-solution-structure-and-porting-rules.md) | Separate repository, the macOS module map, platform-neutral libraries | Accepted |
| [0004](0004-session-and-settings-storage.md) | Session in a DPAPI-protected file, settings in a JSON file | Accepted, one point to verify |
| [0005](0005-system-media-controls.md) | Native System Media Transport Controls, Chromium's own session switched off | Proposed, decided by spike 5.1 |
| [0006](0006-packaging-updates-and-targets.md) | Windows 11 22H2+, x64 and ARM64, unpackaged app, Velopack installer and updates | Accepted, signing open |
| [0007](0007-visual-language-on-windows.md) | The macOS design carried over 1:1, with a fixed list of Windows adaptations | Accepted |

Format of a record: **Context** (what forces a decision), **Decision**,
**Alternatives** (what else was weighed and why not), **Consequences** (what
this costs and what has to be checked).

A claim marked **[verify]** was not confirmed on a Windows machine when the
record was written. The backlog row named next to it confirms it; if it turns
out false, that row adds a new record.
