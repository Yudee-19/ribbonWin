# RibbonWin touchpad gestures — design (short)

Date: 2026-12-04 · Status: approved by owner ("yes go ahead and build it")
Extends: `2026-12-04-ribbon-windows-design.md` (gestures were a v1 non-goal; now in scope).

## Why
The owner tried the throwaway prototype (`spikes/GestureSpike`). Live-sliding 3 windows under three
fingers felt very smooth, and they usually have 4–5 windows open. They turned off Windows' own three-finger
swipes and want RibbonWin to take them over: left/right slide the strip, up shows all windows, down shows
the desktop. In the prototype, newly opened apps weren't added to the strip. RibbonWin already adopts new
windows, so building the gesture into RibbonWin fixes that.

## Behavior
- **Three fingers left/right — carousel.** The strip under the mouse pointer (current virtual desktop,
  that monitor) follows the fingers live. On lift it settles over about 180 ms with ease-out on the
  nearest column start. A flick faster than 1200 px/s goes one column further in the swipe direction. The
  column whose center is nearest the screen center is then focused and activated. The offset is clamped to
  the strip's ends. A strip with 0 columns, or one where everything already fits, does nothing.
- **Three fingers up:** opens Task View (synthesized Win+Tab). If the last gesture was "down" and no window
  has been activated since, up instead restores the windows (Win+D again), matching Windows' default.
- **Three fingers down:** shows the desktop (synthesized Win+D).
- **Alt + mouse wheel** (vertical or tilt): slides the same strip, and settles 150 ms after the last scroll
  event. Without Alt, scroll events pass through untouched. *Amended after owner testing:* Alt + two-finger
  touchpad scroll was meant to work too, but when a modern app (Chrome, VS Code, Explorer…) has focus Windows
  delivers touchpad scrolling to it as a direct-manipulation pan, never as wheel events, so a low-level mouse
  hook can't see it. Owner chose: touchpad users use three fingers; Alt+scroll is for mouse wheels.
- **Settings** (`settings.json`): `gestures` (bool, default true) and `gestureSensitivity` (default 1.5,
  range 0.25–5: a full pad-width swipe moves the strip by that many monitor widths).
- **Windows' own swipes still on:** at startup, if
  `HKCU\Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad\ThreeFingerSlideEnabled` is not 0,
  show a tray balloon once per run: "Turn off Windows' three-finger swipes (Settings → Bluetooth & devices →
  Touchpad → Three-finger gestures → Swipes: Nothing) so RibbonWin can use them." On the owner's machine the
  value is 0, meaning "Nothing".
- **Pause** (and `gestures: false`) disables all gesture handling. No raw-input processing; the Alt+scroll
  hook passes everything through.
- **Off-screen columns** during and after a slide follow the existing rules (park at shared edges, 12 px
  sliver at free edges). During the slide, snap detection, the drag tracker and normal layouts for that
  strip are suspended, and RibbonWin's own moves never count as user moves.
- **No touchpad**: everything else works; only the Alt+scroll fallback is available.

## Non-goals
Four-finger gestures (the owner uses them for volume/media), pinch, gesture customization beyond the two
settings, animations other than the settle.

## Approach
Same structure as the app: pure, tested Core pieces (a gesture recognizer over normalized touch frames,
settle math, a layout at an explicit scroll offset, an up/down toggle rule, settings) plus a thin Win32
layer (raw-input touchpad reader ported from the prototype, Alt+scroll low-level hook, a key sender) and an
App-level GestureController that drives the TilingController.
