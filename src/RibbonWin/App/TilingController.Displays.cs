using RibbonWin.Core;
using RibbonWin.Win32;
using WinFormsTimer = System.Windows.Forms.Timer;

namespace RibbonWin.App;

/// <summary>Virtual-desktop switches and moves, pinned windows, monitor changes (dock / undock, resolution, work area, resume) and restore targets.</summary>
internal sealed partial class TilingController
{
    /// <summary>A pinned verdict is re-checked this much later before acting, so a desktop switch in flight
    /// (registry not yet updated while Windows already reports the new desktop) can't unmanage windows.</summary>
    private const int PinConfirmMs = 500;

    private readonly HashSet<nint> _pinCheck = [];
    /// <summary>Confirmed pinned windows, never re-adopted while pinned: on the desktop its id names, a pinned window
    /// can look normal, so without this it would be adopted there and dropped again on every switch.</summary>
    private readonly HashSet<nint> _pinned = [];
    private readonly WinFormsTimer _pinTimer = new() { Interval = PinConfirmMs };

    private enum Follow { Stays, Moved, PinnedPending }

    /// <summary>
    /// From <see cref="VirtualDesktops.CurrentChanged"/>, or a foreground change onto a desktop other than the cached
    /// one. Only the new desktop's strips are laid out; the other desktops' strips keep their order, widths and scroll.
    /// </summary>
    public void OnDesktopChanged()
    {
        if (Paused) return;
        var current = _desktops.Current();
        if (current == Guid.Empty) return; // unknown (registry unreadable and no desktop for the foreground): keep the cache
        if (current != _currentDesktop) DropAllLayouts("desktop switch");
        _currentDesktop = current;
        // A pinned window is on every desktop; one that isn't on this one was unpinned (or closed).
        _pinned.RemoveWhere(hwnd => !_desktops.IsOnCurrentDesktop(hwnd));
        FollowDesktopMoves();
        AdoptUnknownOnCurrentDesktop();
        RelayoutAll();
        UpdateSlidableAreas(Monitors.All()); // a desktop with no strips requests no layout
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

        if (_slide is not null) _slide.Stale = true; // its monitor geometry may be gone; layouts resume now
        var present = monitors.Select(m => m.DevicePath).ToHashSet(StringComparer.Ordinal);
        var changed = _workspace.OnMonitorsChanged(present, primary.DevicePath);
        EndLayoutsForDisplayChange(monitors, changed); // the others are re-applied by the passes below
        Log.Info($"Display change: {monitors.Count} monitors, {changed.Count} strips re-keyed.");
        foreach (var key in changed) RequestLayout(key); // other desktops' keys only refresh the state file
        RelayoutAll();
        UpdateSlidableAreas(monitors);
    }

    /// <summary>
    /// Windows that the user moved to another desktop (Task View), or that Windows moved off a deleted desktop,
    /// leave their strip and join the end of the target desktop's strip on the same monitor.
    /// </summary>
    private void FollowDesktopMoves()
    {
        var known = _workspace.Strips.Values.SelectMany(s => s.Columns).Select(c => c.Hwnd).ToList();
        int moved = known.Count(hwnd => FollowToItsDesktop(hwnd, _currentDesktop) == Follow.Moved);
        if (moved > 0) Log.Info($"{moved} windows followed a move to another desktop.");
    }

    /// <summary>
    /// Keeps a known window in the strip of the desktop it is really on: if Windows reports another desktop, it
    /// moves to the end of that desktop's strip on the same monitor. A window that looks pinned ("show on all
    /// desktops") is queued for <see cref="ConfirmPinned"/> instead of being moved.
    /// </summary>
    /// <param name="current">The current desktop, as fresh as the caller can get it.</param>
    private Follow FollowToItsDesktop(nint hwnd, Guid current)
    {
        if (_workspace.Find(hwnd) is not { } found) return Follow.Stays;
        var desktop = _desktops.DesktopOf(hwnd);
        if (current != Guid.Empty && Eligibility.IsPinned(desktop, current, _desktops.IsOnCurrentDesktop(hwnd)))
        {
            _pinCheck.Add(hwnd);
            if (!_pinTimer.Enabled) _pinTimer.Start();
            return Follow.PinnedPending;
        }
        if (desktop == Guid.Empty || desktop == found.Key.Desktop) return Follow.Stays;

        var target = found.Key with { Desktop = desktop };
        MoveToStrip(hwnd, target);
        RequestLayout(found.Key);
        RequestLayout(target);
        return Follow.Moved;
    }

    /// <summary>Windows still pinned after <see cref="PinConfirmMs"/> are restored and no longer managed.</summary>
    private void ConfirmPinned()
    {
        _pinTimer.Stop();
        var candidates = _pinCheck.ToList();
        _pinCheck.Clear();
        if (Paused) return;
        var current = _desktops.Current();
        if (current == Guid.Empty) return;

        foreach (var hwnd in candidates)
        {
            if (_workspace.Find(hwnd) is not { } found
                || !Eligibility.IsPinned(_desktops.DesktopOf(hwnd), current, _desktops.IsOnCurrentDesktop(hwnd))) continue;
            _pinned.Add(hwnd);
            Unmanage(hwnd, found.Key, "it is pinned to all desktops");
        }
    }

    /// <summary>Removes a window from its strip, puts it back at its original rect, and forgets it.</summary>
    private void Unmanage(nint hwnd, StripKey key, string why)
    {
        _workspace.Remove(hwnd);
        if (_originals.Remove(hwnd, out var o) && _query.Exists(hwnd))
        {
            var target = RestoreTarget(o.Original, Monitors.All());
            var foreground = _query.Foreground();
            if (_query.IsMinimized(hwnd)) _mover.RestoreMinimized(hwnd, target, o.WasMaximized);
            else _mover.Restore(hwnd, target, o.WasMaximized, IsOnCurrentDesktopOrFalse(hwnd));
            GiveForegroundBack(foreground);
        }
        _names.Remove(hwnd);
        _snap.Forget(hwnd);
        RequestLayout(key);
        Log.Info($"0x{hwnd:X} is no longer managed: {why}.");
    }

    /// <summary>The registry's current desktop, falling back to the cache when it can't be read.</summary>
    private Guid CurrentDesktopNow() => _desktops.Current() is var now && now != Guid.Empty ? now : _currentDesktop;

    /// <summary>Appends manageable windows on the current desktop that we haven't seen yet, left to right.</summary>
    private void AdoptUnknownOnCurrentDesktop()
    {
        var monitors = Monitors.All();
        var found = new List<(nint Hwnd, WindowFacts Facts, Rect Bounds)>();
        foreach (var hwnd in _query.TopLevelWindows())
        {
            if (_workspace.Find(hwnd) is not null || _pinned.Contains(hwnd)) continue;
            var facts = _query.Facts(hwnd, _currentDesktop);
            if (facts.DesktopId != _currentDesktop || !Eligibility.IsManageable(facts, _ignore, _query.SelfElevated)) continue;
            found.Add((hwnd, facts, _query.VisibleBounds(hwnd)));
        }

        foreach (var (hwnd, facts, bounds) in found.OrderBy(f => f.Bounds.X))
            AddWindow(hwnd, facts, afterFocused: false, null, bounds, monitors);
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
