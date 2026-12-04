using RibbonWin.Core;
using RibbonWin.Core.Ui;
using RibbonWin.Win32;
using Drawing = System.Drawing;

namespace RibbonWin.Ui;

/// <summary>
/// <c>RibbonWin.exe --preview-ui</c>: opens the flyout and Settings against <see cref="PreviewController"/>, shows a
/// sample notification, and exits when the windows are closed. Moves no windows, installs no hooks or hotkeys, takes
/// no single-instance mutex, adds no tray icon and writes no settings file.
/// <list type="bullet">
/// <item><c>--page=NAME</c> opens only Settings, at that page (strip, shortcuts, gestures, layouts, apps, help).</item>
/// <item><c>welcome</c> opens only the welcome tour (as on a true first run: paused until Start tiling, or closing it,
/// resumes; "tour seen" is kept in memory). With it,
/// <c>--step=1..4</c> opens at that step, and <c>--readiness=ready|swipes|none</c> stands in for the touchpad check
/// (with <c>swipes</c>, Open touchpad settings acts as if the user turned Windows' swipes off).</item>
/// <item><c>--theme=light|dark</c> forces light or dark instead of following Windows (for screenshots of both).</item>
/// <item><c>--custom</c> starts from values the controls can't show (they read "Custom (...)").</item>
/// <item><c>--readonly</c> makes every save fail, as if settings.json couldn't be written.</item>
/// </list>
/// </summary>
internal static class PreviewUi
{
    public static void Run(string[] args)
    {
        string? Arg(string name) => args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase))?[(name.Length + 1)..];
        var page = Arg("--page");
        bool? forceLight = Arg("--theme")?.ToLowerInvariant() switch { "light" => true, "dark" => false, _ => null };
        bool custom = args.Contains("--custom", StringComparer.OrdinalIgnoreCase);
        bool readOnly = args.Contains("--readonly", StringComparer.OrdinalIgnoreCase);
        bool welcome = args.Contains("welcome", StringComparer.OrdinalIgnoreCase);
        int step = int.TryParse(Arg("--step"), out var s) ? s - 1 : 0;
        ReadinessState? readiness = Arg("--readiness")?.ToLowerInvariant() switch
        {
            "ready" => ReadinessState.Ready,
            "swipes" => ReadinessState.WindowsSwipesOn,
            "none" => ReadinessState.NoTouchpad,
            _ => null,
        };

        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        var controller = new PreviewController(custom, readOnly) { ForcedReadiness = readiness };
        // The tour opens as on a true first run, which starts paused (closing it early resumes).
        if (welcome) controller.Pause();
        using var ui = new UiHost(controller, ex =>
        {
            Log.Error("Preview UI crashed.", ex);
            Application.ExitThread();
        }, new UiStateFile(null, firstRun: true), preview: true, forceLight: forceLight);
        ui.LastWindowClosed += Application.ExitThread;

        if (welcome)
        {
            SynchronizationContext.Current!.Post(_ => ui.ShowWelcome(step, resumeOnEarlyClose: true), null);
            Application.Run();
            return;
        }

        if (page is not null)
        {
            SynchronizationContext.Current!.Post(_ => ui.ShowSettings(page), null);
            Application.Run();
            return;
        }

        var notifier = new Notifier(n => Log.Info($"(preview: no tray icon for a balloon) {n.Title}"), ui.StartToastIcon(AppInfo.DataDir));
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

/// <summary>
/// A stand-in for the tiler: fixed counts, a Paused flag, settings kept in memory (never written), a sample app list,
/// and log lines instead of window moves. Ctrl + Alt + T acts as taken by another app, to show that path.
/// </summary>
internal sealed class PreviewController : IUiController
{
    private static readonly Hotkey TakenByAnotherApp = new(KeyModifiers.Ctrl | KeyModifiers.Alt, 'T');
    private readonly HashSet<HotkeyAction> _registered = [];
    private HashSet<HotkeyAction> _activeBeforeSuspend = [];
    private readonly bool _readOnly;
    private bool _suspended;

    public PreviewController(bool custom, bool readOnly)
    {
        _readOnly = readOnly;
        var s = Settings.Defaults with { Ignore = [.. Settings.Defaults.Ignore, "Spotify"] };
        if (custom) s = s with { Gap = 40, DefaultWidth = 0.4, WidthSteps = [1.0 / 3, 0.5, 0.6, 1.0], GestureSensitivity = 0.4 };
        Settings = s;
        Register();
    }

    public bool Paused { get; private set; }
    public int WindowCount => Paused ? 0 : 5;
    public int MonitorCount => Paused ? 0 : 1;
    public bool StartWithWindows
    {
        get => _startWithWindows;
        set
        {
            _startWithWindows = value;
            Log.Info($"(preview) Start with Windows: {value}.");
        }
    }
    private bool _startWithWindows;
    public event Action? StartWithWindowsChanged;
    public void RefreshStartWithWindows() => StartWithWindowsChanged?.Invoke();
    public Settings Settings { get; private set; }

    /// <summary><c>--readiness=</c>: the touchpad check's answer, instead of this PC's.</summary>
    public ReadinessState? ForcedReadiness { get; set; }

    public event Action? PausedChanged;
    public event Action? StatusChanged;
    public event Action? SettingsChanged;

    public void Pause()
    {
        Log.Info("(preview) Pause.");
        SetPaused(true);
    }

    public void Resume()
    {
        Log.Info("(preview) Resume.");
        SetPaused(false);
    }

    public void ApplyPreset(LayoutShape shape, Drawing.Point screenPoint) => Log.Info($"(preview) Layout {shape} at {screenPoint}.");
    public void BackToStrip(Drawing.Point screenPoint) => Log.Info($"(preview) Back to the strip at {screenPoint}.");

    public string? ShortcutText(HotkeyAction action)
    {
        if (!IsShortcutActive(action)) return null;
        var text = Settings.Hotkeys.FirstOrDefault(h => string.Equals(h.Key, action.ToString(), StringComparison.OrdinalIgnoreCase)).Value;
        return text is not null && HotkeyParser.TryParse(text, out var key, out _) ? ShortcutRules.Display(key) : null;
    }

    public void Quit() => Application.ExitThread();
    public void OpenSettingsFile() => Log.Info("(preview) Open settings file.");
    public void ReloadSettings() => Log.Info("(preview) Reload settings.");

    public SaveResult SaveSettings(Settings settings)
    {
        Log.Info(_readOnly ? "(preview) Settings applied; saving \"failed\" (--readonly)." : "(preview) Settings saved (in memory only).");
        Settings = settings;
        var taken = Register();
        SettingsChanged?.Invoke();
        return new(!_readOnly, taken);
    }

    public bool IsShortcutActive(HotkeyAction action) =>
        _suspended ? _activeBeforeSuspend.Contains(action) : _registered.Contains(action);

    public void SuspendHotkeys(bool suspended)
    {
        if (_suspended == suspended) return;
        if (suspended) _activeBeforeSuspend = [.. _registered];
        _suspended = suspended;
        if (suspended) _registered.Clear(); else Register();
    }

    public ReadinessState GestureReadiness() => ForcedReadiness ?? AppInfo.GestureReadiness();

    public void OpenTouchpadSettings()
    {
        Log.Info("(preview) Open touchpad settings.");
        if (ForcedReadiness == ReadinessState.WindowsSwipesOn) ForcedReadiness = ReadinessState.Ready; // as if fixed there
    }

    public void ShowNotice(Notice notice) => Log.Info($"(preview) Notice: {notice.Title} / {notice.Body}");

    public IReadOnlyList<AppWindow> AppWindows()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return
        [
            new("chrome", null, CantTileReason.None), new("chrome", null, CantTileReason.None), new("chrome", null, CantTileReason.None),
            new("Code", null, CantTileReason.None),
            new("explorer", Path.Combine(windows, "explorer.exe"), CantTileReason.None),
            new("explorer", Path.Combine(windows, "explorer.exe"), CantTileReason.None),
            new("notepad", Path.Combine(windows, "System32", "notepad.exe"), CantTileReason.None),
            new("CalculatorApp", null, CantTileReason.FixedSize),
            new("Taskmgr", Path.Combine(windows, "System32", "Taskmgr.exe"), CantTileReason.Admin),
        ];
    }

    public string DiagnosticInfo() => AppInfo.DiagnosticInfo(Settings);

    /// <summary>Like HotkeyWindow.Register: the parsed shortcuts, except the one "another app" holds.</summary>
    private List<(HotkeyAction Action, Hotkey Key)> Register()
    {
        _registered.Clear();
        var taken = new List<(HotkeyAction, Hotkey)>();
        if (_suspended) return taken;
        foreach (var (action, key) in HotkeyParser.ParseAll(Settings.Hotkeys).Ok)
        {
            if (key == TakenByAnotherApp) taken.Add((action, key));
            else _registered.Add(action);
        }
        return taken;
    }

    private void SetPaused(bool paused)
    {
        if (Paused == paused) return;
        Paused = paused;
        PausedChanged?.Invoke();
        StatusChanged?.Invoke();
    }
}
