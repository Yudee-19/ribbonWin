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
    private Settings _settings;
    private bool _disposed;
    /// <summary>The Windows-swipes reminder was shown this run (at startup or on the first skipped swipe).</summary>
    private bool _swipeNoticeShown;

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

        _ui = new UiHost(this, onCrash);
        _tray = new TrayIcon(_ui.Theme, () =>
            (_controller.Paused, StatusText.Tooltip(_controller.Paused, _controller.TiledWindowCount, _controller.TiledMonitorCount)));
        _tray.Clicked += () => _ui.ToggleFlyout(Cursor.Position, _tray.IconRect());
        _tray.SettingsClicked += () => _ui.ShowSettings(null);
        _tray.PauseClicked += TogglePause;
        _tray.QuitClicked += Quit;
        _notifier = new Notifier(_tray.ShowBalloon, _ui.WriteToastIcon(Path.GetDirectoryName(settingsPath) ?? "."));
        _instance.ShowSettingsRequested += () => _ui.ShowSettings(null);

        if (settingsError is not null) _notifier.Show(Notices.SettingsUnreadable(settingsError, keepingPrevious: false));
        RegisterHotkeys(settings);
        if (ShouldShowSwipeNotice(settings)) NotifySwipes();
    }

    /// <summary>
    /// Adopts the existing windows, then turns gestures on once the message loop runs (the mouse hook needs it pumped).
    /// Separate from the constructor so crash handlers can reach the instance first.
    /// </summary>
    public void Start()
    {
        _controller.Start();
        _tray.Refresh();
        _context.Post(_ => { if (!_disposed) _gestures.Start(); }, null);
    }

    public void RestoreAll() => _controller.RestoreAll();

    /// <summary>Restores every window and stops tiling (events ignored, timers stopped); the UI then offers Resume.</summary>
    public void Pause() => _controller.Pause();

    // ---- IUiController ----

    public bool Paused => _controller.Paused;
    public int WindowCount => _controller.TiledWindowCount;
    public int MonitorCount => _controller.TiledMonitorCount;
    public event Action? PausedChanged;

    public void Resume() => _controller.Resume();

    public void ApplyPreset(LayoutShape shape, System.Drawing.Point screenPoint)
    {
        _controller.TrayPointer = screenPoint; // the layout acts on the monitor under it
        _controller.ApplyPreset(shape, fromTray: true);
    }

    public void BackToStrip(System.Drawing.Point screenPoint) => _controller.BackToStrip(_controller.StripAt(screenPoint));

    public string? ShortcutText(HotkeyAction action)
    {
        if (!_hotkeys.Registered.Contains(action)) return null;
        var text = _settings.Hotkeys.FirstOrDefault(h => string.Equals(h.Key, action.ToString(), StringComparison.OrdinalIgnoreCase)).Value;
        return text is not null && HotkeyParser.TryParse(text, out var key, out _) ? ShortcutRules.Display(key) : null;
    }

    public void Quit()
    {
        _controller.Pause();
        ExitThread();
    }

    public bool StartWithWindows
    {
        get => StartupShortcut.IsEnabled();
        set
        {
            try
            {
                StartupShortcut.Set(value);
            }
            catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException
                                           or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
            {
                Log.Error("Changing Start with Windows failed.", ex);
                _notifier.Show(Notices.StartWithWindowsFailed(ex.Message));
            }
        }
    }

    public void OpenSettingsFile()
    {
        try
        {
            if (!File.Exists(_settingsPath)) SettingsStore.Load(_settingsPath, _settings); // writes the defaults
            Process.Start(new ProcessStartInfo(_settingsPath) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            Log.Error($"Opening {_settingsPath} failed.", ex);
            _notifier.Show(new Notice("The settings file didn't open", $"{ex.Message} You can open it yourself: {_settingsPath}"));
        }
    }

    public void ReloadSettings()
    {
        var (settings, error) = SettingsStore.Load(_settingsPath, _settings);
        _settings = settings;
        _controller.ApplySettings(settings);
        _gestures.ApplySettings(settings);
        if (error is not null) _notifier.Show(Notices.SettingsUnreadable(error, keepingPrevious: true));
        RegisterHotkeys(settings);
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
            _disposed = true;
            _controller.PausedChanged -= OnPausedChanged;
            _gestures.Dispose();
            _controller.Dispose();
            _hotkeys.Dispose();
            _desktops.Dispose();
            _instance.Dispose();
            _ui.Dispose();
            _tray.Dispose();
        }
        base.Dispose(disposing);
    }

    private void OnPausedChanged()
    {
        _tray.Refresh();
        PausedChanged?.Invoke();
    }

    /// <summary>Registers the hotkeys and tells the user about any that can't be read or are taken.</summary>
    private void RegisterHotkeys(Settings settings)
    {
        var (ok, errors) = HotkeyParser.ParseAll(settings.Hotkeys);
        var taken = _hotkeys.Register(ok);
        if (errors.Count > 0) _notifier.Show(Notices.ShortcutsUnreadable(errors));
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
