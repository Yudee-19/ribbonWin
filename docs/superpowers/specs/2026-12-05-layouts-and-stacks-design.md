# RibbonWin layouts and stacks — design

Date: 2026-12-05 · Status: approved by owner ("a", then "looks good" on the playback)
Extends `2026-12-04-ribbon-windows-design.md` and `2026-12-04-gestures-design.md`. Its anti-goals still hold: never
fight the user, never lose windows, no lag.

## Why
The owner compared RibbonWin with Ribbon (meetribbon.app) and asked for Ribbon's layout presets and its four-window
shortcut. Ribbon's guides say:
- its grid layouts are **temporary**: Command-Control-4 "builds a 2×2 grid temporarily", and Command-Control-\\
  "returns everyone to the strip with the widths they had before";
- **stacks** are a separate, permanent strip feature: "stack the focused window into the column on its left" and
  "unstack", with stacked windows sharing the column's height.

The owner chose approach A: build stacks and all the presets, not only the side-by-side ones.

## Goals
1. Permanent **stacks** in the strip: a column can hold 2 or more windows that split its height equally.
2. Temporary **layouts** on one monitor: 2 across, 3 in a row, stack-left (2+1), stack-right (1+2), and 4, 5 and 6
   grids. **Back to the strip** returns everything exactly as it was.
3. Every layout has a global shortcut. The 4-grid is the headline four-window shortcut.
4. A tray **Layouts** submenu, with a small generated picture of each shape (Windows' stand-in for Ribbon's
   menu-bar pictures).

## Non-goals
Tabs, chain mode (undocumented in Ribbon), full-width toggle, focus column 1–9, equalize or resize stack heights by
hand, match widths, floating windows, dragging a window into a layout cell. Layout state is not saved across a crash.

## Behavior

### Stacks (permanent, part of the strip)
- **Ctrl+Alt+S** stacks the focused window into the column on its left: it joins the bottom of that column's stack.
  It does nothing on the first column, or when the focused window is already the only one left in the left column.
- **Ctrl+Alt+Shift+S** unstacks the focused window: it becomes its own column directly right of the stack, with the
  stack's width. It does nothing if the window isn't stacked.
- **Geometry.** A stack has one width (the column's width step). Its windows split the work area's height equally,
  with the same gap between them as between columns. The heights are always equal; there is no manual resize in v1.
  If a window refuses its size, accept what it takes, as everywhere else.
- **Focus.** Ctrl+Alt+←/→ and the three-finger slide move between columns. Entering a stack focuses the window last
  focused in it (the top one at first). **Ctrl+Alt+↑/↓** move focus within a stack.
- **Moving.** Ctrl+Alt+Shift+←/→ moves the whole column (stack) left or right. Ctrl+Alt+R cycles the whole stack's
  width. Ctrl+Alt+N sends only the focused window to the next monitor, as its own column.
- **Closing, minimizing, desktop moves.** Closing, minimizing, sending away or pinning one window removes it from the
  stack; the rest re-split the height, and a stack of one becomes a normal column.
  - Minimize-restore follows the existing slot rule: the window returns to its old position in its stack if that stack still exists
    otherwise to its old column position.
  - Win+D, then restore, gives back the same stacks.
- **Maximize** of a stacked window is the usual temporary full screen. It keeps its place in the stack.
- **Drag.** Dragging a stacked window by hand and dropping it on the same monitor takes it out of the stack and
  reorders it as a column, the existing drop rule. A drop on another window does not stack it in v1.
- **Snap** (Win+←/→) on a stacked window takes it out of the stack, then applies the usual snap handling.
- **Docking and crash recovery** keep stacks. state.json stores stack membership, and the dock/undock merge moves
  whole columns with their stacks intact.

### Layouts (temporary, per monitor)
**Shortcuts:**

| Layout | Default shortcut | Cells (left→right, top→bottom) |
|---|---|---|
| 2 across | Ctrl+Alt+Shift+2 | ½ \| ½ |
| 3 in a row | Ctrl+Alt+Shift+3 | ⅓ \| ⅓ \| ⅓ |
| Stack left (2+1) | Ctrl+Alt+Shift+[ | left ½ split in two rows \| right ½ full height |
| Stack right (1+2) | Ctrl+Alt+Shift+] | left ½ full height \| right ½ split in two rows |
| 4 grid | Ctrl+Alt+Shift+4 | 2 columns × 2 rows |
| 5 grid | Ctrl+Alt+Shift+5 | 3 cells on the top row, 2 on the bottom row |
| 6 grid | Ctrl+Alt+Shift+6 | 3 columns × 2 rows |
| Back to the strip | Ctrl+Alt+Shift+Backspace | — |

All of these are editable in settings.json like the other hotkeys, and all are in the tray Layouts submenu.

**Rules:**
- **Monitor and windows.** A layout applies to the current-desktop strip of the monitor under the pointer. It takes
  the focused window first, then that strip's most-recently-activated windows, until the layout is full.
  - Focus order is tracked per window, newest first, in memory only.
  - Windows that are minimized, maximized or hung are not taken.
- **Too few windows.** With fewer windows than cells, it uses the shape with that many cells: 1 → full screen,
  2 → 2 across, 3 → stack-left, 4 → 4 grid, 5 → 5 grid. Zero windows does nothing.
- **Cell order.** The focused window takes cell 1. The others follow in order of most recent use.
- **Geometry.** Cells fill the work area with the usual gap around and between them. Cells in a row share the width
  equally, and rows share the height equally.
- **While a layout is on (that strip only):**
  - The strip itself is not changed: order, widths, stacks and scroll offset are kept. Only the placement is
    overridden.
  - Windows in the layout sit in their cells, and every other window of that strip is parked out of view. Parking
    follows the existing rules: outside the virtual screen at a shared edge, or a 12 px sliver at a free edge. All the
    others share one parked spot.
  - A window opened while a layout is on joins the strip as usual (next to the focused column), but stays parked. The
    layout does not change.
  - A window closed or minimized while in a layout leaves its cell empty. The other cells don't move.
  - Applying another layout replaces the current one.
  - Clicking or Alt+Tabbing to a parked window switches back to the strip, which scrolls to that window as usual.
  - **Strip shortcuts and gestures switch back to the strip first, then act:** Ctrl+Alt+←/→, Ctrl+Alt+Shift+←/→,
    Ctrl+Alt+R, Ctrl+Alt+S, Ctrl+Alt+Shift+S, the three-finger slide and Alt+wheel.
  - Ctrl+Alt+↑/↓ move focus between cells (top/bottom of the same column of cells).
  - Ctrl+Alt+N, three fingers up/down, maximize, snap and dragging behave as usual. A snapped or dragged window simply
    leaves its cell.
- **Back to the strip** (shortcut, tray, or implied by the actions above) re-lays out that strip normally. The focused
  window stays focused and the strip scrolls to it.
- **Pause, Quit and crash** restore original positions as today. Layout state is dropped: after a restart the
  windows are back in the strip.
- **Desktop switch, or a real display change** (that monitor gone, its resolution or work area changed, or its strip gaining or losing windows in a dock merge) drops that layout, and the strip comes back. Wallpaper changes and resume from sleep do not. Restoring a minimized window into a strip with a layout also ends it.

### Tray
A **Layouts** submenu holds the 7 layouts and "Back to the strip", each with a 16×16 icon drawn at runtime (outlines
of the cells) and its shortcut shown. Items act on the monitor under the pointer at the time the menu was opened.

## Constraints
Same stack as today: C#/.NET 10, WinForms tray, handwritten P/Invoke, pure tested Core. Never run the tiler on the
owner's machine during development. Ctrl+Win+arrows (Windows' virtual-desktop switch) and Win+digits are left alone.
Default hotkeys can't clash with each other or with the existing seven.

## Approaches considered
- **A (chosen):** stacks in the strip, plus temporary layouts as a placement override.
- **B:** side-by-side presets only. Too little of what the owner asked for.
- A layout could also have been built by rewriting the strip into stacked columns. That was rejected: Ribbon's
  layouts are temporary and "back to the strip" must restore the exact strip, which an override gives for free.

## Decisions from the builder check (controller's calls)
1. **Layout candidates are individual windows.** A layout may take one window out of a stack. The strip, including
   stack membership, is never modified by a layout. Back to the strip restores the stack intact.
2. **Recency** comes from the foreground events of managed windows, RibbonWin's own activations included, since
   they are what the user sees focused. Windows never activated this session rank after all activated ones, ordered
   by their distance from the focused column in the strip: nearest first, right before left at equal distance.
3. **Switching back on activation.** A layout ends when a parked window of that strip is activated, except within
   500 ms after a layout window closed or minimized. That window is Windows' automatic fallback, not the user's
   choice. In that case the fallback window stays parked, and focus moves to the most recent remaining cell window,
   if any.
   - **Change from the playback:** a *newly opened* window ends the layout, so the new app is visible rather than
     hidden in the parked spot.
   - Activations on other strips don't affect this layout.
4. **Monitor.** Layout hotkeys act on the strip of the focused window if it is managed, otherwise on the strip under
   the pointer. Tray items use the pointer position when the menu opened. Strip shortcuts act on the focused
   window's strip, as today; "switch back first" applies only if that strip has a layout on.
5. **Stack details.**
   - Ctrl+Alt+S moves only the focused window, even if it is part of a stack.
   - Unstack puts the window directly right of its stack. The stack's remembered focus becomes the window that was
     above it, or the new top.
   - A stack's geometry always uses its width step. Windows refusing a size are accepted as they are.
6. **A maximized stacked window** leaves the others in their slots; they are not re-split while it is maximized.
7. **state.json** gets an optional "stacked on previous" flag per window. Older files load as plain columns. The
   dock/undock merge moves whole columns, so it never splits a stack.
8. **Hotkey parser.** It gains `[`, `]` (VK_OEM_4/VK_OEM_6, position-based, US layout) and `Backspace`. New
   actions: stackLeft, unstack, focusUp, focusDown, layoutTwo, layoutThree, layoutStackLeft, layoutStackRight,
   layoutFour, layoutFive, layoutSix, layoutBack.
9. **Ctrl+Alt+↑/↓** are always registered, as the same family as ←/→. A conflict is reported through the existing
   balloon.
10. **A window that refuses its cell size** is accepted as it is. No clamping.

## Left to the builder
Data representation of stacks (e.g. a per-column "stacked on previous" flag vs. a column holding a list), the icon
drawing, how the layout override hooks into the existing layout pass, and log lines.
