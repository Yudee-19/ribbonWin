using RibbonWin.Core;

namespace RibbonWin.Ui;

/// <summary>
/// What the UI needs from the running app. The real one wraps <c>TilingController</c> (see TrayApp); <c>--preview-ui</c>
/// uses <see cref="PreviewController"/>, which moves no windows.
/// </summary>
internal interface IUiController
{
    bool Paused { get; }

    /// <summary>Windows tiled now, and the monitors they are on (current virtual desktop).</summary>
    int WindowCount { get; }
    int MonitorCount { get; }

    /// <summary>Raised on the UI thread when <see cref="Paused"/> changes.</summary>
    event Action? PausedChanged;

    void Pause();
    void Resume();

    /// <summary>Applies a layout to the monitor at <paramref name="screenPoint"/> (physical pixels).</summary>
    void ApplyPreset(LayoutShape shape, System.Drawing.Point screenPoint);

    /// <summary>Ends the layout on the monitor at <paramref name="screenPoint"/>.</summary>
    void BackToStrip(System.Drawing.Point screenPoint);

    /// <summary>The shortcut text of an action ("Ctrl + Alt + Shift + 2"), or null when it has none that works.</summary>
    string? ShortcutText(HotkeyAction action);

    void Quit();

    // Until Task 3's Settings window: what the old tray menu offered, so nothing is lost meanwhile.
    bool StartWithWindows { get; set; }
    void OpenSettingsFile();
    void ReloadSettings();
}
