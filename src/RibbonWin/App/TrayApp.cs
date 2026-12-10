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
    private readonly string _statePath;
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
    /// <summary>
    /// The actions whose shortcut Windows accepted at the last full registration: what "active" means in Settings and
    /// the flyout. Unchanged while recording suspends the hotkeys, and while a pause frees all but togglePause.
    /// </summary>
    private HashSet<HotkeyAction> _activeShortcuts = [];
    /// <summary>"Your change couldn't be saved" was notified this run (Settings repeats it inline on each row).</summary>
    private bool _notSavedNotified;

    /// <summary>Start with Windows as last read (off the UI thread, see <see cref="RefreshStartWithWindows"/>).</summary>
    private bool _startWithWindows;
    /// <summary>Bumped by every change and read, so a read that finishes after a newer one is dropped.</summary>
    private int _startWithWindowsSeq;

    /// <param name="load">Loading settings at startup: an error, a backup of a bad file and moved shortcuts are notified.</param>
    /// <param name="firstRun">A true first run (<see cref="WelcomeTour.IsFirstRun"/>): starts paused, with the tour.</param>
    /// <param name="onCrash">The UI-thread crash path; WPF dispatcher exceptions are routed to it.</param>
    public TrayApp(SettingsLoad load, string settingsPath, string statePath, bool firstRun, Action<Exception> onCrash)
    {
        var settings = load.Settings;
        _settings = settings;
        _settingsPath = settingsPath;
        _statePath = statePath;
        // Requires the UI thread's WindowsFormsSynchronizationContext (installed in Program.Main).
        _context = SynchronizationContext.Current
            ?? throw new InvalidOperationException("TrayApp must be created on the UI thread.");
        _desktops = new VirtualDesktops(_context);
        _controller = new TilingController(settings, _desktops, statePath);
        _gestures = new GestureController(_controller, settings, _context);
        _hotkeys.Pressed += OnHotkey;
        _gestures.WindowsSwipesConflict += OnWindowsSwipesConflict;
        _controller.PausedChanged += OnPausedChanged;
        _controller.CountsChanged += OnCountsChanged;

        // ui-state.json sits next to settings.json; Reset all settings never touches it (decision 5).
        _uiState = new UiStateFile(Path.Combine(Path.GetDirectoryName(settingsPath) ?? ".", "ui-state.json"), firstRun);
        _ui = new UiHost(this, onCrash, _uiState);
        _gestures.SuppressPausedSwipes = () => _ui.WelcomeIsForeground;
        _tray = new TrayIcon(_ui.Theme, () =>
            (_controller.Paused, StatusText.Tooltip(_controller.Paused, _controller.TiledWindowCount, _controller.TiledMonitorCount)));
        _tray.Clicked += () => _ui.ToggleFlyout(Cursor.Position, _tray.IconRect());
        _tray.SettingsClicked += () => _ui.ShowSettings(null);
        _tray.PauseClicked += TogglePause;
        _tray.QuitClicked += Quit;
        _notifier = new Notifier(_tray.ShowBalloon, _ui.StartToastIcon(Path.GetDirectoryName(settingsPath) ?? "."));
        _instance.ShowSettingsRequested += () => _ui.ShowSettings(null);

        if (load.Error is not null)
        {
            Log.Error($"Loading settings: {load.Error}" + (load.BackupPath is { } b ? $" (copied to {b})" : ""));
            _notifier.Show(Notices.SettingsUnreadable(load.Error, keepingPrevious: false, Path.GetFileName(load.BackupPath)));
        }
        if (load.Moved.Count > 0)
        {
            Log.Info("Settings migrated; moved shortcuts: " + string.Join(", ", load.Moved.Select(m => $"{m.Action} {HotkeyParser.Format(m.From)} -> {HotkeyParser.Format(m.To)}")));
            _notifier.Show(Notices.ShortcutsMoved(load.Moved));
        }
        NotifyHotkeyProblems(settings, RegisterHotkeys(settings));
        // The tour's swipes step covers this on a first run (a swipe skipped later still reminds once).
        if (_uiState.TourSeen && ShouldShowSwipeNotice(settings)) NotifySwipes();
    }

    /// <summary>
    /// Adopts the existing windows (a true first run starts paused instead, decision 1; so does a user who had paused,
    /// <see cref="PauseMemory"/>), then turns gestures on once the message loop runs (the mouse hook needs it pumped)
    /// and, until it has been seen, opens the welcome tour; the tray icon exists by then.
    /// Separate from the constructor so crash handlers can reach the instance first.
    /// </summary>
    public void Start()
    {
        // A true first run starts paused and the tour decides (Start tiling, or closing it early, resumes). Not when a
        // crash state file exists: adopting it is how windows parked by a crash come back. A user who paused stays
        // paused (a crash state file's windows are put back first).
        var mode = PauseMemory.Decide(_uiState.IsFirstRun, _uiState.Paused, File.Exists(_statePath));
        bool startPaused = mode == StartupMode.FirstRunPaused;
        _controller.Start(mode);
        _tray.Refresh();
        RefreshStartWithWindows();
        if (AppInfo.IsPackaged) RemoveOldStartupShortcut();
        _context.Post(_ =>
        {
            if (_disposed) return;
            _gestures.Start();
            if (!_uiState.TourSeen) _ui.ShowWelcome(0, resumeOnEarlyClose: startPaused);
        }, null);
    }

    /// <summary>
    /// Packaged: a Startup-folder shortcut left by a built-from-source RibbonWin would start a second copy at sign-in
    /// (and that copy opens this one's Settings). The startup task replaces it, so it is removed.
    /// </summary>
    private static void RemoveOldStartupShortcut()
    {
        try
        {
            if (StartupShortcut.RemoveIfOld(Environment.ProcessPath ?? "") is { } target)
                Log.Info($"Removed the old Startup-folder shortcut to {target} (the packaged app uses its startup task).");
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or InvalidOperationException
                                       or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            Log.Error("Checking the old Startup-folder shortcut failed.", ex);
        }
    }

    public void RestoreAll() => _controller.RestoreAll();

    /// <summary>The UI-thread crash path is about to exit: windows closed now are closed by the crash, not the user.</summary>
    public void NoteCrash() => _ui.NoteCrash();

    /// <summary>
    /// The exit paths (UI-thread crash, logoff): restores every window and stops tiling, without remembering a pause, so
    /// the next start tiles as the user left it.
    /// </summary>
    public void PauseForExit() => _controller.Pause();

    /// <summary>
    /// The user pauses (tray, Settings, the tour): restores every window and stops tiling (events ignored, timers
    /// stopped), and remembers it, so RibbonWin starts paused until the user resumes.
    /// </summary>
    public void Pause()
    {
        // Saved whatever happens, as the controller really is (a failure part-way may leave it either way).
        try { _controller.Pause(); }
        finally { RememberPause(); }
    }

    // ---- IUiController ----

    public bool Paused => _controller.Paused;
    public int WindowCount => _controller.TiledWindowCount;
    public int MonitorCount => _controller.TiledMonitorCount;
    public event Action? PausedChanged;
    public event Action? StatusChanged;
    public event Action? SettingsChanged;
    public Settings Settings => _settings;

    /// <summary>The user resumes (tray, Settings, the tour): the next start tiles too.</summary>
    public void Resume()
    {
        // Saved whatever happens: if adopting the windows throws, Paused is already false, and the next start tiles.
        try { _controller.Resume(); }
        finally { RememberPause(); }
    }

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
        // Puts the windows back without remembering a pause: tiling on now means tiling on at the next start.
        _controller.Pause();
        ExitThread();
    }

    /// <summary>
    /// The tour and Settings both change it here (<see cref="StartupRegistration"/>: packaged or not). Reading gives the
    /// last state read off the UI thread (packaged, asking Windows can take seconds); <see cref="RefreshStartWithWindows"/>
    /// reads it again.
    /// </summary>
    public bool StartWithWindows
    {
        get => _startWithWindows;
        set
        {
            _startWithWindowsSeq++;
            try
            {
                // Windows may decide instead (Task Manager, policy): the notice says where.
                if (StartupRegistration.Set(value) is { } notice) _notifier.Show(notice);
                else SetStartWithWindowsCache(value);
            }
            catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException
                                           or InvalidOperationException or TimeoutException
                                           or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
            {
                Log.Error("Changing Start with Windows failed.", ex);
                _notifier.Show(Notices.StartWithWindowsFailed(ex.Message));
            }
            RefreshStartWithWindows(); // the real state, whatever Windows decided
        }
    }

    public event Action? StartWithWindowsChanged;

    /// <summary>
    /// Reads Start with Windows on a worker thread and raises <see cref="StartWithWindowsChanged"/> back on the UI thread
    /// when it differs. Called at startup, when Settings › Strip is shown or Settings activated, the tour opens, and
    /// after a change; never from status refreshes.
    /// </summary>
    public async void RefreshStartWithWindows()
    {
        if (_disposed) return;
        int seq = ++_startWithWindowsSeq;
        bool on;
        try
        {
            on = await Task.Run(StartupRegistration.IsEnabled);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Reading Start with Windows failed.", ex);
            return;
        }
        if (_disposed || seq != _startWithWindowsSeq) return; // a newer change or read wins
        SetStartWithWindowsCache(on);
    }

    private void SetStartWithWindowsCache(bool on)
    {
        if (on == _startWithWindows) return;
        _startWithWindows = on;
        StartWithWindowsChanged?.Invoke();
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
        // A file that can't be used is copied to settings.bad.json first: the next change made in Settings rewrites it.
        var load = SettingsStore.LoadDetailed(_settingsPath, _settings, backUpBadFile: true);
        if (load.Error is not null)
        {
            Log.Error($"Reloading settings: {load.Error}" + (load.BackupPath is { } b ? $" (copied to {b})" : ""));
            _notifier.Show(Notices.SettingsUnreadable(load.Error, keepingPrevious: true, Path.GetFileName(load.BackupPath)));
        }
        if (load.Moved.Count > 0) _notifier.Show(Notices.ShortcutsMoved(load.Moved));
        NotifyHotkeyProblems(load.Settings, Apply(load.Settings));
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

    public bool IsShortcutActive(HotkeyAction action) => _activeShortcuts.Contains(action);

    public void SuspendHotkeys(bool suspended)
    {
        if (_disposed || _hotkeysSuspended == suspended) return;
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
        if (!_disposed && !_hotkeysSuspended)
        {
            if (_controller.Paused) FreeShortcutsWhilePaused();
            else
            {
                // Back from a pause: an app may have taken one of the freed shortcuts meanwhile.
                var before = _activeShortcuts;
                var lost = RegisterHotkeys(_settings).Where(t => before.Contains(t.Action)).ToList();
                if (lost.Count > 0) _notifier.Show(Notices.ShortcutsTaken(lost));
            }
        }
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

    /// <summary>
    /// The one registration path. Registers every hotkey (none while suspended for recording), so the ones Windows
    /// refuses are known; while paused, all but togglePause are then let go again. Returns the ones Windows refused.
    /// </summary>
    private IReadOnlyList<(HotkeyAction Action, Hotkey Key)> RegisterHotkeys(Settings settings)
    {
        if (_hotkeysSuspended) return [];
        var taken = _hotkeys.Register(HotkeyParser.ParseAll(settings.Hotkeys).Ok);
        _activeShortcuts = [.. _hotkeys.Registered];
        if (_controller.Paused) FreeShortcutsWhilePaused();
        return taken;
    }

    /// <summary>
    /// While paused, other apps get RibbonWin's shortcuts back: only togglePause stays registered (nothing, if it has
    /// no shortcut; the tray and Settings still resume).
    /// </summary>
    private void FreeShortcutsWhilePaused() => _hotkeys.KeepOnly(HotkeyAction.TogglePause);

    /// <summary>
    /// Tells the user about shortcuts that can't be read or are taken, and about Ctrl + Alt shortcuts that type a
    /// character on their keyboard (AltGr; once per clash, remembered in ui-state.json) at startup and on reload.
    /// </summary>
    private void NotifyHotkeyProblems(Settings settings, IReadOnlyList<(HotkeyAction Action, Hotkey Key)> taken)
    {
        var registered = HotkeyParser.ParseAll(settings.Hotkeys).Ok
            .Where(kv => !taken.Any(t => t.Action == kv.Key))
            .ToDictionary(kv => kv.Key, kv => kv.Value);
        var altGr = ShortcutRules.AltGrClashes(registered, KeyboardLayout.TypedBy);
        var ids = altGr.Select(c => ShortcutRules.AltGrId(c.Key, c.Typed)).ToArray();
        if (ShortcutRules.HasNewAltGrClash(ids, _uiState.AltGrNoticed))
        {
            Log.Info("Shortcuts that type a character on this keyboard: " + string.Join(", ", ids));
            _notifier.Show(Notices.AltGrShortcuts(altGr));
        }
        _uiState.SetAltGrNoticed(ids);

        var unreadable = HotkeyParser.Unreadable(settings.Hotkeys);
        if (unreadable.Count > 0)
        {
            Log.Error("Unreadable shortcuts: " + string.Join("; ", HotkeyParser.ParseAll(settings.Hotkeys).Errors));
            _notifier.Show(Notices.ShortcutsUnreadable(unreadable));
        }
        if (taken.Count > 0) _notifier.Show(Notices.ShortcutsTaken(taken));
    }

    /// <summary>The tray menu's Pause / Resume and the togglePause shortcut: the user's own, so remembered.</summary>
    private void TogglePause()
    {
        if (_controller.Paused) Resume(); else Pause();
    }

    private void OnHotkey(HotkeyAction action)
    {
        if (action == HotkeyAction.TogglePause) TogglePause();
        else _controller.OnHotkey(action);
    }

    /// <summary>Saves the user's pause / resume to ui-state.json (<see cref="PauseMemory"/>), only when it changed.</summary>
    private void RememberPause()
    {
        if (!_disposed) _uiState.SetPaused(_controller.Paused);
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
