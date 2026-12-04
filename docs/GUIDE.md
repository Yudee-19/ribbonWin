# RibbonWin — hands-on guide

A walk-through for trying every RibbonWin feature yourself, from a fresh checkout to the edge cases. Each
section lists what to do and what you should see. For the full reference (every setting and rule), see the
[README](../README.md). For a longer tick-box list, see [manual-test-checklist.md](manual-test-checklist.md).

**Your safety net:** tray icon → **Quit** puts every window back where it was before RibbonWin started.
Use it whenever something looks wrong.

---

## 1. What RibbonWin does, in one picture

```
            ┌──────────── your screen ────────────┐
 [ Mail ]▕  │  [ Chrome  ½ ]   [ VS Code  ½ ]     │  ▏[ Terminal ] [ Slack ]
  waiting   └─────────────────────────────────────┘     waiting
```

- Each monitor (on each virtual desktop) has one horizontal **strip** of windows, side by side.
- A new window opens next to the focused one. The others keep their widths.
- Moving focus **scrolls** the strip. Windows past the edge wait out of view, with a thin sliver showing.
- **Stacks** put 2 or more windows on top of each other in one column.
- **Layouts** temporarily arrange your windows in a grid, then "back to the strip" undoes it exactly.
- **Gestures** use three fingers on the touchpad to slide the strip, open Task View or show the desktop.

---

## 2. One-time setup

### What you need
- Windows 11.
- The .NET 10 SDK, to build. Check with:
  ```bash
  "/c/Program Files/dotnet/dotnet.exe" --list-sdks
  ```
  If it's missing, install it:
  ```powershell
  winget install --id Microsoft.DotNet.SDK.10 -e
  ```

### Turn off Windows' own three-finger swipes
RibbonWin can only use the three-finger swipes if Windows isn't using them. Go to **Settings → Bluetooth &
devices → Touchpad → Three-finger gestures → Swipes: Nothing**.

### Which terminal?
The commands below are for **Git Bash**. Each one also has a **PowerShell** version where the syntax
differs. If a command fails with `syntax error near unexpected token`, you pasted a PowerShell command into
Git Bash, or the other way round.

---

## 3. Build, start, stop

### Run the tests (optional, about 5 s)
```bash
cd /d/Projects/kajkarma/meetribbon && "/c/Program Files/dotnet/dotnet.exe" test tests/RibbonWin.Core.Tests
```
Expected: `Passed! - Failed: 0`.

### Build the app
```bash
cd /d/Projects/kajkarma/meetribbon && "/c/Program Files/dotnet/dotnet.exe" publish src/RibbonWin -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
```
PowerShell: `cd D:\Projects\kajkarma\meetribbon; .\publish.ps1`

> If the build fails with "file is being used by another process", RibbonWin is still running. Quit it
> from the tray first.

### Start it
```bash
/d/Projects/kajkarma/meetribbon/dist/RibbonWin.exe &
```
PowerShell: `& D:\Projects\kajkarma\meetribbon\dist\RibbonWin.exe`

Look for the **three-bar icon** at the bottom right of the taskbar. If you don't see it, click the **^**.

### Stop it
- **Normal stop:** tray icon → **Quit**. Every window goes back to where it was.
- **If the tray isn't reachable** (hard stop):
  ```bash
  taskkill //IM RibbonWin.exe //F
  ```
  After a hard stop, windows stay where RibbonWin last put them. Start RibbonWin again and Quit it from the
  tray to put them back.

### Is it running?
```bash
tasklist | grep -i ribbonwin
```

---

## 4. Diagnostics (read-only, never moves anything)

### What RibbonWin sees: monitors, desktop, which windows it would tile
```bash
cd /d/Projects/kajkarma/meetribbon && powershell -Command "Start-Process -Wait -NoNewWindow -FilePath 'dist\RibbonWin.exe' -ArgumentList '--diag' -RedirectStandardOutput \"\$env:TEMP\ribbon-diag.txt\"" ; cat "$TEMP/ribbon-diag.txt"
```
Every window is listed with `manageable=True/False`. Use this when a window isn't being tiled.

### Touchpad check: 15 seconds; swipe while it runs
```bash
cd /d/Projects/kajkarma/meetribbon && powershell -Command "Start-Process -Wait -NoNewWindow -FilePath 'dist\RibbonWin.exe' -ArgumentList '--diag-gestures' -RedirectStandardOutput \"\$env:TEMP\ribbon-gestures.txt\"" ; cat "$TEMP/ribbon-gestures.txt"
```
Expected:
- your touchpad is listed;
- `Windows' own three-finger swipes: off`;
- as you swipe: `SlideStarted`, `SlideMoved`, `SlideEnded`, `SwipedUp`, `SwipedDown`, and a `frames/s` line.

### Watch the log live (in a second terminal)
```bash
tail -f "$APPDATA/RibbonWin/log.txt"
```
RibbonWin logs every layout start and end with its reason, plus anything unusual.

---

## 5. Feature tour

Start RibbonWin and open **4–5 ordinary app windows**, for example Chrome, File Explorer, Notepad and VS Code.

### 5.1 The strip
| Do | You should see |
|---|---|
| Open the apps one by one | They line up side by side at half width, with 8 px gaps |
| **Ctrl+Alt+→** / **Ctrl+Alt+←** | Focus moves one window over and the strip scrolls; thin slivers show at the edges |
| **Ctrl+Alt+Shift+→** / **←** | The focused window swaps places with its neighbor |
| **Ctrl+Alt+R** (press it a few times) | The focused window cycles ⅓ → ½ → ⅔ → full width |
| Click a sliver at the screen edge | The strip scrolls to that window |
| Drag a window by its title bar and drop it elsewhere | It drops into the nearest slot |
| Drag a window's **edge** to resize it | It snaps to the nearest width step and stays in place |
| Maximize a window, then restore it | It fills the screen, then returns to its slot |
| Minimize a window, then restore it from the taskbar | The gap closes, then it comes back to its old slot |
| Close the focused window | Its neighbor gets focus; the strip doesn't jump |

### 5.2 Stacks
| Do | You should see |
|---|---|
| Focus the 2nd window, press **Ctrl+Alt+S** | It moves under the 1st window; the two share that column's height |
| Press **Ctrl+Alt+↑** / **Ctrl+Alt+↓** | Focus moves between the two stacked windows |
| **Ctrl+Alt+→** from the stack | Focus jumps to the next column; **←** comes back to the window you last used in the stack |
| **Ctrl+Alt+R** on a stacked window | The whole stack changes width |
| **Ctrl+Alt+Shift+S** | The window leaves the stack and becomes its own column to the right |
| Resize a stacked window by its edge | It stays in the stack; the stack takes the new width |
| Drag a stacked window by its title bar | It leaves the stack |
| Close one window of a 2-window stack | The other fills the column again |

### 5.3 Layouts (temporary grids)
| Do | You should see |
|---|---|
| **Ctrl+Alt+Shift+4** | Your 4 most recently used windows fill the screen as a 2×2 grid; the others wait out of view |
| **Ctrl+Alt+Shift+Backspace** | Back to the strip, exactly as before: same order, widths, stacks and scroll |
| **Ctrl+Alt+Shift+2** / **3** | 2 side by side / 3 in a row |
| **Ctrl+Alt+Shift+[** / **]** | 2 stacked + 1 tall / 1 tall + 2 stacked |
| **Ctrl+Alt+Shift+5** / **6** | 5 grid (3 top, 2 bottom) / 6 grid (3×2) |
| With only 3 windows open, press **Ctrl+Alt+Shift+4** | It uses the 3-window shape instead (2 stacked + 1 tall) |
| In a layout, **Ctrl+Alt+↑** / **↓** | Focus moves between cells above and below |
| In a layout, close one window | Its cell stays empty; the layout stays |
| In a layout, open a new app | The layout ends and the new app is visible in the strip |
| In a layout, click a waiting window's sliver (or Alt+Tab to it) | The layout ends and the strip scrolls to that window |
| Tray icon → **Layouts** | All 7 layouts plus "Back to the strip", each with a picture and its shortcut |

`[` and `]` are the two keys right of **P** on a US keyboard.

### 5.4 Gestures (touchpad)
| Do | You should see |
|---|---|
| Three fingers left / right, slowly | The strip follows your fingers; on lift it settles on the nearest window |
| A quick three-finger flick | It goes one window further |
| Three fingers **up** | Task View opens |
| Then three fingers **down** | Task View closes and you're back at your windows, nothing minimized |
| Three fingers **down** (from normal) | The desktop shows |
| Then three fingers **up** | Your windows come back in the **same order and widths** |
| Hold **Alt** + mouse wheel (with a mouse) | The strip slides |
| Two-finger scroll without Alt | Pages scroll normally; RibbonWin doesn't touch it |
| In a layout, three-finger slide | The layout ends, then the strip slides |

> **Alt + two-finger touchpad scroll** only works while an older app, such as a terminal, has focus. In
> modern apps Windows sends two-finger scrolling straight to the app. On the touchpad, use three fingers.

### 5.5 Pause and quit
| Do | You should see |
|---|---|
| **Ctrl+Alt+P** (or tray → Pause) | Every window goes back to where it was before RibbonWin; gestures stop |
| **Ctrl+Alt+P** again | Windows are tiled again |
| Tray → **Quit** | Everything is put back and the tray icon disappears |

---

## 6. Multiple monitors and virtual desktops

| Do | You should see |
|---|---|
| **Ctrl+Alt+N** on a window | It moves to the other monitor's strip |
| Unplug the external monitor | About 1 s later its windows join the end of the laptop's strip |
| Plug it back in | Those windows go back to it, in the same order and widths |
| Undock, move one window yourself, re-dock | That window stays where you put it |
| Swipe or press **Ctrl+Alt+Shift+4** on each monitor | Each monitor can have its own layout at the same time |
| Desktop 1 has [A, B] and desktop 2 has [C]; switch with **Ctrl+Win+←/→** | Each desktop keeps its own strip |
| Task View → move a window to another desktop | It joins that desktop's strip; the old strip closes the gap |

---

## 7. Crash safety (optional)

1. Scroll so that some windows are off-screen.
2. Hard-stop RibbonWin:
   ```bash
   taskkill //IM RibbonWin.exe //F
   ```
3. Start it again:
   ```bash
   /d/Projects/kajkarma/meetribbon/dist/RibbonWin.exe &
   ```
   Expected: your windows come back in their old order, with stacks intact.
4. Tray → **Quit**. Expected: every window returns to where it was before RibbonWin ever touched it.

---

## 8. Settings

Open the settings file:
```bash
notepad "$APPDATA/RibbonWin/settings.json"
```
After saving, use tray → **Reload settings**. A typo shows a tray notification and the old settings are kept.

Useful tweaks:

| Setting | Example | Effect |
|---|---|---|
| `gap` | `12` | Bigger gaps between windows |
| `defaultWidth` | `0.333` | New windows open at ⅓ width |
| `widthSteps` | `[0.25, 0.333, 0.5, 0.666, 0.75, 1]` | Adds ¼ and ¾ to Ctrl+Alt+R |
| `gestureSensitivity` | `2` | Strip moves further per swipe |
| `gestures` | `false` | Turns off touchpad gestures and Alt+scroll |
| `hotkeys` | `"focusUp": "Ctrl+Alt+Shift+Up"` | Changes one shortcut; the rest keep their defaults |
| `ignore` | add `"Spotify"` | That app is never tiled |

**Shortcut clashes to know about:**
- **Ctrl+Alt+↑/↓** is VS Code's "add cursor above/below".
- **Ctrl+Alt+S** is the Settings shortcut in JetBrains IDEs.

While RibbonWin runs, it takes those keys. Remap them under `hotkeys` if you need them in those apps.

---

## 9. Troubleshooting

| Problem | What to do |
|---|---|
| No tray icon | Check `tasklist \| grep -i ribbonwin`. If it's running, look under the taskbar's **^** |
| Build says the file is in use | Quit RibbonWin from the tray, then build again |
| A window isn't tiled | Run `--diag` (section 4) and look at that window's `manageable=` and reason. Admin windows, dialogs, fixed-size and full-screen windows are skipped on purpose |
| Three-finger swipes do nothing | Check Windows' three-finger swipes are set to **Nothing** (section 2), then run `--diag-gestures` |
| Swipe up/down does nothing | Is an admin (elevated) window in front? Windows blocks the keys RibbonWin sends to it |
| A shortcut does nothing | Another app may own it. RibbonWin shows a tray notification naming it at startup; remap it in settings |
| Windows ended up in odd places | Tray → **Quit**. If RibbonWin was hard-stopped, start it and then Quit |
| Something else is wrong | Look at the end of the log: `tail -30 "$APPDATA/RibbonWin/log.txt"` |

### Start completely fresh
Quit RibbonWin first, then delete its settings, state and log. Your windows are not affected.
```bash
rm -rf "$APPDATA/RibbonWin"
```
