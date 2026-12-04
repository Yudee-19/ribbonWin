# RibbonWin user-ready UI — design

Date: 2026-12-05 · Status: approved by owner
- The owner picked approach A, WPF with the .NET Fluent theme, released through the Microsoft Store.
- On the interactive mockup they said "looks perfect", and asked that the accent color follow Windows.

Mockup: `.superpowers/brainstorm/5431-1796395987/content/ui-direction.html` (git-ignored).

## Why
The owner wants to release RibbonWin, for free, to people who have never seen it. Today it is configured by
editing `settings.json`, the tray is a plain menu, and nothing explains the gestures setup. The goal is that a new
user can install it, understand it, set it up and fix common problems without reading a README or touching a file.

## Goals
1. **First-run welcome tour**, shown once and reopenable from Help. It has four steps:
   - **The strip**, with an animated strip illustration.
   - **Key shortcuts**, with animated keycaps.
   - **Three-finger swipes**, with a live check of Windows' own swipe setting:
     - a button opens `ms-settings:devices-touchpad`;
     - the check re-runs when the app gets focus back, and turns green when the swipes are free;
     - with no Precision Touchpad, the step says so and is skippable.
   - **Ready**, with toggles for "Start with Windows" and "Tile the windows that are open now", and a
     **Start tiling** button.
2. **Settings window.** Changes apply immediately, with no Save button. It has a left nav with six pages:
   - **Strip.**
     - A status banner: "Tiling is on · N windows on M monitors", with a Pause / Resume button.
     - A live preview strip.
     - Gap slider (0–24).
     - New-window width as a segmented control: ⅓, ½, ⅔ or Full.
     - Width steps for Ctrl+Alt+R as a multi-select of ¼, ⅓, ½, ⅔, ¾ and Full; at least one must be on.
     - Start with Windows.
   - **Shortcuts.**
     - A searchable list with every action named in plain words.
     - Click a row, then press keys to record a shortcut. Esc cancels. At least one of Ctrl, Alt or Win is required.
     - A warning shows when the shortcut is known to be used by a common app, or when Windows refuses it because
       another app holds it.
     - **Reset all to defaults.**
   - **Gestures.**
     - A readiness card with three states: ready; Windows' swipes are on (with a fix button); no touchpad.
     - Three-finger gestures on/off.
     - Slide distance: a 5-step slider mapped to `gestureSensitivity` values 0.75, 1.1, 1.5, 2.0 and 2.6.
     - A **Try it** strip that you drag with the mouse to feel the settle.
     - Alt + mouse wheel on/off.
   - **Layouts.** The 7 shapes as pictures with their shortcuts. Clicking one applies it to the monitor the settings
     window is on.
   - **Apps.**
     - A searchable list of the apps with open windows, plus apps already turned off even when they aren't running.
     - Each has its icon, name and "N windows", and a Tile on/off switch that writes the `ignore` list by process
       name.
     - Windows RibbonWin can never tile (fixed-size, admin, tool windows) show a "Can't be tiled" chip with the
       reason.
   - **Help and about.**
     - Version, plus "Updates come from the Microsoft Store" (packaged; "Built from source" otherwise).
     - **Put all windows back** (pauses tiling).
     - **Copy diagnostic info**: monitors, touchpad, settings, app version and the last 200 log lines, with window
       titles removed.
     - **Report a problem**: opens a configurable URL, with the diagnostic info copied first.
     - **Show the welcome tour again**.
     - **Reset all settings**, with a confirm.
3. **Tray.**
   - Left-click opens a Windows 11–style flyout. It holds:
     - the app name and status;
     - a big Tiling on/paused toggle, which puts the windows back when paused;
     - one-click layout buttons for the 7 shapes;
     - Settings, Help, Back to the strip, and Quit.
   - Right-click keeps a short classic menu: Settings, Pause/Resume, Quit.
   - The tray icon turns grey while paused.
   - The tooltip shows the status.
4. **Notifications.** Plain words, and they always state the fix. Examples: "Ctrl + Alt + S is taken. Another app
   already uses it. Pick a different shortcut in Settings › Shortcuts." Use Windows toast-style notifications for
   these, replacing the old balloon tips.
5. **Look and feel.**
   - Windows 11 Fluent through WPF's built-in Fluent theme (`ThemeMode`).
   - The Mica backdrop on the settings and welcome windows.
   - Light and dark follow Windows live.
   - **The accent color is always the user's Windows accent and updates live when they change it.** This covers the
     controls, the tray glyph, the preview strips and the layout icons. Nothing hard-codes blue.
   - Animations are short and only answer actions: page change, toggle, toast, flyout open, the step progress, and
     the tour's illustrations. All of them honor Windows' "Animation effects" off setting.
   - Full keyboard navigation and screen-reader names on every control.
6. **New default shortcuts**, chosen to avoid clashes with VS Code and JetBrains (shown in the mockup):
   - focusUp / focusDown: **Ctrl+Alt+Shift+Up / Down**
   - stackLeft: **Ctrl+Alt+K**
   - unstack: **Ctrl+Alt+Shift+K**

   Existing users' `settings.json` keeps whatever they set. The new defaults only apply where a key is missing.
   - **Clash check:** none of the new defaults may collide with the existing ones. Ctrl+Alt+Shift+↑/↓ are free,
     because the move actions use Shift+←/→.
7. **Store packaging.**
   - An MSIX package (Windows Application Packaging project or single-project MSIX) built self-contained for win-x64.
     The tray app runs full trust.
   - Start with Windows uses the MSIX `StartupTask` extension when packaged, and the Startup-folder shortcut when
     unpackaged.
   - Settings, state and log stay in `%APPDATA%\RibbonWin`. When packaged, the app must keep using the same folder.
     MSIX virtualizes AppData, so check that the redirected path still works for the user and document it.
   - The app name and publisher come from one place, ready for the final name.

## Non-goals
- A license or trial; the app is free.
- An in-app updater; the Store handles updates.
- Telemetry or crash upload; diagnostics are only copied when the user asks.
- Localization beyond English. Strings are kept in resources, ready for it.
- A website installer; it can come later from the same build.
- Renaming the product; that's the owner's call before release.

## Anti-goals
- Users must never need to edit a file.
- Settings must never get into a state that breaks tiling. Invalid input is impossible by construction, for
  example no empty width steps and no shortcut without a modifier.
- A UI hang must never stall window tiling. The settings window must not block the tiler's UI thread for long. Both
  can share the WinForms/WPF message loop, but heavy work stays off it.

## Approach
- **One process.** WPF windows run on the same STA UI thread as the existing tiler. WPF and WinForms can share the
  thread: use `System.Windows.Application` with `ShutdownMode=OnExplicitShutdown`, and keep the existing WinForms
  NotifyIcon, or replace it with a lightweight Win32 tray icon. The flyout is a WPF window positioned above the tray
  icon.
- **One source of truth.** The settings model is the existing `Settings` record. The UI edits a copy and saves it
  through `SettingsStore` and the same apply path as "Reload settings" (`TilingController.ApplySettings`, gestures and
  hotkeys).
- **Pure logic in Core with tests.** That covers: the shortcut validation and clash table, the slider-to-sensitivity
  mapping, the width-steps rules, ignore-list edits, diagnostic-text redaction, and the readiness states.

## Decisions from the builder check (controller's calls)
1. **First run and "Tile the windows that are open now".** (Revised by the controller after the whole-feature review.)
   - A **true first run** is one where neither `settings.json` nor `ui-state.json` existed before this launch. A
     `settings.json` of any version (v1 included) means an upgrade, not a first run.
   - On a true first run RibbonWin starts **paused** and shows the tour; no window moves before the user decides.
   - **Start tiling** resumes when "Tile the windows that are open now" is on, and stays paused when it is off. The user
     then resumes from the tray or with Ctrl+Alt+P.
   - **Closing the tour early** (X, Esc) resumes tiling: closing early means the defaults. Quitting RibbonWin or a crash
     while the tour is open resumes nothing.
   - Non-first runs are unchanged: they start tiling, and an upgrader who hasn't seen the tour gets it on top.
   - This is the existing pause; there is no new controller mode.
2. **Settings migration.**
   - `settings.json` gets a `version` field.
   - Upgrading from version 1 (no field) rewrites a hotkey only where its value still equals the **old** default:
     focusUp, focusDown, stackLeft and unstack get the new ones.
   - Version 3 (controller ruling after the review): Ctrl+Alt+<letter> is AltGr+<letter> on many keyboards (Polish
     AltGr+N types "ń"), so sendToNextMonitor moves from Ctrl+Alt+N to **Ctrl+Alt+Shift+N**, by the same rule
     (parsed comparison with the old default; skipped if the new key is already used).
   - Values the user changed are kept. The shortcuts that moved are named once, in a notification.
   - A `settings.json` that can't be used is copied to `settings.bad.json` before anything can overwrite it, and the
     notification says so.
   - This is tested.
7. **AltGr check.** A shortcut that is exactly Ctrl+Alt+<key> and types a character on the active keyboard layout gets
   a non-blocking warning, in the shortcut recorder and on its row, and once as a notification at startup: "On your
   keyboard, Ctrl + Alt + N types ń. RibbonWin will take it while it runs."
8. **Store updates.** RibbonWin registers for restart (RegisterApplicationRestart; not after a crash, a hang or a
   reboot), so a Store update that closes it starts it again.
3. **Windows 11 only.** The minimum is 22H2 (10.0.22621), which is also the MSIX `TargetDeviceFamily` minimum. Every
   design so far assumed Windows 11, and there are no Windows 10 fallbacks.
4. **Pause and second launch.**
   - Pause is not persisted. Every start begins tiling, except a true first run, which waits for the tour
     (decision 1).
   - A second launch opens the Settings window of the running instance, instead of showing "already running".
5. **New stored values.**
   - `altWheel` is a new setting: bool, default true, validated, included in reset.
   - "Tour seen" lives in a separate `%APPDATA%\RibbonWin\ui-state.json`, which Reset all settings does not touch.
   - The report-a-problem URL is a build-time constant. While it is empty, the Report button is hidden and Copy
     diagnostic info remains. The owner supplies the URL before release.
6. **Values the controls can't show** are kept as they are, and the control shows "Custom (0.4)". Editing that
   control replaces the value. Nothing is rewritten silently.

## Left to the builder
MVVM structure, the WPF tray-icon mechanics, the toast API (Windows App SDK notifications vs.
`Microsoft.Toolkit.Uwp.Notifications`; pick what works unpackaged and packaged), the icon rendering (a vector glyph
tinted with the accent), the exact animations within the rules above, and the folder layout of the new UI project.
