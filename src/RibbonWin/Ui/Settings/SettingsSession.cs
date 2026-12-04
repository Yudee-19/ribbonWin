using System.Windows.Threading;
using RibbonWin.Core;
using RibbonWin.Core.Ui;

namespace RibbonWin.Ui.Preferences;

/// <summary>The six pages of the Settings window, in nav order. <c>UiHost.ShowSettings("help")</c> names one.</summary>
internal enum SettingsPage { Strip, Shortcuts, Gestures, Layouts, Apps, Help }

/// <summary>
/// The Settings window's edits. There is no Save button: every change goes straight to
/// <see cref="IUiController.SaveSettings"/> (settings.json, then the same apply path as a reload). Slider changes are
/// debounced (<see cref="SaveSoon"/>), so dragging doesn't rewrite the file on every step.
/// </summary>
internal sealed class SettingsSession : IDisposable
{
    private const int DebounceMs = 300;

    private readonly DispatcherTimer _timer;
    private Settings? _pending;
    private Action<SaveResult>? _pendingDone;

    public SettingsSession(IUiController controller)
    {
        Controller = controller;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(DebounceMs) };
        _timer.Tick += (_, _) => Flush();
        Controller.SettingsChanged += OnControllerChanged;
    }

    public IUiController Controller { get; }

    /// <summary>The settings as the user sees them: a debounced change not yet saved included.</summary>
    public Settings Current => _pending ?? Controller.Settings;

    /// <summary>Raised after the settings changed (saved here, or reloaded from the file). Pages refresh their controls.</summary>
    public event Action? Changed;

    /// <summary>Saves and applies now.</summary>
    public SaveResult Save(Settings settings)
    {
        _timer.Stop();
        _pending = null;
        _pendingDone = null;
        return Controller.SaveSettings(settings);
    }

    /// <summary>Saves after the value has been still for a moment (sliders); <paramref name="done"/> gets the result.</summary>
    public void SaveSoon(Settings settings, Action<SaveResult>? done = null)
    {
        _pending = settings;
        _pendingDone = done;
        _timer.Stop();
        _timer.Start();
    }

    public void Flush()
    {
        _timer.Stop();
        if (_pending is not { } settings) return;
        var done = _pendingDone;
        var result = Save(settings);
        done?.Invoke(result);
    }

    public void Dispose()
    {
        Flush();
        Controller.SettingsChanged -= OnControllerChanged;
    }

    /// <summary>The shortcut of <paramref name="action"/> as stored in <paramref name="settings"/>, or null if unreadable.</summary>
    public static Hotkey? StoredShortcut(Settings settings, HotkeyAction action)
    {
        var text = settings.Hotkeys.FirstOrDefault(h => string.Equals(h.Key, action.ToString(), StringComparison.OrdinalIgnoreCase)).Value;
        return text is not null && HotkeyParser.TryParse(text, out var key, out _) ? key : null;
    }

    /// <summary>"Ctrl + Alt + R", for copy that names a shortcut; <paramref name="fallback"/> when it has none.</summary>
    public static string ShortcutName(Settings settings, HotkeyAction action, string fallback) =>
        StoredShortcut(settings, action) is { } key ? ShortcutRules.Display(key) : fallback;

    // A pending slider value is newer than what the controller holds; don't refresh controls back to the old one.
    private void OnControllerChanged()
    {
        if (_pending is null) Changed?.Invoke();
    }
}
