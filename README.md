# RibbonWin

A scrolling-strip window manager for Windows 11, modeled on Ribbon for Mac. It runs from the system
tray. On each virtual desktop and monitor, app windows sit side by side in one horizontal strip. A new
window opens to the right of the focused one without resizing the others, and moving focus scrolls the
strip so the focused window is fully visible. When RibbonWin pauses or quits, your windows go
back to where they were. If RibbonWin hits an unhandled error, it restores them right away; after a hard
kill, the next start re-tiles them from `state.json` and the next Quit or Pause puts them back where they
originally were.

## Requirements

- Windows 11
- .NET 10 Desktop Runtime (the published exe is framework-dependent). Building needs the .NET 10 SDK.

## Build and run

```powershell
./publish.ps1          # builds dist\RibbonWin.exe (single file, win-x64)
dist\RibbonWin.exe     # starts the tiler; look for the tray icon
```

Tests: `dotnet test RibbonWin.slnx`. Only one instance runs at a time; a second launch shows a tray
notification and exits.

## Shortcuts (defaults)

| Keys | Action |
|---|---|
| Ctrl+Alt+Left / Right | Focus the previous / next column (scrolls the strip) |
| Ctrl+Alt+Shift+Left / Right | Move the focused column left / right |
| Ctrl+Alt+R | Cycle the focused column's width through `widthSteps` |
| Ctrl+Alt+N | Send the focused window to the next monitor |
| Ctrl+Alt+P | Pause / resume tiling |

If another app already owns a shortcut, RibbonWin shows a tray notification naming the conflict and
keeps running.

## Settings

Files live in `%APPDATA%\RibbonWin`:

- `settings.json`: created with defaults on first run
- `state.json`: crash-recovery state, deleted after a clean restore
- `log.txt`: log for debugging misbehaving apps (rolls over to `log.old.txt` at 1 MB)

| Key | Default | Meaning |
|---|---|---|
| `gap` | `8` | Pixels between and around windows (0 to 100) |
| `edgeSliver` | `12` | Pixels of an off-screen window kept visible at a monitor edge with no monitor beside it (1 to 200) |
| `defaultWidth` | `0.5` | Width of a new column, as a fraction of the work area (above 0, at most 1) |
| `widthSteps` | `[0.333.., 0.5, 0.666.., 1.0]` | Widths the cycle shortcut steps through; ascending, each above 0 and at most 1 |
| `hotkeys` | see above | Map of action to key combo, e.g. `"focusLeft": "Ctrl+Alt+Left"` |
| `ignore` | shell, Task Manager, RibbonWin, ... | Process names and/or window class names that are never managed |

Hotkey actions: `focusLeft`, `focusRight`, `moveLeft`, `moveRight`, `cycleWidth`, `sendToNextMonitor`,
`togglePause`. A combo needs at least one modifier (Ctrl, Alt, Shift, Win) and one key (A-Z, 0-9, F1-F24,
or the arrow keys). Hotkeys you leave out keep their defaults.

Use "Reload settings" in the tray menu after editing. Invalid settings keep the previous ones and show
a tray notification with the error.

## Tray menu

Pause / Resume, Reload settings, Open settings file, Start with Windows (checkbox; adds or removes a
Startup-folder shortcut), Quit.

## Diagnostics

```powershell
Start-Process dist\RibbonWin.exe -ArgumentList '--diag' -RedirectStandardOutput diag.txt -Wait
```

`--diag` prints the monitors, the current virtual desktop and every visible top-level window with
whether RibbonWin would manage it, then exits without touching any window. From a console it prints to
that console. Useful when a window isn't being tiled.

## Behavior notes

- One strip per (virtual desktop, monitor). Each desktop keeps its own order, widths and scroll
  position. Windows moved to another desktop join the end of that desktop's strip.
- Docking and undocking: a removed monitor's windows move to the primary monitor's strip and return to
  their old monitor, order and widths when it comes back.
- Maximizing a window is a temporary full screen: it keeps its slot in the strip and returns to its
  column when un-maximized.
- Pausing, quitting (tray Quit, logoff or shutdown) restores every managed window to its original position and
  maximized state, and gives the foreground back to the window that had it. After a crash, an unhandled
  exception restores windows immediately; after a hard kill the next start uses `state.json` to re-tile
  windows in their old order, and the next Quit or Pause restores their original positions (minimized
  windows included).
- Dragging a window to another monitor (or sending it there with Win+Shift+Left / Right) moves it into
  that monitor's strip.
- Off-screen columns: at a monitor edge with no other monitor beside it, an off-screen column keeps a
  sliver visible there. At an edge another monitor borders, columns past the edge (even partly) are
  parked out of sight below all monitors instead, so they never cover the neighbor's strip.
- A window that is "Not responding" is not moved until it responds again.

## Known limits

- Elevated (admin) windows are not managed unless RibbonWin itself runs elevated.
- Windows pinned to all virtual desktops are not managed.
- A window that was maximized before RibbonWin adopted it is re-maximized on Quit or Pause only if it is on
  the current virtual desktop (maximizing activates a window, which could switch desktops); on other
  desktops it goes back to its original position un-maximized.
- With monitors of different heights side by side, a parked column can be closer to the neighbor monitor
  than to its own, so Windows may treat it as on the neighbor (it can be rescaled when monitor DPIs differ).
- Fixed-size windows, dialogs, tool windows and full-screen windows are left alone.
- v1 has no stacks or tabs, no swipe gestures, and no settings window.
