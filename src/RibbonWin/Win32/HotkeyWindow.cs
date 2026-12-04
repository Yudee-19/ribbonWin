using RibbonWin.Core;
using static RibbonWin.Win32.Native;

namespace RibbonWin.Win32;

/// <summary>A message-only window that owns the global hotkeys and raises <see cref="Pressed"/>.</summary>
internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    private static readonly nint HWND_MESSAGE = -3;
    private readonly List<int> _registered = [];
    private readonly HashSet<HotkeyAction> _actions = [];

    public event Action<HotkeyAction>? Pressed;

    /// <summary>The actions whose hotkey is registered now (from the last <see cref="Register"/>).</summary>
    public IReadOnlySet<HotkeyAction> Registered => _actions;

    public HotkeyWindow() => CreateHandle(new CreateParams { Parent = HWND_MESSAGE });

    /// <summary>Replaces any previous registration. Returns one message per hotkey that could not be registered.</summary>
    public IReadOnlyList<string> Register(Dictionary<HotkeyAction, Hotkey> map)
    {
        UnregisterAll();
        var conflicts = new List<string>();
        foreach (var (action, hotkey) in map)
        {
            int id = 1 + (int)action;
            if (RegisterHotKey(Handle, id, (uint)hotkey.Modifiers | MOD_NOREPEAT, hotkey.VirtualKey))
            {
                _registered.Add(id);
                _actions.Add(action);
            }
            else
                conflicts.Add($"{Describe(hotkey)} ({action}) could not be registered; another app is probably using it.");
        }
        return conflicts;
    }

    public void UnregisterAll()
    {
        foreach (var id in _registered) UnregisterHotKey(Handle, id);
        _registered.Clear();
        _actions.Clear();
    }

    public void Dispose()
    {
        if (Handle == 0) return;
        UnregisterAll();
        DestroyHandle();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY)
        {
            var action = (HotkeyAction)((int)m.WParam - 1);
            if (Enum.IsDefined(action)) Pressed?.Invoke(action);
            return;
        }
        base.WndProc(ref m);
    }

    private static string Describe(Hotkey hotkey)
    {
        var parts = new List<string>();
        if (hotkey.Modifiers.HasFlag(KeyModifiers.Ctrl)) parts.Add("Ctrl");
        if (hotkey.Modifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        if (hotkey.Modifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        if (hotkey.Modifiers.HasFlag(KeyModifiers.Win)) parts.Add("Win");
        parts.Add(((Keys)hotkey.VirtualKey).ToString());
        return string.Join("+", parts);
    }
}
