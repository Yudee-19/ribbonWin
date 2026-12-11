# RibbonWin reference

The complete behaviour, settings and build reference. For an overview with pictures, see the
[README](../README.md); for a hands-on walkthrough, the [guide](GUIDE.md).

A scrolling-strip window manager for Windows 11, modeled on Ribbon for Mac. It runs from the system
tray. On each virtual desktop and monitor, app windows sit side by side in one horizontal strip. A new
window opens to the right of the focused one without resizing the others, and moving focus scrolls the
strip so the focused window is fully visible. When RibbonWin pauses or quits, your windows go
back to where they were. If RibbonWin hits an unhandled error, it restores them right away; after a hard
kill, the next start re-tiles them from `state.json` and the next Quit or Pause puts them back where they
originally were.

Everything is set from RibbonWin's own windows: a welcome tour on the first run, a tray flyout (click the
icon) and a Settings window. Nobody needs to edit a file.

**New here?** [docs/GUIDE.md](GUIDE.md) walks through every feature and what you should see.

## Install

- **Microsoft Store** (once it's listed): install RibbonWin and start it from the Start menu. Updates come from the
  Store. Windows 11 22H2 or later.
- **A test package:** `publish-msix.ps1 -TestSign` (below) makes a signed `.msix` and its test certificate; the
  [guide](GUIDE.md#2-install) says how to install them on a test PC.

## Build and run from source

Building needs the .NET 10 SDK only (no Windows SDK or Visual Studio).

```powershell
./publish.ps1           # dist\RibbonWin.exe: unpackaged, single file, win-x64; needs the .NET 10 Desktop Runtime
dist\RibbonWin.exe      # starts the tiler; look for the tray icon
./publish-msix.ps1      # dist-msix\...\RibbonWin_<version>_x64.msix: self-contained, unsigned, for Partner Center
./publish-msix.ps1 -TestSign   # also a copy signed with a self-signed test certificate (kept outside the repo;
                               # its .pfx password is printed once on the first run, then asked for)
```

The MSIX is a single-project MSIX build of `src/RibbonWin` (`packaging/RibbonWin.Package`: manifest, logos and the
MSBuild settings; the packaging tools come from NuGet). Only that build targets `net10.0-windows10.0.22621.0` (the
Windows SDK projection for the startup task and the package's folders, code under `#if RIBBONWIN_MSIX`); the
unpackaged `dist\RibbonWin.exe` stays on `net10.0-windows` and small. The logos and `app.ico` are rendered
from the brand mark (yellow on navy, as on the website and the Store listing) by `packaging/RibbonWin.Package/make-logos.ps1`.

### Submitting to the Microsoft Store

1. Reserve the name in Partner Center, then copy **Product management › Product identity** into
   `packaging/RibbonWin.Package/AppIdentity.props` (package name, publisher, publisher display name, display name)
   and set the version there (the package version is `<version>.0`; raise it for every submission).
2. Optionally set the report-a-problem URL (`AppInfo.ReportProblemUrl` in `src/RibbonWin/Ui/AppInfo.cs`).
3. Run `./publish-msix.ps1` and upload the unsigned `.msix` from `dist-msix` (the Store signs it).
4. `runFullTrust` is a **restricted capability**: Partner Center asks why the app needs it. A suggested answer:

   > RibbonWin is a desktop window manager (Win32, .NET). To arrange the user's windows it must move and resize other
   > apps' top-level windows (SetWindowPos), watch window events across the desktop (SetWinEventHook), register global
   > keyboard shortcuts (RegisterHotKey), read Precision Touchpad input (Raw Input), use a low-level mouse hook for
   > Alt+mouse wheel, and send the Task View / show desktop keys for touchpad gestures (SendInput). None of this is possible from an app container, so the app runs as a full-trust desktop app. It
   > sends nothing over the network itself and collects no data.

Tests: `dotnet test tests/RibbonWin.Core.Tests`. Only one instance runs at a time; a second launch opens the
running instance's Settings window.

## Shortcuts (defaults)

| Keys | Action |
|---|---|
| Ctrl+Alt+Left / Right | Focus the previous / next column (scrolls the strip; entering a stack focuses the window last focused in it) |
| Ctrl+Alt+Shift+Up / Down | Focus the window above / below in the same stack |
| Ctrl+Alt+Shift+Left / Right | Move the focused column (the whole stack) left / right |
| Ctrl+Alt+R | Cycle the focused column's width through `widthSteps` (the whole stack) |
| Ctrl+Alt+K | Stack the focused window into the column on its left (it joins the bottom) |
| Ctrl+Alt+Shift+K | Unstack the focused window: it becomes its own column right of the stack |
| Ctrl+Alt+Shift+N | Send the focused window to the next monitor (out of its stack, as its own column) |
| Ctrl+Alt+P | Pause / resume tiling |

Ctrl + Alt is AltGr on many keyboards (Polish AltGr+N types ń), so new defaults avoid a plain Ctrl+Alt+letter where
they can, and Settings › Shortcuts warns when a Ctrl + Alt shortcut types a character on your keyboard.

**Stacks.** A column can hold several windows that share its height equally. Closing, minimizing, moving to
another desktop, snapping (Win+←/→) or dragging a window out takes it out of its stack; a stack of one is a plain
column again. Stacks survive minimize / restore, Win+D, docking and a crash restart.

## Layouts (temporary)

A layout arranges windows of one monitor's strip in a grid for a while, then **back to the strip** puts the strip
back exactly as it was (order, widths, stacks and scroll are never changed by a layout).

| Keys | Layout | Cells (left→right, top→bottom) |
|---|---|---|
| Ctrl+Alt+Shift+2 | 2 across | ½ \| ½ |
| Ctrl+Alt+Shift+3 | 3 in a row | ⅓ \| ⅓ \| ⅓ |
| Ctrl+Alt+Shift+[ | Stack left (2+1) | left half in two rows \| right half full height |
| Ctrl+Alt+Shift+] | Stack right (1+2) | left half full height \| right half in two rows |
| Ctrl+Alt+Shift+4 | 4 grid | 2 × 2 |
| Ctrl+Alt+Shift+5 | 5 grid | 3 on top, 2 below |
| Ctrl+Alt+Shift+6 | 6 grid | 3 × 2 |
| Ctrl+Alt+Shift+Backspace | Back to the strip | |

`[` and `]` are the keys right of P on a US keyboard (by position, whatever your layout prints on them).

- **Which monitor:** the focused window's strip if RibbonWin manages it, otherwise the strip under the mouse pointer.
  The tray flyout's layouts act on the monitor whose taskbar you opened it from.
- **Which windows:** the focused window takes cell 1, then the most recently used windows of that strip, one per
  cell. Minimized, maximized and hung windows are skipped. With fewer windows than cells it uses the shape that fits:
  1 → full screen, 2 → 2 across, 3 → stack left, 4 → 4 grid, 5 → 5 grid. A stacked window can be taken on its own;
  its stack is intact after back to the strip.
- **The other windows** of that strip wait out of view in one spot (past a monitor edge shared with another
  monitor, or a 12 px sliver at the left edge).
- **While a layout is on:** Ctrl+Alt+Shift+↑/↓ move between cells. Closing or minimizing a cell window leaves its cell
  empty, and focus goes to another cell window; when no cell window is left, the layout ends. Snapping (Win+←/→),
  dragging or resizing a cell window by its border takes it out of its cell and leaves it where you put it.
  Maximize works as usual. Ctrl+Alt+Shift+N sends the window to the other monitor's strip as usual; a window arriving
  in a strip with a layout (Ctrl+Alt+Shift+N, dragged or snapped across) ends that strip's layout, like a new window.
  Applying another layout replaces it.
- **It ends (back to the strip) when:** you press Ctrl+Alt+Shift+Backspace or pick "Back to the strip"; you click
  or Alt+Tab to a waiting window (the strip scrolls to it); a new window opens on that monitor; a strip shortcut
  (Ctrl+Alt+←/→, Ctrl+Alt+Shift+←/→, Ctrl+Alt+R, Ctrl+Alt+K, Ctrl+Alt+Shift+K) or a three-finger slide / Alt+wheel
  acts on that strip (it switches back first, then acts); or you switch desktops, a monitor is added or removed,
  or you pause or quit. Layouts are not kept across a restart.

Each monitor can have its own layout at the same time.

If another app already owns a shortcut, RibbonWin shows a notification naming the conflict (Settings › Shortcuts
marks it too) and keeps running.

## Touchpad gestures

| Gesture | Action |
|---|---|
| Three fingers left / right | Slide the strip under the mouse pointer with your fingers. On release it settles on the nearest column (a quick flick goes one column further), then focuses the column nearest the screen center |
| Three fingers up | Task View (Win+Tab). Right after a three-finger down, up brings the windows back instead |
| Three fingers down | Show the desktop (Win+D). In Task View, down closes Task View and goes back to the open windows instead |
| Alt + mouse wheel (up/down or tilt) | Slide the strip under the pointer; it settles 150 ms after the last scroll. Scrolling without Alt is never touched, nor is Alt+scroll over a monitor whose strip can't slide |

Alt+scroll is for a **mouse wheel**. On the touchpad use three fingers: in modern apps (browsers, VS Code,
File Explorer, Settings) Windows hands two-finger touchpad scrolling straight to the app as a touch pan, so
Alt + two fingers only reaches RibbonWin while an older app (e.g. a terminal) has focus.

Gestures need a Precision Touchpad; without one only Alt + mouse wheel works. A strip whose windows all fit does
not slide. `"gestures": false` turns all of it off: no touchpad input is read and no mouse hook is installed.

### While tiling is paused

A paused RibbonWin gives you Windows' own three-finger swipes back. **Settings › Gestures › When tiling is paused,
three-finger swipes** (`pausedSwipes`) offers the same four choices as Windows' Swipes menu:

| Choice | Left / right | Up | Down |
|---|---|---|---|
| Nothing (`nothing`) | — | — | — |
| **Switch apps and show desktop** (`switchApps`, the default) | The app switcher: it opens as the slide starts, every further 6% of the pad's width (about 7 mm) moves one app (Tab / Shift+Tab; fingers left: back); keep the fingers down and move them down / up to go to the row below / above (Down / Up arrow every further 10% of the pad's height, about the same reach, from 0.15 s after the switcher opens so an arrow never reaches the app in front), like Windows; lifting switches to the selected app | Task View | Show the desktop |
| Switch desktops and show desktop (`switchDesktops`) | Previous / next virtual desktop, once per swipe (fingers left: previous) | Task View | Show the desktop |
| Change audio and volume (`audio`) | Previous / next track, once per swipe (fingers left: previous) | Volume up, one more step every further 6% of the pad's height | Volume down, likewise |

Up and down behave exactly as with tiling on (down in Task View closes it; down then up brings the windows back).
The app switcher holds Alt only while your fingers are down: lifting, a touchpad that goes silent for 3 seconds,
pausing or resuming, a settings change and quitting all let go of it. Alt+scroll is off while paused, and with
`nothing`, or `"gestures": false`, no touchpad input is read while paused.

While paused, RibbonWin also lets go of its shortcuts so other apps get them back (for example Ctrl+Alt+← / →,
VS Code's "move editor into the previous / next group"); only Pause / resume (`togglePause`) stays. They are taken again on resume. If `togglePause` has no
shortcut, none is kept; the tray and Settings still resume.

Windows' own three-finger swipes must be off for RibbonWin's to work: **Settings → Bluetooth & devices →
Touchpad → Three-finger gestures → Swipes: Nothing**. While they are on, RibbonWin leaves three-finger
swipes to Windows (no slides, no up/down, no paused swipes; Alt+scroll still works) and shows a reminder, at startup or on
the first swipe it skips.

If you click a window (or one opens) while a slide is still moving or settling, the settle leaves focus
on that window.

## Settings

Everything below is on the Settings window's pages (Strip, Gestures, Shortcuts, Layouts, Apps, Help and about);
changes apply at once. Under the hood, files live in `%APPDATA%\RibbonWin`. The Store build uses the same path, but
Windows puts the files it **creates** there in `%LOCALAPPDATA%\Packages\<package>\LocalCache\Roaming\RibbonWin`
(removed on uninstall). Files that already existed in `%APPDATA%\RibbonWin` (from a built-from-source run) are used
and changed in place, and stay after an uninstall. Settings › Help › Settings file › Open opens the file in use
either way ([guide, section 8](GUIDE.md#8-where-ribbonwin-keeps-its-files)):

- `settings.json`: created with defaults on first run (a file that can't be used is copied to `settings.bad.json`)
- `state.json`: crash-recovery state, deleted after a clean restore
- `ui-state.json`: whether the welcome tour was seen, which AltGr warnings were shown, and whether you paused
  tiling (`"paused": true`; Reset all settings leaves it alone). With neither file, RibbonWin starts paused for the
  welcome tour (a true first run)
- `log.txt`: log for debugging misbehaving apps (rolls over to `log.old.txt` at 1 MB)

| Key | Default | Meaning |
|---|---|---|
| `gap` | `8` | Pixels between and around windows (0 to 100) |
| `edgeSliver` | `12` | Pixels of an off-screen window kept visible at a monitor edge with no monitor beside it (1 to 200) |
| `defaultWidth` | `0.5` | Width of a new column, as a fraction of the work area (above 0, at most 1) |
| `widthSteps` | `[0.333.., 0.5, 0.666.., 1.0]` | Widths the cycle shortcut steps through; ascending, each above 0 and at most 1 |
| `gestures` | `true` | Touchpad gestures and Alt+scroll on or off |
| `gestureSensitivity` | `1.5` | Monitor widths the strip moves for a full pad-width swipe (0.25 to 5) |
| `pausedSwipes` | `"switchApps"` | Three-finger swipes while tiling is paused: `"nothing"`, `"switchApps"`, `"switchDesktops"` or `"audio"` ([above](#while-tiling-is-paused)) |
| `hotkeys` | see above | Map of action to key combo, e.g. `"focusLeft": "Ctrl+Alt+Left"` |
| `ignore` | shell, Task Manager, RibbonWin, ... | Process names and/or window class names that are never managed |

Hotkey actions: `focusLeft`, `focusRight`, `focusUp`, `focusDown`, `moveLeft`, `moveRight`, `cycleWidth`,
`stackLeft`, `unstack`, `sendToNextMonitor`, `togglePause`, `layoutTwo`, `layoutThree`, `layoutStackLeft`,
`layoutStackRight`, `layoutFour`, `layoutFive`, `layoutSix`, `layoutBack`. A combo needs at least one modifier
(Ctrl, Alt, Shift, Win) and one key (A-Z, 0-9, F1-F24, the arrow keys, `[`, `]` or `Backspace`). Hotkeys you leave out keep their defaults.

After editing the file, use Settings › Help › Settings file › Reload. Invalid settings keep the previous ones and
show a notification with the error. Older files are migrated once (`version` 3: Send to the next monitor moved from
Ctrl+Alt+N to Ctrl+Alt+Shift+N where it was still the old default), with a notification naming what moved.

## Tray

Windows 11 puts new tray icons in the overflow: click ^ next to the clock if you don't see the RibbonWin icon, or
open RibbonWin from Start (it opens Settings). Click the icon for the flyout: status, the Tiling on / Paused switch, the 7 layouts as pictures (with their
shortcuts) and Back to the strip, Settings, Help and Quit. Right-click for Settings, Pause / Resume and Quit.

**Start with Windows** (Settings › Strip, and the tour's last step): the Store build uses its MSIX startup task,
listed in Task Manager › Startup apps (if you turn it off there, only you can turn it back on there; Settings says
so). Built from source, it adds or removes a shortcut in your Startup folder; the Store build removes such a shortcut
when it finds one. A Store update closes RibbonWin and Windows starts it again (RegisterApplicationRestart; never after
a crash).

## Diagnostics

```powershell
Start-Process dist\RibbonWin.exe -ArgumentList '--diag' -RedirectStandardOutput diag.txt -Wait
```

For the Store build, use Settings › Help › Copy diagnostic info (window titles are left out). `--preview-ui` opens
the flyout, Settings or the tour against a fake tiler, moving nothing.

`--diag` prints the monitors, the current virtual desktop and every visible top-level window with
whether RibbonWin would manage it, then exits without touching any window. From a console it prints to
that console. Useful when a window isn't being tiled.

`--diag-gestures` lists the Precision Touchpads and whether Windows' own three-finger swipes are on, then
for 15 s prints the touch contacts, every recognized gesture, and the touchpad's frames per second while
fingers are down. It moves no windows and sends no keys.

## Behavior notes

- One strip per (virtual desktop, monitor). Each desktop keeps its own order, widths and scroll
  position. Windows moved to another desktop join the end of that desktop's strip.
- Docking and undocking: a removed monitor's windows move to the primary monitor's strip and return to
  their old monitor, order and widths when it comes back.
- Maximizing a window is a temporary full screen: it keeps its slot in the strip and returns to its
  column when un-maximized.
- Minimizing a window closes its gap; restoring it puts it back in its old slot with its old width (and
  maximized, if it was). Minimizing everything (three fingers down, Win+D) and restoring keeps the
  arrangement, whatever order the windows come back in. If its strip is gone by then (monitor unplugged,
  window moved to another desktop), it joins like a new window.
- Pausing, quitting (tray Quit, logoff or shutdown) restores every managed window to its original position and
  maximized state, and gives the foreground back to the window that had it. After a crash, an unhandled
  exception restores windows immediately; after a hard kill the next start uses `state.json` to re-tile
  windows in their old order, and the next Quit or Pause restores their original positions (minimized
  windows included).
- Paused stays paused: if you paused (tray, Ctrl+Alt+P, Settings, the tour) and then quit, restart or shut down,
  RibbonWin starts paused next time, leaving your windows alone, until you resume from the tray, Ctrl+Alt+P or
  Settings. Quitting while tiling (Quit pauses only to put the windows back), a logoff or a crash doesn't count as a
  pause: the next start tiles. Only a pause you choose is remembered; one RibbonWin makes itself (quitting, a
  sign-out that then gets cancelled) is not. A `state.json` left by a hard kill while paused puts its windows back and stays paused.
- Dragging a window to another monitor (or sending it there with Win+Shift+Left / Right) moves it into
  that monitor's strip.
- Off-screen columns: at a monitor edge with no other monitor beside it, an off-screen column keeps a
  sliver visible there. At an edge another monitor borders, columns past the edge (even partly) are
  parked out of sight instead, just below (or, with a monitor stacked below, just above) their own
  monitor on its far side, so they never cover the neighbor's strip and Windows keeps them on their own
  monitor (no rescale with mixed DPI, no jump to the neighbor's strip).
- A window that is "Not responding" is not moved until it responds again.

## Known limits

- Paused app switcher: if RibbonWin is ended from Task Manager (End task) while the switcher is open, Alt can stay
  logically pressed until you tap Alt. An elevated (admin) window in front may also drop RibbonWin's Alt up for the
  same reason three-finger up/down do nothing there; tap Alt if a key acts Alt-modified.

- Elevated (admin) windows are not managed unless RibbonWin itself runs elevated. While one is in front,
  three-finger up and down do nothing (Windows blocks keys sent to it).
- Windows pinned to all virtual desktops are not managed.
- A window that was maximized before RibbonWin adopted it is re-maximized on Quit or Pause only if it is on
  the current virtual desktop (maximizing activates a window, which could switch desktops); on other
  desktops it goes back to its original position un-maximized.
- When no out-of-sight spot is clearly nearer a column's own monitor than its neighbors (e.g. a
  full-width column on the middle of three side-by-side monitors), it keeps the sliver at that edge instead
  of being parked, so it partly covers the neighbor. Parking assumes an invisible window border of up to
  8 px; at 200 % scaling a full-width parked column can sit about as close to the neighbor as to its own
  monitor.
- Fixed-size windows, dialogs, tool windows and full-screen windows are left alone.
- No tabs, no chain mode, no four-finger or pinch gestures.
