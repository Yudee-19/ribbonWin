using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using RibbonWin.Core.Ui;
using RibbonWin.Win32;

namespace RibbonWin.Ui;

/// <summary>
/// The notification-area icon: the strip glyph tinted with the Windows accent (grey while paused, redrawn when the
/// accent or taskbar mode changes), the status tooltip, left-click for the flyout and the short right-click menu.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const int BalloonMs = 5000;
    private const int MaxBalloonText = 255;

    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly Theme _theme;
    private readonly Func<(bool Paused, string Tooltip)> _status;
    private readonly Queue<Notice> _balloons = new();
    private readonly System.Windows.Forms.Timer _balloonTimer = new() { Interval = BalloonMs };
    private nint _iconHandle;
    private bool _paused;
    private bool _disposed;
    private long _lastClickAt = long.MinValue / 2;

    public event Action? Clicked;
    public event Action? SettingsClicked;
    public event Action? PauseClicked;
    public event Action? QuitClicked;

    /// <param name="status">Pulled when the icon is hovered or <see cref="Refresh"/> is called.</param>
    public TrayIcon(Theme theme, Func<(bool Paused, string Tooltip)> status)
    {
        _theme = theme;
        _status = status;
        _pauseItem = new ToolStripMenuItem("Pause", null, (_, _) => PauseClicked?.Invoke());
        _menu = new ContextMenuStrip();
        _menu.Items.Add("Settings", null, (_, _) => SettingsClicked?.Invoke());
        _menu.Items.Add(_pauseItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("Quit", null, (_, _) => QuitClicked?.Invoke());
        _menu.Opening += (_, _) => { Refresh(); _pauseItem.Text = _paused ? "Resume" : "Pause"; };

        _icon = new NotifyIcon { ContextMenuStrip = _menu, Text = "RibbonWin" };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) OnLeftClick(); };
        _icon.MouseMove += (_, _) => Refresh();
        _balloonTimer.Tick += (_, _) => ShowNextBalloon();
        _theme.Changed += Redraw;
        Refresh(force: true);
        _icon.Visible = true;
    }

    /// <summary>A double-click is one click: the second click within the system double-click time is ignored.</summary>
    private void OnLeftClick()
    {
        long now = Environment.TickCount64;
        bool second = now - _lastClickAt < SystemInformation.DoubleClickTime;
        _lastClickAt = second ? long.MinValue / 2 : now;
        if (!second) Clicked?.Invoke();
    }

    /// <summary>Re-reads the status: tooltip text, and the glyph if paused changed.</summary>
    public void Refresh() => Refresh(force: false);

    /// <summary>
    /// The icon's rect on screen in physical pixels, or null (in the overflow and closed, or Windows didn't say).
    /// WinForms keeps the icon's window and id private, so they are read by reflection; any failure gives null.
    /// </summary>
    public Rectangle? IconRect()
    {
        try
        {
            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var fields = typeof(NotifyIcon).GetFields(Flags);
            var window = fields.FirstOrDefault(f => typeof(NativeWindow).IsAssignableFrom(f.FieldType))?.GetValue(_icon) as NativeWindow;
            var idField = fields.FirstOrDefault(f => f.Name is "_id" or "id" && f.FieldType == typeof(uint));
            if (window is null || window.Handle == 0 || idField?.GetValue(_icon) is not uint id) return null;
            var identifier = new UiNative.NOTIFYICONIDENTIFIER
            {
                cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<UiNative.NOTIFYICONIDENTIFIER>(),
                hWnd = window.Handle,
                uID = id,
            };
            if (UiNative.Shell_NotifyIconGetRect(ref identifier, out var r) != 0) return null;
            return r.Right > r.Left ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) : null;
        }
        catch (Exception ex) when (ex is FieldAccessException or TargetException or ArgumentException)
        {
            Log.Error("Reading the tray icon position failed.", ex);
            return null;
        }
    }

    /// <summary>The fallback for notifications: a balloon, queued so one never replaces another before it is read.</summary>
    public void ShowBalloon(Notice notice)
    {
        if (_disposed) return;
        _balloons.Enqueue(notice);
        if (!_balloonTimer.Enabled) ShowNextBalloon();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _theme.Changed -= Redraw;
        _balloonTimer.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
        if (_iconHandle != 0) Native.DestroyIcon(_iconHandle);
        _iconHandle = 0;
    }

    private void ShowNextBalloon()
    {
        if (_disposed || !_balloons.TryDequeue(out var n))
        {
            _balloonTimer.Stop();
            return;
        }
        var text = n.Body.Length > MaxBalloonText ? n.Body[..(MaxBalloonText - 1)] + "…" : n.Body;
        _icon.ShowBalloonTip(BalloonMs, n.Title, text, ToolTipIcon.Warning);
        _balloonTimer.Start();
    }

    private void Refresh(bool force)
    {
        if (_disposed) return;
        var (paused, tooltip) = _status();
        _icon.Text = tooltip.Length > 127 ? tooltip[..127] : tooltip;
        if (!force && paused == _paused) return;
        _paused = paused;
        Redraw();
    }

    private void Redraw()
    {
        if (_disposed) return;
        bool light = AccentPalette.TaskbarUsesLightTheme();
        var c = _paused
            ? (light ? Color.FromArgb(0x8A, 0x8A, 0x93) : Color.FromArgb(0x9A, 0x9A, 0xA3))
            : ToDrawing(_theme.Palette.FillFor(light));
        var old = _icon.Icon;
        var oldHandle = _iconHandle;
        _icon.Icon = Glyph.CreateIcon(SystemInformation.SmallIconSize.Width, c, out _iconHandle);
        old?.Dispose();
        if (oldHandle != 0) Native.DestroyIcon(oldHandle);
    }

    private static Color ToDrawing(System.Windows.Media.Color c) => Color.FromArgb(c.R, c.G, c.B);
}

/// <summary>The app glyph: three bars side by side (the strip), at full, 75 % and 50 % strength, as in the mockup.</summary>
internal static class Glyph
{
    public static Bitmap Draw(int size, Color color)
    {
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float unit = size / 16f;
        float gap = MathF.Max(1, MathF.Round(2 * unit));
        float inset = MathF.Round(unit);
        float bar = (size - 2 * inset - 2 * gap) / 3;
        float radius = MathF.Max(1, unit * 1.2f);
        int[] alpha = [255, 191, 128];
        for (int i = 0; i < 3; i++)
        {
            using var brush = new SolidBrush(Color.FromArgb(alpha[i], color));
            using var path = RoundedRect(inset + i * (bar + gap), inset, bar, size - 2 * inset, radius);
            g.FillPath(brush, path);
        }
        return bitmap;
    }

    /// <summary>Caller destroys <paramref name="handle"/> after disposing the icon.</summary>
    public static Icon CreateIcon(int size, Color color, out nint handle)
    {
        using var bitmap = Draw(size, color);
        handle = bitmap.GetHicon();
        return Icon.FromHandle(handle);
    }

    private static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
    {
        var path = new GraphicsPath();
        float d = 2 * r;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
