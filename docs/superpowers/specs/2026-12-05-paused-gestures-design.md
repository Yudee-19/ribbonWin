# Paused-mode swipes and shortcuts — design (short)

Date: 2026-12-05 · Status: approved by owner ("yes build it")

## Why
The owner turned Windows' own three-finger swipes off ("Nothing") so RibbonWin can use them. While RibbonWin is
paused, swipes now do nothing, and RibbonWin's shortcuts still hold keys that other apps want. Instead, a paused
RibbonWin should give the user Windows' standard behavior back.

## Behavior
- A new setting, `pausedSwipes`, offers the same four choices as Windows' "Three-finger gestures › Swipes" menu,
  with the same names. It is used only while tiling is paused. While tiling is on, swipes behave as today.

  | Value | Left / right | Up | Down |
  |---|---|---|---|
  | `nothing` | — | — | — |
  | `switchApps` (default): "Switch apps and show desktop" | App switcher (see below) | Task View (Win+Tab) | Show desktop (Win+D) |
  | `switchDesktops`: "Switch desktops and show desktop" | Ctrl+Win+← / Ctrl+Win+→ (fingers left → previous desktop) | Task View | Show desktop |
  | `audio`: "Change audio and volume" | Previous / next track (media keys; fingers left → previous) | Volume up, stepped | Volume down, stepped |

- **App switcher.**
  - When a horizontal swipe starts, send Alt down and then Tab; the Alt+Tab switcher opens with the next app
    selected.
  - Every further 12% of the pad's width in either direction sends Tab (to the right) or Shift+Tab (to the left).
  - Lifting the fingers sends Alt up, which switches to the selected app.
  - If the gesture ends any other way (the watchdog, Pause/Resume, the app quitting, or a crash path), Alt must
    always be released. The key sender never leaves Alt held.
- **Desktops and tracks** fire once per swipe (one desktop, or one track), on axis lock, like Windows.
- **Volume** sends one volume key at axis lock, then one more per further 6% of the pad's height. Up raises the
  volume and down lowers it.
- **Up and down while paused** reuse today's Task View / show-desktop logic (`VerticalSwipe`), including closing
  Task View with a down swipe.
- **Keyboard while paused.**
  - RibbonWin unregisters all of its hotkeys except togglePause, so other apps get them back.
  - Everything is registered again on resume.
  - If togglePause is unbound, nothing is kept. The tray and Settings still resume.
- **Gestures switched off** (`gestures: false`): no paused swipes either. **Windows' own swipes still on:** RibbonWin
  stays out of the way, as today.
- **Settings › Gestures** gets a row, "When tiling is paused, three-finger swipes", with a dropdown showing the four
  Windows names. The value is saved with `pausedSwipes`. The README, GUIDE and checklist describe it.
- **Migration:** a missing `pausedSwipes` key means `switchApps`. No settings version bump is needed, because the
  per-key default merge handles it.

## Non-goals
Windows' "Custom" mapping from Advanced gestures, and four-finger gestures.
