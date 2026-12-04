using RibbonWin.Core;
using RibbonWin.Win32;

namespace RibbonWin.App;

/// <summary>Virtual-desktop switches, monitor changes (dock / undock, resolution, work area, resume) and restore targets.</summary>
internal sealed partial class TilingController
{
    /// <summary>
    /// From <see cref="VirtualDesktops.CurrentChanged"/>, or a foreground change onto a desktop other than the cached
    /// one. Only the new desktop's strips are laid out; the other desktops' strips keep their order, widths and scroll.
    /// </summary>
    public void OnDesktopChanged()
    {
        if (Paused) return;
        var current = _desktops.Current();
        if (current == Guid.Empty) return; // unknown (registry unreadable and no desktop for the foreground): keep the cache
        _currentDesktop = current;
        FollowDesktopMoves();
        AdoptUnknownOnCurrentDesktop();
        RelayoutAll();
    }

    /// <summary>
    /// From <see cref="DisplayWatcher.Changed"/> (already debounced): re-keys strips for removed or returning monitors,
    /// then re-lays out the current desktop. Other desktops' strips are laid out when that desktop becomes current.
    /// </summary>
    public void OnDisplayChanged()
    {
        if (Paused) return;
        // One snapshot, so the primary is always one of the present monitors.
        var monitors = Monitors.All();
        if (monitors.FirstOrDefault(m => m.IsPrimary) is not { } primary)
        {
            Log.Info($"Display change: {monitors.Count} monitors and no primary (mid-change); waiting for the next event.");
            return;
        }

        var present = monitors.Select(m => m.DevicePath).ToHashSet(StringComparer.Ordinal);
        var changed = _workspace.OnMonitorsChanged(present, primary.DevicePath);
        Log.Info($"Display change: {monitors.Count} monitors, {changed.Count} strips re-keyed.");
        foreach (var key in changed) RequestLayout(key); // other desktops' keys only refresh the state file
        RelayoutAll();
    }

    /// <summary>
    /// Windows that the user moved to another desktop (Task View), or that Windows moved off a deleted desktop,
    /// leave their strip and join the end of the target desktop's strip on the same monitor.
    /// </summary>
    private void FollowDesktopMoves()
    {
        var moves = new List<(nint Hwnd, StripKey From, StripKey To)>();
        foreach (var (key, strip) in _workspace.Strips)
        {
            foreach (var column in strip.Columns)
            {
                var desktop = _desktops.DesktopOf(column.Hwnd);
                if (desktop != Guid.Empty && desktop != key.Desktop)
                    moves.Add((column.Hwnd, key, key with { Desktop = desktop }));
            }
        }

        foreach (var (hwnd, from, to) in moves)
        {
            _workspace.MoveToStrip(hwnd, to);
            RequestLayout(from);
            RequestLayout(to);
        }
        if (moves.Count > 0) Log.Info($"{moves.Count} windows followed a move to another desktop.");
    }

    /// <summary>Appends manageable windows on the current desktop that we haven't seen yet, left to right.</summary>
    private void AdoptUnknownOnCurrentDesktop()
    {
        var monitors = Monitors.All();
        var found = new List<(nint Hwnd, WindowFacts Facts, Rect Bounds)>();
        foreach (var hwnd in _query.TopLevelWindows())
        {
            if (_workspace.Find(hwnd) is not null) continue;
            var facts = _query.Facts(hwnd, _currentDesktop);
            if (facts.DesktopId != _currentDesktop || !Eligibility.IsManageable(facts, _ignore, _query.SelfElevated)) continue;
            found.Add((hwnd, facts, _query.VisibleBounds(hwnd)));
        }

        foreach (var (hwnd, facts, bounds) in found.OrderBy(f => f.Bounds.X))
        {
            var match = StateStore.Match(_saved, hwnd, facts.ProcessName, facts.ClassName);
            AddWindow(hwnd, facts, afterFocused: false, match, bounds, monitors);
        }
    }

    /// <summary>
    /// Where to restore a window: its original rect, or, if that no longer overlaps any monitor (it was on one that
    /// is gone), the same size centered on the primary work area and clamped to it.
    /// </summary>
    private static Rect RestoreTarget(Rect original, IReadOnlyList<MonitorInfo> monitors)
    {
        if (monitors.Count == 0 || monitors.Any(m => Geometry.Intersects(original, m.Bounds))) return original;
        var primary = monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];
        return Geometry.CenterIn(original, primary.WorkArea);
    }
}
