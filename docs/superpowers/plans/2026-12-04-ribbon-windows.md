# Ribbon for Windows Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A Windows tray app that arranges app windows into a horizontal scrolling strip per (virtual desktop, monitor), driven by global hotkeys, with safe restore on quit or crash.

**Architecture:** A pure, unit-tested `RibbonWin.Core` library (strip model, layout math, eligibility rules, workspace of strips, settings, state file) has no Win32 in it. The `RibbonWin` WinForms app holds a thin Win32 layer (P/Invoke for window queries and moves, monitors, virtual desktops, event hooks, hotkeys) and one `TilingController` that turns events into model changes and model changes into window moves.

**Tech Stack:** C# / .NET 10 (`net10.0` core, `net10.0-windows` app with WinForms), xUnit, System.Text.Json, handwritten P/Invoke.

**Spec:** `docs/superpowers/specs/2026-12-04-ribbon-windows-design.md`

## Global Constraints

- .NET 10 SDK, installed with `winget install Microsoft.DotNet.SDK.10`.
- The app is per-monitor DPI aware: `<ApplicationHighDpiMode>PerMonitorV2</ApplicationHighDpiMode>`.
- No admin rights required. Elevated windows are skipped when we aren't elevated.
- Default settings: `gap` 8, `edgeSliver` 12, `defaultWidth` 0.5, `widthSteps` [1/3, 1/2, 2/3, 1].
- Default hotkeys: focusLeft `Ctrl+Alt+Left`, focusRight `Ctrl+Alt+Right`, moveLeft `Ctrl+Alt+Shift+Left`, moveRight `Ctrl+Alt+Shift+Right`, cycleWidth `Ctrl+Alt+R`, sendToNextMonitor `Ctrl+Alt+N`, togglePause `Ctrl+Alt+P`.
- Files: `%APPDATA%\RibbonWin\settings.json`, `state.json`, `log.txt` (rolling, cap 1 MB, keep one `.old`).
- Default ignore list: processes `RibbonWin`, `Taskmgr`, `ShellExperienceHost`, `StartMenuExperienceHost`, `SearchHost`, `LockApp`; classes `Shell_TrayWnd`, `Shell_SecondaryTrayWnd`, `Progman`, `WorkerW`. Matching ignores case.
- Single instance via named mutex `Local\RibbonWin.SingleInstance`.
- Stacks/tabs, swipes, layout presets and a settings window are out of scope.
- The folder isn't a git repo. Task 1 runs `git init`. Commit steps run only if the owner has OK'd committing; otherwise skip them.

## Review Focus

1. **The focused window closes or minimizes.** Focus should move to the column now at the same index (or the last one), and the strip shouldn't jump. The test is in Task 2.
2. **Undock, rearrange, then redock.** A window the user moved to another strip while undocked must stay where the user put it. Only untouched windows go home. The test is in Task 5.
3. **A crash leaves `state.json` behind and Windows has since reused an HWND for another app.** That window must not get the old window's "original rectangle". The test is in Task 7.
4. **`settings.json` has a typo.** Keep the previous settings, report the error, and don't crash. Invalid hotkey strings are reported per action, and the other hotkeys still work. The test is in Task 6.
5. **A window refuses its size** (minimum width larger than its column). There must be no move-resize loop: our own moves must never count as user drags. The test is in Task 8 (`DragTracker`).

---

### Task 1: Scaffold solution, geometry and width steps

**Files:**
- Create: `RibbonWin.sln`, `.gitignore` (dotnet template)
- Create: `src/RibbonWin.Core/RibbonWin.Core.csproj` (`net10.0`, nullable enabled)
- Create: `src/RibbonWin/RibbonWin.csproj` (`WinExe`, `net10.0-windows`, `UseWindowsForms`, `ApplicationHighDpiMode` PerMonitorV2, references Core, `AllowUnsafeBlocks` true)
- Create: `tests/RibbonWin.Core.Tests/RibbonWin.Core.Tests.csproj` (xUnit, references Core)
- Create: `src/RibbonWin.Core/Geometry.cs`, `src/RibbonWin.Core/WidthSteps.cs`
- Test: `tests/RibbonWin.Core.Tests/WidthStepsTests.cs`

**Interfaces:**
- Produces:
  - `public readonly record struct Rect(int X, int Y, int Width, int Height)` with `int Right` and `int Bottom`.
  - `static class WidthSteps`:
    - `int ColumnPixelWidth(double fraction, int workWidth, int gap)` returns `(int)Math.Round(fraction * (workWidth - gap)) - gap`.
    - `double Next(double current, IReadOnlyList<double> steps)` returns the first step greater than `current + 1e-6`, or wraps to `steps[0]`.
    - `double Nearest(int pixelWidth, int workWidth, int gap, IReadOnlyList<double> steps)` returns the step whose `ColumnPixelWidth` is closest to `pixelWidth`.

- [ ] **Step 1: Install the SDK and scaffold.** Run `winget install --id Microsoft.DotNet.SDK.10 -e --accept-source-agreements --accept-package-agreements`, open a new shell, then `git init`, and use `dotnet new sln/classlib/winforms/xunit` plus `dotnet sln add` and `dotnet add reference` to build the layout above. Expected: `dotnet build` succeeds.
- [ ] **Step 2: Write the failing tests** in `WidthStepsTests.cs`:
  - `ColumnPixelWidth(0.5, 1920, 8) == 948`. Two halves plus three gaps fill 1920: `948*2 + 8*3 == 1920`.
  - `ColumnPixelWidth(1.0, 1920, 8) == 1904`.
  - `Next(0.5, steps) == 2/3.0`, `Next(1.0, steps) == 1/3.0`, and `Next(0.4, steps) == 0.5` (a value not on any step goes to the next one up).
  - `Nearest(950, 1920, 8, steps) == 0.5` and `Nearest(1900, 1920, 8, steps) == 1.0`.
- [ ] **Step 3: Run** `dotnet test`. Expected: FAIL (the types don't exist yet).
- [ ] **Step 4: Implement** `Rect` and `WidthSteps` as specified above.
- [ ] **Step 5: Run** `dotnet test`. Expected: PASS.
- [ ] **Step 6: Commit** `feat: scaffold solution, geometry and width steps`.

---

### Task 2: Strip model

**Files:**
- Create: `src/RibbonWin.Core/Strip.cs`
- Test: `tests/RibbonWin.Core.Tests/StripTests.cs`

**Interfaces:**
- Produces:
  - `sealed class Column(nint hwnd, double width)` with `nint Hwnd { get; }`, `double Width { get; set; }`, `bool IsMaximized { get; set; }`.
  - `sealed class Strip` with:
    - `IReadOnlyList<Column> Columns`, `int FocusIndex` (-1 when empty), `Column? Focused`, `int ScrollOffset { get; set; }`.
    - `void InsertAfterFocused(Column c)`: inserts at `FocusIndex + 1` (or 0 when empty) and focuses it.
    - `void Append(Column c, bool focus)`.
    - `void Insert(Column c, int index, bool focus)`: clamps `index`.
    - `bool Remove(nint hwnd)`: if the removed column was focused, focus goes to the same index clamped to the last column. If it was left of focus, `FocusIndex` decrements so the same column stays focused.
    - `int IndexOf(nint hwnd)`, `bool Focus(nint hwnd)`.
    - `nint? Neighbor(int dir)`: the hwnd at `FocusIndex + dir`, or null at an edge (no wrapping).
    - `bool MoveFocused(int dir)`: swaps with the neighbor and keeps focus on the moved column. Returns false at an edge.
    - `void MoveTo(nint hwnd, int newIndex)`: clamps, and focus follows the moved column.

- [ ] **Step 1: Write the failing tests:**
  - `InsertAfterFocused_PutsNewColumnRightOfFocusAndFocusesIt`: from [A*, B], inserting C gives [A, C*, B].
  - `Remove_FocusedMiddle_FocusesColumnNowAtSameIndex`: from [A, B*, C], removing B gives [A, C*].
  - `Remove_FocusedLast_FocusesNewLast`: from [A, B*], removing B gives [A*].
  - `Remove_LeftOfFocus_KeepsSameColumnFocused`: from [A, B, C*], removing A gives [B, C*].
  - `Remove_Only_LeavesEmptyWithFocusMinusOne`.
  - `Neighbor_AtEdges_ReturnsNull` and `Neighbor_OnEmptyStrip_ReturnsNull`.
  - `MoveFocused_SwapsAndKeepsFocus`: from [A, B*, C], `MoveFocused(-1)` gives [B*, A, C]. `MoveFocused(-1)` again returns false.
  - `MoveTo_ClampsIndex`: `MoveTo(A, 99)` puts A last and focuses it.
- [ ] **Step 2: Run** `dotnet test --filter StripTests`. Expected: FAIL.
- [ ] **Step 3: Implement** `Column` and `Strip`.
- [ ] **Step 4: Run** `dotnet test --filter StripTests`. Expected: PASS.
- [ ] **Step 5: Commit** `feat: strip model`.

---

### Task 3: Layout computation

**Files:**
- Create: `src/RibbonWin.Core/Layout.cs`
- Test: `tests/RibbonWin.Core.Tests/LayoutTests.cs`

**Interfaces:**
- Consumes: `Strip`, `Column`, `Rect`, `WidthSteps.ColumnPixelWidth`.
- Produces:
  - `sealed record LayoutSettings(int Gap, int EdgeSliver)`.
  - `readonly record struct WindowPlacement(nint Hwnd, Rect Rect)`.
  - `static class Layout`:
    - `IReadOnlyList<WindowPlacement> Compute(Strip strip, Rect workArea, LayoutSettings s)`: updates `strip.ScrollOffset` and returns a placement for every column, in order, including maximized ones. The caller skips those.
    - `int DropIndex(Strip strip, Rect workArea, LayoutSettings s, int dropCenterScreenX)`.

The algorithm, which the tests don't fully determine:
```
W = workArea.Width; g = Gap
w_i = ColumnPixelWidth(col.Width, W, g)
x_0 = g; x_{i+1} = x_i + w_i + g            // strip coordinates
total = x_last + w_last + g
s = strip.ScrollOffset
f = focused index
if w_f + 2g > W or x_f - g < s:  s = x_f - g
else if x_f + w_f + g > s + W:   s = x_f + w_f + g - W
s = clamp(s, 0, max(0, total - W))
screenX_i = workArea.X + x_i - s
placedX_i = min(max(screenX_i, workArea.X + EdgeSliver - w_i), workArea.Right - EdgeSliver)
rect_i = (placedX_i, workArea.Y + g, w_i, workArea.Height - 2g)
DropIndex: stripX = dropCenterScreenX - workArea.X + s; the index of the first column with
           stripX < x_i + w_i + g/2; otherwise Columns.Count - 1
```

- [ ] **Step 1: Write the failing tests** (work area `(0, 0, 1920, 1040)`, gap 8, sliver 12):
  - `TwoHalves_FillScreen`: [A*(.5), B(.5)] gives A at (8, 8, 948, 1024), B at (964, 8, 948, 1024), scroll 0.
  - `FocusMovesRight_ScrollsMinimally`: [A(.5), B(.5), C*(.5)] gives scroll 956, and C's right edge is at 1912.
  - `FocusBackLeft_ScrollsMinimally`: after that, focusing A gives scroll 0.
  - `FocusMiddleAlreadyVisible_DoesNotScroll`: with scroll 956 and B focused, scroll stays 956.
  - `OffscreenColumns_ClampedToSliver`: [A(1), B(1), C*(1)] gives A at X 12-1904 = -1892, and B also at -1892. They share the sliver.
  - `OffscreenRight_ClampedToSliver`: [A*(1), B(1), C(1)] gives B and C at X 1908.
  - `NonZeroWorkAreaOrigin`: work area `(1920, 0, 2560, 1400)` gives the first column at X 1928.
  - `EmptyStrip_ReturnsNothing`.
  - `DropIndex`: on [A(.5), B(.5), C(.5)] with scroll 0, a drop at center X 100 gives 0, X 1000 gives 1, and X 5000 gives 2.
- [ ] **Step 2: Run** `dotnet test --filter LayoutTests`. Expected: FAIL.
- [ ] **Step 3: Implement** `Layout` using the algorithm above.
- [ ] **Step 4: Run** `dotnet test --filter LayoutTests`. Expected: PASS.
- [ ] **Step 5: Commit** `feat: layout computation`.

---

### Task 4: Window eligibility rules

**Files:**
- Create: `src/RibbonWin.Core/Eligibility.cs`
- Test: `tests/RibbonWin.Core.Tests/EligibilityTests.cs`

**Interfaces:**
- Produces:
  - `[Flags] enum CloakKind { None = 0, App = 1, Shell = 2, Inherited = 4 }`. These values match `DWM_CLOAKED_*`.
  - `sealed record WindowFacts(nint Hwnd, bool Visible, bool Minimized, CloakKind Cloak, bool HasCaption, bool IsToolWindow, bool HasOwner, bool IsPopup, bool Resizable, bool Fullscreen, string ProcessName, string ClassName, bool Elevated, Guid DesktopId, Guid CurrentDesktopId)`.
  - `sealed class IgnoreList(IEnumerable<string> names)` with `bool Matches(string processName, string className)`. Matching ignores case, and a name can match either the process or the class.
  - `static class Eligibility` with `bool IsManageable(WindowFacts f, IgnoreList ignore, bool selfElevated)`.

The rules come from the spec's "Which windows are managed" section:
- Required: visible, not minimized, has a caption, not a tool window, no owner, resizable, not fullscreen.
- Not ignored, and not (elevated and we aren't).
- `DesktopId != Guid.Empty`. An empty ID means it's pinned to all desktops or unknown, so it isn't managed.
- Cloak is either `None`, or exactly `Shell` with `DesktopId != CurrentDesktopId` (the window is on another desktop). Any `App` or `Inherited` cloak is rejected.
- `IsPopup && !HasCaption` is rejected. Because a caption is already required, this is covered by that rule.

- [ ] **Step 1: Write the failing tests.** Start from a `Normal()` factory whose facts are all manageable, then add one test per rule that flips a single fact:
  - `NormalWindow_IsManageable`.
  - `Minimized_No`, `ToolWindow_No`, `Owned_No`, `NotResizable_No`, `Fullscreen_No`, `NoCaption_No`.
  - `IgnoredByProcess_No` (`"taskmgr"` vs `"Taskmgr"`) and `IgnoredByClass_No` (`"WorkerW"`).
  - `ElevatedWhenWeAreNot_No` and `ElevatedWhenWeAre_Yes`.
  - `PinnedEmptyDesktop_No`.
  - `ShellCloakedOnOtherDesktop_Yes`, `ShellCloakedOnCurrentDesktop_No`, `AppCloaked_No`.
- [ ] **Step 2: Run** `dotnet test --filter EligibilityTests`. Expected: FAIL.
- [ ] **Step 3: Implement** the rules above.
- [ ] **Step 4: Run** `dotnet test --filter EligibilityTests`. Expected: PASS.
- [ ] **Step 5: Commit** `feat: window eligibility rules`.

---

### Task 5: Workspace (strips per desktop and monitor, docking)

**Files:**
- Create: `src/RibbonWin.Core/Workspace.cs`
- Test: `tests/RibbonWin.Core.Tests/WorkspaceTests.cs`

**Interfaces:**
- Consumes: `Strip`, `Column`.
- Produces:
  - `readonly record struct StripKey(Guid Desktop, string Monitor)`.
  - `sealed record Located(StripKey Key, Strip Strip, Column Column)`.
  - `sealed class Workspace` with:
    - `IReadOnlyDictionary<StripKey, Strip> Strips`, `Strip GetOrCreate(StripKey key)`, `Located? Find(nint hwnd)`.
    - `void Add(nint hwnd, StripKey key, double width, bool afterFocused)`: if `afterFocused`, it calls `InsertAfterFocused`; otherwise it appends and focuses.
    - `bool Remove(nint hwnd)`: also forgets the home monitor.
    - `void MoveToStrip(nint hwnd, StripKey target)`: appends and focuses, keeps the width, and clears the home monitor, because this counts as a user move.
    - `string? HomeMonitorOf(nint hwnd)`.
    - `IReadOnlyList<StripKey> OnMonitorsChanged(IReadOnlyCollection<string> present, string primary)`: returns the keys of strips that changed and need a re-layout.
    - `IEnumerable<StripKey> KeysForDesktop(Guid desktop)`.

The `OnMonitorsChanged` algorithm:
```
for each strip whose Monitor ∉ present (in key order):
    dest = GetOrCreate((key.Desktop, primary))
    for each column (in order, index k): append to dest without changing focus;
        home[hwnd] = (key.Monitor, k)        // keep the first home if one is already set
    delete the strip
for each monitor m ∈ present that is someone's home:
    the windows w with home[w].Monitor == m, sorted by home index;
    for each, if it still exists and its current strip key has the same desktop: move it into
    (desktop, m) at the end in that order, keeping its width, and clear home[w]
```

- [ ] **Step 1: Write the failing tests** (desktop D, monitors "LAPTOP" (primary) and "EXT"):
  - `Add_AfterFocused_InsertsNextToFocus`.
  - `Find_ReturnsKeyStripColumn` and `Find_Unknown_ReturnsNull`.
  - `MonitorRemoved_AppendsWindowsToPrimaryInOrder`: LAPTOP [A], EXT [B, C] with EXT removed gives LAPTOP [A, B, C] and the EXT strip is gone. A stays focused.
  - `MonitorReturned_SendsUntouchedWindowsHomeInOrderWithWidths`: then EXT comes back gives LAPTOP [A] and EXT [B, C], with the original widths.
  - `MonitorReturned_UserMovedWindowStays` (Review Focus 2): after undocking, `MoveToStrip(B, (D2, "LAPTOP"))`, then redock gives EXT [C] only, and B stays on D2.
  - `MonitorReturned_ClosedWindowIgnored`: remove C while undocked, redock, and EXT is [B].
  - `MonitorRemoved_PerDesktop`: strips (D, EXT) and (D2, EXT) merge into (D, LAPTOP) and (D2, LAPTOP) respectively.
  - `OnMonitorsChanged_ReturnsChangedKeys`.
- [ ] **Step 2: Run** `dotnet test --filter WorkspaceTests`. Expected: FAIL.
- [ ] **Step 3: Implement** `Workspace` using the algorithm above.
- [ ] **Step 4: Run** `dotnet test --filter WorkspaceTests`. Expected: PASS.
- [ ] **Step 5: Commit** `feat: workspace with per-desktop strips and dock handling`.

---

### Task 6: Settings and hotkey parsing

**Files:**
- Create: `src/RibbonWin.Core/Settings.cs`, `src/RibbonWin.Core/Hotkeys.cs`
- Test: `tests/RibbonWin.Core.Tests/SettingsTests.cs`, `tests/RibbonWin.Core.Tests/HotkeyParserTests.cs`

**Interfaces:**
- Produces:
  - `enum HotkeyAction { FocusLeft, FocusRight, MoveLeft, MoveRight, CycleWidth, SendToNextMonitor, TogglePause }`.
  - `sealed record Settings` with the Global Constraints defaults: `int Gap`, `int EdgeSliver`, `double DefaultWidth`, `double[] WidthSteps`, `Dictionary<string, string> Hotkeys` (keys in camelCase action names), `string[] Ignore`.
  - `static Settings Settings.Defaults`.
  - `static class SettingsStore`:
    - `(Settings Settings, string? Error) Load(string path, Settings fallback)`: a missing file writes the defaults and returns them. Invalid JSON or values return `fallback` and an error message. Valid values are: `gap` 0–100, `edgeSliver` 1–200, `widthSteps` non-empty, each in (0, 1], sorted, and `defaultWidth` in (0, 1].
    - `string Serialize(Settings s)`: indented camelCase JSON.
  - `[Flags] enum KeyModifiers : uint { None = 0, Alt = 1, Ctrl = 2, Shift = 4, Win = 8 }`. These are the `MOD_*` values.
  - `readonly record struct Hotkey(KeyModifiers Modifiers, uint VirtualKey)`.
  - `static class HotkeyParser`:
    - `bool TryParse(string text, out Hotkey hotkey, out string? error)`. Parts are split on `+`, case-insensitive. Modifiers are `Ctrl`/`Control`, `Alt`, `Shift` and `Win`. The single key is `Left`/`Right`/`Up`/`Down` (VK 0x25–0x28), `A`–`Z`, `0`–`9`, or `F1`–`F24`. At least one modifier is required.
    - `(Dictionary<HotkeyAction, Hotkey> Ok, List<string> Errors) ParseAll(Dictionary<string, string> map)`: a bad or unknown entry gets its own error line, and the others still parse.

- [ ] **Step 1: Write the failing tests:**
  - `Parse_CtrlAltRight` gives `(Ctrl|Alt, 0x27)`.
  - `Parse_CaseInsensitiveWithSpaces` (`" ctrl + alt + r "`) gives `(Ctrl|Alt, 0x52)`.
  - `Parse_NoModifier_Fails`, `Parse_UnknownKey_Fails`, `Parse_TwoKeys_Fails`.
  - `ParseAll_OneBadEntry_OthersStillParse` (Review Focus 4).
  - `Load_MissingFile_WritesDefaults` (uses a temp directory).
  - `Load_InvalidJson_ReturnsFallbackAndError` (Review Focus 4).
  - `Load_OutOfRangeGap_ReturnsFallbackAndError`.
  - `Load_PartialFile_FillsMissingFromDefaults`: `{"gap": 4}` gives gap 4 and the default hotkeys.
  - `RoundTrip_SerializeThenLoad_Equal`.
- [ ] **Step 2: Run** `dotnet test --filter "SettingsTests|HotkeyParserTests"`. Expected: FAIL.
- [ ] **Step 3: Implement** both files. `Load_PartialFile` passes by deserializing onto a defaults instance (`JsonSerializerOptions` with `PropertyNameCaseInsensitive`, and the record uses `init` properties with defaults).
- [ ] **Step 4: Run** the same filter. Expected: PASS.
- [ ] **Step 5: Commit** `feat: settings and hotkey parsing`.

---

### Task 7: Crash-safety state file

**Files:**
- Create: `src/RibbonWin.Core/StateStore.cs`
- Test: `tests/RibbonWin.Core.Tests/StateStoreTests.cs`

**Interfaces:**
- Produces:
  - `sealed record WindowState(long Hwnd, string ProcessName, string ClassName, Rect Original, bool WasMaximized, Guid Desktop, string Monitor, string? HomeMonitor, int Order, double Width)`.
  - `static class StateStore`:
    - `void Save(string path, IReadOnlyList<WindowState> states)`: writes a temp file, then `File.Move(overwrite: true)` so the write is atomic.
    - `IReadOnlyList<WindowState> Load(string path)`: a missing or corrupt file returns empty.
    - `void Delete(string path)`.
    - `WindowState? Match(IReadOnlyList<WindowState> states, long hwnd, string processName, string className)`: the HWND must match, and the process and class must match ignoring case.

- [ ] **Step 1: Write the failing tests:**
  - `SaveLoad_RoundTrip`.
  - `Load_Missing_ReturnsEmpty`.
  - `Load_Corrupt_ReturnsEmpty`: the file content is `{not json`.
  - `Match_SameHwndDifferentProcess_ReturnsNull` (Review Focus 3).
  - `Match_AllEqual_ReturnsState`.
  - `Match_CaseInsensitive`.
- [ ] **Step 2: Run** `dotnet test --filter StateStoreTests`. Expected: FAIL.
- [ ] **Step 3: Implement** `StateStore`.
- [ ] **Step 4: Run** the same filter. Expected: PASS.
- [ ] **Step 5: Commit** `feat: crash-safety state file`.

---

### Task 8: Win32 layer and diagnostics mode

**Files:**
- Create: `src/RibbonWin/Win32/Native.cs` (all `DllImport`s, constants and structs in one place)
- Create: `src/RibbonWin/Win32/WindowQuery.cs`, `Win32/WindowMover.cs`, `Win32/Monitors.cs`, `Win32/VirtualDesktops.cs`
- Create: `src/RibbonWin.Core/DragTracker.cs`
- Create: `src/RibbonWin/Log.cs`
- Modify: `src/RibbonWin/Program.cs`: `--diag` prints a report and exits
- Test: `tests/RibbonWin.Core.Tests/DragTrackerTests.cs`

**Interfaces:**
- Consumes: `WindowFacts`, `CloakKind`, `Rect`, `WindowPlacement`.
- Produces:
  - `static class Log`:
    - `void Info(string msg)` and `void Error(string msg, Exception? ex = null)`.
    - Writes to `%APPDATA%\RibbonWin\log.txt` with a 1 MB rollover.
  - `sealed class WindowQuery`:
    - `WindowFacts Facts(nint hwnd, Guid currentDesktop)`.
    - `IEnumerable<nint> TopLevelWindows()` (uses `EnumWindows`).
    - `Rect VisibleBounds(nint hwnd)` (uses `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS)`).
    - `bool IsMaximized(nint hwnd)` (`IsZoomed`).
    - `bool SelfElevated`.
  - `sealed class WindowMover`:
    - `void Apply(IReadOnlyList<WindowPlacement> placements)`: does one `BeginDeferWindowPos` batch with `SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER`. It converts each visible rect to an outer rect by adding the difference between `GetWindowRect` and the extended frame bounds. If the batch fails, it falls back to `SetWindowPos` for each window.
    - `void Restore(nint hwnd, Rect original, bool maximize)`: `ShowWindow(SW_RESTORE)` if the window is maximized, then `SetWindowPos`, then `ShowWindow(SW_MAXIMIZE)` if `maximize` is true.
    - `void Unmaximize(nint hwnd)`.
    - `bool Activate(nint hwnd)`: calls `SetForegroundWindow`. If that fails, it sends a synthetic Alt down/up with `keybd_event(VK_MENU)` and retries once.
  - `sealed record MonitorInfo(string DevicePath, Rect WorkArea, Rect Bounds, bool IsPrimary)`.
  - `static class Monitors`:
    - `IReadOnlyList<MonitorInfo> All()`: the device path comes from `EnumDisplayDevices(szDevice, 0, EDD_GET_DEVICE_INTERFACE_NAME).DeviceID`, falling back to `szDevice` when empty.
    - `MonitorInfo ForWindow(nint hwnd)` (uses `MonitorFromWindow(MONITOR_DEFAULTTONEAREST)`).
  - `sealed class VirtualDesktops : IDisposable`:
    - `Guid Current()`: reads a 16-byte `REG_BINARY` from `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops\CurrentVirtualDesktop`. If that fails, it uses `DesktopOf(GetForegroundWindow())`.
    - `Guid DesktopOf(nint hwnd)`: COM `IVirtualDesktopManager` (CLSID `aa509086-5ca9-4c25-8f95-589d3c07b48a`, IID `a5cd92ff-29be-454c-8d04-d82879fb3f1b`) `GetWindowDesktopId`. It returns `Guid.Empty` on failure.
    - `event Action? CurrentChanged`: raised from a background thread blocked on `RegNotifyChangeKeyValue` on the `VirtualDesktops` key, marshalled to the UI thread with a `SynchronizationContext` captured at construction.
  - `sealed class DragTracker` (Core, pure; Review Focus 5):
    - `void OnMoveSizeStart(nint hwnd)`.
    - `bool OnMoveSizeEnd(nint hwnd)`: true only if a start was seen for this hwnd. It clears the state.
    - Our own `SetWindowPos` calls never produce `MOVESIZESTART`, so they can never count as a user drag.

- [ ] **Step 1: Write the failing `DragTracker` tests:**
  - `EndWithoutStart_IsNotUserDrag`.
  - `StartThenEnd_IsUserDrag`.
  - `EndClearsState`: a second end returns false.
  - `StartForOtherWindow_DoesNotCount`.
- [ ] **Step 2: Run** `dotnet test --filter DragTrackerTests`. Expected: FAIL. Then implement `DragTracker` and run again. Expected: PASS.
- [ ] **Step 3: Implement** `Native`, `WindowQuery`, `WindowMover`, `Monitors`, `VirtualDesktops` and `Log`.
  - Facts mapping:
    - `HasCaption` = `(style & WS_CAPTION) == WS_CAPTION`.
    - `IsToolWindow` = `exStyle & WS_EX_TOOLWINDOW`.
    - `HasOwner` = `GetWindow(GW_OWNER) != 0`.
    - `IsPopup` = `style & WS_POPUP`.
    - `Resizable` = `style & WS_THICKFRAME`.
    - `Fullscreen` = `GetWindowRect` equals the monitor bounds and the window has no caption.
    - `Cloak` comes from `DWMWA_CLOAKED`.
    - Process name comes from `QueryFullProcessImageName` (`PROCESS_QUERY_LIMITED_INFORMATION`) without its extension.
    - `Elevated` comes from `OpenProcessToken` + `TokenElevation`; if the process or token can't be opened, treat it as elevated.
- [ ] **Step 4: Implement `--diag`.** `RibbonWin.exe --diag` attaches to the parent console (`AttachConsole(-1)`) and prints:
  - each monitor's device path, work area and primary flag;
  - the current desktop GUID;
  - for every top-level visible window: hwnd, process, class, title, visible bounds, cloak, desktop GUID, and `IsManageable`.
- [ ] **Step 5: Verify by hand.** Run `dotnet run --project src/RibbonWin -- --diag`.
  - Expected: monitors are listed with non-empty device paths, and a non-empty current-desktop GUID is shown.
  - Open apps (browser, Explorer folder, VS Code) are `manageable=True`.
  - The taskbar, the desktop and Task Manager are `False`.
  - A window on another virtual desktop shows `Cloak=Shell` and `manageable=True`.
- [ ] **Step 6: Commit** `feat: win32 layer and --diag`.

---

### Task 9: Tiling controller, event hooks, hotkeys, tray

**Files:**
- Create: `src/RibbonWin/Win32/EventHooks.cs`, `Win32/HotkeyWindow.cs`
- Create: `src/RibbonWin/App/TilingController.cs`, `App/TrayApp.cs`
- Modify: `src/RibbonWin/Program.cs`

**Interfaces:**
- Consumes: everything above.
- Produces:
  - `sealed class EventHooks : IDisposable` with `event Action<uint evt, nint hwnd>? WinEvent`.
    - It uses one `SetWinEventHook(EVENT_MIN, EVENT_MAX, 0, cb, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS)` and forwards only `idObject == OBJID_WINDOW && idChild == 0`.
    - It forwards only these events: `SYSTEM_FOREGROUND` 0x3, `MOVESIZESTART` 0xA, `MOVESIZEEND` 0xB, `MINIMIZESTART` 0x16, `MINIMIZEEND` 0x17, `OBJECT_DESTROY` 0x8001, `OBJECT_SHOW` 0x8002, `OBJECT_HIDE` 0x8003, `OBJECT_LOCATIONCHANGE` 0x800B, `OBJECT_CLOAKED` 0x8017, `OBJECT_UNCLOAKED` 0x8018.
    - The callback delegate is kept in a field so the garbage collector doesn't collect it.
  - `sealed class HotkeyWindow : NativeWindow, IDisposable`:
    - `IReadOnlyList<string> Register(Dictionary<HotkeyAction, Hotkey> map)`: uses ids `1 + (int)action` and `MOD_NOREPEAT`, and returns a message for each conflict.
    - `void UnregisterAll()`.
    - `event Action<HotkeyAction>? Pressed`.
  - `sealed class TilingController : IDisposable`:
    - `void Start()`: runs the startup adoption described below.
    - `void Pause()` and `void Resume()`, plus `bool Paused`.
    - `void ApplySettings(Settings s)`.
    - `void OnHotkey(HotkeyAction a)`.
    - `void RestoreAll()`: restores every managed window, then deletes `state.json`.
    - `void OnDisplayChanged()` and `void OnDesktopChanged()`. Task 10 fills these in; leave them as stubs that call `RelayoutAll()` for now.
  - `sealed class TrayApp : ApplicationContext`:
    - Owns the `NotifyIcon`, with a generated 16×16 icon: three vertical bars drawn into a `Bitmap`.
    - Menu: Pause/Resume, Reload settings, Open settings file, Start with Windows (Task 10), Quit.
    - `void Notify(string title, string text)` shows a balloon tip.

The controller's behavior, as the spec and this plan fix it:
- It keeps `Dictionary<nint, (Rect Original, bool WasMaximized)> originals`, `DragTracker`, `Workspace`, and `Guid currentDesktop`.
- **Adopt(hwnd, afterFocused):**
  - Do nothing if the window is already known or not manageable.
  - Record the original rect and maximized state, and un-maximize it if it was maximized.
  - Key = `(DesktopOf(hwnd), Monitors.ForWindow(hwnd).DevicePath)`. Add it with `DefaultWidth`, unless a `StateStore.Match` supplies the width.
  - Schedule a re-layout of that key, and save the state (debounced 500 ms).
- **Startup:**
  - Load `state.json`, then enumerate the manageable windows.
  - Windows with a match take their original rect and maximized state from the file and are ordered by `(Desktop, Monitor, Order)`.
  - The rest are ordered by the current `VisibleBounds.X`. Before ordering, a window more than 50% outside every monitor's bounds is moved to its monitor's work-area origin.
  - Focus each strip on the foreground window if it's in that strip, otherwise on column 0. Lay everything out.
- **Events:**
  - `OBJECT_SHOW`, `UNCLOAKED`, `MINIMIZEEND`: Adopt(afterFocused: true) into the strip of the current desktop and the window's monitor.
  - `DESTROY`, `HIDE`, `MINIMIZESTART`:
    - If the window is cloaked with `Shell` and its desktop isn't the current one, ignore the event (it's on another desktop).
    - Otherwise remove the window and re-lay out its strip.
  - `CLOAKED`: if the window's desktop is still the current one and the cloak isn't `Shell`, treat it as a hide.
  - `SYSTEM_FOREGROUND`:
    - If the window is managed and its strip key's desktop differs from `DesktopOf(hwnd)`, it was moved to another desktop: call `MoveToStrip`.
    - Then `Focus` it and re-lay out its strip.
    - If it isn't managed, try to Adopt it.
  - `MOVESIZESTART` goes to `DragTracker`.
  - `MOVESIZEEND`, when `DragTracker` says it was a user drag:
    - If the window's monitor changed, call `MoveToStrip` to the new monitor's strip.
    - Otherwise set `Width = WidthSteps.Nearest(visibleWidth, …)` and `MoveTo(hwnd, Layout.DropIndex(...))`.
    - Re-lay out.
  - `LOCATIONCHANGE` on a managed window:
    - When `IsMaximized` differs from `column.IsMaximized`, update it and re-lay out the strip.
    - Keyboard Snap (Win+←/→, Snap Layouts): if no drag is active, more than 150 ms have passed since our last `Apply` touched this hwnd, and the visible width differs from the last applied width by more than 20 px, treat it once as a manual resize (snap the width to the nearest step and re-lay out).
    - Ignore everything else. This keeps our own moves, and windows that refuse a size, from looping.
  - Hotkey registration conflicts and settings errors go to `TrayApp.Notify`.
- **Re-layout:**
  - Coalesce requests per `StripKey` with a 30 ms `System.Windows.Forms.Timer`.
  - Lay out only strips whose desktop is the current one.
  - Call `Layout.Compute`, filter out `IsMaximized` columns, then call `WindowMover.Apply`.
- **Hotkeys:**
  - Each one acts on the strip that holds the foreground window, or, if that isn't managed, on the current desktop's strip for the monitor under the cursor.
  - FocusLeft/Right: `Neighbor` then `Activate`. MoveLeft/Right: `MoveFocused`. CycleWidth: `WidthSteps.Next`.
  - SendToNextMonitor: the next monitor in `Monitors.All()` order, wrapping around, then `MoveToStrip`; no-op with one monitor. TogglePause: Pause or Resume.
  - Every hotkey is a no-op on an empty strip.
- **Pause:** `RestoreAll()`, then clear the workspace, then ignore events. **Resume:** run the Startup adoption without a state file.
- **Program.cs:**
  - Mutex: if another instance is running, notify and exit.
  - Load settings; `SettingsStore.Load` errors become tray notifications.
  - Hook `Application.ThreadException` and `AppDomain.UnhandledException` to `RestoreAll()` plus `Log.Error`.
  - Hook `SystemEvents.SessionEnding` and `Application.ApplicationExit` to `RestoreAll()`, then `Application.Run(new TrayApp(...))`.

- [ ] **Step 1: Implement** `EventHooks`, `HotkeyWindow`, `TilingController`, `TrayApp`, `Program`.
- [ ] **Step 2: Build.** Run `dotnet build -c Release`. Expected: 0 errors. Then run `dotnet test`. Expected: all pass.
- [ ] **Step 3: Verify by hand** on one monitor and one desktop:
  - Open 3 apps. They form a strip of halves.
  - Ctrl+Alt+→ / ← scrolls and focuses, and slivers show at the edges.
  - Ctrl+Alt+R cycles widths, and Ctrl+Alt+Shift+← / → reorders.
  - Maximize one window, then restore it: it returns to its slot.
  - Drag a window by hand to a new spot: it reorders and snaps width.
  - Close the focused window: the neighbor gets focus and there's no jump.
  - Tray Quit: every window is back where it started.
- [ ] **Step 4: Commit** `feat: tiling controller, hooks, hotkeys and tray`.

---

### Task 10: Virtual desktops, docking, crash recovery, start with Windows

**Files:**
- Modify: `src/RibbonWin/App/TilingController.cs` (`OnDesktopChanged`, `OnDisplayChanged`, state saving)
- Modify: `src/RibbonWin/App/TrayApp.cs` (Start with Windows)
- Create: `src/RibbonWin/App/StartupShortcut.cs`

**Interfaces:**
- Consumes: `VirtualDesktops.CurrentChanged`, `Workspace.OnMonitorsChanged`, `StateStore`.
- Produces:
  - `static class StartupShortcut`:
    - `bool IsEnabled()`.
    - `void Set(bool enabled)`: creates or deletes `%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\RibbonWin.lnk`, pointing at `Environment.ProcessPath`. It uses `WScript.Shell` through `Type.GetTypeFromProgID` and `dynamic`.

Behavior:
- **OnDesktopChanged:** fires from `VirtualDesktops.CurrentChanged` and from any `SYSTEM_FOREGROUND` where `Current()` differs from the cached value.
  - Update `currentDesktop`.
  - Adopt any manageable windows on the new desktop that aren't known yet.
  - Re-lay out every strip in `KeysForDesktop(currentDesktop)`. Strips on other desktops aren't touched.
- **OnDisplayChanged:**
  - Subscribe to `SystemEvents.DisplaySettingsChanged`, `SystemEvents.UserPreferenceChanged` (category `Desktop`, for work-area changes) and `SystemEvents.PowerModeChanged` (`Resume`).
  - Debounce for 1000 ms, then call `Workspace.OnMonitorsChanged(present paths, primary path)` and re-lay out all strips on the current desktop. Strips for other desktops are laid out when that desktop becomes current.
- **Restore when the original monitor is gone:** if `originals[hwnd]` doesn't intersect any monitor's bounds, restore it centered on the primary work area at its original size, clamped to the work area.
- **State saving:** after any workspace change, debounced to 500 ms, call `StateStore.Save`, writing every managed window's state with its strip key, order, width and home monitor. `RestoreAll` calls `StateStore.Delete`.

- [ ] **Step 1: Implement** the above.
- [ ] **Step 2: Build and test.** Run `dotnet build -c Release`, then `dotnet test`. Expected: 0 errors, all tests pass.
- [ ] **Step 3: Verify by hand:**
  - **Desktops:** desktop 1 has [A, B] and desktop 2 has [C]. Switch back and forth: each keeps its order, widths and scroll.
  - **Move between desktops:** use Task View to move A to desktop 2. It joins the end of desktop 2's strip.
  - **Dock:** with the external monitor holding [B, C], unplug it. B and C append on the laptop screen. Plug it back in: B and C return in order.
  - **Dock with a user move:** repeat, but Ctrl+Alt+N B somewhere while undocked. B stays.
  - **Crash:** end `RibbonWin` in Task Manager while windows are scrolled off-screen, then start it again. The windows keep their old order, and tray Quit restores their pre-Ribbon positions.
  - **Settings:** add a typo to `settings.json` and reload. A balloon shows the error and the old hotkeys still work.
  - **Start with Windows:** toggling it adds or removes the `.lnk` file.
- [ ] **Step 3b: Write the dock check as a unit-level guard.** If any dock behavior misbehaves in Step 3, reproduce it as a `WorkspaceTests` case before fixing it.
- [ ] **Step 4: Commit** `feat: virtual desktops, docking, crash recovery, autostart`.

---

### Task 11: Publish and README

**Files:**
- Create: `README.md` (what it is, shortcuts table, settings keys, `--diag`, known limits: elevated windows, pinned windows unmanaged)
- Create: `publish.ps1`

- [ ] **Step 1: Write `publish.ps1`.** It runs `dotnet publish src/RibbonWin -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist`.
- [ ] **Step 2: Run** `./publish.ps1`. Expected: `dist\RibbonWin.exe` exists and launches with a tray icon.
- [ ] **Step 3: Write the README.**
- [ ] **Step 4: Commit** `docs: readme and publish script`.
