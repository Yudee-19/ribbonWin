# RibbonWin — hands-on guide

A walk-through for trying every RibbonWin feature yourself. Everything is done from RibbonWin's own windows: the
welcome tour, the tray flyout and Settings. You never need to edit a file. Each section lists what to do and what
you should see. For the full reference (every setting and rule), see the [reference](REFERENCE.md). For a longer
tick-box list, see [manual-test-checklist.md](manual-test-checklist.md). Building from source and the
command-line tools are in the [appendix](#appendix-a-build-and-run-from-source).

**Your safety net:** click the tray icon → **Quit**, or **Settings › Help › Put all windows back**. Every window
goes back to where it was before RibbonWin started. Use it whenever something looks wrong.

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

## 2. Install

You need Windows 11 (22H2 or later).

- **From the Microsoft Store:** install RibbonWin and start it from the Start menu. Updates come from the Store.
- **A test package (.msix)** someone built for you with `publish-msix.ps1 -TestSign`: once per PC, import the
  `RibbonWin-TestSign.cer` that came with it into **Local Machine › Trusted People** (double-click it › Install
  Certificate › Local Machine › Place all certificates in: Trusted People). Then double-click the
  `..._TestSigned.msix` and choose Install.
- **From source:** see [Appendix A](#appendix-a-build-and-run-from-source).

Uninstall a Store or test package from **Windows Settings › Apps › Installed apps › RibbonWin**. That removes the
files the package created, but not files that were already in `%APPDATA%\RibbonWin` from a built-from-source run
(see [section 8](#8-where-ribbonwin-keeps-its-files)).

---

## 3. First run: the welcome tour

The first time RibbonWin starts (no `settings.json` and no `ui-state.json` yet), it starts **paused**, so nothing
moves, and opens **Welcome to RibbonWin**, four steps:

| Step | What it shows |
|---|---|
| 1. Your windows, side by side | What the strip is |
| 2. A few keys do most of it | Your current shortcuts for next window, resize, the 4 grid and pause |
| 3. Slide with three fingers | Whether the swipes are ready. If Windows' own three-finger swipes are on, it says so and has a button that opens the touchpad settings: set **Three-finger gestures › Swipes** to **Nothing**, and the box turns ready. Without a touchpad the button says **Skip** |
| 4. All set | Two switches: **Start with Windows** (on) and **Tile the windows that are open now** (on). **Start tiling** finishes |

- **Start tiling** with **Tile the windows that are open now** on: RibbonWin tiles your windows now.
- With it off, RibbonWin stays **paused**: your windows stay where they are until you resume from the tray (or
  Ctrl+Alt+P).
- Closing the tour early (X or Esc) means the defaults: RibbonWin starts tiling. It also counts as seen; the tour
  doesn't open again. Reopen it from **Settings › Help › Show the welcome tour again**.
- Upgrading from an older RibbonWin: it keeps tiling as before, and the tour's **Start with Windows** shows how it is
  set now (it is only changed if you change it).
- Starting RibbonWin again while it runs opens its **Settings** window instead of a second copy.

---

## 4. The tray

RibbonWin lives in the notification area, next to the clock: the **three-bar icon**, in your Windows accent color
(grey while paused). Windows 11 puts new icons in the overflow: **click ^ next to the clock if you don't see the
RibbonWin icon — or open RibbonWin from Start (it opens Settings).** To keep it in view, drag it from the overflow
onto the taskbar, or turn it on under Windows Settings › Personalization › Taskbar › Other system tray icons.
Hovering it shows how many windows are tiled.

- **Click** the icon: the **flyout** opens above it, with
  - the status and a big **Tiling on / Paused** switch;
  - the 7 **layouts** as pictures (each acts on the monitor the flyout opened on) and **Back to the strip**;
  - **Settings**, **Help** (Settings › Help), and **Quit**.
  It closes when you click elsewhere or press Esc. Without a mouse: **Win+B** moves to the tray, the arrow keys
  to RibbonWin, **Enter** opens the flyout and **Shift+F10** the menu.
- **Right-click** the icon: a short menu with **Settings**, **Pause / Resume** and **Quit**.

Notifications (a shortcut taken by another app, Windows' swipes on, a setting that couldn't be saved, shortcuts
that moved in an update, a Ctrl + Alt shortcut that types a character on your keyboard) appear as Windows
notifications from RibbonWin.

When the Store updates RibbonWin while it runs, Windows closes it (your windows go back) and starts it again.

---

## 5. Settings

Open it from the flyout, the right-click menu, or by starting RibbonWin again. Every change applies at once;
there is no Save button.

| Page | What's there |
|---|---|
| **Strip** | A live preview, the gap between windows, the new-window width, the widths the resize shortcut steps through, and **Start with Windows** |
| **Gestures** | Three-finger gestures on/off (with the touchpad check), the slide distance with a **Try it** area you can drag with the mouse, **When tiling is paused, three-finger swipes** (Windows' own choices, [6.4](#64-gestures-touchpad)), and **Alt + mouse wheel slides the strip** |
| **Shortcuts** | Every action with its shortcut. Click one, press the new keys (Esc cancels). Keys another action uses, or that Windows keeps for itself, are refused right away; keys a well-known app uses (VS Code, JetBrains), and Ctrl + Alt keys that type a character on your keyboard (AltGr, e.g. Polish Ctrl + Alt + N types ń), are allowed with a warning; keys Windows refuses because another app holds them go back to the previous shortcut, which keeps working. **Reset all to defaults** at the bottom |
| **Layouts** | The 7 layouts; click one to try it on your screen |
| **Apps** | The apps with open windows. Turn an app off to keep it out of the strip (it stays where you put it); apps that can't be tiled (admin windows, fixed-size windows) say why |
| **Help and about** | Version, **Put all windows back**, **Copy diagnostic info** (no window titles), **Report a problem** (when the build has a report page), **Show the welcome tour again**, **Reset all settings**, and under Advanced the **Settings file** (Open, Reload) |

**Start with Windows:**
- From the Store or a test package, Windows lists RibbonWin under **Task Manager › Startup apps**. If you turn it
  off there, only you can turn it back on there: switching it on in Settings shows a notification saying so. Your
  organization's policy may also decide it; then Settings says that instead.
- Built from source, it's a `RibbonWin.lnk` shortcut in your Startup folder (`shell:startup`).

---

## 6. Feature tour

Start RibbonWin and open **4–5 ordinary app windows**, for example Chrome, File Explorer, Notepad and VS Code.

### 6.1 The strip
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
| Settings › Strip › move the gap slider | The preview and your real windows change right away |

### 6.2 Stacks
| Do | You should see |
|---|---|
| Focus the 2nd window, press **Ctrl+Alt+K** | It moves under the 1st window; the two share that column's height |
| Press **Ctrl+Alt+Shift+↑** / **Ctrl+Alt+Shift+↓** | Focus moves between the two stacked windows |
| **Ctrl+Alt+→** from the stack | Focus jumps to the next column; **←** comes back to the window you last used in the stack |
| **Ctrl+Alt+R** on a stacked window | The whole stack changes width |
| **Ctrl+Alt+Shift+K** | The window leaves the stack and becomes its own column to the right |
| Resize a stacked window by its edge | It stays in the stack; the stack takes the new width |
| Drag a stacked window by its title bar | It leaves the stack |
| Close one window of a 2-window stack | The other fills the column again |

The keys above are the defaults; **Settings › Shortcuts** shows yours.

### 6.3 Layouts (temporary grids)
| Do | You should see |
|---|---|
| Tray flyout → the **4 grid** picture (or **Ctrl+Alt+Shift+4**) | Your 4 most recently used windows fill the screen as a 2×2 grid; the others wait out of view |
| Flyout → **Back to the strip** (or **Ctrl+Alt+Shift+Backspace**) | Back to the strip, exactly as before: same order, widths, stacks and scroll |
| **Ctrl+Alt+Shift+2** / **3** | 2 side by side / 3 in a row |
| **Ctrl+Alt+Shift+[** / **]** | 2 stacked + 1 tall / 1 tall + 2 stacked |
| **Ctrl+Alt+Shift+5** / **6** | 5 grid (3 top, 2 bottom) / 6 grid (3×2) |
| With only 3 windows open, pick the 4 grid | It uses the 3-window shape instead (2 stacked + 1 tall) |
| In a layout, **Ctrl+Alt+Shift+↑** / **↓** | Focus moves between cells above and below |
| In a layout, close one window | Its cell stays empty; the layout stays |
| In a layout, open a new app | The layout ends and the new app is visible in the strip |
| In a layout, click a waiting window's sliver (or Alt+Tab to it) | The layout ends and the strip scrolls to that window |
| Settings › Layouts › click a layout | It applies to your screen, like the flyout |

`[` and `]` are the two keys right of **P** on a US keyboard.

### 6.4 Gestures (touchpad)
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
| Settings › Gestures › Slide distance | Further or shorter slides; try it in the **Try it** area |

**While tiling is paused**, three-finger swipes do what Windows' own would. Pick which in **Settings › Gestures ›
When tiling is paused, three-finger swipes** (the same four names as Windows' Swipes menu; off, with a hint, while
three-finger gestures are off):

| Choice | Left / right | Up / down |
|---|---|---|
| Nothing | Nothing | Nothing |
| **Switch apps and show desktop** (default) | The Alt+Tab switcher opens; keep sliding to move along it (about 7 mm, a sixteenth of the pad, per app), and without lifting move your fingers down / up to reach the row below / above, like Windows (a row move right as the switcher opens lands a moment later); lift to switch | Task View / show the desktop, as above |
| Switch desktops and show desktop | One virtual desktop back (fingers left) or forward | Task View / show the desktop, as above |
| Change audio and volume | Previous (fingers left) or next track | Volume up / down; keep moving for more steps |

> **Alt + two-finger touchpad scroll** only works while an older app, such as a terminal, has focus. In
> modern apps Windows sends two-finger scrolling straight to the app. On the touchpad, use three fingers.

### 6.5 Pause and quit
| Do | You should see |
|---|---|
| Flyout → **Tiling on** switch (or **Ctrl+Alt+P**) | Every window goes back to where it was before RibbonWin; the strip stops sliding and three-finger swipes do what Windows' own would ([6.4](#64-gestures-touchpad)); the icon turns grey |
| While paused, press a RibbonWin shortcut such as **Ctrl+Alt+←** in VS Code | The app gets it: VS Code moves the editor into the previous group (RibbonWin lets go of all its shortcuts while paused, except **Ctrl+Alt+P**) |
| The switch again | Windows are tiled again |
| Pause, then quit, restart or shut down the laptop and start again | RibbonWin starts **paused** (grey icon, windows left alone, nothing pops up) and stays paused until you resume from the tray, **Ctrl+Alt+P** or Settings |
| Flyout → **Quit** | Everything is put back and the tray icon disappears. If tiling was on, it is on again at the next start: Quit doesn't count as a pause. Only a pause you choose is remembered; one RibbonWin makes itself (quitting, a sign-out that then gets cancelled) is not |

---

## 7. Multiple monitors and virtual desktops

| Do | You should see |
|---|---|
| **Ctrl+Alt+Shift+N** on a window | It moves to the other monitor's strip |
| Unplug the external monitor | About 1 s later its windows join the end of the laptop's strip |
| Plug it back in | Those windows go back to it, in the same order and widths |
| Undock, move one window yourself, re-dock | That window stays where you put it |
| Open the flyout on each monitor's taskbar and pick a layout | Each monitor can have its own layout at the same time |
| Desktop 1 has [A, B] and desktop 2 has [C]; switch with **Ctrl+Win+←/→** | Each desktop keeps its own strip |
| Task View → move a window to another desktop | It joins that desktop's strip; the old strip closes the gap |

---

## 8. Where RibbonWin keeps its files

`settings.json` (everything on the Settings pages), `ui-state.json` (whether you've seen the tour, and whether you paused tiling),
`state.json` (crash recovery) and `log.txt` (rolls over to `log.old.txt` at 1 MB). RibbonWin always uses
`%APPDATA%\RibbonWin`, but where each file really is depends on how you installed it:

| Installed | The real folder |
|---|---|
| Built from source (`dist\RibbonWin.exe`) | `%APPDATA%\RibbonWin` |
| Microsoft Store or test package, on a PC that never ran a built-from-source RibbonWin | `%LOCALAPPDATA%\Packages\<RibbonWin package>\LocalCache\Roaming\RibbonWin`. Windows puts the files the packaged app **creates** under `%APPDATA%` there, and deletes that folder when you uninstall |
| Microsoft Store or test package, on a PC that already has `%APPDATA%\RibbonWin` from a built-from-source run | **Both.** Files that already existed there (usually `settings.json`, `ui-state.json`, `log.txt`) are used and changed **in place**, so the packaged app keeps your settings, and they **stay after you uninstall**. Files it creates new go to the package folder above |

RibbonWin saves `settings.json` by writing a new file and swapping it in, so on such a PC a copy can also appear
in the package folder after a change. **Settings › Help › Settings file › Open** always opens the file RibbonWin is
actually using (it compares the two). To look yourself:
```powershell
Get-ChildItem "$env:APPDATA\RibbonWin", "$env:LOCALAPPDATA\Packages\*RibbonWin*\LocalCache\Roaming\RibbonWin" -ErrorAction SilentlyContinue
```
To remove everything after uninstalling the package, also delete `%APPDATA%\RibbonWin` if it exists.

---

## 9. Troubleshooting

| Problem | What to do |
|---|---|
| No tray icon | Click **^** next to the clock if you don't see the RibbonWin icon — or open RibbonWin from Start (it opens Settings) |
| A window isn't tiled | **Settings › Apps**: is its app turned off, or does it say why it can't be tiled? Admin windows, dialogs, fixed-size and full-screen windows are skipped on purpose |
| Three-finger swipes do nothing | **Settings › Gestures** shows the touchpad check; fix what it says (usually Windows' own swipes set to **Nothing**) |
| Swipe up/down does nothing | Is an admin (elevated) window in front? Windows blocks the keys RibbonWin sends to it |
| A shortcut does nothing | Another app may own it: **Settings › Shortcuts** marks it; pick another one |
| Start with Windows won't turn on | Packaged: turn RibbonWin on in **Task Manager › Startup apps** (the notification says so). If your organization manages the PC, its policy may decide |
| Settings opens by itself when you sign in | Two copies start with Windows (e.g. a built-from-source one and the Store one). The Store build removes a built-from-source `RibbonWin.lnk` from `shell:startup` when it starts; otherwise turn Start with Windows off in the one you don't use. With both builds installed, starting either one while the other runs just opens the running one's Settings |
| A character won't type (e.g. ń, €) | Your keyboard types it with AltGr, which Windows sends as Ctrl + Alt, and a RibbonWin shortcut uses that key. **Settings › Shortcuts** marks it; pick a different shortcut (adding Shift works) |
| "Your settings couldn't be read" | RibbonWin uses the defaults (or keeps the previous settings on Reload) and copied your file to `settings.bad.json` next to `settings.json`, so you can fix it and copy it back |
| Windows ended up in odd places | Flyout → **Quit**, or **Settings › Help › Put all windows back**. If RibbonWin was hard-stopped, start it and then Quit |
| Something else is wrong | **Settings › Help › Copy diagnostic info** and paste it into your report |
| Start completely fresh | **Settings › Help › Reset all settings**. Or quit RibbonWin and delete `%APPDATA%\RibbonWin`; packaged, also uninstall (that removes the package folder, but not `%APPDATA%\RibbonWin`, see [section 8](#8-where-ribbonwin-keeps-its-files)) |

---

## Appendix A: Build and run from source

You need the .NET 10 SDK. Check with:
```bash
"/c/Program Files/dotnet/dotnet.exe" --list-sdks
```
If it's missing: `winget install --id Microsoft.DotNet.SDK.10 -e`.

The commands are for **Git Bash**; each also has a **PowerShell** version where the syntax differs. If a command
fails with `syntax error near unexpected token`, you pasted a PowerShell command into Git Bash, or the other way
round.

### Run the tests (optional, about 5 s)
```bash
cd /d/Projects/kajkarma/meetribbon && "/c/Program Files/dotnet/dotnet.exe" test tests/RibbonWin.Core.Tests
```
Expected: `Passed! - Failed: 0`.

### Build the unpackaged app
```bash
cd /d/Projects/kajkarma/meetribbon && "/c/Program Files/dotnet/dotnet.exe" publish src/RibbonWin -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
```
PowerShell: `cd D:\Projects\kajkarma\meetribbon; .\publish.ps1`. It needs the .NET 10 Desktop Runtime to run.

> If the build fails with "file is being used by another process", RibbonWin is still running. Quit it
> from the tray first.

### Build the Store package (MSIX)
```powershell
cd D:\Projects\kajkarma\meetribbon; .\publish-msix.ps1            # dist-msix\...\RibbonWin_<version>_x64.msix, unsigned, for Partner Center
.\publish-msix.ps1 -TestSign                                       # also ..._TestSigned.msix and a test certificate
```
It needs only the .NET 10 SDK (the packaging tools come from NuGet) and builds a self-contained win-x64 app, so
the package doesn't need the .NET runtime. `-TestSign` writes the certificate to
`%LOCALAPPDATA%\RibbonWin-TestCert` (never into the repository) and installs nothing; see [section 2](#2-install)
for installing the test package. The `.pfx` is password-protected: the first run prints a generated password
**once** (it isn't stored anywhere); later runs ask for it, or take
`-CertPassword (Read-Host -AsSecureString)`. Lost it? Delete that folder and the next run makes a new
certificate (import its new `.cer` on the test PC). The app name, publisher and version are in
`packaging\RibbonWin.Package\AppIdentity.props`.

### Start and stop the unpackaged app
```bash
/d/Projects/kajkarma/meetribbon/dist/RibbonWin.exe &
```
PowerShell: `& D:\Projects\kajkarma\meetribbon\dist\RibbonWin.exe`

- **Normal stop:** flyout → **Quit**. Every window goes back to where it was.
- **If the tray isn't reachable** (hard stop): `taskkill //IM RibbonWin.exe //F`. Windows stay where RibbonWin
  last put them. Start RibbonWin again and Quit it to put them back.
- **Is it running?** `tasklist | grep -i ribbonwin`

## Appendix B: Command-line diagnostics (read-only, never move anything)

These work with the built-from-source exe. With the Store build, use **Settings › Help › Copy diagnostic info**.

### What RibbonWin sees: monitors, desktop, which windows it would tile
```bash
cd /d/Projects/kajkarma/meetribbon && powershell -Command "Start-Process -Wait -NoNewWindow -FilePath 'dist\RibbonWin.exe' -ArgumentList '--diag' -RedirectStandardOutput \"\$env:TEMP\ribbon-diag.txt\"" ; cat "$TEMP/ribbon-diag.txt"
```
Every window is listed with `manageable=True/False`.

### Touchpad check: 15 seconds; swipe while it runs
```bash
cd /d/Projects/kajkarma/meetribbon && powershell -Command "Start-Process -Wait -NoNewWindow -FilePath 'dist\RibbonWin.exe' -ArgumentList '--diag-gestures' -RedirectStandardOutput \"\$env:TEMP\ribbon-gestures.txt\"" ; cat "$TEMP/ribbon-gestures.txt"
```
Expected: your touchpad is listed; `Windows' own three-finger swipes: off`; as you swipe: `SlideStarted`,
`SlideMoved`, `SlideEnded`, `SwipedUp`, `SwipedDown`, and a `frames/s` line.

### The UI without the tiler
`dist\RibbonWin.exe --preview-ui` opens the flyout and Settings against a fake tiler (add `welcome` for the tour,
`--page=shortcuts` for one page): nothing on your desktop moves, no shortcut is registered and nothing is saved.
It ends when you close its windows.

### Watch the log live (in a second terminal)
```bash
tail -f "$APPDATA/RibbonWin/log.txt"
```
Packaged: `Get-Content -Wait (Get-ChildItem "$env:LOCALAPPDATA\Packages\*RibbonWin*\LocalCache\Roaming\RibbonWin\log.txt")`,
or `%APPDATA%\RibbonWin\log.txt` if that existed before the package was installed ([section 8](#8-where-ribbonwin-keeps-its-files)).
RibbonWin logs every layout start and end with its reason, plus anything unusual.

## Appendix C: Crash safety (optional)

1. Scroll so that some windows are off-screen.
2. Hard-stop RibbonWin: `taskkill //IM RibbonWin.exe //F` (or end it in Task Manager).
3. Start it again. Expected: your windows come back in their old order, with stacks intact.
4. Flyout → **Quit**. Expected: every window returns to where it was before RibbonWin ever touched it.

## Appendix D: The settings file

Everything on the Settings pages is also in `settings.json` ([section 8](#8-where-ribbonwin-keeps-its-files)).
Open it with **Settings › Help › Settings file › Open**, edit, save, then click **Reload** next to it. A mistake
shows a notification and the previous settings are kept; the file is copied to `settings.bad.json` first, so a later
change made in Settings can't lose your edit. The keys are listed in the [reference](REFERENCE.md#settings).

**Shortcut clashes to know about:** while RibbonWin runs, it takes the keys it uses. Settings › Shortcuts warns
when you pick keys a well-known app uses, for example Ctrl+Alt+↑/↓ (VS Code's "add cursor above/below") or
Ctrl+Alt+S (JetBrains' Settings). Settings from before version 2 that still had those old defaults were moved to
the new ones (Ctrl+Alt+Shift+↑/↓, Ctrl+Alt+K and Ctrl+Alt+Shift+K); shortcuts you had changed are kept. Version 3
moved Send to the next monitor from Ctrl+Alt+N to Ctrl+Alt+Shift+N, because Ctrl + Alt is AltGr on many keyboards
(Polish AltGr+N types ń). A notification names the shortcuts that moved, once. Settings › Shortcuts also warns when a
Ctrl + Alt shortcut types a character on your current keyboard layout.
