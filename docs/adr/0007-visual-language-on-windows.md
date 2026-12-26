# ADR 0007. The macOS design carried over 1:1, with a fixed list of Windows adaptations

Status: accepted, 2026-12-26.

## Context

The owner's brief is to study the macOS interface, its effects and its design
decisions, and carry them to Windows **as fully as possible**. The macOS app
has a distinct look that is not the stock macOS look either: dark only, a
window tinted by the artwork of the playing track, floating glass bars,
capsule chips and pills, a red accent, white primary buttons.

There are two easy ways to get this wrong:

- **"Fluent-ise" it:** rebuild the app from stock WinUI controls with default
  styles (NavigationView rail, CommandBar, 4 px corners, the user's accent
  colour). The result is a native Windows app that no longer looks like
  RutaWave.
- **Imitate macOS:** traffic lights, a fake menu bar, ⌘ glyphs, macOS-style
  scroll bars. The result looks like RutaWave and feels foreign on Windows.

The macOS app also has three looks in one code base (Liquid Glass on macOS
26, translucent window with opaque bars on macOS 15, fully opaque on macOS
14); one has to be the reference.

## Decision

**The content is RutaWave's; the chrome and the system surfaces are Windows'.**

1. **Reference look: macOS 26**, the one in the macOS screenshots. The opaque
   macOS 14 look is the Windows fallback when transparency is unavailable.
2. **Copied 1:1** from the Swift code: layout, spacing scale, sizes, radii,
   breakpoints, the colour tokens with their contrast variants, the artwork
   colour algorithm, animation durations, the component set, every text,
   every state (loading, empty, error, offline), every menu and its order.
3. **System controls restyled, not rebuilt,** wherever a WinUI control has the
   same behaviour (lists, selection, text boxes, flyouts, dialogs, switches,
   sliders). A control is replaced only when restyling cannot reach the
   design.
4. **The app's own accent.** The accent resources are overridden with
   `#FF0033`; the user's Windows accent colour is ignored, because red
   progress, switches and segments are part of the look.
5. **Dark only**, as on macOS.
6. **Adapted to Windows — the complete list** is [01 §10](../01-porting-map.md#10-deliberate-differences-from-macos).
   The ones that change what the user sees:

   | Area | macOS | Windows | Why |
   |---|---|---|---|
   | Window chrome | traffic lights at the left | caption buttons at the right, snap layouts | system convention; G3 of the PRD |
   | Top strip | 64 pt toolbar, 42 pt search field | 48 px tall title bar, 36 px search field | caption buttons keep the system size; a 64 px strip would need custom caption buttons |
   | Glass | Liquid Glass | Desktop Acrylic behind the window, in-app Acrylic on the player bar, search field, toast and selection bar, both tinted with the theme colour | the nearest Windows materials; layering and tint rules unchanged |
   | Font | SF Pro, body 13 | Segoe UI Variable, body 14 | system font; 14 is its body size and 13 reads too small |
   | Icons | SF Symbols | Segoe Fluent Icons, with drawn paths for the few missing symbols | system icon font; no bundled icon set |
   | Motion | spring presets | eased animations of the same durations | no equivalent presets |
   | Commands | menu bar | keyboard accelerators + in-window menus + the notification-area menu | Windows apps of this kind have no menu bar |
   | Focus | system ring off, custom ring on a few elements | focus visual always on, in the app's focus colour | keyboard users on Windows expect it everywhere |

7. **Mica is not used.** Mica shows only the desktop wallpaper's colour and
   cannot carry the artwork tint the way the macOS window does; tinted Desktop
   Acrylic is the closer match.
8. **Nothing Windows-only is added** to the interface (no compact navigation
   rail, no command bar, no breadcrumb), and nothing macOS-only is imitated.

Visual parity is checked by comparison: for each screen of 01 §9, a Windows
screenshot at 100 % scale next to the macOS screenshot of the same state; a
difference not in 01 §10 is a defect.

## Alternatives

| Option | Why not |
|---|---|
| Stock Fluent look (NavigationView, default styles, system accent, Mica) | Fastest to build, but it stops being recognisably RutaWave and fails the brief |
| Pixel imitation of macOS, including chrome | Foreign on Windows; breaks snap layouts, keyboard conventions and assistive technology expectations |
| Keep the 64 px top strip with custom-drawn caption buttons | Custom caption buttons lose the snap-layout flyout or need fragile hit-test work, for 16 px of height |
| Keep body text at 13 | Segoe UI Variable at 13 is visibly smaller than SF Pro at 13; row heights do not depend on it, so 14 costs nothing |
| Bundle an icon set matching SF Symbols (for example Fluent System Icons as files) | A dependency and assets to keep in sync, for a difference few would notice; the system font is used first and gaps are drawn |
| Follow the user's Windows accent colour | The red accent is part of the brand, and the macOS app sets its own accent too |
| Support the light theme | The macOS app is dark only by decision |

## Consequences

- Most custom styling is concentrated in one theme assembly of resources
  (tokens, brushes, text styles, button styles, list item containers); screens
  use tokens only. Row 4.1 builds it before any screen.
- Overriding accent and focus resources and restyling list containers is
  fiddly in WinUI and is the main source of visual defects; it is done once,
  in the theme, never per screen.
- In a Windows **contrast theme** the brand colours give way to system
  colours for text, strokes and focus, and acrylic and the artwork tint are
  off. That screen will not match the macOS Increase Contrast look, on
  purpose.
- Windows text scaling scales the 40 and 24 headings, which macOS keeps fixed;
  layouts are checked up to 150 %.
- Acrylic costs GPU time and is turned off by Windows in battery saver and
  remote sessions; the opaque fallback must look finished, not broken.
- When the macOS design changes, 01 is updated first and the screen issue
  second.
