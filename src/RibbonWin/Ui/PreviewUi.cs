using RibbonWin.Core;
using RibbonWin.Core.Ui;
using RibbonWin.Win32;
using Drawing = System.Drawing;

namespace RibbonWin.Ui;

/// <summary>
/// <c>RibbonWin.exe --preview-ui</c>: opens the flyout and Settings against <see cref="PreviewController"/>, shows a
/// sample notification, and exits when the windows are closed. Moves no windows, installs no hooks or hotkeys, takes
/// no single-instance mutex and adds no tray icon. Tasks 3 and 4 add their windows here.
/// </summary>
internal static class PreviewUi
{
    public static void Run()
    {
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        var controller = new PreviewController();
        using var ui = new UiHost(controller, ex =>
        {
            Log.Error("Preview UI crashed.", ex);
            Application.ExitThread();
        }, preview: true);
        ui.LastWindowClosed += Application.ExitThread;

        var notifier = new Notifier(n => Log.Info($"(preview: no tray icon for a balloon) {n.Title}"),
            ui.WriteToastIcon(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RibbonWin")));
        HotkeyParser.TryParse("Ctrl+Alt+S", out var taken, out _);

        // Where the tray would be: the bottom-right of the primary monitor's work area.
        var work = Monitors.All().First(m => m.IsPrimary).WorkArea;
        var anchor = new Drawing.Point(work.Right - 120, work.Bottom + 10);
        SynchronizationContext.Current!.Post(_ =>
        {
            ui.ShowSettings(null);
            ui.ToggleFlyout(anchor, null);
            notifier.Show(Notices.ShortcutsTaken([(HotkeyAction.StackLeft, taken)]));
        }, null);
        Application.Run();
    }
}

/// <summary>A stand-in for the tiler: fixed counts, a Paused flag, and log lines instead of window moves.</summary>
internal sealed class PreviewController : IUiController
{
    public bool Paused { get; private set; }
    public int WindowCount => 5;
    public int MonitorCount => 1;
    public bool StartWithWindows { get; set; }

    public event Action? PausedChanged;

    public void Pause() => SetPaused(true);
    public void Resume() => SetPaused(false);

    public void ApplyPreset(LayoutShape shape, Drawing.Point screenPoint) => Log.Info($"(preview) Layout {shape} at {screenPoint}.");
    public void BackToStrip(Drawing.Point screenPoint) => Log.Info($"(preview) Back to the strip at {screenPoint}.");

    public string? ShortcutText(HotkeyAction action)
    {
        var name = char.ToLowerInvariant(action.ToString()[0]) + action.ToString()[1..];
        return Settings.Defaults.Hotkeys.TryGetValue(name, out var text) && HotkeyParser.TryParse(text, out var key, out _)
            ? ShortcutRules.Display(key)
            : null;
    }

    public void Quit() => Application.ExitThread();
    public void OpenSettingsFile() => Log.Info("(preview) Open settings file.");
    public void ReloadSettings() => Log.Info("(preview) Reload settings.");

    private void SetPaused(bool paused)
    {
        if (Paused == paused) return;
        Paused = paused;
        PausedChanged?.Invoke();
    }
}
