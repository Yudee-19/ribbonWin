# Ribbon for Windows — Design

Date: 2026-12-04
Status: draft, awaiting approval (builder check done; owner answered desktops, maximize, monitors)

## Intent

A personal Windows version of Ribbon (meetribbon.app), a scrolling window manager for Mac. On each
monitor, app windows sit side by side in one horizontal strip. Opening a window puts it next to the
focused one without resizing the others. Moving focus scrolls the strip. It's for the owner's own
daily use: it doesn't need to be sold, licensed or distributed, so the priority is reliable daily
behavior and quick changes to how it feels.

## Goals

- One strip per monitor. Each window keeps the width it was given.
- A new window goes immediately to the right of the focused window on the same monitor.
- The strip scrolls so the focused window is always fully visible.
- Global keyboard shortcuts, editable in a settings file.
- When the app quits or crashes cleanly, every managed window goes back to where it was before.
- Runs from the system tray with almost no visible UI.

## Non-goals (v1)

- Stacks and tabs (explicitly excluded by the owner).
- Trackpad swipe gestures.
- Preset layout pictures (2-across, grids, chain mode).
- A settings window (a JSON file is enough).
- Installer, licensing, auto-update, code signing.
- Moving windows between virtual desktops via Ribbon shortcuts (Windows' own Task View still works).

## Anti-goals

- Fighting the user: if a window refuses a size or position, accept what it took and don't loop
  re-applying it.
- Losing windows: no window may end up unreachable off-screen after quit, pause or a crash of the
  manager.
- Lag or flicker on every focus change that makes normal use worse than no tiling at all.

## Constraints

- Windows 11 (owner's machine: Windows 11 Home). Windows 10 support is nice to have, not required.
- C# on .NET 10 (current LTS; .NET 8 left support in Nov 2026), WinForms only for the tray icon and
  message loop. Win32 calls through P/Invoke. The .NET 10 SDK must be installed with winget, because
  it isn't on the machine yet. *(Builder's call.)*
- Owner's machine is a laptop that docks to external monitors daily and uses virtual desktops
  regularly. Both are first-class in v1.
- No admin rights required. It can't manage elevated (admin) windows from a non-elevated process.
  That's an OS limit, so those windows are skipped.
- Per-monitor DPI aware (PerMonitorV2) so coordinates are correct on mixed-scale monitors.

## Approaches considered

1. **C# .NET tray app (chosen).** Direct Win32 interop (SetWinEventHook, RegisterHotKey,
   SetWindowPos), small, and quick to iterate. Gets the exact Ribbon feel the owner wants.
2. **Configure Komorebi's scrolling layout.** No code, but Komorebi's behavior rather than Ribbon's,
   and tuning is limited to its config options.
3. **AutoHotkey script.** Fastest start, but fragile for event tracking and multi-monitor use.

The owner picked 1.

## Behavior

### Which windows are managed

A top-level window is managed when all of these are true:
- visible and not minimized; not cloaked for any reason *other than* being on another virtual
  desktop (UWP suspended/hidden-shell cloaks are excluded);
- it has a caption and is not a tool window (no WS_EX_TOOLWINDOW), has no owner window (so not a
  dialog), and is not a popup without a caption;
- it's resizable (WS_THICKFRAME); fixed-size windows are left alone;
- it's not fullscreen (covering a whole monitor without a frame);
- its process or class name isn't in the ignore list (defaults include the shell, Task Manager and
  the app itself);
- the process isn't elevated when we aren't.

Windows that stop meeting these conditions (minimized, closed, gone fullscreen) leave the strip, and
the strip closes the gap. When a minimized window is restored, it goes back in next to the focused
window.

### Virtual desktops

- There is one strip per (virtual desktop, monitor) pair. Each desktop keeps its own column order,
  widths and scroll offset.
- A window's desktop comes from the documented `IVirtualDesktopManager.GetWindowDesktopId`. The
  current desktop comes from the registry value
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops\CurrentVirtualDesktop`.
  If that value can't be read, the foreground window's desktop is used instead. These are stable but
  partly undocumented, so it's isolated behind one small interface.
- A desktop switch is detected from foreground changes plus a cheap re-check of the current desktop
  ID. Windows on other desktops stay in their strips (they're cloaked by Windows, not removed), and
  only the active desktop's strips are laid out.
- If the user moves a window to another desktop (Task View, or "show on all desktops"), it leaves its
  old strip and joins the end of the target desktop's strip on the same monitor. Pinned
  ("all desktops") windows are not managed.
- When a desktop is deleted, Windows moves its windows to a neighbor, and they join that desktop's
  strip at the end.

### Monitors (dock / undock, sleep, resolution and DPI changes)

- Strips are keyed by the monitor's stable device path, not by its handle or index.
- When `WM_DISPLAYCHANGE` / `WM_DPICHANGED` / device-change notifications arrive, the change is
  debounced (about 1 s), then monitors are re-enumerated:
  - **Monitor removed:** its windows are appended to the primary monitor's strip, in order, on the
    same desktop. Each remembers its *home monitor*.
  - **Monitor returns** (same device path): windows whose home is that monitor and that haven't been
    moved by the user since go back to that monitor's strip, in their old order and widths.
  - **Resolution, DPI or work-area change:** re-lay out with the same width fractions.
- A window whose original rectangle (for restore) is on a monitor that no longer exists is restored
  centered on the primary monitor at its original size, clamped to fit.

### Strip model and layout

- Each strip has an ordered list of columns, and each column holds exactly one window in v1.
- A column's width is a fraction of the monitor's work area (excluding the taskbar): ⅓, ½, ⅔ or 1.
  New windows default to ½ (configurable).
- Windows fill the work area's full height, with a configurable gap (default 8 px) between and around
  windows.
- The strip has a scroll offset. After any change, the offset adjusts as little as possible so the
  focused column is fully visible. If the focused column is wider than the screen, it aligns to the
  left edge.
- Columns outside the visible area are placed off-screen at their real strip x-position, but clamped
  so that a sliver (default 12 px) stays visible at the monitor edge. Several off-screen windows on
  the same side all share that sliver, stacked on top of each other.
- Moves are batched with BeginDeferWindowPos/DeferWindowPos where possible to avoid flicker. Moves
  aren't animated in v1.
- A window's own invisible resize borders (the DWM extended frame) are compensated for so the visible
  edges line up with the gaps.

### Focus and events

- Event hooks: object create/show/destroy/hide, foreground change, minimize start/end, move/size end.
- When a window gains focus by any means (click, Alt+Tab, taskbar), the strip scrolls to it.
- When the user finishes dragging or resizing a managed window by hand, the manager re-lays out the
  strip. A manual width change snaps to the nearest width step. Dropping a window elsewhere on the
  same monitor reorders it to the slot nearest its drop position *(builder's call)*. A manual drag
  to another monitor moves the window into that monitor's strip, at the end.

### Maximize and snap

- Maximize (button, double-click title, Win+Up) is a **temporary full screen**. The window keeps its
  slot and width in the strip and is left alone while maximized. The rest of the strip is laid out as
  if it were there. When it's un-maximized, it goes back to its column size and position.
- Windows Snap (Win+Left/Right, Snap Layouts) is treated like a manual resize: the result snaps to
  the nearest width step and the strip re-lays out *(builder's call)*.

### Shortcuts (defaults, editable)

| Keys | Action |
|---|---|
| Ctrl+Alt+← / → | Focus the previous/next column (scrolls) |
| Ctrl+Alt+Shift+← / → | Move the focused column left/right in the strip |
| Ctrl+Alt+R | Cycle the focused column's width ⅓ → ½ → ⅔ → 1 → ⅓ |
| Ctrl+Alt+N | Send the focused window to the next monitor (added at the end of that strip, focused) |
| Ctrl+Alt+P | Pause or resume tiling |

If a hotkey is already taken by another app, registration fails. Show a tray notification naming the
conflict and keep running.

### Pause, quit, and restore

- When the manager first adopts a window, it records that window's original rectangle and
  maximized state.
- Pause: restore every managed window's original rectangle and stop managing. Resume: re-adopt
  windows in the order they're currently arranged on screen, left to right.
- Quit (tray menu, Ctrl+C, or Windows shutdown/logoff): same restore as pause, then exit.
- Crash safety *(builder's call)*:
  - State file `%APPDATA%\RibbonWin\state.json` holds, for each managed window, its HWND, process
    name, class name, original rectangle, maximized flag, desktop ID, home monitor, order and width.
    It's written (debounced) whenever that changes and deleted after a clean restore.
  - On an unhandled exception, attempt the same restore as quit.
  - At startup, if a state file exists (the last run didn't exit cleanly), windows that still exist
    are matched by HWND plus process and class name. They take their original rectangles from the
    file, and their previous order and widths are reused, rather than reading positions off the
    screen.
  - Any eligible window that is mostly off-screen and not in the state file is pulled back on-screen
    before layout.
- Windows that were maximized before adoption are un-maximized when adopted and re-maximized on
  restore.

### Startup

- At launch, adopt the existing eligible windows on each monitor, ordered by their current
  left-edge x position. The foreground window gets focus.
- Single instance only (named mutex). A second launch shows a tray notification and exits.
- Starting with Windows: a tray menu toggle that adds or removes a shortcut in the user's Startup
  folder.

### Tray menu

Pause/Resume · Reload settings · Open settings file · Start with Windows (checkbox) · Quit.

### Settings file

`%APPDATA%\RibbonWin\settings.json`, created with defaults on first run:
- `gap`, `edgeSliver`, `defaultWidth`, `widthSteps`
- `hotkeys` (action → key combo string such as `"Ctrl+Alt+Right"`)
- `ignore` (list of process names and/or window class names)

Reload re-registers hotkeys and re-lays out. Invalid JSON keeps the previous settings and shows a
tray notification with the error.

## Project layout (builder's call within this shape)

- `src/RibbonWin/`: the app (tray, event hooks, strip model, layout, hotkeys, settings).
- `tests/RibbonWin.Tests/`: unit tests for the pure parts (strip model, scroll-offset math, width
  cycling, window-eligibility rules on fake window data, settings parsing). The Win32 layer is
  checked by hand.
- Logging to `%APPDATA%\RibbonWin\log.txt` (rolling, small) to debug misbehaving apps.

## Left to the builder

- Internal class structure, threading (all window moves on the UI thread is the expected default),
  and the P/Invoke approach (handwritten or CsWin32).
- Exact debouncing of event bursts.
- Tray icon artwork (a simple generated icon is fine).
- How to handle windows with minimum widths larger than their column (accept the size the window
  takes and lay the rest out around it).
