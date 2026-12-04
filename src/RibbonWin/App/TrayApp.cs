using System.Diagnostics;
using System.Runtime.InteropServices;
using RibbonWin.Core;
using RibbonWin.Core.Ui;
using RibbonWin.Ui;
using RibbonWin.Win32;

namespace RibbonWin.App;

/// <summary>
/// The running app: owns the controller, gestures, hotkeys, virtual-desktop watcher, the tray icon and the WPF UI
/// (<see cref="UiHost"/>), and is the <see cref="IUiController"/> the UI talks to.
/// </summary>
internal sealed class TrayApp : ApplicationContext, IUiController
{
    private readonly string _settingsPath;
    private readonly SynchronizationContext _context;
    private readonly VirtualDesktops _desktops;
    private readonly TilingController _controller;
    private readonly GestureController _gestures;
    private readonly HotkeyWindow _hotkeys = new();
    private readonly UiHost _ui;
    private readonly TrayIcon _tray;
    private readonly INotifier _notifier;
    private readonly SingleInstance _instance = new();
    private readonly UiStateFile _uiState;
    private Settings _settings;
    private bool _disposed;
    /// <summary>The Windows-swipes reminder was shown this run (at startup or on the first skipped swipe).</summary>
    private bool _swipeNoticeShown;
    /// <summary>A shortcut is being recorded in Settings: no hotkey is registered meanwhile.</summary>
    private bool _hotkeysSuspended;
    /// <summary>The registered actions when recording started: what "active" means while suspended.</summary>
    private HashSet<HotkeyAction> _activeBeforeSuspend = [];
    /// <summary>"Your change couldn't be saved" was notified this run (Settings repeats it inline on each row).</summary>
    private bool _notSavedNotified;

    /// <param name="settingsError">An error from loading settings at startup, shown as a notification.</param>
    /// <param name="onCrash">The UI-thread crash path; WPF dispatcher exceptions are routed to it.</param>
    public TrayApp(Settings settings, string settingsPath, string statePath, string? settingsError, Action<Exception> onCrash)
    {
        _settings = settings;
        _settingsPath = settingsPath;
        // Requires the UI thread's WindowsFormsSynchronizationContext (installed in Program.Main).
        _context = SynchronizationContext.Current
            ?? throw new InvalidOperationException("TrayApp must be created on the UI thread.");
        _desktops = new VirtualDesktops(_context);
        _controller = new TilingController(settings, _desktops, statePath);
        _gestures = new GestureController(_controller, settings, _context);
        _hotkeys.Pressed += _controller.OnHotkey;
        _gestures.WindowsSwipesConflict += OnWindowsSwipesConflict;
        _controller.PausedChanged += OnPausedChanged;
        _controller.CountsChanged += OnCountsChanged;

        // ui-state.json sits next to settings.json; Reset all settings never touches it (decision 5).
        _uiState = new UiStateFile(Path.Combine(Path.GetDirectoryName(settingsPath) ?? ".", "ui-state.json"));
        _ui = new UiHost(this, onCrash, _uiState);
        _tray = new TrayIcon(_ui.Theme, () =>
            (_controller.Paused, StatusText.Tooltip(_controller.Paused, _controller.TiledWindowCount, _controller.TiledMonitorCount)));
        _tray.Clicked += () => _ui.ToggleFlyout(Cursor.Position, _tray.IconRect());
        _tray.SettingsClicked += () => _ui.ShowSettings(null);
        _tray.PauseClicked += TogglePause;
        _tray.QuitClicked += Quit;
        _notifier = new Notifier(_tray.ShowBalloon, _ui.StartToastIcon(Path.GetDirectoryName(settingsPath) ?? "."));
        _instance.ShowSettingsRequested += () => _ui.ShowSettings(null);

        if (settingsError is not null)
        {
            Log.Error($"Loading settings: {settingsError}");
            _notifier.Show(Notices.SettingsUnreadable(settingsError, keepingPrevious: false));
        }
        NotifyHotkeyProblems(settings, RegisterHotkeys(settings));
        // The tour's swipes step covers this on a first run (a swipe skipped later still reminds once).
        if (_uiState.TourSeen && ShouldShowSwipeNotice(settings)) NotifySwipes();
    }

    /// <summary>
    /// Adopts the existing windows, then turns gestures on once the message loop runs (the mouse hook needs it pumped)
    /// and, until it has been seen, opens the welcome tour: tiling has started and the tray icon exists by then.
    /// Separate from the constructor so crash handlers can reach the instance first.
    /// </summary>
    public void Start()
    {
        _controller.Start();
        _tray.Refresh();
        _context.Post(_ =>
        {
            if (_disposed) return;
            _gestures.Start();
            if (!_uiState.TourSeen) _ui.ShowWelcome();
        }, null);
    }

    public void RestoreAll() => _controller.RestoreAll();

    /// <summary>The UI-thread crash path is about to exit: windows closed now are closed by the crash, not the user.</summary>
    public void NoteCrash() => _ui.NoteCrash();

    /// <summary>Restores every window and stops tiling (events ignored, timers stopped); the UI then offers Resume.</summary>
    public void Pause() => _controller.Pause();

    // ---- IUiController ----

    public bool Paused => _controller.Paused;
    public int WindowCount => _controller.TiledWindowCount;
    public int MonitorCount => _controller.TiledMonitorCount;
    public event Action? PausedChanged;
    public event Action? StatusChanged;
    public event Action? SettingsChanged;
    public Settings Settings => _settings;

    public void Resume() => _controller.Resume();

    public void ApplyPreset(LayoutShape shape, System.Drawing.Point screenPoint)
    {
        _controller.TrayPointer = screenPoint; // the layout acts on the monitor under it
        _controller.ApplyPreset(shape, fromTray: true);
    }

    public void BackToStrip(System.Drawing.Point screenPoint) => _controller.BackToStrip(_controller.StripAt(screenPoint));

    public string? ShortcutText(HotkeyAction action)
    {
        if (!IsShortcutActive(action)) return null;
        var text = _settings.Hotkeys.FirstOrDefault(h => string.Equals(h.Key, action.ToString(), StringComparison.OrdinalIgnoreCase)).Value;
        return text is not null && HotkeyParser.TryParse(text, out var key, out _) ? ShortcutRules.Display(key) : null;
    }

    public void Quit()
    {
        _controller.Pause();
        ExitThread();
    }

    /// <summary>The tour and Settings both change it here (<see cref="StartupRegistration"/>: packaged or not).</summary>
    public bool StartWithWindows
    {
        get => StartupRegistration.IsEnabled();
        set
        {
            try
            {
                // Windows may decide instead (Task Manager, policy): the notice says where.
                if (StartupRegistration.Set(value) is { } notice) _notifier.Show(notice);
            }
            catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException
                                           or InvalidOperationException or TimeoutException
                                           or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
            {
                Log.Error("Changing Start with Windows failed.", ex);
                _notifier.Show(Notices.StartWithWindowsFailed(ex.Message));
            }
        }
    }

    public void OpenSettingsFile()
    {
        // Packaged, Notepad can't see the app's redirected %APPDATA%: open the file where Windows really keeps it.
        string path = _settingsPath;
        try
        {
            if (!File.Exists(_settingsPath)) SettingsStore.Load(_settingsPath, _settings); // writes the defaults
            path = AppInfo.RealPath(_settingsPath);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            Log.Error($"Opening {path} failed.", ex);
            _notifier.Show(Notices.SettingsFileDidNotOpen(path));
        }
    }

    public void ReloadSettings()
    {
        var (settings, error) = SettingsStore.Load(_settingsPath, _settings);
        if (error is not null)
        {
            Log.Error($"Reloading settings: {error}");
            _notifier.Show(Notices.SettingsUnreadable(error, keepingPrevious: true));
        }
        NotifyHotkeyProblems(settings, Apply(settings));
    }

    public SaveResult SaveSettings(Settings settings)
    {
        if (_disposed) return new(false, []);
        bool saved = true;
        try
        {
            SettingsStore.Save(_settingsPath, settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            saved = false;
            Log.Error($"Saving {_settingsPath} failed.", ex);
            if (!_notSavedNotified)
                _notifier.Show(Notices.SettingsNotSaved(AppInfo.RealPath(Path.GetDirectoryName(_settingsPath) ?? _settingsPath)));
            _notSavedNotified = true;
        }
        // Settings shows taken shortcuts on its Shortcuts page, so no notification here.
        return new(saved, Apply(settings));
    }

    public bool IsShortcutActive(HotkeyAction action) =>
        _hotkeysSuspended ? _activeBeforeSuspend.Contains(action) : _hotkeys.Registered.Contains(action);

    public void SuspendHotkeys(bool suspended)
    {
        if (_disposed || _hotkeysSuspended == suspended) return;
        if (suspended) _activeBeforeSuspend = [.. _hotkeys.Registered];
        _hotkeysSuspended = suspended;
        if (suspended) _hotkeys.UnregisterAll();
        else RegisterHotkeys(_settings);
    }

    public ReadinessState GestureReadiness() => AppInfo.GestureReadiness();

    public void OpenTouchpadSettings() => AppInfo.OpenTouchpadSettings();

    public IReadOnlyList<AppWindow> AppWindows() => _controller.AppWindows();

    public string DiagnosticInfo() => AppInfo.DiagnosticInfo(_settings);

    public void ShowNotice(Notice notice)
    {
        if (!_disposed) _notifier.Show(notice);
    }

    // ----

    protected override void ExitThreadCore()
    {
        _ui.Dispose();
        _tray.Dispose();
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            // The UI first, while everything is live: closing Settings saves a change still waiting.
            _ui.Dispose();
            _disposed = true;
            _controller.PausedChanged -= OnPausedChanged;
            _controller.CountsChanged -= OnCountsChanged;
            _gestures.Dispose();
            _controller.Dispose();
            _hotkeys.Dispose();
            _desktops.Dispose();
            _instance.Dispose();
            _tray.Dispose();
        }
        base.Dispose(disposing);
    }

    private void OnPausedChanged()
    {
        _tray.Refresh();
        PausedChanged?.Invoke();
        StatusChanged?.Invoke();
    }

    private void OnCountsChanged()
    {
        _tray.Refresh();
        StatusChanged?.Invoke();
    }

    /// <summary>
    /// The one apply path, for a reload and for every change made in Settings: the tiler, gestures, then the hotkeys.
    /// Returns the shortcuts Windows refused.
    /// </summary>
    private IReadOnlyList<(HotkeyAction Action, Hotkey Key)> Apply(Settings settings)
    {
        _settings = settings;
        _controller.ApplySettings(settings);
        _gestures.ApplySettings(settings);
        var taken = RegisterHotkeys(settings);
        SettingsChanged?.Invoke();
        return taken;
    }

    /// <summary>Registers the hotkeys (none while suspended for recording). Returns the ones Windows refused.</summary>
    private IReadOnlyList<(HotkeyAction Action, Hotkey Key)> RegisterHotkeys(Settings settings)
    {
        if (_hotkeysSuspended) return [];
        return _hotkeys.Register(HotkeyParser.ParseAll(settings.Hotkeys).Ok);
    }

    /// <summary>Tells the user about shortcuts that can't be read or are taken (startup and reload).</summary>
    private void NotifyHotkeyProblems(Settings settings, IReadOnlyList<(HotkeyAction Action, Hotkey Key)> taken)
    {
        var unreadable = HotkeyParser.Unreadable(settings.Hotkeys);
        if (unreadable.Count > 0)
        {
            Log.Error("Unreadable shortcuts: " + string.Join("; ", HotkeyParser.ParseAll(settings.Hotkeys).Errors));
            _notifier.Show(Notices.ShortcutsUnreadable(unreadable));
        }
        if (taken.Count > 0) _notifier.Show(Notices.ShortcutsTaken(taken));
    }

    private void TogglePause()
    {
        if (_controller.Paused) _controller.Resume(); else _controller.Pause();
    }

    /// <summary>
    /// Windows' own three-finger swipes would fire alongside ours. Only worth saying with gestures on and a touchpad
    /// present (the registry value is missing, meaning on, on machines that never had one).
    /// </summary>
    private static bool ShouldShowSwipeNotice(Settings settings) =>
        settings.Gestures && KeySender.WindowsThreeFingerSwipesEnabled() && TouchpadReader.IsPresent();

    /// <summary>A swipe was skipped because Windows' own swipes are on: remind once, unless startup already did.</summary>
    private void OnWindowsSwipesConflict()
    {
        if (_disposed || _swipeNoticeShown) return;
        NotifySwipes();
    }

    /// <summary>Once per run (toasts stack; the balloon fallback queues, so none replaces another).</summary>
    private void NotifySwipes()
    {
        _swipeNoticeShown = true;
        _notifier.Show(Notices.WindowsSwipesOn);
    }
}
