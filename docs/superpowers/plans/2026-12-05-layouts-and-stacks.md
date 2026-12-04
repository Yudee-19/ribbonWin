# Layouts and Stacks Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Permanent stacks in the strip (Ctrl+Alt+S / Ctrl+Alt+Shift+S, ↑/↓ focus), plus temporary per-monitor
layouts (2, 3, 2+1, 1+2, 4, 5, 6 grids) with shortcuts, back to the strip, and a tray Layouts submenu.

**Architecture:**
- **Stacks are Core strip data.** Each `Column` gets a `StackedOnPrevious` flag. Consecutive flagged columns form
  one visual column ("group") that splits the height.
- **Layouts are a placement override.** Core `Presets` computes the cell rects and `Recency` picks the windows.
  `TilingController` holds a per-strip `ActiveLayout` that replaces `Layout.Compute`'s placements for that strip
  without touching the strip.

**Tech Stack:** C# / .NET 10, WinForms, xUnit, handwritten P/Invoke.

**Spec:** `docs/superpowers/specs/2026-12-05-layouts-and-stacks-design.md`, including its "Decisions from the
builder check" section, which is binding.

## Global Constraints
- **Default hotkeys (new):**
  - stackLeft `Ctrl+Alt+S`
  - unstack `Ctrl+Alt+Shift+S`
  - focusUp `Ctrl+Alt+Up`
  - focusDown `Ctrl+Alt+Down`
  - layoutTwo `Ctrl+Alt+Shift+2`
  - layoutThree `Ctrl+Alt+Shift+3`
  - layoutStackLeft `Ctrl+Alt+Shift+[`
  - layoutStackRight `Ctrl+Alt+Shift+]`
  - layoutFour `Ctrl+Alt+Shift+4`
  - layoutFive `Ctrl+Alt+Shift+5`
  - layoutSix `Ctrl+Alt+Shift+6`
  - layoutBack `Ctrl+Alt+Shift+Backspace`
- **Existing defaults stay unchanged.** None of the defaults, old or new, may collide.
- **Gap between stacked windows** is the same `gap` as between columns. Heights are always equal.
- **Fewer windows than cells:** 1 → full, 2 → two, 3 → stackLeft, 4 → four, 5 → five.
- **Activation fallback window:** 500 ms.
- **Never launch the tiler** on this machine. That means no run without `--diag` or `--diag-gestures`.
- **Commit trailer:** `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Review Focus
1. **Closing the last window in a stack, or the top one.** The remaining windows re-split and the next window
   becomes the top. A stack of one is a plain column. Test in Task 1.
2. **Win+D then restore with stacks.** The same stacks come back. Test in Task 2, on Workspace minimize/restore
   slots.
3. **Old state.json without the stack flag.** It loads as plain columns. Test in Task 2.
4. **A layout hotkey with 0 or 1 eligible windows.** It does nothing (0) or goes full screen (1), with no throw.
   Test in Task 3.
5. **Closing a layout window must not end the layout.** Windows activates a parked window as a fallback, and that
   must not count. Task 5 owns this; it is a manual check.

---

### Task 1: Stacks in the strip model and layout geometry (Core)

**Files:**
- Modify `src/RibbonWin.Core/Strip.cs` and `src/RibbonWin.Core/Layout.cs`.
- Tests: `tests/RibbonWin.Core.Tests/StripStackTests.cs`, and additions to `LayoutTests.cs`.

**Interfaces:**
- Produces:
  - `Column.StackedOnPrevious { get; set; }` (bool, default false).
  - `Strip.Groups` → `IReadOnlyList<ColumnGroup>`, where
    `readonly record struct ColumnGroup(int Start, int Count)` covers columns `Start..Start+Count-1`.
  - `Strip.GroupIndexOf(nint hwnd)`.
  - `Strip.StackIntoLeft(nint hwnd)` → bool.
    - Moves the window to the end of the previous group with `StackedOnPrevious = true`.
    - It takes that group's width.
    - Returns false if the window is in group 0, or if it is the only window of its group and that group is the
      leftmost.
  - `Strip.Unstack(nint hwnd)` → bool.
    - Moves the window directly after its group as a new group with the same width.
    - Returns false if the window is not stacked.
  - Group-level neighbor focus: `Strip.NeighborGroupWindow(int dir)` → `nint?`.
    - Returns the remembered focus of the adjacent group, or its first window.
    - Each group remembers its last-focused hwnd; `Focus()` updates it.
  - `Strip.NeighborInGroup(int dir)` → `nint?`. Up is -1, down is +1, and there is no wrap.
  - Group-level moves: `MoveFocused(dir)` and `MoveTo(hwnd, index)` move the whole group of the window, keeping its
    flags.
  - `Remove(hwnd)` must keep the flags consistent: if the removed window was a group's first, the next window's
    `StackedOnPrevious` becomes false.
  - Width changes through `Column.Width` apply to the whole group. Add `Strip.SetGroupWidth(nint hwnd, double width)`.
- Layout:
  - All geometry (`Measure`, `Compute`, `ComputeAt`, `MaxScroll`, `ColumnStarts`, `ColumnXs`, `DropIndex`, parking)
    works per group, using the group's first column width.
  - Each window in a group of k gets height `(H - 2g - (k-1)g) / k` (last one absorbs rounding), stacked top to
    bottom.
  - `ColumnStarts`, `ColumnXs` and `MaxScroll` return per-group values. `Carousel.SettleTarget`'s focus index is
    then a group index.
  - Add `Layout.GroupOf(Strip, int groupIndex)` if callers need it.
  - Every existing caller and test that assumed one window per column keeps passing with no stacks: an unstacked
    strip has groups of 1.

- [ ] **Step 1: Write the failing tests.**
  - `StackIntoLeft_JoinsPreviousGroupBottom_TakesItsWidth`
  - `StackIntoLeft_FirstGroup_ReturnsFalse`
  - `Unstack_PutsWindowRightOfGroup_SameWidth`
  - `Remove_TopOfStack_NextBecomesTop` (Review Focus 1)
  - `Remove_DownToOne_IsPlainColumn`
  - `NeighborGroupWindow_SkipsWithinStack_UsesRememberedFocus`
  - `NeighborInGroup_UpDown_NoWrap`
  - `MoveFocused_MovesWholeGroup`
  - `SetGroupWidth_AppliesToAll`
  - Layout tests:
    - Two ½ groups where group 0 is a stack of 2, at work area (0,0,1920,1040), gap 8. Expect:
      - stack windows at (8,8,948,508) and (8,524,948,508), since (1040−16−8)/2 = 508;
      - the second group at (964,8,948,1024).
    - `ComputeAt_WithStacks_MatchesCompute`.
    - `MaxScroll_CountsGroupsNotWindows`.
    - `ColumnStarts_PerGroup`.
- [ ] **Step 2: Run the tests.** Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run the full suite.** Expected: PASS, including every existing test.
- [ ] **Step 5: Commit** `feat: stacked columns in the strip model and layout`.

### Task 2: Stack-aware workspace, minimize slots, docking and state file (Core)

**Files:**
- Modify `src/RibbonWin.Core/Workspace.cs` and `src/RibbonWin.Core/StateStore.cs`.
- Tests: add to `WorkspaceTests.cs`, `MinimizedSlotTests.cs` and `StateStoreTests.cs`.

**Interfaces:**
- **Workspace.**
  - `Add`/`Remove`/`MoveToStrip` keep the flags consistent through Task 1's `Strip` API.
  - `MoveToStrip` moves a single window as its own column.
  - The `OnMonitorsChanged` merge and the return home move whole groups, flags intact. A group's home is its first
    window's home.
- **Minimize slots.**
  - A slot also remembers whether the window was stacked, plus its group anchor (the hwnd of its group's first
    remaining window).
  - `TryRestore` puts the window back at the bottom of that group if the anchor is still a group start in the same
    strip. Otherwise it uses the existing position rule.
  - Restoring a whole Win+D batch in any order reproduces the stacks.
- **StateStore.**
  - `WindowState` gains `bool StackedOnPrevious = false`, an optional init property.
  - A JSON file without the field deserializes as false.
  - The controller's save and restore paths are Task 4's job. Here only the record and its tests change.

- [ ] **Step 1: Write the failing tests.**
  - `Undock_MergesGroupsIntact`
  - `Redock_ReturnsGroupsIntact`
  - `MoveToStrip_StackedWindow_LeavesStack_ArrivesAsColumn`
  - `WinD_AllMinimized_RestoreAnyOrder_SameStacks` (theory over permutations; Review Focus 2)
  - `Minimize_StackMember_RestoresIntoStack`
  - `Minimize_StackGone_FallsBackToColumn`
  - `StateStore_OldJsonWithoutFlag_LoadsFalse` (Review Focus 3)
  - `StateStore_RoundTripsFlag`
- [ ] **Step 2: Run the tests.** Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run the full suite.** Expected: PASS.
- [ ] **Step 5: Commit** `feat: stack-aware workspace, minimize slots, docking and state`.

### Task 3: Presets, recency, hotkey actions (Core)

**Files:**
- Create `src/RibbonWin.Core/Presets.cs` and `src/RibbonWin.Core/Recency.cs`.
- Modify `src/RibbonWin.Core/Hotkeys.cs` and `src/RibbonWin.Core/Settings.cs`.
- Tests: `PresetsTests.cs` and `RecencyTests.cs`, plus additions to `HotkeyParserTests.cs` and `SettingsTests.cs`.

**Interfaces:**
- **Presets.**
  - `enum LayoutShape { Full, Two, Three, StackLeft, StackRight, Four, Five, Six }`.
  - `static class Presets`:
    - `int Cells(LayoutShape)`
    - `LayoutShape FitFor(LayoutShape requested, int windows)`: returns the requested shape if there are enough
      windows, otherwise the count rule 1 → Full, 2 → Two, 3 → StackLeft, 4 → Four, 5 → Five.
    - `IReadOnlyList<Rect> CellRects(LayoutShape, Rect workArea, int gap)`, in cell order.
  - Cell geometry:
    - Rows share the height equally and the cells of a row share its width equally, with gaps all round.
    - StackLeft cells are: left column top, left column bottom, right column (full height).
    - StackRight cells are: left column (full height), right column top, right column bottom.
    - Five is 3 cells on the top row and 2 on the bottom row.
    - The focused window always goes in cell 0.
  - `int[] UpDownNeighbors(LayoutShape, int cell)`: the cell above and below in the same column of cells, or -1.
- **Recency.** `sealed class Recency`:
  - `void Touch(nint hwnd)` records the hwnd as most recent.
  - `void Forget(nint hwnd)`.
  - `IReadOnlyList<nint> Pick(nint focused, IReadOnlyList<nint> stripOrder, int focusedIndex, Func<nint,bool> eligible, int count)`
    returns:
    - the focused window first;
    - then eligible windows by recency, newest first;
    - then the never-touched eligible ones by distance from `focusedIndex` in `stripOrder`, nearest first, right
      before left;
    - capped at `count`.
- **Hotkeys and settings.**
  - Parser: `[` = 0xDB (VK_OEM_4), `]` = 0xDD (VK_OEM_6), `Backspace` = 0x08.
  - The `HotkeyAction` enum and the defaults get the twelve new actions from Global Constraints, with camelCase
    names.
  - The settings merge keeps per-key defaults.

- [ ] **Step 1: Write the failing tests.**
  - Presets:
    - `CellRects_Four`: at (0,0,1920,1040) with gap 8, the cells are (8,8,948,508), (964,8,948,508),
      (8,524,948,508) and (964,524,948,508).
    - `CellRects_StackLeft_Order`.
    - `CellRects_Five_TopThreeBottomTwo`.
    - `CellRects_Six`.
    - `FitFor_Counts` (Review Focus 4: 1 → Full; 0 is handled by the caller).
    - `UpDownNeighbors_Four`.
  - Recency:
    - `Pick_FocusedFirst_ThenRecent_ThenNearest`.
    - `Pick_SkipsIneligible`.
    - `Pick_FewerThanCount`.
    - `Forget_Removes`.
  - Parser and settings:
    - `Parse_Brackets_Backspace`.
    - `Defaults_ParseAll_NoDuplicates` (every default hotkey is unique).
    - `PartialFile_KeepsNewDefaults`.
- [ ] **Step 2: Run the tests.** Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run the full suite.** Expected: PASS.
- [ ] **Step 5: Commit** `feat: layout presets, recency picker, new hotkey actions`.

### Task 4: Stacks in the app

**Files:** modify `src/RibbonWin/App/TilingController*.cs`. Add a partial `TilingController.Stacks.cs` rather than
growing the main file.

**Behavior** (spec "Stacks"):
- **Hotkeys.** StackLeft, Unstack, FocusUp and FocusDown map to the Task 1 APIs. FocusLeft and FocusRight now use
  `NeighborGroupWindow`.
- **Moves and width.**
  - MoveLeft/MoveRight move the whole group.
  - CycleWidth uses `SetGroupWidth`.
  - SendToNextMonitor moves one window as its own column.
- **Removal.** Closing, minimizing, desktop moves, pinning, a drop on the same monitor and Snap take a window out
  of its stack, using the existing drop and snap rules on the now-unstacked window.
- **Maximize.** A maximized stacked window keeps its place, and the others keep their slots.
- **Gestures.** The settle focus index is a group: activate that group's remembered window.
- **State.**
  - SaveState writes `StackedOnPrevious`.
  - Crash recovery rebuilds stacks from the saved order and flags.
  - Docking uses the Task 2 Workspace.

- [ ] **Step 1: Implement.**
- [ ] **Step 2: Verify.** Release build with 0 warnings, the full test suite, and `--diag` / `--diag-gestures`.
- [ ] **Step 3: Docs.**
  - README: stack shortcuts.
  - `docs/manual-test-checklist.md`: a new "8. Stacks" section covering:
    - stack, unstack and ↑/↓;
    - closing the top window;
    - minimize and restore;
    - Win+D;
    - dock and undock;
    - a crash restart;
    - a gesture onto a stack;
    - maximize inside a stack;
    - dragging out of a stack.
- [ ] **Step 4: Commit** `feat: stacks in the tiler`.

### Task 5: Temporary layouts, back to the strip, tray Layouts menu

**Files:**
- Create `src/RibbonWin/App/TilingController.Layouts.cs` and `src/RibbonWin/App/LayoutIcons.cs`.
- Modify `TilingController.cs` (`RunPendingLayouts` hook, activation, hotkeys) and `TrayApp.cs`.

**Interfaces:**
- **Controller methods.**
  - `ApplyPreset(LayoutShape shape, bool fromTray)`.
  - `BackToStrip(StripKey? key = null)`.
  - `bool HasLayout(StripKey key)`.
  - `sealed class ActiveLayout(LayoutShape Shape, IReadOnlyList<nint> CellWindows /* 0 = empty cell */, Rect WorkArea)`,
    stored as `Dictionary<StripKey, ActiveLayout>`.
- **Monitor and window choice** (spec Decisions 2 and 4).
  - The strip is the focused window's strip if that window is managed. Otherwise it is the strip under the pointer;
    tray items use the pointer position captured when the menu opened.
  - Recency is fed from `OnForeground` for managed windows.
  - Eligible means: in the strip, not minimized, not maximized, not hung.
  - Use `Presets.FitFor` with the eligible count. With 0 eligible windows, do nothing.
- **Placement.**
  - `RunPendingLayouts`: for a strip with a layout, apply the cell rects to the cell windows. All other windows of
    that strip go to the parked spot, computed with the same parking/sliver code as off-screen columns (one shared
    spot, at the left edge of the monitor).
  - The existing `ApplyLayout`, `SnapDetector.BeginApply` and skip-hung rules are reused.
- **Ending a layout** (spec Decision 3):
  - Activation of a parked window of that strip ends it, except within 500 ms after a cell window
    closed/minimized/was destroyed. In that case keep the layout and activate the most recent remaining cell window,
    if there is one.
  - A newly adopted window on that strip ends the layout.
  - Strip shortcuts and gestures acting on that strip end it first, then act. That covers FocusLeft/Right,
    MoveLeft/Right, CycleWidth, StackLeft, Unstack, the three-finger slide (`BeginSlide`) and Alt+wheel.
  - Desktop switch, display change, Pause and RestoreAll drop all layouts.
- **While a layout is on.**
  - A cell window that is closed or minimized leaves an empty cell.
  - FocusUp/FocusDown in a layout move between cells using `Presets.UpDownNeighbors`.
  - A snapped or dragged cell window leaves its cell; the cell becomes empty.
- **Tray.**
  - A "Layouts" submenu holds the 7 shapes plus "Back to the strip".
  - Each item has a 16×16 icon drawn by `LayoutIcons.For(LayoutShape)`: cell outlines from `Presets.CellRects` scaled
    to 14×14. Dispose the icons.
  - Each item shows its shortcut text from settings.
  - Capture the cursor position on the menu's Opening event.

- [ ] **Step 1: Implement.**
- [ ] **Step 2: Verify.** Release build with 0 warnings, the full test suite, and both diag modes.
- [ ] **Step 3: Docs.**
  - README: a layouts section and a shortcut table.
  - Checklist: a new "9. Layouts" section covering:
    - each of the 7 shapes;
    - fewer windows than cells;
    - back to the strip restores exactly;
    - clicking a parked window;
    - closing a cell window keeps the layout (Review Focus 5);
    - a new app ends the layout;
    - a gesture or strip shortcut ends it first;
    - ↑/↓ between cells;
    - the tray menu;
    - layouts on two monitors at once;
    - a desktop switch;
    - Pause and Quit.
- [ ] **Step 4: Commit** `feat: temporary layouts, back to the strip, tray Layouts menu`.
