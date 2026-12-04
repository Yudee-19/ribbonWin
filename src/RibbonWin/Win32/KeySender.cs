using System.Runtime.InteropServices;
using Microsoft.Win32;
using RibbonWin.Core;
using static RibbonWin.Win32.Native;

namespace RibbonWin.Win32;

/// <summary>Synthesizes the Windows shortcuts the vertical swipes stand for, and reads Windows' own swipe setting.</summary>
internal static class KeySender
{
    private const string PrecisionTouchPadKey = @"Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad";
    private const string ThreeFingerSlideValue = "ThreeFingerSlideEnabled";

    /// <summary>Task View.</summary>
    public static void WinTab() => WinPlus(VK_TAB);

    /// <summary>Show desktop (and, pressed again, restore).</summary>
    public static void WinD() => WinPlus(VK_D);

    /// <summary>
    /// Closes Task View, back to the open windows. Escape rather than Win+Tab: if Task View was already closed some way
    /// RibbonWin didn't see, Escape is harmless, while Win+Tab would open it again.
    /// </summary>
    public static void Escape()
    {
        INPUT[] inputs = [Key(VK_ESCAPE, 0), Key(VK_ESCAPE, KEYEVENTF_KEYUP)];
        uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        if (sent == 1) SendInput(1, [inputs[1]], Marshal.SizeOf<INPUT>()); // never leave Escape held down
        if (sent != inputs.Length) Log.Error($"SendInput sent {sent} of {inputs.Length} Escape events (error {Marshal.GetLastWin32Error()}).");
    }

    /// <summary>
    /// True when Windows' own three-finger swipes are on: HKCU ...\PrecisionTouchPad\ThreeFingerSlideEnabled is
    /// anything but an explicit 0 (<see cref="WindowsSwipeSetting.IsOn"/>). A missing key or value is Windows'
    /// default, which is on; so is a registry that can't be read.
    /// </summary>
    public static bool WindowsThreeFingerSwipesEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PrecisionTouchPadKey);
            return WindowsSwipeSetting.IsOn(key?.GetValue(ThreeFingerSlideValue));
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return WindowsSwipeSetting.IsOn(null);
        }
    }

    /// <summary>LWin down, key down, key up, LWin up, in one SendInput call so nothing interleaves.</summary>
    private static void WinPlus(ushort vk)
    {
        KeyStroke[] strokes = [new(VK_LWIN, false), new(vk, false), new(vk, true), new(VK_LWIN, true)];
        var inputs = strokes.Select(ToInput).ToArray();
        uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        if (sent == inputs.Length) return;
        Log.Error($"SendInput sent {sent} of {inputs.Length} key events (error {Marshal.GetLastWin32Error()}).");
        // Never leave a key logically held down: release whatever the sent part pressed, last pressed first.
        var release = KeyRelease.StillDown(strokes, (int)sent).Select(k => ToInput(new KeyStroke(k, Up: true))).ToArray();
        if (release.Length > 0 && SendInput((uint)release.Length, release, Marshal.SizeOf<INPUT>()) != release.Length)
            Log.Error($"Releasing {release.Length} held key(s) failed (error {Marshal.GetLastWin32Error()}).");
    }

    private static INPUT ToInput(KeyStroke k) =>
        Key(k.Vk, (k.Vk == VK_LWIN ? KEYEVENTF_EXTENDEDKEY : 0) | (k.Up ? KEYEVENTF_KEYUP : 0));

    private static INPUT Key(ushort vk, uint flags) => new() { type = INPUT_KEYBOARD, wVk = vk, dwFlags = flags };
}
