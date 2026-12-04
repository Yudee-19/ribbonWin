using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using RibbonWin.Core;
using RibbonWin.Win32;

namespace RibbonWin.App;

/// <summary>The tray icon and menu; owns the controller, gestures, hotkeys and virtual-desktop watcher.</summary>
internal sealed class TrayApp : ApplicationContext
{
    private const string AppName = "RibbonWin";
    private const int BalloonMs = 5000;
    private const int MaxBalloonText = 255;
    private const string SwipeNotice = "Turn off Windows' three-finger swipes (Settings → Bluetooth & devices → "
        + "Touchpad → Three-finger gestures → Swipes: Nothing) so RibbonWin can use them.";

    private readonly string _settingsPath;
    private readonly SynchronizationContext _context;
    private readonly VirtualDesktops _desktops;
    private readonly TilingController _controller;
    private readonly GestureController _gestures;
    private readonly HotkeyWindow _hotkeys = new();
    private readonly NotifyIcon _icon;
    private readonly nint _iconHandle;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _startupItem;
    private readonly ToolStripMenuItem _layoutsMenu;
    /// <summary>The Layouts submenu items with their hotkey actions, for the shortcut text.</summary>
    private readonly List<(ToolStripMenuItem Item, HotkeyAction Hotkey)> _layoutItems = [];
    private readonly List<Image> _menuImages = [];
    private Settings _settings;
    private bool _disposed;
    /// <summary>The Windows-swipes reminder was shown this run (at startup or on the first skipped swipe).</summary>
    private bool _swipeNoticeShown;

    /// <param name="settingsError">An error from loading settings at startup, shown as a balloon.</param>
    public TrayApp(Settings settings, string settingsPath, string statePath, string? settingsError)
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

        _pauseItem = new ToolStripMenuItem("Pause", null, (_, _) => TogglePause());
        _startupItem = new ToolStripMenuItem("Start with Windows", null, (_, _) => ToggleStartWithWindows());
        var menu = new ContextMenuStrip();
        _layoutsMenu = CreateLayoutsMenu();
        menu.Items.Add(_layoutsMenu);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_pauseItem);
        menu.Items.Add("Reload settings", null, (_, _) => ReloadSettings());
        menu.Items.Add("Open settings file", null, (_, _) => OpenSettingsFile());
        menu.Items.Add(_startupItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Quit", null, (_, _) => Quit());
        menu.Opening += (_, _) =>
        {
            _controller.TrayPointer = Cursor.Position; // layout items act on the monitor under it
            UpdateLayoutShortcuts();
            _layoutsMenu.Enabled = !_controller.Paused; // layouts do nothing while paused
            _pauseItem.Text = _controller.Paused ? "Resume" : "Pause";
            _startupItem.Checked = StartupShortcut.IsEnabled();
        };

        var icon = CreateIcon(out _iconHandle);
        _icon = new NotifyIcon { Icon = icon, Text = AppName, ContextMenuStrip = menu, Visible = true };

        var messages = new List<string>();
        if (settingsError is not null) messages.Add(settingsError);
        messages.AddRange(RegisterHotkeys(settings));
        if (messages.Count > 0) Notify("RibbonWin settings", string.Join(Environment.NewLine, messages));
        if (ShouldShowSwipeNotice(settings)) NotifySwipes(afterAnother: messages.Count > 0);
    }

    /// <summary>
    /// Adopts the existing windows, then turns gestures on once the message loop runs (the mouse hook needs it pumped).
    /// Separate from the constructor so crash handlers can reach the instance first.
    /// </summary>
    public void Start()
    {
        _controller.Start();
        _context.Post(_ => { if (!_disposed) _gestures.Start(); }, null);
    }

    public void RestoreAll() => _controller.RestoreAll();

    /// <summary>Restores every window and stops tiling (events ignored, timers stopped); the menu then offers Resume.</summary>
    public void Pause() => _controller.Pause();

    public void Notify(string title, string text)
    {
        Log.Info($"Notify: {title}: {text}");
        if (text.Length > MaxBalloonText) text = text[..(MaxBalloonText - 1)] + "…";
        _icon.ShowBalloonTip(BalloonMs, title, text, ToolTipIcon.Warning);
    }

    /// <summary>For a second instance: shows a balloon from a temporary tray icon, then returns.</summary>
    public static void ShowOnce(string title, string text)
    {
        using var icon = CreateIcon(out var handle);
        using var tray = new NotifyIcon { Icon = icon, Text = AppName, Visible = true };
        using var timer = new System.Windows.Forms.Timer { Interval = BalloonMs };
        tray.ShowBalloonTip(BalloonMs, title, text, ToolTipIcon.Info);
        timer.Tick += (_, _) => Application.ExitThread();
        timer.Start();
        Application.Run();
        tray.Visible = false;
        Native.DestroyIcon(handle);
    }

    protected override void ExitThreadCore()
    {
        _icon.Visible = false;
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _gestures.Dispose();
            _controller.Dispose();
            _hotkeys.Dispose();
            _desktops.Dispose();
            _icon.Visible = false;
            _icon.ContextMenuStrip?.Dispose();
            _icon.Icon?.Dispose();
            _icon.Dispose();
            foreach (var image in _menuImages) image.Dispose();
            Native.DestroyIcon(_iconHandle);
        }
        base.Dispose(disposing);
    }

    /// <summary>The Layouts submenu: the 7 shapes and "Back to the strip", each with its picture and shortcut.</summary>
    private ToolStripMenuItem CreateLayoutsMenu()
    {
        var layouts = new ToolStripMenuItem("Layouts");
        (string Text, LayoutShape Shape, HotkeyAction Hotkey)[] shapes =
        [
            ("2 across", LayoutShape.Two, HotkeyAction.LayoutTwo),
            ("3 in a row", LayoutShape.Three, HotkeyAction.LayoutThree),
            ("Stack left (2+1)", LayoutShape.StackLeft, HotkeyAction.LayoutStackLeft),
            ("Stack right (1+2)", LayoutShape.StackRight, HotkeyAction.LayoutStackRight),
            ("4 grid", LayoutShape.Four, HotkeyAction.LayoutFour),
            ("5 grid", LayoutShape.Five, HotkeyAction.LayoutFive),
            ("6 grid", LayoutShape.Six, HotkeyAction.LayoutSix),
        ];
        foreach (var (text, shape, hotkey) in shapes)
            AddLayoutItem(layouts, text, LayoutIcons.For(shape), hotkey, () => _controller.ApplyPreset(shape, fromTray: true));
        layouts.DropDownItems.Add(new ToolStripSeparator());
        AddLayoutItem(layouts, "Back to the strip", LayoutIcons.Strip(), HotkeyAction.LayoutBack, () =>
        {
            if (_controller.TrayPointer is { } p) _controller.BackToStrip(_controller.StripAt(p));
        });
        UpdateLayoutShortcuts();
        return layouts;
    }

    private void AddLayoutItem(ToolStripMenuItem parent, string text, Image image, HotkeyAction hotkey, Action onClick)
    {
        _menuImages.Add(image);
        var item = new ToolStripMenuItem(text, image, (_, _) => onClick()) { ShowShortcutKeys = true };
        parent.DropDownItems.Add(item);
        _layoutItems.Add((item, hotkey));
    }

    /// <summary>Shortcut text from the current settings; blank if the hotkey is not set or could not be registered.</summary>
    private void UpdateLayoutShortcuts()
    {
        foreach (var (item, hotkey) in _layoutItems)
        {
            var text = _hotkeys.Registered.Contains(hotkey)
                ? _settings.Hotkeys.FirstOrDefault(h => string.Equals(h.Key, hotkey.ToString(), StringComparison.OrdinalIgnoreCase)).Value
                : null;
            item.ShortcutKeyDisplayString = text ?? "";
        }
    }

    private IReadOnlyList<string> RegisterHotkeys(Settings settings)
    {
        var (ok, errors) = HotkeyParser.ParseAll(settings.Hotkeys);
        return [.. errors, .. _hotkeys.Register(ok)];
    }

    private void TogglePause()
    {
        if (_controller.Paused) _controller.Resume(); else _controller.Pause();
    }

    private void ReloadSettings()
    {
        var (settings, error) = SettingsStore.Load(_settingsPath, _settings);
        _settings = settings;
        _controller.ApplySettings(settings);
        _gestures.ApplySettings(settings);
        var messages = new List<string>();
        if (error is not null) messages.Add($"{error} Keeping the previous settings.");
        messages.AddRange(RegisterHotkeys(settings));
        if (messages.Count > 0) Notify("RibbonWin settings", string.Join(Environment.NewLine, messages));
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
        NotifySwipes(afterAnother: false);
    }

    /// <summary>Once per run. After another balloon it waits for that one to time out, so neither replaces the other.</summary>
    private void NotifySwipes(bool afterAnother)
    {
        _swipeNoticeShown = true;
        if (!afterAnother)
        {
            Notify("RibbonWin", SwipeNotice);
            return;
        }
        var timer = new System.Windows.Forms.Timer { Interval = BalloonMs };
        timer.Tick += (_, _) =>
        {
            timer.Dispose();
            if (!_disposed) Notify("RibbonWin", SwipeNotice);
        };
        timer.Start();
    }

    private void ToggleStartWithWindows()
    {
        try
        {
            StartupShortcut.Set(!StartupShortcut.IsEnabled());
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException
                                       or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            Log.Error("Changing Start with Windows failed.", ex);
            Notify("RibbonWin", $"Could not change Start with Windows: {ex.Message}");
        }
        _startupItem.Checked = StartupShortcut.IsEnabled();
    }

    private void OpenSettingsFile()
    {
        try
        {
            if (!File.Exists(_settingsPath)) SettingsStore.Load(_settingsPath, _settings); // writes the defaults
            Process.Start(new ProcessStartInfo(_settingsPath) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            Notify("RibbonWin", $"Could not open {_settingsPath}: {ex.Message}");
        }
    }

    private void Quit()
    {
        _controller.Pause();
        ExitThread();
    }

    /// <summary>A 16x16 icon of three vertical bars (a strip of columns), drawn at runtime. Caller destroys <paramref name="handle"/>.</summary>
    private static Icon CreateIcon(out nint handle)
    {
        using var bitmap = new Bitmap(16, 16);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            using var side = new SolidBrush(Color.FromArgb(170, 96, 165, 250));
            using var middle = new SolidBrush(Color.FromArgb(255, 59, 130, 246));
            g.FillRectangle(side, 1, 3, 4, 10);
            g.FillRectangle(middle, 6, 1, 4, 14);
            g.FillRectangle(side, 11, 3, 4, 10);
        }
        handle = bitmap.GetHicon();
        return Icon.FromHandle(handle);
    }
}
