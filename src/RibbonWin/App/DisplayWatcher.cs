using Microsoft.Win32;
using WinFormsTimer = System.Windows.Forms.Timer;

namespace RibbonWin.App;

/// <summary>
/// Collapses display, work-area and resume notifications into one <see cref="Changed"/> event, raised on the UI
/// thread once things have been quiet for <see cref="DebounceMs"/> (docking fires a burst of them).
/// </summary>
internal sealed class DisplayWatcher : IDisposable
{
    public const int DebounceMs = 1000;

    private readonly SynchronizationContext _uiContext;
    private readonly WinFormsTimer _timer = new() { Interval = DebounceMs };
    private bool _disposed;

    /// <summary>Raised on the UI thread after the burst settles.</summary>
    public event Action? Changed;

    /// <param name="uiContext">The UI thread's context; must be created on the UI thread (the timer belongs to it).</param>
    public DisplayWatcher(SynchronizationContext uiContext)
    {
        ArgumentNullException.ThrowIfNull(uiContext);
        _uiContext = uiContext;
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            Changed?.Invoke();
        };
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    /// <summary>True from the first notification until <see cref="Changed"/> fires: windows are being moved by Windows.</summary>
    public bool Settling => _timer.Enabled;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _timer.Dispose();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => Schedule();

    // Desktop covers work-area changes (taskbar moved, resized or auto-hide toggled).
    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.Desktop) Schedule();
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) Schedule();
    }

    /// <summary>SystemEvents may raise on its own thread, so the timer is always (re)started on the UI thread.</summary>
    private void Schedule() => _uiContext.Post(_ =>
    {
        if (_disposed) return;
        _timer.Stop();
        _timer.Start();
    }, null);
}
