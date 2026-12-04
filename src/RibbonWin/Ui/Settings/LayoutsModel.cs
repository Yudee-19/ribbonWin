using RibbonWin.Core;
using RibbonWin.Core.Ui;

namespace RibbonWin.Ui.Preferences;

/// <summary>Settings › Layouts: the 7 shapes, applied to the monitor the Settings window is on.</summary>
internal sealed class LayoutsModel(SettingsSession session, Func<System.Drawing.Point> settingsWindowCenter)
{
    public static readonly (LayoutShape Shape, HotkeyAction Hotkey)[] Shapes =
    [
        (LayoutShape.Two, HotkeyAction.LayoutTwo),
        (LayoutShape.Three, HotkeyAction.LayoutThree),
        (LayoutShape.StackLeft, HotkeyAction.LayoutStackLeft),
        (LayoutShape.StackRight, HotkeyAction.LayoutStackRight),
        (LayoutShape.Four, HotkeyAction.LayoutFour),
        (LayoutShape.Five, HotkeyAction.LayoutFive),
        (LayoutShape.Six, HotkeyAction.LayoutSix),
    ];

    public bool Paused => session.Controller.Paused;

    public string ShortcutOf(HotkeyAction hotkey) => SettingsSession.ShortcutName(session.Current, hotkey, "No shortcut");

    /// <summary>Applies the shape and returns what to tell the user.</summary>
    public string Apply(LayoutShape shape, HotkeyAction hotkey)
    {
        session.Controller.ApplyPreset(shape, settingsWindowCenter());
        var back = SettingsSession.StoredShortcut(session.Current, HotkeyAction.LayoutBack) is { } key
            ? ShortcutRules.Display(key) + " goes back to the strip."
            : "Back to the strip in the tray menu puts it back.";
        return $"{ShortcutRules.FriendlyName(hotkey)} is on this screen. {back}";
    }
}
