using RibbonWin.Core;
using RibbonWin.Core.Ui;
using RibbonWin.Win32;

namespace RibbonWin.App;

/// <summary>What Settings › Apps lists: the open app windows, read-only.</summary>
internal sealed partial class TilingController
{
    /// <summary>
    /// The app windows open now, grouped later by process (<see cref="AppsList.Build"/>): every window the tiler
    /// manages (on any desktop), plus the visible app windows of this desktop it doesn't, each with the reason it can
    /// never be tiled, if any. RibbonWin's own windows are left out. Reads only; moves nothing.
    /// </summary>
    public IReadOnlyList<AppWindow> AppWindows()
    {
        var current = CurrentDesktopNow();
        var paths = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var result = new List<AppWindow>();
        foreach (var hwnd in _query.TopLevelWindows())
        {
            bool managed = _workspace.Find(hwnd) is not null;
            if (!managed && !_query.IsVisible(hwnd)) continue;
            var facts = _query.Facts(hwnd, current);
            if (string.Equals(facts.ProcessName, OwnProcessName, StringComparison.OrdinalIgnoreCase)) continue;
            if (!managed && !AppsList.IsAppWindow(facts, _query.Title(hwnd).Length > 0)) continue;
            var reason = managed ? CantTileReason.None : AppsList.ReasonFor(facts, _query.SelfElevated);
            // Cached per app name: Store apps share one frame-host process, so a pid key would mix them up.
            if (!paths.TryGetValue(facts.ProcessName, out var path)) paths[facts.ProcessName] = path = WindowQuery.ImagePath(hwnd);
            result.Add(new AppWindow(facts.ProcessName, path, reason));
        }
        return result;
    }
}
