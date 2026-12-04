using System.Globalization;

namespace RibbonWin.Core.Ui;

/// <summary>The status wording of the tray tooltip, the flyout and the Settings banner.</summary>
public static class StatusText
{
    /// <summary>"5 windows on 2 monitors".</summary>
    public static string Summary(int windows, int monitors) => $"{Count(windows, "window")} on {Count(monitors, "monitor")}";

    public static string FlyoutSubtitle(bool paused, int windows) => paused ? "Paused" : $"Tiling {Count(windows, "window")}";

    public static string ToggleTitle(bool paused) => paused ? "Tiling is paused" : "Tiling is on";

    public static string ToggleHint(bool paused) =>
        paused ? "Click to tile your windows again" : "Click to pause and put windows back";

    /// <summary>The tray tooltip; Windows cuts it at 127 characters, which this never reaches.</summary>
    public static string Tooltip(bool paused, int windows, int monitors) =>
        paused ? "RibbonWin · Paused" : $"RibbonWin · Tiling {Summary(windows, monitors)}";

    private static string Count(int n, string noun) =>
        n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? noun : noun + "s");
}
