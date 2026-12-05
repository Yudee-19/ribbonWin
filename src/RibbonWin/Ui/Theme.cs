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
        // High Contrast: the theme's highlight color, never the accent (read live from GetSysColor).
        if (HighContrast)
        {
            var h = ToWpf(System.Drawing.SystemColors.Highlight);
            return new(h, h, h);
        }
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

    /// <summary>A High Contrast theme is on (read live, unlike WPF's cached SystemParameters.HighContrast).</summary>
    public static bool HighContrast => SystemInformation.HighContrast;

    /// <summary>Text on a High Contrast highlight fill.</summary>
    public static WpfMedia.Color HighlightText => ToWpf(System.Drawing.SystemColors.HighlightText);

    /// <summary>Disabled (paused) text in a High Contrast theme.</summary>
    public static WpfMedia.Color GrayText => ToWpf(System.Drawing.SystemColors.GrayText);

    private static WpfMedia.Color ToWpf(System.Drawing.Color c) => WpfMedia.Color.FromRgb(c.R, c.G, c.B);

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
/// <item><c>RwAccentBrush</c>: accent fill (toggle on, layout pictures).</item>
/// <item><c>RwOnAccentBrush</c>: text and icons on that fill.</item>
/// <item><c>RwBrandFocusBrush</c>, <c>RwBrandSideBrush</c>: the app's mark (the focused and side columns), in the
/// brand colors for the app's light or dark mode, not the accent.</item>
/// </list>
/// Refreshed on <see cref="SystemEvents.UserPreferenceChanged"/> (General covers the ImmersiveColorSet broadcast sent
/// when the accent or light/dark mode changes; Color, VisualStyle and Accessibility (High Contrast) cover the rest).
/// <see cref="Changed"/> then tells non-WPF users (the tray icon, title-bar icons), only when something they draw with
/// really changed. In High Contrast the system highlight colors replace the accent.
/// </summary>
internal sealed class Theme : IDisposable
{
    public const string AccentBrushKey = "RwAccentBrush";
    public const string OnAccentBrushKey = "RwOnAccentBrush";
    public const string BrandFocusBrushKey = "RwBrandFocusBrush";
    public const string BrandSideBrushKey = "RwBrandSideBrush";

    private readonly Wpf.ResourceDictionary _resources;

    public AccentPalette Palette { get; private set; }

    /// <summary>What the brushes and glyphs were last drawn from: <see cref="Changed"/> fires only when it differs.</summary>
    private (AccentPalette Palette, bool AppsLight, bool TaskbarLight, bool HighContrast) _drawnFrom;

    /// <summary>Raised on the UI thread after the accent, light/dark mode or High Contrast changed.</summary>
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
        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle
            or UserPreferenceCategory.Accessibility)) return;
        if (!Apply()) return; // a setting change that doesn't touch colors (General is broadcast for many)
        try { Changed?.Invoke(); }
        catch (Exception ex) { Log.Error("A theme listener failed.", ex); }
    }

    /// <summary>Re-reads the colors; false (nothing replaced) when nothing changed.</summary>
    private bool Apply()
    {
        var palette = AccentPalette.Read();
        bool light = AccentPalette.AppsUseLightTheme();
        bool hc = AccentPalette.HighContrast;
        var now = (palette, light, AccentPalette.TaskbarUsesLightTheme(), hc);
        if (_resources.Contains(AccentBrushKey) && now == _drawnFrom) return false;
        _drawnFrom = now;
        Palette = palette;
        _resources[AccentBrushKey] = Frozen(Palette.FillFor(light));
        _resources[OnAccentBrushKey] = Frozen(hc ? AccentPalette.HighlightText : light ? WpfMedia.Colors.White : WpfMedia.Colors.Black);
        var (focus, side) = Glyph.ColorsFor(light);
        _resources[BrandFocusBrushKey] = Frozen(WpfMedia.Color.FromArgb(focus.A, focus.R, focus.G, focus.B));
        _resources[BrandSideBrushKey] = Frozen(WpfMedia.Color.FromArgb(side.A, side.R, side.G, side.B));
        return true;
    }

    private static WpfMedia.SolidColorBrush Frozen(WpfMedia.Color c)
    {
        var b = new WpfMedia.SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
