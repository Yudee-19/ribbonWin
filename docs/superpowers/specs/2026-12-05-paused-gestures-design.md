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
  - While the fingers stay down, the selection follows them in two dimensions, like Windows' own swipe (the
    switcher is a grid when many windows are open). Each axis steps on its own, so a diagonal move can change
    both:
    - every further 6% of the pad's width (`AppStep`, about 7 mm; 12% felt sluggish next to Windows) sends Tab
      (fingers right) or Shift+Tab (fingers left), which wrap at the ends as before;
    - every further 10% of the pad's height (`AppRowStep`; a pad is about 16:10, so about the same reach) sends Down
      arrow (fingers down: the row below) or Up arrow (fingers up: the row above). A slide frame more than `DriftRatio`
      (2) times as sideways as vertical adds no row travel, so a sideways slide's drift never changes rows while a
      deliberate diagonal still does.
  - Columns use Tab / Shift+Tab, not Left / Right arrow: Alt+Tab is handled by the system while Alt is held, so it is
    safe at once, whereas an arrow sent before Explorer's switcher has keyboard focus reaches the app in front, and
    on a fast flick Alt+Left is a browser's Back. Rows have no Tab equivalent, so they use Up / Down arrow, but only
    once `RowArrowDelayMs` (150 ms) has passed since the opening Tab. Row travel before then still counts: the step
    is deferred and sent on the next move, or on the gesture timer if the fingers rest. The recognizer's slide moves
    carry `DeltaY` for this (`SlideMoved(DeltaX, DeltaY)`); tiling ignores it. The lock move is never a step on
    either axis.
  - Tab, Shift+Tab and the row arrows are only ever sent while RibbonWin holds Alt (the key sender checks), never
    bare; the key sender sends no Left / Right arrow in the switcher at all.
  - A swipe that *starts* up or down (before any horizontal lock) keeps its meaning below (Task View / show
    desktop). Only Switch apps gets the second dimension; Switch desktops and Audio ignore vertical slide moves.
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
