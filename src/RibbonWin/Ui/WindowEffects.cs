using System.Windows.Interop;
using RibbonWin.Win32;
using Wpf = System.Windows;
using WpfMedia = System.Windows.Media;

namespace RibbonWin.Ui;

/// <summary>
/// Per-window setup for WPF windows living in the WinForms message loop: keyboard interop (Tab, Esc, typing), the
/// DWM backdrop (Mica or Acrylic) with rounded corners, and the dark-mode frame following Windows live. If the
/// backdrop can't be set the window gets Fluent's solid background instead.
/// </summary>
internal static class WindowEffects
{
    public static void Attach(Wpf.Window window, Theme theme, int backdrop)
    {
        // The WinForms loop doesn't run WPF's keyboard preprocessing; this hooks it in for this window.
        System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(window);
        window.SourceInitialized += (_, _) => Apply(window, backdrop);
        void OnTheme() => Apply(window, backdrop);
        theme.Changed += OnTheme;
        window.Closed += (_, _) => theme.Changed -= OnTheme;
    }

    private static void Apply(Wpf.Window window, int backdrop)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == 0) return;
        int dark = AccentPalette.AppsUseLightTheme() ? 0 : 1;
        UiNative.DwmSetWindowAttribute(hwnd, UiNative.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        int round = UiNative.DWMWCP_ROUND;
        UiNative.DwmSetWindowAttribute(hwnd, UiNative.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));

        int type = backdrop;
        bool ok = UiNative.DwmSetWindowAttribute(hwnd, UiNative.DWMWA_SYSTEMBACKDROP_TYPE, ref type, sizeof(int)) >= 0;
        if (ok)
        {
            var margins = new UiNative.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            ok = UiNative.DwmExtendFrameIntoClientArea(hwnd, ref margins) >= 0;
        }
        if (ok && HwndSource.FromHwnd(hwnd)?.CompositionTarget is { } target)
        {
            target.BackgroundColor = WpfMedia.Colors.Transparent;
            window.Background = WpfMedia.Brushes.Transparent;
        }
        else
        {
            window.SetResourceReference(Wpf.Window.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        }
    }
}
