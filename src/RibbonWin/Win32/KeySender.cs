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
        INPUT[] inputs =
        [
            Key(VK_LWIN, KEYEVENTF_EXTENDEDKEY),
            Key(vk, 0),
            Key(vk, KEYEVENTF_KEYUP),
            Key(VK_LWIN, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP),
        ];
        uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        if (sent == inputs.Length) return;
        Log.Error($"SendInput sent {sent} of {inputs.Length} key events (error {Marshal.GetLastWin32Error()}).");
        // Never leave Win logically held down.
        if (sent > 0) SendInput(1, [Key(VK_LWIN, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP)], Marshal.SizeOf<INPUT>());
    }

    private static INPUT Key(ushort vk, uint flags) => new() { type = INPUT_KEYBOARD, wVk = vk, dwFlags = flags };
}
