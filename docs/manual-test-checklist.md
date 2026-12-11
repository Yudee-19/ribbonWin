# RibbonWin manual test checklist

The tiler has never been run by the people who built it. Running it rearranges your real windows. Work
through this list on your own machine. Tray **Quit** puts every window back where it started.

Logs are in `%APPDATA%\RibbonWin\log.txt` (packaged: usually `%LOCALAPPDATA%\Packages\*RibbonWin*\LocalCache\Roaming\RibbonWin`,
see [GUIDE.md section 8](GUIDE.md#8-where-ribbonwin-keeps-its-files)). `RibbonWin.exe --diag` shows what RibbonWin
sees without moving anything. Shortcuts below are the defaults (stack Ctrl+Alt+K, unstack Ctrl+Alt+Shift+K, focus
up/down Ctrl+Alt+Shift+↑/↓); where an older item names Ctrl+Alt+S / Ctrl+Alt+↑/↓, use those.

## 1. Basics (one monitor, one desktop)
- [ ] Start `RibbonWin.exe` and open 3 resizable apps. They form a strip of half-width columns with 8 px gaps,
      and the tray shows the three-bar icon.
- [ ] Ctrl+Alt+→ / ← moves focus column by column and scrolls the strip, with 12 px slivers at the free edges.
      Afterwards, Alt+F still opens app menus normally.
- [ ] Ctrl+Alt+R cycles ⅓ → ½ → ⅔ → 1. Ctrl+Alt+Shift+← / → swaps the focused column with its neighbour.
- [ ] Maximize a window (button or Win+↑): it fills the screen and the others don't move. Restore it: it goes
      back to its slot and width.
- [ ] Win+← / Win+→ on a column: the strip re-lays out right away. There is no overlap, loop or flicker.
- [ ] Drag a window by its title bar: it reorders to the nearest slot. Resize an edge: the width snaps to a step.
      Click and drag a column that isn't focused: it doesn't jump while you drag.
- [ ] Close the focused window: the neighbour gets focus and the strip doesn't jump far.
- [ ] Minimize a window in the middle of the strip: the gap closes. Focus another column, then restore it: it
      returns to its old slot with its old width (not next to the focused column). A maximized column
      minimized and restored comes back maximized in its slot.
- [ ] Minimize two or three columns, restore them in a different order: each lands back in its own slot.
- [ ] Click a sliver, or Alt+Tab to an off-screen window: the strip scrolls to it.
- [ ] Ctrl+Alt+P or tray Pause: every window returns to its original spot. Resume re-tiles them.
- [ ] Paused stays paused: pause, Quit, start RibbonWin again: it starts paused (grey icon, no window moves, nothing
      pops up) and `ui-state.json` has `"paused": true`. Same after a reboot (Start with Windows on). Resume, Quit,
      start again: it tiles. Quit while tiling, start again: it tiles (Quit is not remembered as a pause).
- [ ] Each route is remembered: pause by Ctrl+Alt+P, the tray menu, the flyout switch, Settings › Strip and Help ›
      Put all windows back, and resume by each of them; restart after each and check paused / tiling matches.
- [ ] A typo in `settings.json`, then Settings › Help › Settings file › Reload: a notification names the error and
      the old hotkeys still work. A hotkey that is already taken: a notification names the conflict.
- [ ] Launch RibbonWin a second time: the running instance opens its Settings window; no second tray icon.
- [ ] Tray Quit: every window is back where it started, `state.json` is gone, and the tray icon disappears.

## 2. Maximized windows, focus, and hung apps
- [ ] Start or Resume with several maximized windows: none flash or activate in turn, and the window that was in
      front stays in front.
- [ ] Pause or Quit with an originally maximized window on the current desktop: it comes back maximized. On
      another desktop: no desktop switch, and it comes back un-maximized at its original position.
- [ ] A window on monitor 1 closes itself while you work on monitor 2: focus stays on monitor 2.
- [ ] Make an app "Not responding" (e.g. a debugger break): RibbonWin stays responsive.
- [ ] Heavy typing and scrolling in a browser: no CPU spike from RibbonWin.

## 3. Virtual desktops
- [ ] Open a window on desktop 2, switch to desktop 1, and run `--diag`. That window's row shows `Cloak=Shell`
      and `manageable=True`.
- [ ] Desktop 1 holds [A, B] and desktop 2 holds [C]. Switch back and forth: each keeps its order, widths and
      scroll.
- [ ] A new window on a fresh desktop is tiled, and stays tiled after you switch away and back.
- [ ] On desktop 1, move A to desktop 2 with Task View and stay on desktop 1: the gap closes at once. On desktop
      2, A is at the end of the strip.
- [ ] Move a window onto the current desktop with Task View: it joins the strip at once.
- [ ] Delete a desktop: its windows join the neighbour desktop's strip.
- [ ] Task View, "Show this window on all desktops": the window returns to its pre-Ribbon spot, the gap closes,
      and it is never re-tiled while it's pinned. Run `--diag` while it's pinned and note its `desktop=` value.

## 4. Docking and monitors
- [ ] With [B, C] on the external monitor, unplug it. About 1 s later B and C are added on the laptop, and their
      widths are unchanged. Plug it back in: they return in order, with the same widths.
- [ ] Undock, move B yourself (Ctrl+Alt+Shift+N or drag), then re-dock: B stays where you put it.
- [ ] Change resolution or scaling, move or auto-hide the taskbar, sleep and resume: the strip re-lays out about
      1 s later.
- [ ] Start docked, undock, then Quit: a window that started on the external monitor comes back centred on the
      laptop.
- [ ] Monitors side by side with more columns than fit: hidden columns at the shared edge are invisible on both
      monitors, the outer edges keep a 12 px sliver, and clicking near the shared edge never activates a hidden
      column.
- [ ] Mixed scaling (e.g. a 150 % laptop next to a taller 100 % external), on either side: scrolling doesn't
      rescale or flicker hidden windows. A slow app (VS Code, Slack, Teams) hidden for 5+ s never jumps into the
      other monitor's strip.
- [ ] No shadow or sliver shows at the bottom of a monitor while full-width columns are hidden, with the
      taskbar shown or auto-hidden.
- [ ] Win+Shift+→ on a visible column moves it to the other monitor's strip.

## 5. Crash recovery
- [ ] End RibbonWin in Task Manager while windows are scrolled off-screen, then start it again: the windows keep
      their order, and Quit restores their original spots.
- [ ] Hard kill with a column minimized, restart, un-minimize it, then Quit: it returns to its pre-Ribbon spot.
- [ ] After a hard-kill restart, minimize and restore a recovered window: it rejoins the strip on its current
      monitor and doesn't jump back to an old one.
- [ ] Hard kill while undocked, restart, then dock: the external monitor's windows go back there.
- [ ] Watch the time `state.json` was last modified: plain focus changes don't rewrite it, but reordering,
      resizing or minimizing does.

## 6. Start with Windows (built from source)
- [ ] Toggling Settings › Strip › Start with Windows adds or removes `RibbonWin.lnk` in your Startup folder. Sign
      out and back in with it on: RibbonWin starts and tiles your windows. (Packaged: section 10.)

## 7. Gestures
Before you start, run `RibbonWin.exe --diag-gestures` and check it lists your touchpad. Open 4–5 half-width
windows so the strip is wider than the screen.
- [ ] Slide and settle: rest three fingers and move them slowly left and right. The strip follows your fingers
      with no stutter. Lift: within about 0.2 s it eases onto the nearest column, and the column nearest the
      screen center is focused (its title bar is active).
- [ ] Flick: a quick three-finger flick goes one column further than where you lifted. Slide, pause, then lift:
      no extra column.
- [ ] The strip never slides past its first or last column. With only 2 half-width windows (everything fits),
      a three-finger slide does nothing.
- [ ] Up and down: three fingers up opens Task View. Three fingers down shows the desktop, and up right after
      brings the windows back. Down, click a window, then up: Task View opens.
- [ ] Down in Task View: three fingers up (Task View opens), then three fingers down: Task View closes and you are
      back at the open windows exactly as before, nothing minimized. A further down then shows the desktop.
      Up, click a window in Task View, then down: the desktop shows (normal down).
- [ ] Down → up keeps the arrangement: with 4–5 columns of mixed widths (one scrolled off-screen), three
      fingers down then up. Every window returns in the same order with the same widths, on the same
      monitor, and the strip is not reshuffled around the focused column.
- [ ] Alt+scroll (needs a mouse): hold Alt and turn the mouse wheel: the strip slides and settles 150 ms after
      you stop. Releasing Alt does not open the app's menu bar. (Alt + two-finger touchpad scroll only works
      while an older app such as a terminal has focus; on the touchpad use three fingers.)
- [ ] Plain scroll untouched: two-finger scroll without Alt scrolls pages and documents as usual, in every
      direction.
- [ ] Alt+scroll where nothing can slide: with only 2 half-width windows (everything fits), or over a monitor
      with no strip, Alt+wheel reaches the app under the pointer (e.g. Alt+wheel in a browser or editor works
      as without RibbonWin).
- [ ] Mouse stays smooth: make RibbonWin's UI busy (e.g. many windows opening at once) while moving and
      scrolling the mouse: the pointer and plain scrolling never lag.
- [ ] Click during the settle: Alt+scroll, release, and within ~0.3 s click another window (or press
      Ctrl+Alt+→ mid-slide). The strip settles but focus stays on the window you picked; it is not taken
      back by the settle column.
- [ ] A window opening mid-slide (e.g. a timed popup, or Win+E with your other hand): no crash, it joins the
      strip, and the settle lands on a column. Same for a window closing or minimizing mid-slide.
- [ ] Lifting one finger mid-slide (3 → 2): the slide ends and settles; the strip is never left half-way.
      Swapping one finger for another quickly also ends it cleanly, with no jump.
- [ ] Pause stops the strip: after Ctrl+Alt+P, three-finger slides don't move any strip and Alt+scroll goes to the
      app under the pointer. Resume: they work again. With `"gestures": false` and Reload settings, three-finger
      swipes and Alt+scroll do nothing, paused or not.
- [ ] Paused, Switch apps and show desktop (the default): three fingers sideways opens the Alt+Tab switcher with the
      next app selected; keep sliding right (Tab) and back left (Shift+Tab), about an eighth of the pad per step,
      wrapping at the ends; lift: that app comes to the front.
- [ ] Switcher rows (open 6+ windows so the switcher shows two rows, e.g. 3 on top, 2 below): hold the switcher open
      and move fingers down/up: the selection moves to the row below/above (about a tenth of the pad's height, about 7 mm, per
      row); diagonal moves change column and row; a long sideways slide doesn't jump rows by itself. Lift: the
      selected app comes to the front. A swipe that starts downward (not sideways) still shows the desktop.
- [ ] Fast flicks: with a browser in front that has a page to go Back to, flick three fingers sideways as fast as
      you can, both ways, several times: the switcher switches apps and the browser never goes Back (or Forward).
      Open the switcher and move down at once, without pausing: the selection still reaches row 2 (a moment later
      is fine).
- [ ] Up: Task View; down: Task View closes. Down from normal: the desktop; up: the windows come back.
- [ ] Alt is never stuck after the switcher: after each of these, type in Notepad and press F (no menu opens, no
      Alt-shortcut fires) and check the on-screen keyboard shows Alt up: lift normally; lift one finger (3 → 2);
      add a fourth finger; hold the switcher open and press Ctrl+Alt+P (resume) with the other hand; hold the
      fingers still for 2+ s, then lift (a pad that stops reporting while fingers rest lets go after 3 s, and the
      log says so).
- [ ] Paused, Switch desktops and show desktop (with 2+ virtual desktops): fingers left goes one desktop back, right
      one forward, once per swipe however far you slide. Up / down as above.
- [ ] Paused, Change audio and volume (music playing): fingers left = previous track, right = next, once per swipe.
      Up: volume up with Windows' volume flyout, and keeps stepping up while you keep moving up (about 1/16 of the
      pad per step); move back down without lifting: it steps down. Down: volume down likewise.
- [ ] Paused, Nothing: three-finger swipes do nothing at all (and the log says "Gestures off.").
- [ ] Settings › Gestures › When tiling is paused: the dropdown lists exactly Nothing / Switch apps and show desktop /
      Switch desktops and show desktop / Change audio and volume; a change applies at once while paused (no
      restart) and is saved as `pausedSwipes`. Turn off Three-finger gestures: the dropdown is disabled with a hint.
      Narrator reads "When tiling is paused, three-finger swipes, combo box".
- [ ] Shortcuts are freed while paused: pause, then in VS Code (two editor groups) press Ctrl+Alt+← / → (focusLeft
      / focusRight's defaults; VS Code moves the editor into the previous / next group): VS Code gets it. Ctrl+Alt+P still resumes, and after resuming every RibbonWin shortcut works again. Settings ›
      Shortcuts shows no "taken by another app" warnings while paused. Record a new shortcut while paused: it is
      saved, and works after resuming.
- [ ] Paused with Windows' own swipes on: only Windows acts (no double Alt+Tab, no extra Task View, no stray volume
      steps) and no "turn off Windows' swipes" reminder appears while paused.
- [ ] Fingers resting across a switch: rest three fingers, press Ctrl+Alt+P with the other hand, then slide or move
      up/down without lifting: nothing happens (no slide, no switcher, no Task View) until you lift all fingers.
      The same when resuming.
- [ ] Welcome tour (Help › Show the welcome tour again while paused): with the tour window in front, three-finger
      swipes send nothing; click another window and they work again. Step 3 says "(after Start tiling)".
- [ ] Balloon: turn Windows' three-finger swipes back on (Swipes: Switch apps and show desktop) and restart
      RibbonWin: a balloon asks you to turn them off. Set them to Nothing and restart: no balloon.
- [ ] Windows' swipes on mid-run: with RibbonWin running (swipes off at start), turn Windows' swipes on and
      wait 2 s. Three fingers up / down / sideways: only Windows acts (Task View stays open, the desktop
      stays shown, no double app switch, the strip doesn't slide) and the balloon appears once. Alt+scroll
      still slides. Turn them off again: after 2 s RibbonWin's swipes work again.
- [ ] Resting fingers: start a three-finger slide and hold the fingers still for 2+ s, then drift up or down
      without lifting: the strip settles once and nothing else happens (no Task View, no desktop) until you
      lift all fingers. `--diag-gestures` prints `frames/s` each second while fingers are down.
- [ ] Docked: with two monitors, a slide on each monitor moves only the strip under the pointer. Hidden columns at
      the shared edge stay out of sight on both monitors during and after the slide.

## 8. Stacks
Open 4 windows (A B C D, half width) on one monitor.
- [ ] Stack: focus B, Ctrl+Alt+S: B joins A's column at the bottom, both share the height equally with a gap
      between them and the same width as A. Focus C, Ctrl+Alt+S: C joins the bottom (three equal rows). Ctrl+Alt+S
      on A (first column) does nothing.
- [ ] ↑/↓: Ctrl+Alt+↑/↓ move focus within the stack and stop at the top / bottom (no wrap). Ctrl+Alt+→ then ←
      comes back to the stack window that was last focused, not the top.
- [ ] Unstack: focus B in the stack, Ctrl+Alt+Shift+S: B becomes its own column right of the stack, with the
      stack's width; the others re-split the height. On a plain column it does nothing.
- [ ] Moving and width: Ctrl+Alt+Shift+←/→ on a stacked window moves the whole stack; Ctrl+Alt+R cycles the whole
      stack's width. Ctrl+Alt+Shift+N (two monitors) sends only the focused window, as its own column.
- [ ] Closing the top window of a stack: the next window becomes the top, the rest re-split the height and keep
      their order. Close one of a stack of two: the other is a normal full-height column.
- [ ] Minimize and restore: minimize the middle window of a 3-stack: the other two re-split. Restore it: it is back
      in its old place in the stack. Minimize a stacked window, unstack the rest until the stack is gone, restore:
      it comes back as a plain column at its old position.
- [ ] Win+D, then Win+D again (or three fingers down, then up): the same stacks, order and widths come back.
- [ ] Dock and undock: with a stack on the external monitor, undock: the stack moves to the laptop whole. Dock
      again: it goes back as one stack.
- [ ] Crash restart: with a stack, end RibbonWin in Task Manager and start it again: the stack is rebuilt with the
      same order. Close one stacked window while RibbonWin is down: the rest still come back stacked.
- [ ] Gesture onto a stack: slide the strip with three fingers and settle on a stack: the window last focused in
      that stack is focused (not always the top).
- [ ] Maximize inside a stack: maximize a stacked window: it goes full screen, the others keep their slots (not
      re-split). Un-maximize: it is back in its slot in the stack.
- [ ] Dragging out of a stack: drag a stacked window by its title bar and drop it elsewhere on the same monitor:
      it leaves the stack and becomes a column at the drop position, with the width you dropped it at. Win+← /
      Win+→ on a stacked window also takes it out, then snaps as usual.
- [ ] Resize a stacked window's border (right edge, bottom edge, a corner): it stays stacked; its stack's width
      follows (snapped to the nearest width step) and the heights stay equal. Resizing a plain column by its left
      edge changes its width without reordering it. Note: dragging by the title bar until Windows snaps the window
      to a screen edge counts as a move (it leaves the stack), unless the snap happens to keep one edge in place.
- [ ] Height-only change: Win+Shift+↑ on a stacked window (or an app that resizes its own height) keeps it in its
      stack; it is put back in its slot once.
- [ ] A window that refuses a short height (minimum size) in a stack is left at the size it takes; nothing loops.

## 9. Layouts
Open 7 windows (A..G) on one monitor; focus them in the order G F E D C B A (A last). Keep `log.txt` open: each
layout start / end logs one line with the shape, the window count and the reason.
- [ ] Each shape: Ctrl+Alt+Shift+2, 3, [, ], 4, 5, 6 in turn: the cells match the reference table (docs/REFERENCE.md), with the usual gap
      around and between them. A is in cell 1, then B, C... (most recent first). The other windows are out of view
      (a 12 px sliver at the left edge on one monitor, nothing visible at a shared edge). Each new layout replaces
      the previous one.
- [ ] Fewer windows than cells: with 3 windows, Ctrl+Alt+Shift+6 gives stack left; with 1 window, full screen.
      Minimize all but 2, Ctrl+Alt+Shift+4: 2 across. Maximized and minimized windows are never taken. With a
      maximized window in the strip, Ctrl+Alt+Shift+2: both cell windows are in front of it.
- [ ] Back to the strip: note the strip (order, widths, a stack, scroll), apply the 4 grid, Ctrl+Alt+Shift+Backspace:
      the strip is exactly as noted, the stack intact, the focused window still focused and in view.
- [ ] Clicking a waiting window: in a 2-across layout, click the sliver (or Alt+Tab to a waiting window): the layout
      ends and the strip scrolls to that window.
- [ ] Closing a cell window keeps the layout: in a 4 grid, close the focused cell window: its cell stays empty, the
      other three don't move, no waiting window appears, and focus goes to the most recently used cell window.
      Minimize a cell window: same. Restore it (from the taskbar, or by an app that restores itself without taking
      focus): the layout ends and the strip shows it, never parked.
- [ ] A new app ends the layout: in a 3-in-a-row layout, open Notepad: the layout ends and Notepad is visible next
      to the focused column.
- [ ] Gestures and strip shortcuts end it first: in a layout, Ctrl+Alt+→ goes back to the strip, then focuses the
      next column. Same for Ctrl+Alt+Shift+←/→, Ctrl+Alt+R, Ctrl+Alt+S, Ctrl+Alt+Shift+S, a three-finger slide and
      Alt+wheel (the strip comes back, then slides). On a strip whose columns all fit, neither a slide nor Alt+wheel
      ends the layout.
- [ ] ↑/↓ between cells: in stack left, Ctrl+Alt+↓ from cell 1 goes to cell 2, ↑ comes back; ↑/↓ in the right
      (full-height) cell does nothing. In a 4 / 6 grid ↑/↓ move within a column of cells. Into an empty cell: nothing.
- [ ] Snap and drag: Win+← on a cell window: it snaps and leaves its cell (the cell stays empty, the layout stays).
      Drag a cell window by its title bar: it stays where dropped. Resize a cell window by its border: it also leaves
      its cell and keeps the size you gave it. Maximize a cell window, then restore it: it goes back to its cell.
      Ctrl+Alt+Shift+N on a cell window sends it to the other monitor's strip; its cell stays empty. The last cell window:
      in 2 across, drag one cell window out, then drag the other into a new strip position: the layout ends and the
      drop applies (the window moves to where it was dropped in the strip, not back to its old slot). Same with
      Win+← on the last cell window: the layout ends right away and the snap applies as usual.
- [ ] A window arriving ends the layout: with a layout on monitor 1, Ctrl+Alt+Shift+N a window from monitor 2 (or drag it
      across, or Win+Shift+→ it across): monitor 1's layout ends and the window is visible and focused.
- [ ] No cell windows left: in 2 across, close both cell windows (or minimize both, then restore one): the layout
      ends and the strip comes back, never an empty screen with everything parked. Close a cell window right as
      Windows activates a waiting window (e.g. Alt+F4 quickly): the layout stays and the other cell is focused.
- [ ] Tray flyout: click the tray icon: the 7 layout pictures and Back to the strip (section 10 covers them in
      detail). Picking one acts on the monitor the flyout opened on.
- [ ] Two monitors: a 4 grid on one monitor and 2 across on the other at the same time; back to the strip on one
      leaves the other's layout on. Clicking a window on the other monitor doesn't end this one's layout. Waiting
      windows at the shared edge are never visible on the other monitor.
- [ ] Desktop switch: with a layout on, switch desktop and back: the strip is back (no layout). Same after docking
      or undocking, or changing the resolution or taskbar size. A wallpaper change (or a slideshow step) and
      sleep / resume with the same monitors keep the layout on.
- [ ] Pause and Quit: with a layout on, Pause: every window goes back to its original place (from before
      RibbonWin). Resume: plain strips, no layout. With a layout on, Quit: same restore.

## 10. Settings, tour and tray
Run the built-from-source exe for most of this; the last group needs the package from `publish-msix.ps1 -TestSign`
installed on a test PC (see [GUIDE.md section 2](GUIDE.md#2-install)). `RibbonWin.exe --preview-ui` shows the same
windows without the tiler.

**Theme and accent**
- [ ] Windows Settings › Personalization › Colors: change the accent color while the flyout and Settings are open.
      Within a second the tray icon, the flyout, Settings' switches and selection, and the preview take the new
      accent; nothing needs a restart.
- [ ] Switch Windows between light and dark mode: the flyout, Settings and the tour follow; the tray icon stays
      readable on the taskbar (light or dark taskbar). Paused, the icon is grey.
- [ ] Display scale: set the main monitor to 125 %, then 150 % (Windows Settings › System › Display › Scale) while
      RibbonWin runs: the tray icon is redrawn crisp at each scale (no blur), without a restart.
- [ ] High Contrast (Windows Settings › Accessibility › Contrast themes, e.g. Night sky): switches, the selection,
      the tray icon and the layout pictures use the theme's highlight color, not the accent; turning it off brings the
      accent back. Changing an unrelated setting (e.g. the mouse speed) doesn't redraw anything (no log line).

**Shortcuts (Settings › Shortcuts)**
- [ ] Click a shortcut, press Ctrl+Alt+J: it is saved and works at once (tiling keys reach the Settings window
      while recording; nothing moves). Esc while recording cancels and keeps the old one.
- [ ] Press keys another action uses (e.g. Ctrl+Alt+R for focus left): refused right away, the row names the other
      action and keeps listening. A key without a modifier, or Win+L-style keys Windows keeps: refused the same way.
- [ ] Clash warning: pick Ctrl+Alt+Up for focus up: it is saved, with a warning naming VS Code.
- [ ] Windows refusal: start an app that registers a global hotkey (or a second tool holding Ctrl+Alt+F9), then
      record that key: the row says it's taken and the previous shortcut is back and still works.
- [ ] Reset all to defaults: every shortcut returns to the README defaults, and they work.
- [ ] AltGr: add a keyboard layout with AltGr letters (e.g. Polish (Programmers)) and switch to it. Record
      Ctrl+Alt+N for any action: it is saved, with the warning "On your keyboard, Ctrl + Alt + N types ń. RibbonWin
      will take it while it runs." Ctrl+Alt+Shift+N gets no such warning. With the US layout, Ctrl+Alt+N gets none.
- [ ] AltGr at startup: with that layout active and a Ctrl+Alt+<letter> shortcut that types a character, start
      RibbonWin: one notification names it; the next start doesn't repeat it (until the shortcut or layout changes).
- [ ] Migration notice: put a v2 `settings.json` (`"version": 2`, `"sendToNextMonitor": "Ctrl+Alt+N"`) in place and
      start: a notification says Send to the next monitor is now Ctrl + Alt + Shift + N; the file now has
      `"version": 3`; the next start says nothing.
- [ ] Bad settings: set `"gap": 9999` in `settings.json` and start: the notification says the defaults are used and
      the file was copied to `settings.bad.json`, which holds your edit; change a setting in Settings: `settings.json`
      is rewritten, `settings.bad.json` is unchanged.

**Apps (Settings › Apps)**
- [ ] Turn a running desktop app (e.g. Notepad) off: its windows leave the strip and stay where they are; the
      strip closes the gap. Turn it on: they join the strip again.
- [ ] A Store app (e.g. Calculator or Windows Settings, `ApplicationFrameHost`): it is listed under its own name
      and icon; turning it off and on works like a desktop app.
- [ ] A tray app with a window (e.g. Teams, Discord, Spotify): listed while its window is open; turned off, it
      stays listed as "Not running" after you close it to the tray, and stays off when it reopens.
- [ ] An admin window (Task Manager run as administrator) is listed under the ones that can't be tiled, with the
      reason. RibbonWin itself is never listed.

**Layouts from Settings and the flyout**
- [ ] Settings › Layouts: click the 4 grid: it applies to the monitor Settings is on; Back to the strip restores.
- [ ] Flyout: click each layout picture in turn, then Back to the strip: same results as the shortcuts in
      section 9. With two monitors, the flyout on each taskbar acts on its own monitor. While paused, the layouts
      are unavailable.
- [ ] Change a layout's shortcut in Settings: the flyout's tooltip / label shows the new keys.

**Help (Settings › Help and about)**
- [ ] The version line reads "Version 1.0.1 · Updates come from the Microsoft Store" in the package, and
      "Version 1.0.1 · Built from source" in `dist\RibbonWin.exe`.
- [ ] Put all windows back: every window returns, tiling is paused, and the message names the resume shortcut.
- [ ] Copy diagnostic info, paste into Notepad: monitors, touchpad, settings, version, log lines; no window titles.
- [ ] Report a problem is hidden while the build has no report URL (`AppInfo.ReportProblemUrl` empty).
- [ ] Settings file › Open opens `settings.json` in your editor: the file RibbonWin is using (packaged, see the
      packaged group below for which one). Edit the gap, save, Reload: it applies.
- [ ] Reset all settings › Reset everything: the defaults are back; the tour doesn't reopen on the next start.

**Welcome tour**
- [ ] True first run (quit, then move `settings.json` and `ui-state.json` away): RibbonWin starts **paused** (grey
      tray icon, no window moves) and the tour opens. Back/Next work, Step 2 shows your current shortcuts, Step 3
      matches the touchpad state (ready / swipes on with the Open touchpad settings button / no touchpad with Skip).
      Start tiling tiles the windows now, with a "RibbonWin is on" notification that says to click ^ if the icon
      isn't visible; Start with Windows is on.
- [ ] Stay paused: true first run again; on Step 4 turn off "Tile the windows that are open now": Start tiling
      moves nothing, RibbonWin stays paused, and the notification says how to resume. `ui-state.json` has
      `"paused": true`; sign out and in (or Quit and start again): still paused, nothing tiled. Same when the tour is
      reopened from Help while paused and finished with the switch off.
- [ ] Close early: true first run again; close the tour with X (or Esc) on any step: tiling starts (the defaults)
      and the tour is marked seen. Quit from the tray while the tour is open on a first run: nothing gets tiled.
- [ ] Upgrade: keep `settings.json` (any version, also one without `"version"`) and remove only `ui-state.json`:
      RibbonWin tiles at once as before, the tour opens on top, and its Start with Windows shows how it is set now
      (off stays off unless you turn it on; Start tiling leaves it alone when unchanged).
- [ ] Reopen: Settings › Help › Show the welcome tour again: it opens at step 1; closing it with X changes nothing.
      The tour never opens by itself again once seen (closing it early counts as seen).

**Tray and second launch**
- [ ] Click the tray icon: the flyout rises above it, shows the status and the window count, and closes on Esc or a
      click elsewhere. Double-clicking the icon doesn't open and close it at once. Right-click: Settings, Pause
      (Resume while paused), Quit.
- [ ] Click-away: with the flyout open, click the desktop, the taskbar, another app's window and the Start button
      in turn: each closes the flyout (and clicking the tray icon right after reopens it, not closes it twice).
- [ ] Keyboard only: Win+B, arrow keys to the RibbonWin icon, Enter: the flyout opens with focus inside it; Tab
      moves through it, Esc closes it. Win+B, arrow to RibbonWin, Shift+F10 (or the menu key): the right-click menu
      opens.
- [ ] Overflow: leave the icon in the overflow (^). Open ^, click RibbonWin: the flyout opens near the overflow
      panel, fully on screen and not covering the taskbar; it isn't placed at the screen corner or off-screen.
- [ ] With RibbonWin running, start it again (Start menu or the exe): its Settings window opens (or comes to the
      front if open); no second instance, no "already running" message.

**Start with Windows, packaged** (test-signed MSIX installed; never on the owner's main desktop)
- [ ] Fresh install, finish the tour with Start with Windows on: Task Manager › Startup apps lists RibbonWin as
      Enabled. Sign out and in: RibbonWin starts and tiles, with no second instance and no Settings window.
- [ ] Settings › Strip › Start with Windows off: Task Manager shows Disabled; on again: Enabled.
- [ ] Disable RibbonWin in Task Manager › Startup apps, then turn the switch on in Settings: a notification says
      it's off in Task Manager and how to turn it on there; the switch goes back to off. Enable it in Task Manager:
      the switch shows on when Settings reopens. While Settings › Strip is open, the window and the tiler never
      freeze (the state is read in the background when the page shows or the window is activated).
- [ ] Upgrade from a built-from-source run that had Start with Windows on (`RibbonWin.lnk` in `shell:startup`):
      install the package and start it: the log says the old Startup-folder shortcut was removed, and signing in
      starts only the packaged RibbonWin (no Settings window popping up).
- [ ] Store update while running: install a test package with a higher version over the running one (double-click
      the new `.msix` › Update, or `Add-AppxPackage -ForceUpdateFromAnyVersion` after RibbonWin has run at least a
      minute). Windows closes RibbonWin (every window goes back), installs, and starts it again: tiling is on, no tour,
      no Settings window, and the log shows "restarted by Windows after an update". Hard-stopping RibbonWin in Task
      Manager does **not** start it again (no restart after a crash).
- [ ] Uninstall while running: Windows Settings › Apps › RibbonWin › Uninstall with RibbonWin tiling: RibbonWin
      closes, every window goes back to where it was, nothing is left in the tray, and it doesn't start again.
- [ ] Clean PC (no `%APPDATA%\RibbonWin` before installing): `log.txt` and `settings.json` are under
      `%LOCALAPPDATA%\Packages\*RibbonWin*\LocalCache\Roaming\RibbonWin`, and `%APPDATA%\RibbonWin` doesn't appear
      in File Explorer. Notifications show RibbonWin's name and the package's icon. Uninstalling removes that folder
      and the Startup apps entry.
- [ ] PC that already has `%APPDATA%\RibbonWin` from a built-from-source run (quit that build first): install the
      package and start it. It starts with your existing settings (e.g. a gap you had set) and doesn't show the tour
      if you'd seen it. Change the gap in Settings, then Settings › Help › Settings file › Open: the file that opens
      shows the new gap; note its path (real `%APPDATA%\RibbonWin` or the package folder). Quit and start again: the
      gap is kept. Note where `log.txt` gets the new lines (both folders: `Get-ChildItem "$env:APPDATA\RibbonWin",
      "$env:LOCALAPPDATA\Packages\*RibbonWin*\LocalCache\Roaming\RibbonWin"`). Uninstall: `%APPDATA%\RibbonWin`
      is still there, the package folder is gone.

## Known limits
- Admin (elevated) windows aren't managed unless RibbonWin itself runs as admin.
- Full-width columns on the middle of three side-by-side monitors keep a 12 px sliver at the shared edge.
- At 200 % scaling, a hidden full-width column can tie in distance between monitors and pick up the neighbour's
  scaling.
- With `gap` below 8, hidden full-width columns at a shared edge fall back to the sliver.
- When an elevated (admin) window is in front, three-finger up and down do nothing: Windows blocks keys
  injected into it (unless RibbonWin itself runs as admin).
