namespace RibbonWin.Core;

/// <summary>Windows' own three-finger swipe setting (HKCU ...\PrecisionTouchPad\ThreeFingerSlideEnabled).</summary>
public static class WindowsSwipeSetting
{
    /// <summary>
    /// True unless the value is explicitly 0. A missing value means Windows' default, which is on.
    /// </summary>
    public static bool IsOn(object? registryValue) => registryValue switch
    {
        int i => i != 0,
        long l => l != 0,
        _ => true,
    };
}
