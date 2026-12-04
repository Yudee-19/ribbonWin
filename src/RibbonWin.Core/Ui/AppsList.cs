using System.Globalization;

namespace RibbonWin.Core.Ui;

/// <summary>Why a window can never be tiled (from its <see cref="WindowFacts"/>), or None.</summary>
public enum CantTileReason { None, Admin, ToolWindow, FixedSize, Pinned }

/// <summary>One open app window, as the Apps page sees it.</summary>
/// <param name="ImagePath">The process image path (for its icon and name), or null if unreadable.</param>
/// <param name="Reason">None for a window RibbonWin tiles (or would, if its app weren't turned off).</param>
public sealed record AppWindow(string ProcessName, string? ImagePath, CantTileReason Reason);

/// <summary>The order of the Apps page: apps with open windows, then turned-off apps that aren't running, then the ones that can't be tiled.</summary>
public enum AppRowKind { Running, NotRunning, CantTile }

/// <param name="Windows">Tileable windows open now (Running only).</param>
/// <param name="Tiled">Not in the ignore list (the Tile switch).</param>
public sealed record AppRow(string ProcessName, string? ImagePath, AppRowKind Kind, int Windows, bool Tiled, CantTileReason Reason)
{
    public string Subtitle => Kind switch
    {
        AppRowKind.Running => Windows.ToString(CultureInfo.InvariantCulture) + (Windows == 1 ? " window" : " windows"),
        AppRowKind.NotRunning => "Not running",
        _ => AppsList.ReasonText(Reason),
    };
}

public static class AppsList
{
    /// <summary>A window the user would call an app window: visible on this desktop, titled, captioned, not owned.</summary>
    public static bool IsAppWindow(WindowFacts f, bool hasTitle) =>
        f.Visible && f.Cloak == CloakKind.None && !f.HasOwner && f.HasCaption && hasTitle && f.ProcessName.Length > 0;

    /// <summary>
    /// The lasting reasons <see cref="Eligibility.IsManageable"/> refuses an app window. Passing states (minimized,
    /// fullscreen) and the ignore list are not reasons: such a window still counts as its app's.
    /// </summary>
    public static CantTileReason ReasonFor(WindowFacts f, bool selfElevated)
    {
        if (f.Elevated && !selfElevated) return CantTileReason.Admin;
        if (f.IsToolWindow) return CantTileReason.ToolWindow;
        if (!f.Resizable) return CantTileReason.FixedSize;
        if (Eligibility.IsPinned(f.DesktopId, f.CurrentDesktopId, f.OnCurrentDesktop)) return CantTileReason.Pinned;
        return CantTileReason.None;
    }

    public static string ReasonText(CantTileReason reason) => reason switch
    {
        CantTileReason.FixedSize => "Fixed size, never tiled",
        CantTileReason.ToolWindow => "Tool window, never tiled",
        CantTileReason.Admin => "Runs as administrator, so it can't be tiled",
        CantTileReason.Pinned => "Shown on all desktops, so it isn't tiled",
        _ => "",
    };

    /// <summary>
    /// One row per process: Running when it has a tileable window, else CantTile (with its first window's reason);
    /// then a NotRunning row for each ignore entry with no window. Names are compared case-insensitively.
    /// </summary>
    /// <param name="hidden">Never listed (RibbonWin itself).</param>
    /// <param name="system">Built-in ignore entries (the shell): not listed unless they have windows.</param>
    public static IReadOnlyList<AppRow> Build(IEnumerable<AppWindow> windows, IReadOnlyCollection<string> ignore,
        IEnumerable<string> hidden, IEnumerable<string> system)
    {
        var cmp = StringComparer.OrdinalIgnoreCase;
        var hide = new HashSet<string>(hidden, cmp);
        var ignored = new HashSet<string>(ignore, cmp);
        var rows = new List<AppRow>();
        foreach (var group in windows.Where(w => !hide.Contains(w.ProcessName)).GroupBy(w => w.ProcessName, cmp))
        {
            var list = group.ToList();
            var path = list.Select(w => w.ImagePath).FirstOrDefault(p => p is not null);
            int tileable = list.Count(w => w.Reason == CantTileReason.None);
            rows.Add(tileable > 0
                ? new AppRow(group.Key, path, AppRowKind.Running, tileable, !ignored.Contains(group.Key), CantTileReason.None)
                : new AppRow(group.Key, path, AppRowKind.CantTile, 0, !ignored.Contains(group.Key), list[0].Reason));
        }

        var listed = new HashSet<string>(rows.Select(r => r.ProcessName), cmp);
        var builtIn = new HashSet<string>(system, cmp);
        foreach (var name in ignore.Distinct(cmp))
            if (!listed.Contains(name) && !hide.Contains(name) && !builtIn.Contains(name))
                rows.Add(new AppRow(name, null, AppRowKind.NotRunning, 0, false, CantTileReason.None));

        return rows.OrderBy(r => r.Kind).ThenBy(r => r.ProcessName, cmp).ToList();
    }
}
