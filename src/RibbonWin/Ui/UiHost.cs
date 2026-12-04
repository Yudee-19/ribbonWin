using System.Drawing.Imaging;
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
    private readonly HashSet<Wpf.Window> _open = [];
    private TrayFlyout? _flyout;
    private long _flyoutClosedAt;
    private SettingsPlaceholder? _settings;
    private bool _disposed;

    public Theme Theme { get; }

    /// <summary>Raised when the last RibbonWin window closes (<c>--preview-ui</c> exits then).</summary>
    public event Action? LastWindowClosed;

    /// <param name="onCrash">The app's UI-thread crash path (restore windows, exit); WPF dispatcher exceptions go there.</param>
    /// <param name="preview">The flyout stays open when it loses focus, so it can be looked at.</param>
    public UiHost(IUiController controller, Action<Exception> onCrash, bool preview = false)
    {
        _controller = controller;
        _preview = preview;
        var app = Wpf.Application.Current ?? new Wpf.Application();
        app.ShutdownMode = Wpf.ShutdownMode.OnExplicitShutdown;
#pragma warning disable WPF0001 // ThemeMode is marked experimental in .NET 9/10; it is the supported way to get Fluent.
        app.ThemeMode = Wpf.ThemeMode.System;
#pragma warning restore WPF0001
        app.DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = true;
            onCrash(e.Exception);
        };
        Theme = new Theme(app.Resources);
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
    /// Opens (or brings forward) the Settings window at <paramref name="page"/> ("help" for Help; null for the first
    /// page). The entry point for the tray, the flyout and a second launch. Task 3 puts the real window here.
    /// </summary>
    public void ShowSettings(string? page)
    {
        if (_disposed) return;
        if (_settings is null)
        {
            _settings = new SettingsPlaceholder(_controller, Theme);
            Track(_settings, () => _settings = null);
            _settings.Show();
        }
        _settings.ShowPage(page);
        if (_settings.WindowState == Wpf.WindowState.Minimized) _settings.WindowState = Wpf.WindowState.Normal;
        _settings.Activate();
    }

    /// <summary>
    /// Writes the glyph in the accent as a PNG (the unpackaged toast icon). Returns its path, or null if it couldn't.
    /// </summary>
    public string? WriteToastIcon(string dataDir)
    {
        try
        {
            Directory.CreateDirectory(dataDir);
            var path = Path.Combine(dataDir, "icon.png");
            var c = Theme.Palette.Accent;
            using var bitmap = Glyph.Draw(64, Drawing.Color.FromArgb(c.R, c.G, c.B));
            bitmap.Save(path, ImageFormat.Png);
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
