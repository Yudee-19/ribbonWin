using System.Drawing.Imaging;
using RibbonWin.Ui.Preferences;
using RibbonWin.Ui.Welcome;
using RibbonWin.Win32;
using Drawing = System.Drawing;
using Wpf = System.Windows;

namespace RibbonWin.Ui;

/// <summary>
/// The WPF side of RibbonWin. WPF runs on the same STA thread as the tiler, pumped by the existing WinForms message
/// loop: the WPF <see cref="Wpf.Application"/> exists only for its resources, the Fluent theme
/// (<c>ThemeMode.System</c>: light/dark follow Windows live) and dispatcher exceptions, and never runs its own loop.
/// <c>ShutdownMode.OnExplicitShutdown</c>: closing any window never exits the app; only Quit does.
/// </summary>
internal sealed class UiHost : IDisposable
{
    /// <summary>A click on the tray icon this soon after the flyout closed by losing focus is the same click.</summary>
    private const long ReopenGuardMs = 400;

    private readonly IUiController _controller;
    private readonly bool _preview;
    private readonly UiStateFile _uiState;
    private readonly HashSet<Wpf.Window> _open = [];
    private TrayFlyout? _flyout;
    private long _flyoutClosedAt;
    private SettingsWindow? _settings;
    private WelcomeWindow? _welcome;
    private string? _toastIconPath;
    /// <summary>The color icon.png was last written in: it is rewritten only when the accent really changed.</summary>
    private System.Windows.Media.Color? _toastIconColor;
    private bool _disposed;

    public Theme Theme { get; }

    /// <summary>Raised when the last RibbonWin window closes (<c>--preview-ui</c> exits then).</summary>
    public event Action? LastWindowClosed;

    /// <param name="onCrash">The app's UI-thread crash path (restore windows, exit); WPF dispatcher exceptions go there.</param>
    /// <param name="uiState">ui-state.json (whether the welcome tour was seen).</param>
    /// <param name="preview">The flyout stays open when it loses focus, so it can be looked at.</param>
    /// <param name="forceLight"><c>--preview-ui --theme=</c> only: light or dark instead of following Windows.</param>
    public UiHost(IUiController controller, Action<Exception> onCrash, UiStateFile uiState, bool preview = false, bool? forceLight = null)
    {
        _controller = controller;
        _uiState = uiState;
        _preview = preview;
        var app = Wpf.Application.Current ?? new Wpf.Application();
        app.ShutdownMode = Wpf.ShutdownMode.OnExplicitShutdown;
        AccentPalette.ForceLight = forceLight;
#pragma warning disable WPF0001 // ThemeMode is marked experimental in .NET 9/10; it is the supported way to get Fluent.
        app.ThemeMode = forceLight switch { true => Wpf.ThemeMode.Light, false => Wpf.ThemeMode.Dark, _ => Wpf.ThemeMode.System };
#pragma warning restore WPF0001
        app.DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = true;
            NoteCrash();
            onCrash(e.Exception);
        };
        Theme = new Theme(app.Resources);
        // The Settings styles, app-wide: pages are built before they join a window, so their StaticResource lookups
        // must find these in the application's resources.
        app.Resources.MergedDictionaries.Add(new Wpf.ResourceDictionary
        {
            Source = new Uri("/RibbonWin;component/Ui/Controls/SettingsStyles.xaml", UriKind.Relative),
        });
    }

    /// <summary>Opens the flyout, or closes it when it is open (a second click on the tray icon).</summary>
    public void ToggleFlyout(Drawing.Point anchor, Drawing.Rectangle? iconRect)
    {
        if (_disposed) return;
        if (_flyout is not null)
        {
            _flyout.Close();
            return;
        }
        if (Environment.TickCount64 - _flyoutClosedAt < ReopenGuardMs) return;
        var flyout = new TrayFlyout(_controller, Theme, anchor, iconRect, ShowSettings, closeOnDeactivate: !_preview);
        _flyout = flyout;
        Track(flyout, () =>
        {
            _flyout = null;
            _flyoutClosedAt = Environment.TickCount64;
        });
        flyout.Open();
    }

    /// <summary>
    /// Opens (or brings forward) the Settings window at <paramref name="page"/> (a <see cref="SettingsPage"/> name such
    /// as "help", case-insensitive; null keeps the current page, Strip when new). The entry point for the tray, the
    /// flyout and a second launch.
    /// </summary>
    public void ShowSettings(string? page)
    {
        if (_disposed) return;
        if (_settings is null)
        {
            _settings = new SettingsWindow(_controller, Theme, ShowWelcome);
            Track(_settings, () => _settings = null);
            _settings.Show();
        }
        if (page is not null && Enum.TryParse<SettingsPage>(page, ignoreCase: true, out var p)) _settings.ShowPage(p);
        if (_settings.WindowState == Wpf.WindowState.Minimized) _settings.WindowState = Wpf.WindowState.Normal;
        _settings.Activate();
    }

    /// <summary>The welcome tour is open and is the foreground window (paused swipes send nothing then).</summary>
    public bool WelcomeIsForeground => _welcome?.IsActive == true;

    /// <summary>
    /// Opens the welcome tour (at startup until it was seen, and from Help › Show the welcome tour again), or brings it
    /// forward when it is open. False only after shutdown began.
    /// </summary>
    public bool ShowWelcome() => ShowWelcome(0);

    /// <param name="step">The step to open at (0–3): <c>--preview-ui welcome --step=</c>.</param>
    /// <param name="resumeOnEarlyClose">A true first run started paused: closing the tour early resumes tiling.</param>
    public bool ShowWelcome(int step, bool resumeOnEarlyClose = false)
    {
        if (_disposed) return false;
        if (_welcome is not null)
        {
            _welcome.BringForward();
            return true;
        }
        _welcome = new WelcomeWindow(_controller, Theme, _uiState, step, resumeOnEarlyClose);
        Track(_welcome, () => _welcome = null);
        _welcome.Open();
        return true;
    }

    /// <summary>
    /// RibbonWin is closing because of a crash: an open welcome tour closes without being marked seen (Quit still
    /// counts as seen). Call before the crash path disposes the UI.
    /// </summary>
    public void NoteCrash()
    {
        if (_welcome is not null) _welcome.ClosingForCrash = true;
    }

    /// <summary>
    /// The unpackaged toast icon: the glyph in the accent as a PNG, rewritten whenever the accent changes. Returns its
    /// path, or null when packaged (the package logo is used) or if it couldn't be written.
    /// </summary>
    public string? StartToastIcon(string dataDir)
    {
        if (AppInfo.IsPackaged) return null;
        _toastIconPath = WriteToastIcon(dataDir);
        if (_toastIconPath is not null) Theme.Changed += RewriteToastIcon;
        return _toastIconPath;
    }

    private void RewriteToastIcon()
    {
        if (_disposed || _toastIconPath is null || _toastIconColor == Theme.Palette.Accent) return;
        WriteToastIcon(Path.GetDirectoryName(_toastIconPath)!);
    }

    private string? WriteToastIcon(string dataDir)
    {
        try
        {
            Directory.CreateDirectory(dataDir);
            var path = Path.Combine(dataDir, "icon.png");
            var c = Theme.Palette.Accent;
            using var bitmap = Glyph.Draw(64, Drawing.Color.FromArgb(c.R, c.G, c.B));
            bitmap.Save(path, ImageFormat.Png);
            _toastIconColor = c;
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException)
        {
            Log.Error("Writing the toast icon failed.", ex);
            return null;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Theme.Changed -= RewriteToastIcon;
        // Quitting (or a crash) closes the tour: that is not the user closing it early, so it resumes nothing.
        if (_welcome is not null) _welcome.ClosingForQuit = true;
        foreach (var w in _open.ToList()) w.Close();
        Theme.Dispose();
    }

    private void Track(Wpf.Window window, Action onClosed)
    {
        _open.Add(window);
        window.Closed += (_, _) =>
        {
            _open.Remove(window);
            onClosed();
            if (_open.Count == 0 && !_disposed) LastWindowClosed?.Invoke();
        };
    }
}
