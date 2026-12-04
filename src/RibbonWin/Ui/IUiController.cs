using RibbonWin.Core;
using RibbonWin.Core.Ui;

namespace RibbonWin.Ui;

/// <param name="Saved">False when settings.json couldn't be written (the settings still apply for this run).</param>
/// <param name="Taken">The shortcuts Windows refused.</param>
internal sealed record SaveResult(bool Saved, IReadOnlyList<(HotkeyAction Action, Hotkey Key)> Taken);

/// <summary>
/// What the UI needs from the running app. The real one wraps <c>TilingController</c> (see TrayApp); <c>--preview-ui</c>
/// uses <see cref="PreviewController"/>, which moves no windows. Everything is called and raised on the UI thread.
/// </summary>
internal interface IUiController
{
    bool Paused { get; }

    /// <summary>Windows tiled now, and the monitors they are on (current virtual desktop).</summary>
    int WindowCount { get; }
    int MonitorCount { get; }

    /// <summary>Raised when <see cref="Paused"/> changes.</summary>
    event Action? PausedChanged;

    /// <summary>Raised when <see cref="WindowCount"/> or <see cref="MonitorCount"/> may have changed (cheap to handle).</summary>
    event Action? StatusChanged;

    void Pause();
    void Resume();

    /// <summary>Applies a layout to the monitor at <paramref name="screenPoint"/> (physical pixels).</summary>
    void ApplyPreset(LayoutShape shape, System.Drawing.Point screenPoint);

    /// <summary>Ends the layout on the monitor at <paramref name="screenPoint"/>.</summary>
    void BackToStrip(System.Drawing.Point screenPoint);

    /// <summary>The shortcut text of an action ("Ctrl + Alt + Shift + 2"), or null when it has none that works.</summary>
    string? ShortcutText(HotkeyAction action);

    void Quit();

    /// <summary>
    /// Start with Windows as last read (cheap: never asks Windows on the UI thread). Setting it changes it, then reads
    /// it again.
    /// </summary>
    bool StartWithWindows { get; set; }

    /// <summary>Reads Start with Windows again off the UI thread; <see cref="StartWithWindowsChanged"/> follows if it differs.</summary>
    void RefreshStartWithWindows();

    /// <summary>Raised on the UI thread when <see cref="StartWithWindows"/> changed.</summary>
    event Action? StartWithWindowsChanged;

    // ---- Settings ----

    /// <summary>The settings in use.</summary>
    Settings Settings { get; }

    /// <summary>Raised after <see cref="Settings"/> changed (a save from the UI, or a reload).</summary>
    event Action? SettingsChanged;

    /// <summary>
    /// Saves <paramref name="settings"/> to settings.json, then applies it through the same path as a reload (tiler,
    /// gestures, hotkeys). A failed write is notified once per run (Settings also says so on the row); the settings
    /// still apply for this run.
    /// </summary>
    SaveResult SaveSettings(Settings settings);

    /// <summary>True when the action's shortcut is registered (Windows didn't refuse it).</summary>
    bool IsShortcutActive(HotkeyAction action);

    /// <summary>While true, no global shortcut is registered, so a shortcut being recorded reaches the Settings window.</summary>
    void SuspendHotkeys(bool suspended);

    void OpenSettingsFile();

    /// <summary>Reads settings.json again and applies it (for edits made in the file).</summary>
    void ReloadSettings();

    // ---- Gestures, apps, help ----

    ReadinessState GestureReadiness();

    /// <summary>Opens Windows Settings › Bluetooth &amp; devices › Touchpad.</summary>
    void OpenTouchpadSettings();

    /// <summary>The app windows open now (Settings › Apps).</summary>
    IReadOnlyList<AppWindow> AppWindows();

    /// <summary>Monitors, touchpad, settings, version and the last log lines, with window titles removed.</summary>
    string DiagnosticInfo();

    /// <summary>Shows a notification (the welcome tour's "RibbonWin is on").</summary>
    void ShowNotice(Notice notice);
}
