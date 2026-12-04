# User-Ready UI Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make RibbonWin releasable to new users. That means:
- a first-run welcome tour;
- a WPF Fluent settings window with six pages;
- a tray flyout;
- plain-language notifications;
- the Windows accent color and light/dark theme followed live;
- clash-free default shortcuts with settings migration;
- Microsoft Store (MSIX) packaging.

**Architecture:** WPF windows share the existing tiler's STA UI thread in the same process.
- The app project enables both `UseWPF` and `UseWindowsForms`.
- A `System.Windows.Application` runs with `ShutdownMode=OnExplicitShutdown`.
- Pure rules live in Core with tests: settings v2 and migration, shortcut rules, the slider mapping, ignore edits,
  diagnostics redaction, and readiness.
- All UI edits go through `SettingsStore` and the existing apply path.

**Tech Stack:** C#/.NET 10, WPF with built-in Fluent theme (`ThemeMode`), WinForms (existing), xUnit, MSIX.

**Spec:** `docs/superpowers/specs/2026-12-05-user-ready-ui-design.md`, including its "Decisions from the builder
check". The approved mockup is `.superpowers/brainstorm/5431-1796395987/content/ui-direction.html`. It is the
visual reference: copy its wording, page structure and behavior.

## Global Constraints
- **Windows 11 22H2+ only.** The MSIX minimum is 10.0.22621.0.
- **Accent color:** always the Windows accent, live. No hard-coded blue anywhere: XAML, the tray glyph, or the
  layout and strip pictures.
- **Theme:** light and dark follow Windows live.
- **Animations:** respect `SystemParameters.ClientAreaAnimation` / the "Animation effects" setting.
- **New default hotkeys:**
  - focusUp `Ctrl+Alt+Shift+Up`
  - focusDown `Ctrl+Alt+Shift+Down`
  - stackLeft `Ctrl+Alt+K`
  - unstack `Ctrl+Alt+Shift+K`
  - All other defaults are unchanged.
- **Migration from v1** (no `version` field): rewrite only values equal to the old defaults. The old defaults were
  `Ctrl+Alt+Up`, `Ctrl+Alt+Down`, `Ctrl+Alt+S` and `Ctrl+Alt+Shift+S`.
- **New setting:** `altWheel`, default true.
- **Tour seen** is stored in `%APPDATA%\RibbonWin\ui-state.json`.
- **Report-a-problem URL:** a build-time constant, empty for now, so the button is hidden.
- **Slide-distance slider:** steps 1–5 map to `gestureSensitivity` 0.75, 1.1, 1.5, 2.0, 2.6.
- **Gap slider:** 0–24.
- **Width chips:** ¼, ⅓, ½, ⅔, ¾ and Full; at least one must be on.
- **Values a control can't show** display as "Custom (value)" and are never rewritten silently.
- **Diagnostics redact window titles.**
- **Never launch the tiler** on this machine (no run without `--diag` or `--diag-gestures`). The UI may be checked
  with a `--preview-ui` flag: it opens the settings and welcome windows against an in-memory fake controller,
  moves no windows and installs no hooks or hotkeys.
- **Commit trailer:** `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Review Focus
1. **An old settings.json with hand-edited values.** Migration keeps them and the UI shows "Custom". Test in Task 1.
2. **Recording a shortcut that Windows refuses** because another app owns it. The UI says which shortcut, and the
   previous one stays active. Task 3; manual.
3. **Changing the Windows accent or theme while the settings window and flyout are open.** Both update without a
   restart. Task 2; manual.
4. **Closing the settings window must never stop tiling or exit the app.** Task 2.
5. **Turning off the last width chip is impossible**, and so is a shortcut without Ctrl, Alt or Win. Tests in
   Task 1.

---

### Task 1: Core rules: settings v2 and migration, UI rules (Core + tests)

**Files:**
- Modify `src/RibbonWin.Core/Settings.cs` and `Hotkeys.cs`.
- Create `src/RibbonWin.Core/Ui/ShortcutRules.cs`, `SettingsUi.cs`, `Diagnostics.cs` and `Readiness.cs`.
- Tests go in `tests/RibbonWin.Core.Tests/` under matching names.

**Interfaces:**
- **Settings and migration.**
  - `Settings` gains `int Version = 2` and `bool AltWheel = true`.
  - `SettingsStore.Load` migrates v1 to v2 using the old→new default table above, then writes the file back.
  - The new defaults are in `Settings.Defaults`.
- **`ShortcutRules`.**
  - `ShortcutCheck Check(Hotkey candidate, HotkeyAction forAction, IReadOnlyDictionary<HotkeyAction, Hotkey> current)`
    returns `{ Ok, Problem: None | NoModifier | UsedByRibbonWin(action) | KnownAppClash(appName, what) }`.
  - The known-app clash table holds at least:
    - VS Code: Ctrl+Alt+Up/Down "Add cursor above/below";
    - JetBrains: Ctrl+Alt+S "Settings" and Ctrl+Alt+Shift+S "Project Structure";
    - Windows: Ctrl+Alt+Del is refused, and Win+L is refused.
  - `string Display(Hotkey)` renders like "Ctrl + Alt + Shift + ↑".
  - `string FriendlyName(HotkeyAction)` gives the plain-English names in the mockup.
- **`SettingsUi`.**
  - `double SensitivityForStep(int step)` and `int StepForSensitivity(double)`, which returns 0 for a value that
    isn't one of the five (shown as Custom).
  - `ChipState WidthChips(double[] steps)`, plus `double[]? Toggle(double[] steps, double chip)`. Toggle returns
    null if it would empty the steps.
  - `string? CustomLabel(double value, double[] options)`.
  - `string[] SetTiled(string[] ignore, string processName, bool tiled)`, case-insensitive with no duplicates.
- **`Diagnostics.Build(...)`** takes the monitors, touchpad info, settings JSON, app version and log lines, and
  returns text with every `title=` field and quoted window title replaced by `[title]`.
- **`Readiness.For(bool hasTouchpad, bool windowsSwipesOn)`** returns `Ready | WindowsSwipesOn | NoTouchpad`.

- [ ] **Step 1: Write the failing tests.**
  - `Load_V1_MigratesOnlyOldDefaults` (Review Focus 1)
  - `Load_V1_KeepsUserChanged`
  - `Defaults_NoDuplicates`
  - `Check_NoModifier`
  - `Check_UsedByOtherAction`
  - `Check_VsCodeClash`
  - `Sensitivity_RoundTrip_AndCustom`
  - `Toggle_LastChip_ReturnsNull` (Review Focus 5)
  - `CustomLabel`
  - `SetTiled_AddsRemoves_CaseInsensitive`
  - `Diagnostics_RedactsTitles`
  - `Readiness_States`
  - `AltWheel_DefaultTrue_Validated`
- [ ] **Step 2: Run.** Expected: FAIL.
- [ ] **Step 3: Implement.** Then run the full suite. Expected: PASS.
- [ ] **Step 4: Wire the app.** Make the gesture controller honor `AltWheel`: no wheel hook while it is false.
- [ ] **Step 5: Commit** `feat: settings v2 with migration and UI rules`.

### Task 2: WPF shell, theming, notifications, tray flyout, single-instance handoff

**Files:**
- Modify `src/RibbonWin/RibbonWin.csproj` (`UseWPF` true), `Program.cs` and `App/TrayApp.cs`.
- Create:
  - `src/RibbonWin/Ui/UiHost.cs`: WPF Application, Fluent `ThemeMode="System"`, Mica.
  - `Ui/Theme.cs`: the accent brush resources, and their live updates on `SystemEvents.UserPreferenceChanged` /
    `SystemParameters` changes.
  - `Ui/Notifier.cs`: Windows toast notifications that work both packaged and unpackaged, replacing the
    `NotifyIcon` balloons.
  - `Ui/TrayFlyout.xaml(.cs)`.
  - `Ui/TrayIcon.cs`: the accent-tinted, grey-when-paused glyph, regenerated when the accent changes.
  - `Ui/SingleInstance.cs`: a named pipe or window message that asks the running instance to open Settings.

**Behavior** (spec Goals 3–5, Decision 4):
- **Tray clicks.** A left-click opens the flyout above the tray icon. Clicking away or pressing Esc closes it. A
  right-click opens a short classic menu: Settings, Pause/Resume, Quit.
- **Status.** The tooltip shows the status, and the icon is grey while paused.
- **Flyout contents.** It matches the mockup: status, the big toggle, the 7 layout buttons, Settings, Help, Back to
  the strip, and Quit. The layout and status text comes from `TilingController`. Add small read-only properties to
  it if needed: window and monitor counts, `Paused`.
- **Window closing.** Closing any WPF window never exits the app (Review Focus 4).
- **Second launch.** It opens Settings in the first instance.
- **Notifications.** Every existing balloon notification, for hotkey conflicts, settings errors and the swipes
  notice, now goes through `Notifier` with the plain-words copy from the spec.
- **`--preview-ui` flag.** Opens the flyout and settings against a fake controller and exits when they are closed.
  Add it here, and extend it in Tasks 3 and 4.

- [ ] **Step 1: Implement.**
- [ ] **Step 2: Verify.** Release build with 0 warnings, full tests, `--diag`, and a screenshot or visual check via
  `--preview-ui` if possible.
- [ ] **Step 3: Commit** `feat: WPF shell, live accent theme, toasts, tray flyout, single instance`.

### Task 3: Settings window (6 pages)

**Files:** create `src/RibbonWin/Ui/Settings/SettingsWindow.xaml(.cs)`, one view per page
(`StripPage`, `ShortcutsPage`, `GesturesPage`, `LayoutsPage`, `AppsPage`, `HelpPage`), the view-models, and
`Ui/Controls/StripPreview` (an animated mini strip). Wire Settings from the tray, the flyout and single-instance.

**Behavior:** spec Goal 2 and the mockup, copy included.
- Every change saves through `SettingsStore`, then applies through the existing Reload path: `ApplySettings`,
  gestures and hotkey re-registration.
- **Shortcuts.** Recording uses `ShortcutRules`. When `RegisterHotKey` fails for a newly recorded shortcut, keep the
  previous one active and show the message (Review Focus 2).
- **Apps.** The list is enumerated from the tiler's managed and known windows plus the ignore list. Use process icons
  via `Icon.ExtractAssociatedIcon` of the process path. The "Can't be tiled" reasons come from the eligibility facts.
- **Layouts.** Clicking a shape calls `ApplyPreset` for the settings window's monitor.
- **Help.**
  - **Put all windows back** calls `Pause()`.
  - **Copy diagnostic info** uses `Diagnostics.Build`.
  - **Report a problem** is hidden while the URL is empty.
  - **Show the welcome tour again** opens it (Task 4).
  - **Reset all settings** asks to confirm, writes defaults and keeps `ui-state.json`.

- [ ] **Step 1: Implement.**
- [ ] **Step 2: Verify.** Release build with 0 warnings, full tests, and `--preview-ui` showing every page.
- [ ] **Step 3: Commit** `feat: settings window`.

### Task 4: Welcome tour

**Files:** create `src/RibbonWin/Ui/Welcome/WelcomeWindow.xaml(.cs)` and `Ui/UiState.cs` (`ui-state.json`:
`tourSeen`).

**Behavior:** spec Goal 1 and the mockup.
- It is shown at startup when `tourSeen` is false.
- The swipes step re-checks `Readiness` on window activation. Its button opens `ms-settings:devices-touchpad`.
- With no touchpad, it says so and the step can be skipped.
- On **Start tiling**:
  - set `tourSeen`;
  - apply "Start with Windows";
  - if "Tile the windows that are open now" is off, call `Pause()` (Decision 1).
- Closing the tour early counts as seen, with the defaults (tile, and start with Windows unchanged).

- [ ] **Step 1: Implement.**
- [ ] **Step 2: Verify.** Release build with 0 warnings, full tests, and `--preview-ui welcome`.
- [ ] **Step 3: Commit** `feat: welcome tour`.

### Task 5: MSIX packaging, startup task, docs

**Files:**
- Create `packaging/RibbonWin.Package/` (Windows Application Packaging Project or single-project MSIX). It needs:
  - a manifest with `runFullTrust`;
  - a `windows.startupTask` extension;
  - `TargetDeviceFamily` MinVersion 10.0.22621.0;
  - placeholder publisher and display name taken from one `AppIdentity` place;
  - generated logo assets, rendered from the strip glyph.
- Create `src/RibbonWin/App/StartupRegistration.cs`. It uses the MSIX `StartupTask` API when packaged and the
  existing Startup-folder shortcut when unpackaged.
- Add `publish-msix.ps1`.
- Update the README and `docs/GUIDE.md` (UI-first instructions) and the checklist (new section "10. Settings, tour
  and tray").

**AppData:** verify that the packaged app's `%APPDATA%\RibbonWin` access works (MSIX redirection), and document what
path users and the guide should look at.

- [ ] **Step 1: Implement.**
- [ ] **Step 2: Verify.** Build the MSIX (signing with a local test certificate if needed for the build only; do not
  install), Release build with 0 warnings, full tests.
- [ ] **Step 3: Commit** `feat: MSIX packaging and startup task`.
