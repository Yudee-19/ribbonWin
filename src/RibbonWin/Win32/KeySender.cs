using System.Runtime.InteropServices;
using Microsoft.Win32;
using RibbonWin.Core;
using static RibbonWin.Win32.Native;

namespace RibbonWin.Win32;

/// <summary>
/// Synthesizes the Windows shortcuts the swipes stand for, and reads Windows' own swipe setting. The paused-mode app
/// switcher holds Alt across a gesture: whether it is held is tracked here and only here (<see cref="AltHeld"/>), and
/// <see cref="ReleaseHeldKeys"/> lets it go from any path (gesture end, watchdog, pause / resume, settings, exit, crash).
/// </summary>
internal static class KeySender
{
    private static readonly object Gate = new();
    private static bool _altHeld;

    /// <summary>True while RibbonWin holds Alt down for the app switcher.</summary>
    public static bool AltHeld
    {
        get { lock (Gate) return _altHeld; }
    }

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

    /// <summary>Holds Alt down (the app switcher opens at the first Tab). Nothing if RibbonWin already holds it.</summary>
    public static void HoldAlt()
    {
        lock (Gate)
        {
            if (_altHeld) return;
            KeyStroke[] strokes = [new(VK_MENU, false)];
            _altHeld = Send(strokes, "Alt down");
        }
    }

    /// <summary>
    /// Tab (or Shift+Tab, <paramref name="back"/>) in the app switcher: the first Tab opens it, then each moves one app
    /// right / left (wrapping). Only while RibbonWin holds Alt: a bare Tab would type into the foreground app.
    /// </summary>
    public static void SwitcherTab(bool back)
    {
        lock (Gate)
        {
            if (!_altHeld) return;
            KeyStroke[] strokes = back
                ? [new(VK_SHIFT, false), new(VK_TAB, false), new(VK_TAB, true), new(VK_SHIFT, true)]
                : [new(VK_TAB, false), new(VK_TAB, true)];
            Send(strokes, back ? "Shift+Tab" : "Tab");
        }
    }

    /// <summary>
    /// Up or Down arrow in the open app switcher: the selection moves one row (<paramref name="vk"/> is VK_UP or
    /// VK_DOWN; nothing else is sent). Only while RibbonWin holds Alt: a bare arrow would reach the foreground app.
    /// Left / Right are never sent here: Alt+Left is a browser's Back if the switcher doesn't have focus yet.
    /// </summary>
    public static void SwitcherArrow(ushort vk)
    {
        if (vk is not (VK_UP or VK_DOWN)) return;
        lock (Gate)
        {
            if (!_altHeld) return;
            Send([new(vk, false), new(vk, true)], $"switcher arrow 0x{vk:X2}");
        }
    }

    /// <summary>
    /// Lets go of every key RibbonWin holds down (Alt, for the app switcher). Safe to call from any path and thread, any
    /// number of times: it does nothing unless a key is held.
    /// </summary>
    public static void ReleaseHeldKeys()
    {
        lock (Gate)
        {
            if (!_altHeld) return;
            _altHeld = false;
            KeyStroke[] up = [new(VK_MENU, true)];
            // One retry: a failed Alt up would leave every later key press Alt-modified.
            if (!Send(up, "Alt up")) Send(up, "Alt up (retry)");
        }
    }

    /// <summary>Previous / next virtual desktop (Ctrl+Win+← / →).</summary>
    public static void SwitchDesktop(bool previous)
    {
        ushort arrow = previous ? VK_LEFT : VK_RIGHT;
        Send([new(VK_CONTROL, false), new(VK_LWIN, false), new(arrow, false), new(arrow, true), new(VK_LWIN, true), new(VK_CONTROL, true)],
            previous ? "Ctrl+Win+Left" : "Ctrl+Win+Right");
    }

    /// <summary>Previous / next track (media keys).</summary>
    public static void Track(bool previous) => Tap(previous ? VK_MEDIA_PREV_TRACK : VK_MEDIA_NEXT_TRACK);

    /// <summary>One volume step up or down (the volume keys, so Windows shows its volume flyout).</summary>
    public static void Volume(bool up) => Tap(up ? VK_VOLUME_UP : VK_VOLUME_DOWN);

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
    private static void WinPlus(ushort vk) =>
        Send([new(VK_LWIN, false), new(vk, false), new(vk, true), new(VK_LWIN, true)], "Win shortcut");

    private static void Tap(ushort vk) => Send([new(vk, false), new(vk, true)], $"key 0x{vk:X2}");

    /// <summary>
    /// Sends the strokes in one SendInput call so nothing interleaves. If only part of them went, whatever that part
    /// pressed is released again (last pressed first), so no key is left logically held down. True when all went.
    /// </summary>
    private static bool Send(KeyStroke[] strokes, string what)
    {
        var inputs = strokes.Select(ToInput).ToArray();
        uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        if (sent == inputs.Length) return true;
        Log.Error($"SendInput sent {sent} of {inputs.Length} key events for {what} (error {Marshal.GetLastWin32Error()}).");
        var release = KeyRelease.StillDown(strokes, (int)sent).Select(k => ToInput(new KeyStroke(k, Up: true))).ToArray();
        if (release.Length > 0 && SendInput((uint)release.Length, release, Marshal.SizeOf<INPUT>()) != release.Length)
            Log.Error($"Releasing {release.Length} held key(s) failed (error {Marshal.GetLastWin32Error()}).");
        return false;
    }

    /// <summary>The Win key, arrows and media / volume keys are extended keys.</summary>
    private static bool IsExtended(ushort vk) =>
        vk is VK_LWIN or VK_LEFT or VK_RIGHT or VK_UP or VK_DOWN or VK_VOLUME_DOWN or VK_VOLUME_UP or VK_MEDIA_NEXT_TRACK or VK_MEDIA_PREV_TRACK;

    private static INPUT ToInput(KeyStroke k) =>
        Key(k.Vk, (IsExtended(k.Vk) ? KEYEVENTF_EXTENDEDKEY : 0) | (k.Up ? KEYEVENTF_KEYUP : 0));

    private static INPUT Key(ushort vk, uint flags) => new() { type = INPUT_KEYBOARD, wVk = vk, dwFlags = flags };
}
