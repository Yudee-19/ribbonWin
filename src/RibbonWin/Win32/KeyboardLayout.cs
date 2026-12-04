using System.Runtime.InteropServices;
using System.Text;
using RibbonWin.Core;

namespace RibbonWin.Win32;

/// <summary>
/// What a key types on the active keyboard layout with Ctrl + Alt held, which is AltGr on layouts that have it (Polish
/// AltGr + N types "ń"). Read-only: ToUnicodeEx with flag 4 leaves the keyboard state (dead keys) alone.
/// </summary>
internal static class KeyboardLayout
{
    private const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LCONTROL = 0xA2, VK_RMENU = 0xA5;
    private const uint MAPVK_VK_TO_VSC = 0;
    private const uint DontChangeKeyboardState = 4;

    [DllImport("user32.dll")]
    private static extern nint GetKeyboardLayout(uint idThread);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyEx(uint uCode, uint uMapType, nint dwhkl);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ToUnicodeEx(uint wVirtKey, uint wScanCode, byte[] lpKeyState,
        [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pwszBuff, int cchBuff, uint wFlags, nint dwhkl);

    /// <summary>
    /// The text <paramref name="key"/>'s key types with Ctrl + Alt (and the shortcut's Shift) on the active layout, or
    /// null when it types nothing printable. Only asked for plain Ctrl + Alt shortcuts (<see cref="Core.Ui.ShortcutRules.IsAltGrCombo"/>).
    /// </summary>
    public static string? TypedBy(Hotkey key)
    {
        try
        {
            var layout = ActiveLayout();
            var state = new byte[256];
            state[VK_CONTROL] = state[VK_LCONTROL] = 0x80;
            state[VK_MENU] = state[VK_RMENU] = 0x80;
            if (key.Modifiers.HasFlag(KeyModifiers.Shift)) state[VK_SHIFT] = 0x80;
            uint scan = MapVirtualKeyEx(key.VirtualKey, MAPVK_VK_TO_VSC, layout);
            var buffer = new StringBuilder(8);
            int n = ToUnicodeEx(key.VirtualKey, scan, state, buffer, buffer.Capacity, DontChangeKeyboardState, layout);
            // A dead key (n < 0) still types its accent.
            var text = n == 0 ? "" : buffer.ToString(0, Math.Min(Math.Abs(n), buffer.Length));
            return text.Length > 0 && text.All(c => !char.IsControl(c) && !char.IsWhiteSpace(c)) ? text : null;
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or ExternalException)
        {
            Log.Error("Reading the keyboard layout failed.", ex);
            return null;
        }
    }

    /// <summary>The layout of the window the user is typing in (the foreground window's thread), else this thread's.</summary>
    private static nint ActiveLayout()
    {
        var foreground = Native.GetForegroundWindow();
        uint thread = foreground != 0 ? Native.GetWindowThreadProcessId(foreground, out _) : 0;
        var layout = thread != 0 ? GetKeyboardLayout(thread) : 0;
        return layout != 0 ? layout : GetKeyboardLayout(0);
    }
}
