# GestureSpike (throwaway)

A prototype to find out whether sliding real windows live under three fingers feels smooth enough for
RibbonWin. It is not part of RibbonWin: no tests, no settings, and the code will not be reused as is.

It takes up to 8 windows on the primary monitor and lays them out as a strip of half-width columns. Three
fingers on the touchpad slide the strip. When you lift your fingers it settles on the nearest column, and a
flick carries on to the next one. The column nearest the screen centre is then activated. Off-screen columns
keep a 12 px sliver visible at the screen edge, like RibbonWin does.

## Before you run it

1. Quit RibbonWin (tray menu → Quit) so the two don't fight over windows.
2. Free three-finger swipes for the spike: Settings → Bluetooth & devices → Touchpad → Three-finger gestures →
   Swipes: **Nothing**. Put it back afterwards if you want.

## Run

```powershell
dotnet build spikes/GestureSpike -c Release
spikes\GestureSpike\bin\Release\net10.0-windows\GestureSpike.exe           # lists the windows, Enter starts
spikes\GestureSpike\bin\Release\net10.0-windows\GestureSpike.exe --probe   # touchpad check only, 10 s, moves nothing
```

## Controls

| Input | Effect |
|---|---|
| Three fingers left / right | Slide the strip; lift to settle |
| Alt + two-finger sideways scroll | Fallback: slides the strip; settles 150 ms after the last scroll |
| Alt + mouse wheel | Same as above (wheel up = earlier columns) |
| Ctrl+Alt+Q | Quit and restore |

## Exit

Ctrl+Alt+Q, Ctrl+C in the console, or closing the console window. Every window goes back to its original
position, and maximized windows are maximized again. A crash restores them too. If the process is killed hard
(Task Manager), run `GestureSpike.exe --restore`. The spike refuses to start again until you do.

## Metrics (one line per gesture)

`[Touchpad] frames=42 batch avg=3.10ms max=9.80ms coalesced=12 late(>16.7ms)=0 inputs=55 release v=1830px/s -> column 3/5`

- **frames**: window-move batches applied (one per ~16 ms at most, drag plus settle).
- **batch avg / max**: time spent in `EndDeferWindowPos`, which moves all windows at once. Anything near
  16 ms means a 60 fps slide isn't possible.
- **coalesced**: input updates that were replaced by a newer one before they were drawn. This is normal and
  shows input arrives faster than frames.
- **late**: frames where the batch took longer than one frame (16.7 ms). These are dropped frames.
- **inputs**: touchpad frames or wheel events during the gesture.
- **release v**: velocity at release. Above 1200 px/s counts as a flick.
- **hungSkips / fallbacks**: windows skipped because they weren't responding, and batches that failed and
  were redone with async `SetWindowPos`.

Lines starting with `3-finger gesture START/END` and `touchpad: N contact(s) down` show whether touchpad
input arrives at all. If none appear, check the Windows touchpad setting above.

## Knobs (constants at the top of the files)

- `TouchpadInput.Sensitivity` (1.5): the full pad width moves the strip 1.5 × the screen width.
- `Carousel.UseAsyncWindowPos` (false): adds `SWP_ASYNCWINDOWPOS` to the batch. Try both.
- `Carousel.ClampToEdgeSliver`, `SettleMs` (180), `FlingVelocityPxPerSec` (1200).
- `WheelInput.PxPer120` (160): strip pixels per wheel notch.
