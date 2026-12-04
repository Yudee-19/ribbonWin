using Microsoft.Win32;
using Wpf = System.Windows;
using WpfMedia = System.Windows.Media;

namespace RibbonWin.Ui;

/// <summary>The Windows accent palette, read live from the registry (what Settings › Personalization › Colors writes).</summary>
internal readonly record struct AccentPalette(WpfMedia.Color Light2, WpfMedia.Color Accent, WpfMedia.Color Dark1)
{
    private const string AccentKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";
    private const string DwmKey = @"Software\Microsoft\Windows\DWM";
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>
    /// AccentPalette is 8 RGBA entries: Light3, Light2, Light1, Accent, Dark1, Dark2, Dark3, unused. Falls back to the
    /// DWM accent (ABGR), then to WPF's SystemColors accent.
    /// </summary>
    public static AccentPalette Read()
    {
        try
        {
            using var accent = Registry.CurrentUser.OpenSubKey(AccentKey);
            if (accent?.GetValue("AccentPalette") is byte[] { Length: >= 32 } p)
                return new(Rgb(p, 1), Rgb(p, 3), Rgb(p, 4));
            using var dwm = Registry.CurrentUser.OpenSubKey(DwmKey);
            if (dwm?.GetValue("AccentColor") is int abgr)
            {
                var c = WpfMedia.Color.FromRgb((byte)abgr, (byte)(abgr >> 8), (byte)(abgr >> 16));
                return new(c, c, c);
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            Log.Error("Reading the accent color failed.", ex);
        }
        return new(Wpf.SystemColors.AccentColorLight2, Wpf.SystemColors.AccentColor, Wpf.SystemColors.AccentColorDark1);
    }

    /// <summary>The accent Windows itself uses for accent fills: the lighter shade on dark, the darker one on light.</summary>
    public WpfMedia.Color FillFor(bool light) => light ? Dark1 : Light2;

    /// <summary>Set only by <c>--preview-ui --theme=</c>: light (true) or dark (false) instead of Windows' app mode.</summary>
    public static bool? ForceLight { get; set; }

    /// <summary>Apps in light mode (Settings › Personalization › Colors › app mode). Missing means light.</summary>
    public static bool AppsUseLightTheme() => ForceLight ?? ReadPersonalize("AppsUseLightTheme");

    /// <summary>The taskbar (and tray) in light mode ("Windows mode"). Missing means light.</summary>
    public static bool TaskbarUsesLightTheme() => ReadPersonalize("SystemUsesLightTheme");

    private static bool ReadPersonalize(string name)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue(name) is not int v || v != 0;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static WpfMedia.Color Rgb(byte[] p, int i) => WpfMedia.Color.FromRgb(p[i * 4], p[i * 4 + 1], p[i * 4 + 2]);
}

/// <summary>
/// The app-wide accent brushes, kept live. WPF's Fluent theme (ThemeMode.System) follows light/dark by itself; these
/// resources follow the accent and are what RibbonWin's own XAML uses for accent fills:
/// <list type="bullet">
/// <item><c>RwAccentBrush</c>: accent fill (toggle on, glyph, layout pictures).</item>
/// <item><c>RwOnAccentBrush</c>: text and icons on that fill.</item>
/// <item><c>RwPausedGlyphBrush</c>: the grey of the glyph while paused.</item>
/// </list>
/// Refreshed on <see cref="SystemEvents.UserPreferenceChanged"/> (General covers the ImmersiveColorSet broadcast sent
/// when the accent or light/dark mode changes; Color and VisualStyle cover the rest). <see cref="Changed"/> then tells
/// non-WPF users (the tray glyph).
/// </summary>
internal sealed class Theme : IDisposable
{
    public const string AccentBrushKey = "RwAccentBrush";
    public const string OnAccentBrushKey = "RwOnAccentBrush";
    public const string PausedGlyphBrushKey = "RwPausedGlyphBrush";

    private readonly Wpf.ResourceDictionary _resources;

    public AccentPalette Palette { get; private set; }

    /// <summary>Raised on the UI thread after the accent or light/dark mode may have changed.</summary>
    public event Action? Changed;

    /// <summary>Must be created on the UI thread: SystemEvents raises the event on the subscribing thread's context.</summary>
    public Theme(Wpf.ResourceDictionary resources)
    {
        _resources = resources;
        Apply();
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)) return;
        Apply();
        try { Changed?.Invoke(); }
        catch (Exception ex) { Log.Error("A theme listener failed.", ex); }
    }

    private void Apply()
    {
        Palette = AccentPalette.Read();
        bool light = AccentPalette.AppsUseLightTheme();
        _resources[AccentBrushKey] = Frozen(Palette.FillFor(light));
        _resources[OnAccentBrushKey] = Frozen(light ? WpfMedia.Colors.White : WpfMedia.Colors.Black);
        _resources[PausedGlyphBrushKey] = Frozen(light ? WpfMedia.Color.FromRgb(0x8A, 0x8A, 0x93) : WpfMedia.Color.FromRgb(0x7C, 0x7C, 0x86));
    }

    private static WpfMedia.SolidColorBrush Frozen(WpfMedia.Color c)
    {
        var b = new WpfMedia.SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
