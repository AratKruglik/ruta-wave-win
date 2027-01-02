# 01. Porting map — macOS to Windows

Every interface decision, effect and platform service of RutaWave for macOS,
and what stands for it on Windows.

- **Reference:** [`AratKruglik/ruta-wave`](https://github.com/AratKruglik/ruta-wave)
  at `d267d5cfb6a0cdecd87904efbd2851ae6d127832`. Paths in the "macOS source"
  columns are relative to that repository.
- **The code is the reference, not the macOS design book.** `docs/07` and
  `docs/08` of the macOS repository describe an older design; where they
  differ from the Swift code, the code wins. Sizes below are from the code.
- **The reference look is the macOS 26 one** (the one in the macOS
  screenshots): translucent window, floating glass bars. The opaque macOS 14
  look is the fallback when Windows transparency is off.
- **Units:** one macOS point is one Windows effective pixel. Every size is
  copied 1:1 unless §10 lists it.

Labels: **[same]** — reproduced as is; **[adapted]** — translated to the
Windows convention named in the row; **[dropped]** — not carried over, with
the reason; **[verify]** — to confirm on a Windows machine in the row's
backlog issue. Rows marked [verify] state the intended API; if it turns out
wrong, the issue fixes this file in the same pull request.

---

## 1. Rules of the port

1. **Same layout, same numbers.** Spacing, sizes, radii, breakpoints, colours
   and durations come from §4 and are not "Fluent-ised".
2. **System controls where Windows has one with the same behaviour**
   (`ListView` selection, `AutoSuggestBox`, `MenuFlyout`, `ContentDialog`,
   `ToggleSwitch`, `Slider`). They are restyled to the tokens of §4, not
   rebuilt.
3. **Windows conventions win for chrome and system surfaces:** caption buttons
   on the right, Ctrl instead of ⌘, the notification area instead of the menu
   bar, the taskbar instead of the Dock, the system media flyout instead of
   Control Centre, an installer instead of a DMG.
4. **No web UI.** WebView2 appears only as the hidden player and the sign-in
   page.
5. **Nothing is added.** A Windows capability the macOS app has no counterpart
   for (Jump Lists, widgets, live tiles) is out of scope.

---

## 2. Window and shell

### 2.1. Windows

| macOS | Windows | Label | macOS source |
|---|---|---|---|
| Main window, hidden title bar, default 1280 × 800, minimum 720 × 600 | One `Window`; `ExtendsContentIntoTitleBar = true`; default 1280 × 800 and minimum 720 × 600 effective pixels through `AppWindow` / `OverlappedPresenter` | [same] | `App/RutawaveApp.swift:51-61`, `App/Theme/DesignTokens.swift:77-80` |
| A restored frame smaller than the minimum is grown back, staying on screen | Saved placement is clamped to the minimum size and to a visible monitor before it is applied | [same] | `App/Shell/WindowFrameMonitor.swift:52-67` |
| System window restoration | The app saves size, position and maximised state in its settings file and restores them | [adapted] | — |
| Traffic lights at the left, inside the 64 pt toolbar strip | Windows caption buttons at the right, inside the title bar strip; snap layouts work on the maximise button | [adapted] | `App/Shell/ShellView.swift:98-106` |
| Window dragged by the toolbar, zoom on double-click | The empty area of the title bar strip is the drag region; double-click maximises (system behaviour) | [same] | — |
| Dark only (`preferredColorScheme(.dark)`) | `RequestedTheme = Dark` on every window; caption buttons use the dark palette | [same] | `App/Shell/RootView.swift:119` |
| No initial focus when the window becomes key | No element is focused on activation; the first Tab goes to the title bar | [same] [verify] | `App/Shell/InitialFocus.swift:7-48` |
| File ▸ New Window replaced: one main window | One main window; one process (single instance, §6.5) | [same] | `App/Shell/AppCommands.swift:22-26` |
| Closing the main window does not quit; playback continues | With the notification-area icon on: closing hides to the notification area and playback continues. With it off: closing quits, after saving the position. Minimising always keeps playing | [adapted] | `App/RutawaveApp.swift:209-212` |
| Quit waits up to 2 s for a pending undoable removal, then saves the position | The same on exit | [same] | `App/RutawaveApp.swift:219-240` |
| Keep the window on top (`NSWindow.level = .floating`) | `OverlappedPresenter.IsAlwaysOnTop` | [same] | `App/Shell/WindowLevel.swift:24-26` |
| Hidden 1 × 1 window hosting the player web view | A WebView2 controller parented to a message-only window (`HWND_MESSAGE`); see [ADR 0002](adr/0002-playback-in-hidden-webview2.md) | [adapted] | `App/PlayerHost.swift:13-34` |
| Mini Player window, 320 pt wide, always floating, dragged by its background, ⌘W closes | Second `Window`, 320 wide, always on top, no title bar text, whole background is the drag region, a small close button; Ctrl+W and Alt+F4 close it | [adapted] | `App/PlayerBar/MiniPlayer.swift` |
| Settings window (system Settings scene), 480 pt wide, ⌘, | Separate non-resizable `Window`, 480 wide, Ctrl+, ; one instance | [same] | `App/Shell/SettingsView.swift:16-38` |
| Native full screen; Full Screen Player ⇧⌘F; Esc leaves | `AppWindow.SetPresenter(FullScreen)`; Full Screen Player on F11; Esc leaves | [adapted] | `App/Shell/FullScreenMonitor.swift:37-77` |
| Debug windows (Player Debug, Call Debug) | Same two windows in Debug builds | [same] | `App/RutawaveApp.swift:69-72` |

### 2.2. Title bar (the macOS toolbar)

The macOS toolbar is a 64 pt transparent strip. On Windows it is the `TitleBar`
control in its tall mode, **48** effective pixels high, so the caption buttons
keep their system size ([ADR 0007](adr/0007-visual-language-on-windows.md)).
The top clearance of every page is therefore 48, not 64.

| macOS (left → right) | Windows (left → right) | Label |
|---|---|---|
| Traffic lights | — (caption buttons are at the right) | [adapted] |
| Sidebar toggle `sidebar.left` | Pane toggle button | [same] |
| **Go** menu, only while the sidebar is hidden: the current section's icon, lists the four sections | The same button and menu | [same] |
| Back, Forward; Back also closes the player page | The same, as two buttons of our own: the title bar control puts its built-in back button before the pane toggle | [same] |
| Search field in the centre: min 160 / ideal 480 (240 below a 1100 window) / max 720, 42 pt high | `AutoSuggestBox` as the title bar content, same widths; height 36 so it fits the 48 strip | [adapted] |
| Avatar 32 pt circle (signed in) or a prominent "Sign in" pill (guest) | The same, immediately left of the caption buttons | [same] |
| — | Minimise, maximise, close | [adapted] |

The four leading buttons share one glass capsule on macOS 26. On Windows they
are four subtle title-bar buttons with no shared background.

### 2.3. Sidebar and content

| macOS | Windows | Label | macOS source |
|---|---|---|---|
| `NavigationSplitView`, sidebar fixed at 240 | `SplitView` (inline), pane 240, with a `ListView` inside | [same] | `ShellView.swift:64-97` |
| Auto-collapse below a window width of 1100; a manual toggle below 1100 is a per-session override; above 1100 the toggle writes the `sidebarCollapsed` preference | The same rules, driven by the window's `SizeChanged` | [same] | `ShellView.swift:141-145, 229-238`, `App/Shell/WindowLayout.swift:4-8` |
| Collapsed means hidden, not an icon rail | Collapsed means hidden; no compact rail | [same] | — |
| Showing the sidebar must not grow the window | `SplitView` never resizes the window; nothing to undo | [same] | `ShellView.swift:240-258` |
| Sections: Home, Explore, Library, Podcasts; re-selecting the active one pops to its root and scrolls to the top | The same | [same] | `App/Navigation/NavigationModel.swift:121-129` |
| One `NavigationStack` per section; browser-like Back/Forward across sections | One `Frame` per section driven by the ported `NavigationModel`; the model, not the frames' own back stacks, is the source of truth | [same] | `NavigationModel.swift` |
| Content max width 1200, centred; pages get their width rounded to the breakpoints 640 and 1100 | The same | [same] | `ShellView.swift:273-278, 326-339` |
| Content scrolls under both bars; top clearance 64, bottom clearance 72 while the player bar shows | Content scrolls under both bars; top clearance 48, bottom clearance 72 | [adapted] | `ShellView.swift:344-365` |
| 64 pt gradient `themeBase → clear` over the top of the content so toolbar controls stay readable | 48 px gradient, the same colours | [adapted] | `ShellView.swift:198-206` |
| System scroll-edge blur (hard at the top, soft at the bottom) | Not available; the top gradient and the acrylic player bar do the job | [dropped] | `ShellView.swift:354` |

---

## 3. Materials, colour and effects

### 3.1. Translucency

Windows has two materials that matter here: **Desktop Acrylic** (blurs what is
behind the window) and **in-app Acrylic** (blurs the app content behind an
element). Liquid Glass has no Windows counterpart; the substitutes keep the
layering, the tint and the shapes.

| macOS (macOS 26) | Windows | Label | macOS source |
|---|---|---|---|
| Window background: ultra-thin material + `themeBase` at 55 % — the desktop shows through | Desktop Acrylic system backdrop with tint `themeBase` and tint opacity 0.55, through a custom `SystemBackdrop` over `DesktopAcrylicController` so the tint can follow the artwork colour | [adapted] [verify] | `App/Theme/Glass.swift:45-67` |
| `glassSurface`: `themeBase` at 70 % behind the shape + Liquid Glass. Used by the search field, the player bar, the toast, the selection bar | In-app `AcrylicBrush` with tint `themeBase`, tint opacity 0.7, clipped to the same shape | [adapted] | `Glass.swift:20-43` |
| System glass on toolbar buttons | Subtle button style (transparent at rest, `surfaceFill` on hover) | [adapted] | `App/Shell/TopBar.swift:20-43` |
| System popover glass (account, guest prompt, add to playlist) | `Flyout` with the default acrylic flyout background, tinted `themeBase` | [adapted] | `Glass.swift:69-76` |
| Rules: glass only above content; never glass on glass; no extra tint, border or shadow on glass | The same rules for acrylic | [same] | macOS `docs/07-designbook.md:145-171` |
| Reduce Transparency: every surface becomes opaque `themeBase` | Windows **Transparency effects** off (`UISettings.AdvancedEffectsEnabled == false`), battery saver, or a remote session: the same opaque fallback. `AcrylicBrush` falls back by itself; the window backdrop is switched by the app | [same] | `Glass.swift:25-41` |
| UI tests force glass opaque | The same switch for UI tests | [same] | `Glass.swift:8-17` |
| Artist photo continued and blurred under the toolbar and sidebar (`backgroundExtensionEffect`) | The hero photo starts at the window top and runs under the title bar; no mirrored extension under the sidebar | [adapted] | `App/Entity/ArtistHeader.swift:104-110` |
| Player bar corners concentric with the window corners, minimum radius 20 | Fixed radius 20 | [adapted] | `App/PlayerBar/PlayerBar.swift:58-64` |

### 3.2. Artwork colour theme

Ported as pure code, bit for bit.

| Step | Rule | macOS source |
|---|---|---|
| Sample | Load the current track's artwork at 32 px, average all pixels | `App/Theme/ArtworkTheme.swift:45-67` |
| Clamp | To HSB; keep the hue; saturation ≤ 0.45; brightness clamped to 0.18…0.28 | `App/Theme/ThemeColor.swift:13-23` |
| Neutral | `#313131` when there is no artwork or the setting is off | `ThemeColor.swift:12` |
| Header top | Base with brightness × 1.15 | `ThemeColor.swift:25-27` |
| Applies to | Window backdrop tint, acrylic tint, flyout tint, top gradient, player page background, search dropdown, row action capsule, artist hero fade, header gradient | — |
| Animation | None in the macOS code; none on Windows | — |
| Test | Secondary text keeps ≥ 4.5:1 on every clamped extreme | `AppTests/ArtworkThemeTests.swift:23` |

### 3.3. Gradients, shadows, hover

| Element | Spec | Label |
|---|---|---|
| Header gradient | Vertical, `themeHeaderTop → themeBase at 0 %`, 400 high, full width, starting at the window top. On album, playlist, podcast pages and Home with a mood chip selected | [same] |
| Artist name fade | `clear → themeBase` behind the name at the bottom of the hero | [same] |
| Chip row edge fade | Opacity mask: opaque to 94 %, transparent at the trailing edge, only when the row overflows | [same] |
| Lyrics bottom fade | Opacity mask over the last 48; content bottom margin 72 | [same] |
| Shadow | One only: search dropdown, black 25 %, radius 16, offset y 4 | [same] |
| Disabled | Opacity 0.4 | [same] |
| Pressed | Opacity 0.7 and scale 0.97 (no scale when animations are off) | [same] |
| Hover | Animated over 0.12 s | [same] |
| Pointer | Hand cursor over links, cards, tiles and clickable artwork; arrow over controls laid on a card | [same] |
| Focus | The macOS app turns the system focus ring off and draws a 2 px `strokeFocus` ring on a few elements. On Windows keyboard focus must always be visible: the system focus visual stays on, recoloured to `strokeFocus` | [adapted] |

Button styles (macOS `App/Components/ButtonStyles.swift`), all [same]:

| Style | Rest | Hover |
|---|---|---|
| Pill | capsule 32 high, `surfaceFill`, text `textPrimary`, medium body, 16 side padding | white overlay 8 % |
| Pill, prominent | capsule, `surfaceInverse`, text `textOnInverse` | black overlay 8 % |
| Icon, lift | label draws its own fill | brightness +0.08 |
| Icon, circle | bare glyph | `surfaceFill` circle behind |
| Icon, highlight | menu-like row | `surfaceFill` rounded rectangle, radius 4 |
| Link | text, `accentLink` or inherited colour | underline, hand cursor |
| Bar icon button | hit area max(size, 32); on = filled glyph in the active tint over a `surfaceFill` circle | circle |
| Circle icon button | 40 circle `surfaceFill` (selected: `surfaceInverse`), glyph 16 | — |

### 3.4. Motion

| Token | macOS | Windows | Use |
|---|---|---|---|
| `hover` | 0.12 s snappy spring | 0.12 s, ease-out | hover fades, toast in/out, progress line |
| `panel` | 0.2 s snappy spring | 0.2 s, ease-out | shelf and chip paging, artwork fade-in, scroll to a row, row reorder, lyrics follow |
| `page` | 0.5 s smooth spring | 0.5 s, ease-out (cubic) | player page slide from the bottom |
| `pageSettled` | 0.8 s | 0.8 s | when the slid page counts as settled |
| `push` | 0.5 s system push | `Frame` navigation with a slide-from-right transition; section roots appear in place | page push |
| `toastDuration` | 3 s | 3 s | plain toast |
| `toastActionDuration` | 6 s | 6 s | toast with Undo |

- Springs become eased animations of the same duration. [adapted]
- **Animation effects** off (`UISettings.AnimationsEnabled == false`) turns
  every app animation off, as Reduce Motion does on macOS. [same]
- Symbol transitions: play ↔ pause and the volume glyph swap with a 0.12 s
  cross-fade; the now-playing waveform is three bars animated in a loop,
  static at 70 % opacity when paused or when animations are off. [adapted]
- Karaoke: the word fill is driven by the composition clock
  (`CompositionTarget.Rendering`); whole-word steps when animations are off.
  [adapted]
- Not used on macOS and not added: shared-element transitions, haptics.

---

## 4. Design tokens

### 4.1. Colours

All [same]. The app is dark only. The "Contrast" column is the macOS Increase
Contrast variant; on Windows it applies when a **contrast theme** is on, except
that text and strokes then use the system contrast colours (§8.1).

| Token | Default | Contrast | Use |
|---|---|---|---|
| `themeBase` | `#313131` | `#313131` | neutral base; replaced at run time by the artwork colour |
| `surfaceFill` | white 10 % | white 16 % | chips, pills, round buttons, hovered rows, tiles, artwork placeholder |
| `surfaceRaised` | white 12 % | white 18 % | selected row, dropdown, tooltip |
| `surfaceField` | white 15 % | white 22 % | text fields on the opaque fallback |
| `surfaceInverse` | `#F1F1F1` | `#FFFFFF` | primary play button, prominent pill, selected chip |
| `textPrimary` | `#F1F1F1` | `#FFFFFF` | titles, body |
| `textSecondary` | white 70 % | white 88 % | subtitles, durations |
| `textTertiary` | `#AAAAAA` | `#CCCCCC` | field icons, placeholder glyphs, explicit badge |
| `textOnInverse` | `#0F0F0F` | `#000000` | text on inverse surfaces |
| `textDisabled` | `#717171` | `#999999` | disabled menu rows |
| `accentProgress` | `#FF0033` | `#FF0033` | progress fill and knob, drop indicator, active repeat / shuffle / Up next / Lyrics glyphs; also the app accent: switches, sliders, the selected segment |
| `accentLink` | `#3EA6FF` | `#8AC8FF` | text links (Retry, Undo, More/Less, "Playing from" source) |
| `strokeSubtle` | white 20 % | white 45 % | progress track, dividers |
| `strokeFocus` | `#F1F1F1` | `#FFFFFF` | focus visual |
| `scrim` | black 60 % | — | overlays on artwork |
| `shadow` | black 25 % | — | dropdown shadow |

The Windows accent colour of the user is **not** used: the app overrides the
accent resources with `accentProgress` so switches, sliders and the selected
segment are red, as on macOS. [same]

App icon gradient: `#E8253F → #9E0E24`. Brand red in badges and the banner:
`#E8253F`.

### 4.2. Typography

Font: **Segoe UI Variable** (the Windows 11 system font) in place of SF Pro.
[adapted]

| Token | macOS | Windows | Use |
|---|---|---|---|
| `display` | 40 bold | 40 bold | entity titles, page titles, artist name |
| `shelfTitle` | 24 bold | 24 bold | shelf headers, page headings, dialog titles, account name |
| `shelfStrapline` | 12 | 12 | uppercase line above a shelf title |
| `body` | 13 | **14** | body, metadata, durations |
| `title` | 13 medium | **14 semibold** | track and card titles, section titles |
| `button` | 13 medium | **14 semibold** | pills, chips |
| `caption` | 12 | 12 | subtitles, time label, hints |
| lyrics | 18 regular; current line 20 semibold; line spacing 8 | the same | Lyrics tab |
| explicit badge | 10 bold | 10 bold | "E" |

Body text is 14, not 13: 14 is the Windows body size and Segoe UI Variable at
13 reads smaller than SF Pro at 13. Row heights are unchanged, so layouts do
not move ([ADR 0007](adr/0007-visual-language-on-windows.md)). Times and ranks
use tabular digits.

### 4.3. Spacing, sizes, radii

All [same] except the top bar height.

| Group | Values |
|---|---|
| Spacing scale | 4, 8, 12, 16, 24, 32, 48 |
| Page side padding | 32 when the page is ≥ 1100 wide, else 24 |
| Shelf gap | 48 vertical; card gap 16 |
| Radii | thumbnail 4; card 8; tile 12; cover 12; player bar 20; pills, chips, fields = capsule |
| Bars | title bar **48** (macOS 64); player bar 64; floating inset 8; progress 3 (5 on hover); knob 12 |
| Sidebar | width 240; auto-collapse below 1100; playlist thumbnail 32 |
| Window | minimum 720 × 600; default 1280 × 800; content max width 1200 |
| Icons | pin 10; trend 12; row 16; bar 20; sidebar 24; transport 20 in a 32 target; play 24 in a 36 target |
| Hit target | 32 × 32 minimum; pill height 32 |
| Player bar | artwork 40 × 40 (video 71 × 40); centre block max 560; volume slider 80 |
| Avatar | 32 (title bar), 64 (account flyout header), 24 (identity rows) |
| Mini Player | width 320; artwork 64; padding 12 |
| Chips | height 36; shelf arrow buttons 36 |
| Cards | 180 × 180 minimum, stretching to fill; play button 40; Explore tile min height 108 |
| Rows | compact 56 (thumbnail 48); detailed 64 (thumbnail 48); numbered 48 (thumbnail 32); rank column 56; explicit badge 14; quick picks 4 rows per column; row column min width 440; artist column min width 280 |
| Breakpoints | page width 1100 (wide) and 640 (header side by side, player artwork shown); bar width 900 (compact bar) and 1100 (volume slider always visible) |
| Entity | cover 240 (160 below 640); artist hero 360 high; action button 40; play button 64 |
| Player page | artwork max 560; right panel 360–420; padding 32 horizontal, 48 top, 16 bottom |
| Search | field 36 high (macOS 42); text row 48; entity row 56; 4 rows per section |
| Drag | drop indicator: 2 line with a 6 dot |
| Opacities | unavailable 0.4; pressed 0.7; paused glyph 0.7; hover tint 0.08; acrylic tint 0.7; window tint 0.55 |

### 4.4. Icons

SF Symbols are replaced by **Segoe Fluent Icons**, the icon font Windows 11
ships, so no icon files are bundled. [adapted] The rule "outline at rest,
filled when on" stays: where the font has no filled twin, the "on" state is
the same glyph in the active tint on a `surfaceFill` circle, which the macOS
app already does for bar buttons.

The table gives the intended glyph by its name in the Segoe Fluent Icons list.
Row 4.1 of the backlog resolves each name to its code point in one resource
dictionary and reviews the result next to the macOS screenshots; a symbol with
no acceptable glyph gets a small vector path in the same dictionary.

| SF Symbol (macOS) | Segoe Fluent Icons glyph | Used for |
|---|---|---|
| `house` | Home | Home section |
| `safari` | Globe | Explore section |
| `books.vertical` | Library | Library section |
| `mic` | Microphone | Podcasts section |
| `sidebar.left` | GlobalNavButton | sidebar toggle |
| `chevron.left` / `.right` / `.up` / `.down` | ChevronLeft / ChevronRight / ChevronUp / ChevronDown | back, forward, shelf arrows, player page |
| `magnifyingglass` | Search | search field, suggestion rows |
| `xmark.circle.fill`, `xmark` | Cancel | clear field, close |
| `person.crop.circle` | Contact | avatar placeholder, Account tab |
| `checkmark` | CheckMark | selected option, "Played" |
| `exclamationmark.triangle` | Warning | permission row |
| `clock` | Clock | History |
| `clock.arrow.circlepath` | History | search history row |
| `trash` | Delete | delete history entry, delete playlist |
| `plus` / `minus` | Add / Remove | new playlist, exception list |
| `pin.fill` | Pinned | "Auto-generated" |
| `heart.fill` | HeartFill | Liked music placeholder |
| `music.note` | MusicNote | artwork placeholder, notification-area icon fallback |
| `ellipsis` | More | ⋯ menus |
| `link` | Link | copy link |
| `line.3.horizontal.decrease` | Filter | filter field |
| `arrow.up.arrow.down` | Sort | sort menu |
| `play.fill` / `pause.fill` | Play / Pause | transport |
| `backward.fill` / `forward.fill` | Previous / Next | transport |
| `repeat` / `repeat.1` | RepeatAll / RepeatOne | repeat |
| `shuffle` | Shuffle | shuffle |
| `hand.thumbsup` (`.fill`) | Like (LikeDislike set) | like |
| `hand.thumbsdown` (`.fill`) | Dislike | dislike |
| `speaker.slash.fill` | Mute | volume 0 or muted |
| `speaker.wave.1.fill` / `.2` / `.3` | Volume1 / Volume2 / Volume3 | volume levels |
| `list.bullet` | BulletedList | Up next |
| `music.mic` | Microphone (with a note path if needed) | Lyrics |
| `waveform` | three animated bars (drawn, §3.4) | now playing |
| `square` / `checkmark.square.fill` | Checkbox / CheckboxComposite | row checkbox |
| `text.line.first.and.arrowtriangle.forward` | Next | Play next |
| `text.line.last.and.arrowtriangle.forward` | BulletedList | Add to queue |
| `text.badge.plus` | Add | Add to playlist |
| `minus.circle` | Remove | remove from queue / playlist / history |
| `square.and.arrow.up` | Share | Share |
| `pencil` | Edit | Edit playlist |
| `arrowtriangle.up.fill` / `.down.fill` | CaretSolidUp / CaretSolidDown | chart trend |
| `bookmark` / `bookmark.fill` | two drawn paths (Bookmarks is a list with a ribbon) | save to library |
| `dot.radiowaves.left.and.right` | drawn path | radio |
| `person.badge.plus` | AddFriend | subscribe |
| `music.note.list` | MusicInfo | Explore tile: New releases |
| `chart.line.uptrend.xyaxis` | AreaChart | Explore tile: Charts |
| `face.smiling` | Emoji2 | Explore tile: Moods & genres |
| `gearshape` | Settings | General tab |
| `play.circle` | PlayBadge12 / Play in a circle | Playback tab |
| `puzzlepiece.extension` | Puzzle | Extras tab |
| `arrow.triangle.2.circlepath` | Sync | Updates tab |
| `keyboard` | KeyboardClassic | Shortcuts tab |

### 4.5. App icon

The same artwork as the macOS icon: a play triangle inside three nested wavy
five-petal rings (the ruta flower) on the red gradient `#E8253F → #9E0E24`,
in a rounded square. Source vectors:
macOS `App/AppIcon.icon/Assets/{play,ring-inner,ring-middle,ring-outer}.svg`
and `icon.json`. Windows needs an `.ico` with 16, 20, 24, 32, 40, 48, 64 and
256 px images, PNG assets for notifications, and a monochrome-friendly 16 px
variant for the notification area. [same]

---

## 5. Controls and layout

| macOS (SwiftUI) | Windows (WinUI 3) | Notes |
|---|---|---|
| `ScrollView` + `LazyVStack` | `ListView` (rows) or `ItemsRepeater` in a `ScrollView` | virtualised |
| `LazyVGrid(.adaptive(min: 180))` | `ItemsRepeater` with `UniformGridLayout`, min item width 180, items stretched | |
| Card carousel: whole cards fill the width, snap to cards, arrows page by the visible count, bleeds into the page margins, no scroll bar | Horizontal `ScrollView` + `ItemsRepeater`; card width computed from the viewport so whole cards fit (min 180, gap 16); mandatory snap points; arrows animate to the next page in 0.2 s | [same] |
| `List` + `.onMove` (queue) | `ListView` with `CanReorderItems` | built-in reorder |
| `List(selection:)` sidebar | `ListView` single selection | arrows move and navigate |
| Track list selection: click, ⌘-click, ⇧-click, ⇧↑/↓, ⌘A | `ListView` `SelectionMode="Extended"` — Ctrl-click, Shift-click, Shift+arrows, Ctrl+A are built in | [adapted] |
| `ViewThatFits`, custom `Layout` | `VisualStateManager` with width triggers, or a small custom panel where the choice depends on measured content | entity action row has four fallbacks |
| `Picker(.segmented)` | `Segmented` from the Windows Community Toolkit, selected segment `accentProgress` | player tabs, Library sections |
| `Picker(.menu)` | `ComboBox` | chart country, privacy, settings |
| `Menu` buttons (⋯, Sort, Save, Go) | `Button` with a `MenuFlyout` | no drop arrow |
| `.contextMenu` | `ContextFlyout` = the same `MenuFlyout`, from one builder | §9.11 |
| `.sheet` | `ContentDialog` | sign in, new / edit playlist |
| `.popover` | `Flyout` | account, guest prompt, add to playlist |
| `.confirmationDialog`, `.alert` | `ContentDialog` with a destructive primary button | |
| `Toggle(.switch)` | `ToggleSwitch` with the On/Off text hidden | |
| `Slider` | `Slider` | volume |
| `ProgressView` | `ProgressRing` | |
| `TextField` | `TextBox`; multi-line with `AcceptsReturn` | |
| `Form(.grouped)` in Settings | `SettingsCard` / `SettingsExpander` from the Windows Community Toolkit | the Windows 11 settings look |
| `TabView` (Settings tabs with icons) | `SelectorBar` with icons above the cards | |
| `ContentUnavailableView` | the ported `LoadErrorView` / `EmptyPageView` | text only, no icon |
| `.redacted(reason: .placeholder)` | skeleton templates: the real layout with `surfaceFill` blocks, not interactive, hidden from Narrator; no shimmer | |
| `ShareLink` | the Windows share dialog (`DataTransferManager` for a window) | "Share" menu item |
| `NSPasteboard` | `Clipboard` | "Copy link" |
| `.draggable` / `.dropDestination` with private types + a public URL | `CanDrag` / `DragStarting` and `AllowDrop` / `Drop` with a private data format + the web link | §9.12 |
| TipKit `TipView` | `TeachingTip`-style inline banner + a "shown" flag in settings | one-time multi-select tip |
| `.help` tooltips | `ToolTipService.ToolTip` | every icon button |
| `.onHover`, `.onContinuousHover` | `PointerEntered` / `PointerMoved` | seek tooltip follows the pointer |
| `AsyncImage`, `ArtworkImage` with an `NSCache` and ImageIO down-sampling | `BitmapImage` with `DecodePixelWidth` set to the display size; fade-in 0.2 s on first load; one retry after 1 s; `surfaceFill` placeholder with a glyph at 35 % of the short side | the platform caches decoded images |
| `UndoManager` (Edit ▸ Undo for toast actions) | a small undo stack owned by the toast centre; Ctrl+Z / Ctrl+Y | Windows has no window undo manager |
| `@Observable` models | view models with `CommunityToolkit.Mvvm` (`ObservableObject`, source-generated properties), in a platform-neutral library | [ADR 0003](adr/0003-solution-structure-and-porting-rules.md) |

---

## 6. Platform services

### 6.1. Playback, sign-in, API

| macOS | Windows | Label | Decision |
|---|---|---|---|
| Hidden `WKWebView` playing `music.youtube.com/watch` | Hidden WebView2 controller on a message-only window | [adapted] | [ADR 0002](adr/0002-playback-in-hidden-webview2.md) |
| `bridge.js` posting to `window.webkit.messageHandlers.player` | The same file; the post call becomes `window.chrome.webview.postMessage` | [same] | ADR 0002 |
| `callAsyncJavaScript` returning a boolean | DevTools `Runtime.evaluate` with `awaitPromise` (`ExecuteScriptAsync` does not await the promise) | [adapted] | ADR 0002 |
| `WKWebsiteDataStore.nonPersistent()` for guests, `.default()` when signed in | An InPrivate profile for guests, the default profile when signed in, in one user data folder under `%LOCALAPPDATA%\RutaWave\WebView2` | [adapted] | ADR 0002 |
| `inactiveSchedulingPolicy = .none`, autoplay without a gesture | `--autoplay-policy=no-user-gesture-required`; throttling checked in the VM | [verify] | ADR 0002 |
| `webViewWebContentProcessDidTerminate` | `CoreWebView2.ProcessFailed` | [same] | ADR 0002 |
| Sign-in `WKWebView` with a Safari user agent | Sign-in WebView2 in a dialog with the runtime's own Edge user agent | [verify] | [ADR 0004](adr/0004-session-and-settings-storage.md) |
| `WKHTTPCookieStoreObserver` | Cookies re-read on every navigation event | [adapted] | ADR 0004 |
| Keychain item with the session cookies | DPAPI-protected file `%LOCALAPPDATA%\RutaWave\session.bin` | [adapted] | ADR 0004 |
| `URLSession`, ephemeral, no cookie storage, redirects rejected | `HttpClient` over a `SocketsHttpHandler` with `UseCookies = false`, `AllowAutoRedirect = false` | [same] | — |
| `CryptoKit` SHA-1 for `SAPISIDHASH` | `System.Security.Cryptography.SHA1` | [same] | — |
| Safari version read from `/Applications/Safari.app` for the user agent | WebView2 Runtime version read from the environment for the user agent | [adapted] | ADR 0004 |
| `Locale.current` → `hl` / `gl` | `CultureInfo.CurrentUICulture` / `RegionInfo.CurrentRegion` | [same] | — |
| `UserDefaults` | One JSON file `%LOCALAPPDATA%\RutaWave\settings.json` behind the ported `Preferences` type, with a change notification | [adapted] | ADR 0004 |
| `os.Logger` with privacy annotations | `Microsoft.Extensions.Logging` to the debugger and a rolling file; ids hashed, titles and cookies never logged | [adapted] | — |
| `NWPathMonitor` | `NetworkInformation.NetworkStatusChanged` | [same] | — |

### 6.2. System media controls

| macOS | Windows | Label |
|---|---|---|
| Control Centre / lock screen Now Playing, through WebKit's Media Session driven from an isolated script world | System Media Transport Controls: the flyout above the volume slider, the lock screen, Bluetooth and keyboard media keys | [adapted] |
| Title, artist, album, artwork, position; "not playing" during an ad | The same fields | [same] |
| Actions: play, pause, previous, next, seek to a position; no ±10 s skip | The same buttons and the position-change request | [same] |
| Updated only on real changes, never on time ticks | The same reducer (`NowPlayingRules`), ported | [same] |

How: [ADR 0005](adr/0005-system-media-controls.md).

### 6.3. Notification area, taskbar, start-up

| macOS | Windows | Label |
|---|---|---|
| Menu bar item (optional, off by default), `music.note` glyph, tooltip "RutaWave" | Notification-area icon (optional, off by default), the app icon, tooltip "RutaWave" or "Title — Artist" | [adapted] |
| Left click: menu, or play/pause when the setting is on; right click or ⌥-click: menu | Left click: show the window, or play/pause when the setting is on; right click: menu | [adapted] |
| Menu: header "Title — Artist" or "Not playing"; Play/Pause, Previous, Next; Mini Player; Show RutaWave; Check for Updates…; Quit | The same menu | [same] |
| Dock menu: header, Play/Pause, Previous, Next | Taskbar thumbnail toolbar: Previous, Play/Pause, Next | [adapted] |
| "Hide the Dock icon" (needs the menu bar item) | "Keep running in the notification area when the window is closed" (needs the notification-area icon) | [adapted] |
| No Dock badge or progress | No taskbar badge or progress | [same] |
| "Open at login" (`SMAppService`), with the approval state and a link to Login Items | "Start with Windows": a value under `HKCU\…\CurrentVersion\Run`; the state shown respects a disable made in Task Manager; link to **Settings ▸ Apps ▸ Startup** | [adapted] [verify] |
| Relaunch for the language change (`NSWorkspace.openApplication`) | Restart through the Windows App SDK restart API | [adapted] |

### 6.4. Notifications

| macOS | Windows | Label |
|---|---|---|
| `UNUserNotificationCenter`; fixed identifier `track-change`, each post replaces the previous one | `AppNotificationManager`; tag `track-change`, same replacement | [same] |
| Title = track, body = artist, artwork attachment (≤ 1 MB, image type, 2 s timeout, no redirects, allow-listed hosts) | The same content; the artwork is downloaded to a temporary file under the same limits | [same] |
| Posted only when the plugin is on, the app is not in front, and permission is granted; not for ads; not for the track restored at launch; a track that starts paused is announced when it first sounds | The same rules (`TrackNotificationRules`), ported | [same] |
| Permission requested lazily; a denied state shows a row with "Open Notification Settings" | No prompt on Windows; when notifications are off for the app, the same row links to **Settings ▸ System ▸ Notifications** | [adapted] |
| Click shows the main window | The same | [same] |
| "Update available" notification, click runs the update check | The same | [same] |

### 6.5. Links and instances

| macOS | Windows | Label |
|---|---|---|
| `rutawave://` URL scheme | Registered per user with the Windows App SDK activation registration at start-up | [same] |
| `https://music.youtube.com/…` opened with the app | Accepted as a command-line argument and as text dropped on the window; the app does not register as an `https` handler | [same] |
| `.webloc` files | — | [dropped] macOS file type |
| Link grammar (`MusicLink`): `/`, `explore`, `library`, `history`, `new_releases`, `charts`, `moods_and_genres`, `watch?v=&list=`, `playlist?list=`, `browse/<id>`, `channel/<UC…>`, `podcast/<id>`, `search?q=` | The same parser, ported with its tests | [same] |
| Links never spawn extra windows | Single instance: a second launch redirects its activation to the first and exits | [adapted] |

### 6.6. Calls

| macOS | Windows | Label |
|---|---|---|
| A "call" = another app is recording from an audio input; detected through CoreAudio process objects, never opening the microphone | A "call" = another process has an **active audio session on a capture device**; detected by enumerating WASAPI sessions on the capture endpoints, never opening the microphone | [adapted] [verify] |
| Debounce: 1.5 s to enter, 5 s to leave | The same | [same] |
| Not a call: own process; system dictation and voice-memo apps; user exceptions (bundle ids, matching helpers) | Not a call: own process; a built-in list of Windows system processes found in the spike; user exceptions (executables picked in a file dialog, matched by executable name) | [adapted] |
| Any read error keeps the previous state | The same | [same] |
| Reaction rules in `PlaybackService` (pause, hold a pending start, resume only if the pause was ours) | Ported unchanged | [same] |

### 6.7. Updates and distribution

| macOS | Windows | Label |
|---|---|---|
| DMG, drag to Applications | Per-user installer (`Setup.exe`), no administrator rights | [adapted] |
| Sparkle 2, appcast from GitHub Releases | Velopack, release feed from GitHub Releases | [adapted] |
| Channels: stable, beta; a beta build starts on beta; beta → stable never installs an older version | The same, per architecture | [same] |
| Automatic check on; automatic download and install off; install on quit | The same | [same] |
| Developer ID signing and notarisation | Authenticode signing | [adapted] |
| arm64 only | x64 and ARM64 | [decision] |

Details: [ADR 0006](adr/0006-packaging-updates-and-targets.md).

---

## 7. Keyboard

⌘ becomes Ctrl. Three rules shape the rest:

- **No Ctrl+Alt+letter.** On many layouts, the Ukrainian one included,
  Ctrl+Alt is AltGr and types a character. ⌥⌘ shortcuts move to Ctrl+Shift.
- **No Ctrl+Alt+arrow.** Graphics drivers have used it for screen rotation.
- **Windows conventions where they exist:** Alt+←/→ for back and forward, F11
  for full screen, Delete to remove, Ctrl+Y to redo.

| Command | macOS | Windows |
|---|---|---|
| Settings | ⌘, | Ctrl+, |
| New playlist | ⌘N | Ctrl+N |
| Undo / Redo (toast actions) | ⌘Z / ⇧⌘Z | Ctrl+Z / Ctrl+Y (also Ctrl+Shift+Z) |
| Toggle sidebar | ⌃⌘S | Ctrl+B |
| Full Screen Player | ⇧⌘F | F11 |
| Show the main window | ⌘0 | — (notification-area icon, taskbar) |
| Mini Player | ⇧⌘M | Ctrl+Shift+M |
| Back / Forward | ⌘[ / ⌘] | Alt+← / Alt+→; mouse buttons 4 / 5 |
| Home / Explore / Library / Podcasts | ⌘1 / ⌘2 / ⌘3 / ⌘4 | Ctrl+1 / Ctrl+2 / Ctrl+3 / Ctrl+4 |
| Filter (on a page with a filter), else Search | ⌘F | Ctrl+F |
| Search | ⌘L | Ctrl+L (also Ctrl+E) |
| Play / Pause | Space | Space |
| Previous / Next | ⌘← / ⌘→ | Ctrl+← / Ctrl+→ |
| Seek back / forward 10 s | ⇧⌘← / ⇧⌘→ | Ctrl+Shift+← / Ctrl+Shift+→ |
| Volume up / down (5 %) | ⌘↑ / ⌘↓ | Ctrl+↑ / Ctrl+↓ |
| Mute | ⌥⌘↓ | Ctrl+M |
| Repeat / Shuffle | ⌘R / ⌘S | Ctrl+R / Ctrl+S |
| Like / Dislike | ⌥⌘L / ⌥⌘D | Ctrl+Shift+L / Ctrl+Shift+D |
| Move selected rows up / down | ⌥⌘↑ / ⌥⌘↓ | Alt+Shift+↑ / Alt+Shift+↓ |
| Player page | ⌘P | Ctrl+P |
| Up next | ⌥⌘U | Ctrl+Shift+U |
| Show current track | ⌘J | Ctrl+J |
| Remove selected rows | ⌫ | Delete (Backspace also works) |
| Select all rows | ⌘A | Ctrl+A |
| Close the Mini Player | ⌘W | Ctrl+W, Alt+F4 |
| Quit | ⌘Q | Ctrl+Q; "Quit" in the notification-area menu |
| Shuffle from the Play button | ⌥-click | Alt-click |

Rules carried over unchanged:

- Shortcuts that use the arrow keys are off while the search or filter field
  has focus, so the field keeps word navigation.
- Playback shortcuts are off when there is no track.
- Space plays or pauses only when no text field and no button has focus.
- Search field: ↑/↓ move through suggestions and wrap; Enter runs the
  highlight or the typed query; Esc closes the list, then clears the text,
  then leaves the field.
- Filter field: Esc clears, a second Esc leaves.
- Player page: Esc clears the queue selection, then closes the page; in Full
  Screen Player Esc leaves it.
- Track lists: Enter or double-click plays; ↑/↓ do not wrap; Esc clears the
  selection; one selection per page.
- Dialogs: Enter is the default action, Esc cancels.
- Focus order: title bar → sidebar → content → player bar. The sidebar is out
  of the tab order while the player page is open.

**Where the commands live without a menu bar.** Windows apps of this kind have
no menu bar, and the macOS menu bar is the only place some commands are
visible. On Windows every command of the table is a keyboard accelerator, and:

- playback commands are in the player bar and its ⋯ menu;
- navigation commands are in the title bar and the sidebar;
- Settings, History and Sign out are in the account flyout; guests get
  Settings from a gear button in the same place;
- Mini Player, Check for Updates and Quit are in the notification-area menu
  and in the account flyout;
- Settings ▸ Shortcuts lists all of them, as on macOS.

Mouse: buttons 4 / 5 go back and forward; the wheel over the volume control
changes the volume in 5 % steps; a horizontal touchpad swipe does **not**
navigate (WinUI has no back-swipe convention). [adapted]

---

## 8. Accessibility and localisation

### 8.1. Accessibility

| macOS | Windows | Label |
|---|---|---|
| VoiceOver labels on every control; row label = number, title, artists, album, duration + "Liked", "Now playing", "Paused", "Unavailable" | `AutomationProperties.Name` with the same composed texts, read by Narrator | [same] |
| Traits: selected, header, container | `AutomationProperties` heading level, landmark type, selection state through the control's automation peer | [same] |
| Announcements: toasts, offline banner, the row reached with arrow keys | Live regions (`AutomationProperties.LiveSetting`) and `RaiseNotificationEvent` | [same] |
| Progress line as a slider "Playback position", value "0:07 of 3:47", adjust ±10 s; volume as adjustable with a percent value | Custom automation peers exposing the range-value pattern with the same names and steps | [same] |
| Reduce Motion | **Animation effects** off: all app animations off, symbol swaps instant, waveform static, karaoke by whole words, no press scale | [same] |
| Reduce Transparency | **Transparency effects** off: opaque `themeBase` everywhere (§3.1) | [same] |
| Increase Contrast: asset-catalog variants | **Contrast themes**: surfaces use the Contrast column of §4.1; text, strokes, focus and disabled states use the Windows system contrast colours; acrylic is off; the artwork colour theme is off | [adapted] |
| Differentiate Without Colour: an "on" bar button uses a filled-in-circle glyph | Applied when a contrast theme is on | [adapted] |
| Text size: body tokens are system text styles; 40 and 24 headings are fixed | Windows **Text size** scales all text, headings included; layouts must hold up to 150 % | [adapted] |
| Keyboard: everything hover-only is also in the context menu and reachable by Tab | The same | [same] |
| Automated audit in UI tests (Xcode accessibility audit) | Accessibility Insights for Windows on each screen, by hand, before each release; automated UI tests check names and focus order | [adapted] |

### 8.2. Localisation

| macOS | Windows | Label |
|---|---|---|
| One String Catalog, `App/Localizable.xcstrings`, 398 keys, English source, Ukrainian translation | `.resw` resources for `en-US` and `uk-UA`, **generated** from that catalog by a script kept in this repository; the generated files are committed | [adapted] |
| Plural forms in the catalog (Ukrainian one / few / many / other) | Keys with a suffix per form (`.one`, `.few`, `.many`, `.other`) and a small plural selector for English and Ukrainian | [adapted] |
| A test requires a Ukrainian value for every key and every plural form | The same test over the `.resw` files | [same] |
| Language picker: System / English / Українська; needs a restart | The same, through the app language override of the Windows App SDK; restart offered | [same] [verify] |
| Strings that name macOS things ("menu bar", "Dock", "Login Items", ⌘ glyphs) | Replaced by Windows wording in a small override file next to the generator, in both languages | [adapted] |
| Locale-aware durations and dates | .NET culture-aware formatting | [same] |
| Server text shown verbatim; left-to-right only; the name "RutaWave" is never translated | The same | [same] |

---

## 9. Screens

Each screen is reproduced with the layout of the macOS code. This section is
the checklist for visual parity; the macOS files named are the specification.

### 9.1. Sidebar

macOS: `App/Shell/SidebarView.swift`.

- Four section rows with icon and label.
- "Playlists" section: "New playlist" pill (guests get the "Sign in to create
  playlists" flyout); playlist rows with a 32 cover (radius 4), title up to
  two lines, subtitle one line; Liked music pinned, with a heart placeholder
  and "Auto-generated".
- Guest: a card with the explanation and a "Sign in" pill.
- States: three skeleton rows; "Your playlists will show up here."; "Couldn't
  load playlists" + Retry.
- Context menu: Play, Shuffle, Play next, Add to queue, Copy link, Share; then
  Delete playlist… / Remove from library / Remove from library or delete….
- Drop target: tracks dropped on a playlist are added; on Liked music they are
  liked (max 500); refused on a playlist known not to be owned.
- Keyboard: arrows move and navigate; Delete asks to delete or remove.
- 48 bottom margin.

### 9.2. Browse pages

Home, Explore, New releases, Moods & genres, a mood category, "More", Charts.
macOS: `App/Browse/BrowseScreen.swift`, `ShelfView.swift`, `ChartsScreen.swift`.

- Vertical scroll: optional page title (`display`), optional header, chip row,
  shelves 48 apart, paging footer.
- Home: mood chips; selecting one filters the shelves and shows the header
  gradient.
- Charts: a country picker above the shelves.
- Shelf header: optional uppercase strapline, title 24 bold; at the right a
  "Show all" pill and two 36 round arrows, shown only when the carousel
  overflows.
- Shelf layouts: `cards` (carousel), `rows` (carousel of columns of four
  rows, column min 440, 280 for artists), `grid` (adaptive, min 180), `list`,
  Explore tiles (three equal tiles, min height 108, radius 12), mood / genre
  link grid (min 180, 64 high, radius 8, a 4 coloured stripe at the leading
  edge, at most two rows when the shelf has "Show all").
- States: a skeleton of the real layout per page type; "Couldn't load …" +
  Retry; page-specific empty text; paging spinner or "Couldn't load more" +
  Retry. Reloads when the network returns.

### 9.3. Search

macOS: `App/Search/*`.

- Field: search glyph, placeholder "Search songs, albums, artists", clear
  button when not empty. Leaving a results page empties the field.
- Dropdown, never taking focus from the field: history rows (48, history
  glyph, delete button), text suggestions (48, the typed prefix in primary and
  the rest in secondary), a divider, entity rows (56, 40 thumbnail, round for
  artists). `surfaceRaised` over `themeBase`, bottom corners radius 8, the one
  shadow of the app.
- Opens on a click in the field, on typing, on Ctrl+F / Ctrl+L, on ↑/↓ —
  never when focus merely returns. Debounce 150 ms. History limit 7, signed in
  only. Errors hide the list silently.
- An entity row opens its page; a song starts a radio.
- Results: chip row ("All" + server filters). All: "Top result" card, then a
  section per type (four rows) with "Show all". Filtered: one list or an
  adaptive grid with infinite paging (prefetch ten items before the end).
- "Showing results for X" + "Search instead for Y".
- Top result card: `surfaceFill` panel, radius 12, padding 16; artwork 240
  (round for artists); title 24 bold; pills by type.
- States: skeleton per filter type; "Couldn't load search results"; a
  no-results view naming the query.

### 9.4. Library

macOS: `App/Library/LibraryScreen.swift`.

- Header: "Library" (24 bold); filter field (200 × 32 capsule); sort menu pill;
  History pill. Two lines when it does not fit.
- Section switcher: segmented (Playlists, Songs, Albums, Artists,
  Subscriptions), a combo box when too narrow.
- Playlists / Albums: adaptive grid (min 180), "New playlist" card first
  (hidden while filtering), "Liked music" second. Songs: "Play" (prominent) and
  "Shuffle" pills, the one-time tip, detailed rows with selection. Artists /
  Subscriptions: artist rows.
- Filter: every word must match title, artist or album, ignoring case and
  diacritics; all pages load while it is active, with a spinner in the field.
- States: skeletons per section; "Couldn't load your library"; per-section
  empty hints; a no-match view. Guest: "Enjoy your favourite music" + Sign in.

### 9.5. History and Podcasts

macOS: `App/Library/HistoryScreen.swift`, `PodcastsScreen.swift`.

- History: rows grouped by day; "Remove from history" in the context menu and
  the selection bar; Delete removes the selection; the removal is sent when
  its Undo toast closes.
- Podcasts: "Saved shows" (card grid), "Episodes for Later" (episode rows),
  "Channels" (artist rows with round avatars); each section with its own
  skeleton, inline error, empty hint and paging footer.
  "Couldn't load your podcasts" only when all three fail. [adapt] A section
  asks for its next page when its end is ten items below the window; the
  macOS footers are in a plain `VStack` and ask without any scrolling.

### 9.6. Entity pages

macOS: `App/Entity/*`.

- Album / playlist / podcast header: wide (page ≥ 640) cover 240 at the left
  and the text column at the right, bottom-aligned, gap 32; narrow: stacked,
  cover 160. Title 40 bold up to two lines, explicit badge, owner links,
  secondary lines, description of three lines with More / Less.
- Action row: Play — a 64 circle, `surfaceInverse`, toggling to pause while
  this page plays, Alt-click shuffles; Shuffle pill; Save to library / Remove
  from library pill; copy-link and ⋯ round buttons (40); filter field at the
  trailing end. Four responsive fallbacks, from titled buttons with the filter
  on one line down to icon-only buttons with the filter below.
- ⋯: Play next, Add to queue, Like all, Dislike all (asks first), Edit
  playlist… (own), Share.
- Album body: numbered rows (48); then shelves. Playlist body: the tip banner;
  detailed rows; own playlists reorder by drag with the red insertion line,
  Alt+Shift+↑/↓ and Delete; a "Suggestions" list with an "Add" pill per row.
  Podcast body: episode rows with paging; Play is "Play latest", and there is
  no Shuffle, filter or ⋯.
- Artist page: hero image full width × 360, running under the title bar; name
  40 bold over a fade; Shuffle (prominent), Radio, Subscribe / Subscribed,
  subscriber count, copy-link and ⋯; shelves; "About" with expandable text.
- States: skeleton; "This … isn't available" + Back; "Couldn't load this …" +
  Retry; inline paging error; per-type empty notes.

### 9.7. Player bar

macOS: `App/PlayerBar/*`.

- Shown once a track is loaded or starting. Floating acrylic panel, 64 high,
  inset 8 from the left, right and bottom, radius 20, padding 16. A click on
  its background toggles the player page. Tracks dropped on it play next.
- Progress line on the top edge, inset by the corner radius: 16 hit area, 3
  track, 5 on hover or drag with a 12 red knob and a time tooltip following
  the pointer; click seeks; drag scrubs and seeks on release; disabled during
  an ad or with an unknown duration.
- Left: Previous, Play / Pause (ring while buffering), Next (disabled during
  an ad), time label "0:07 / 3:47" (click toggles to remaining; width reserved
  for the widest value), Repeat, Shuffle.
- Centre (max 560): artwork 40, title (or "Ad"), subtitle with artist links
  and an album link, Like, Dislike (setting), ⋯.
- Right: volume (four speaker states; click mutes; slider 80, always visible
  at ≥ 1100 bar width, otherwise appearing on hover; wheel changes volume),
  Up next, Lyrics (disabled without lyrics), chevron.
- Below 900 bar width the time label, Repeat and Shuffle leave the bar;
  Repeat and Shuffle move into ⋯.

### 9.8. Player page

macOS: `App/PlayerPage/*`.

- An overlay over the content column only; sidebar, title bar and player bar
  stay. Slides up from the bottom in 0.5 s. Built once and kept alive while
  closed. Opaque `themeBase`.
- Close chevron at the top-left; Esc clears the selection first, then closes.
- While it is open, the content under it and the sidebar are out of the tab
  order and hidden from Narrator. The mouse still reaches the sidebar.
- Two columns, gap 32: artwork (square up to 560, radius 12, click toggles
  play/pause, hover shows a scrim and a glyph; hidden below 640) and a panel
  360–420 wide with the segmented picker "Up next | Lyrics | Related".
- Up next: "Playing from" + source link; "Save" pill menu; radio chips; queue
  of compact rows; double-click or Enter jumps; drag reorders; Delete removes;
  multi-select with the compact selection bar; drop appends; auto-scroll
  centres the current row. Empty: "Your queue is empty".
- The player replaces the whole queue with each message, so `UpNextViewModel`
  gives every row a key that stays with it. Selection, focus and scroll follow
  the key; macOS shifts index keys after its own edits instead.
- Lyrics: plain (selectable, 18, bottom fade), timed (current line 20
  semibold, others secondary, click a line to seek, auto-scroll), karaoke
  (per-word fill, click a word to seek, "Estimated timing" caption).
  Each line is a button, and Narrator hears the current one as selected. The
  words are hidden from it. The whole list is one tab stop: Tab comes to the
  current line, the arrows move from there. Mouse clicks leave the focus alone,
  so Space still pauses.
- Related: shelves 32 apart in panel form; any navigation out closes the page.
- Show current track (Ctrl+J): scroll the visible list to the playing row,
  else open the playback source and scroll there, else open Up next.

### 9.9. Mini Player

macOS: `App/PlayerBar/MiniPlayer.swift`. Width 320, padding 12: artwork 64
(click shows the main window), title, artist ("Ad" / "Not playing" states),
Previous, Play / Pause, Next, Like; a 3 progress line along the bottom edge,
not interactive.

### 9.10. Dialogs, flyouts, banners

| UI | Content |
|---|---|
| Sign in (dialog, min 520 × 640) | optional "Your session expired. Sign in again."; the Google page; Cancel |
| New / Edit playlist (dialog, 420 wide) | Title (auto-focused, counter near 150 characters), Description (3–6 lines), Privacy (Public / Unlisted / Private); Cancel, Create / Save |
| Account (flyout, 280 wide) | avatar 64, name, handle; identity rows when channels exist; History; Settings…; Mini Player; Check for Updates…; Sign out; Quit |
| Guest prompt (flyout) | one-line reason + prominent "Sign in" |
| Add to playlist (flyout, 260 wide, list max 240) | "Search playlists" field; "New playlist…"; the user's playlists |
| Delete / remove playlist, Dislike all (dialogs) | destructive action + Cancel with the macOS texts |
| Session store unavailable (full window) | "Couldn't access the saved session", "Try again", "Continue without signing in" |
| Offline banner (under the title bar) | "You're offline" + the macOS explanation |
| Guest banner | "Couldn't reach YouTube Music" + Retry |
| Toast | one at a time, centred above the player bar with an 8 gap; acrylic capsule, padding 16 × 12; optional "Undo" link; 3 s, or 6 s with Undo; paused by hover or focus; a new toast replaces the old one |
| Selection bar | from two selected rows, pinned at the top of the list: acrylic capsule 48 high, "N selected", Next, Queue, Playlist, Remove, Clear; icons only when it does not fit |

### 9.11. Context menus

One builder for every ⋯ button and every right-click
(macOS `App/Components/ItemMenu.swift`, `ItemActions.swift`).

| Item / place | Actions, in order |
|---|---|
| Song | Play, Start radio, Play next, Add to queue, Add to playlist…, Go to album, Go to artist (submenu when several), Copy link, Share |
| Song in own playlist | … + Remove from playlist |
| Song in History | … + Remove from history |
| Queue row | Play next, Remove from queue, Add to playlist…, Go to album, Go to artist, Like, Copy link, Share |
| Player bar ⋯ | Start radio, Add to playlist…, Go to album, Go to artist, Copy link, Share, Open player page (+ Repeat, Shuffle when the bar is compact; "Don't play after the call" when it applies) |
| Album / playlist card | Open, Play, Start radio, Play next, Add to queue, Save to library or Remove from library, Copy link, Share |
| Artist | Open, Shuffle, Start radio, Copy link, Share |
| Podcast show | Open, Play, Copy link, Share |
| Episode | Play, Copy link, Share |
| Link tile | Open |

A playlist in the sidebar: Play, Shuffle, Play next, Add to queue, Copy link,
Share, then "Delete playlist…" (own), "Remove from library" (someone else's) or
"Remove from library or delete…" (owner not known yet); none of the three for
Liked music.

Queue-changing items are disabled while the queue is locked (ad, player not
ready). Account-only actions stay visible for guests and open the sign-in
flyout.

### 9.12. Drag and drop

macOS: `App/Components/TrackDrag.swift`.

- Payload: video ids, or a playlist id, plus the source playlist and row ids
  for rows of an own playlist; max 500 rows; ids validated on drop.
- A private in-app data format, plus the `music.youtube.com` link as a web
  link and as text for other apps. Any app can read every format of a drag, so
  the private one carries a random token and the payload stays in the process.
- Sources: track rows (a selected row drags the whole selection), cards.
  Episodes do not drag.
- Targets: sidebar playlist (add / like), player bar (play next), Up next
  (append), own playlist rows (top half = before, bottom half = after), the
  zone below the last row (move to the end).

### 9.13. Settings

macOS: `App/Shell/SettingsView.swift`. Defaults are the macOS defaults.

| Tab | Controls (Windows wording where it differs) |
|---|---|
| General | Language (System / English / Українська, "Restart now"); Open on (Last page / Home / Explore / Library / Podcasts); **Start with Windows**; **Show in the notification area**; **Click the notification-area icon to play or pause**; **Keep running in the notification area when the window is closed**; Keep the window on top; Use artwork colours |
| Playback | Resume the last track at launch; Show the dislike button; Use the podcast host as the artist; Pause during calls; Resume after the call; "Don't pause for these apps" (icon + name, add / remove, a file dialog limited to executables) |
| Extras | One switch per plugin (Notifications, with the "notifications are off" row); Karaoke lyrics with its two caption lines |
| Updates | Channel (Stable / Beta); Check for updates automatically; Download and install updates automatically; Notify about new versions; Version; Last checked; Check now |
| Shortcuts | Read-only table of the shortcuts of §7 and the mouse actions |
| Account | "Signed in as" name + handle, Sign out; or the guest explanation |

---

## 10. Deliberate differences from macOS

Everything not listed here is expected to match the macOS app.

| # | Difference | Why |
|---|---|---|
| 1 | Caption buttons at the right; no traffic lights | Windows window chrome |
| 2 | Title bar strip 48 high, search field 36 high (macOS 64 and 42) | Caption buttons keep the system size |
| 3 | Acrylic in place of Liquid Glass; no scroll-edge blur; no concentric corners; no mirrored artist photo under the sidebar | The effects do not exist on Windows |
| 4 | Segoe UI Variable; body text 14 (macOS 13) | System font and its body size |
| 5 | Segoe Fluent Icons in place of SF Symbols | System icon font |
| 6 | Springs become eased animations of the same duration | No spring presets with the same feel |
| 7 | No menu bar; commands are accelerators plus in-window menus | Windows convention |
| 8 | Ctrl in place of ⌘; ⌥⌘ shortcuts on Ctrl+Shift; Alt+←/→, F11, Ctrl+M, Ctrl+B, Alt+Shift+↑/↓, Delete | AltGr and Windows conventions (§7) |
| 9 | Notification-area icon in place of the menu bar item; left click shows the window | Windows convention |
| 10 | Taskbar thumbnail buttons in place of the Dock menu | Windows counterpart |
| 11 | Closing the window quits unless the notification-area icon is on | A windowless app with no icon is unreachable on Windows |
| 12 | System media flyout in place of Control Centre | Windows counterpart |
| 13 | Keyboard focus visual always on | Windows accessibility expectation |
| 14 | Contrast themes use system colours for text and strokes; text size scales headings too | Windows accessibility model |
| 15 | No touchpad swipe for back / forward | No such convention in WinUI |
| 16 | Call exceptions are executables, not bundle ids | Windows has no bundle ids |
| 17 | No `.webloc` support | macOS file type |
| 18 | Installer and Velopack in place of DMG and Sparkle; x64 and ARM64 | Platform |
| 19 | Window placement saved by the app | No system window restoration |
