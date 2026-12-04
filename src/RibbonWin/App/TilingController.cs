using RibbonWin.Core;
using RibbonWin.Win32;
using LayoutSettings = RibbonWin.Core.LayoutSettings;
using WinFormsTimer = System.Windows.Forms.Timer;

namespace RibbonWin.App;

/// <summary>
/// Turns window events and hotkeys into Workspace changes and applies the resulting layout.
/// Everything here runs on the UI thread (WinEvent callbacks, timers, hotkeys).
/// Virtual-desktop and display handling is in TilingController.Displays.cs.
/// </summary>
internal sealed partial class TilingController : IDisposable
{
    private const int LayoutDelayMs = 30;
    private const int SaveDelayMs = 500;
    private const long SnapQuietMs = 150;
    private const int SnapThresholdPx = 20;

    private readonly VirtualDesktops _desktops;
    private readonly WindowQuery _query;
    private readonly WindowMover _mover = new();
    private readonly string _statePath;
    private readonly Dictionary<nint, (Rect Original, bool WasMaximized)> _originals = [];
    private readonly Dictionary<nint, (string Process, string Class)> _names = [];
    private readonly SnapDetector _snap = new(SnapQuietMs, SnapThresholdPx);
    private readonly DragTracker _drags = new();
    private readonly HashSet<StripKey> _pendingLayout = [];
    private readonly WinFormsTimer _layoutTimer = new() { Interval = LayoutDelayMs };
    private readonly WinFormsTimer _saveTimer = new() { Interval = SaveDelayMs };
    private EventHooks? _hooks;
    private DisplayWatcher? _display;
    private Workspace _workspace = new();
    private IReadOnlyList<WindowState> _saved = [];
    private Settings _settings = null!;
    private IgnoreList _ignore = null!;
    private LayoutSettings _layout = null!;
    private Guid _currentDesktop;

    public bool Paused { get; private set; }

    public TilingController(Settings settings, VirtualDesktops desktops, string statePath)
    {
        _desktops = desktops;
        _query = new WindowQuery(desktops);
        _statePath = statePath;
        UseSettings(settings);
        _layoutTimer.Tick += (_, _) => RunPendingLayouts();
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveState(); };
        _pinTimer.Tick += (_, _) => ConfirmPinned();
        _desktops.CurrentChanged += OnDesktopChanged;
    }

    /// <summary>Loads the crash state file, adopts existing windows, and starts listening for events.</summary>
    public void Start()
    {
        if (_hooks is not null) return;
        _saved = StateStore.Load(_statePath);
        AdoptExisting();
        _hooks = new EventHooks();
        _hooks.WinEvent += OnWinEvent;
        _display = new DisplayWatcher(SynchronizationContext.Current
            ?? throw new InvalidOperationException("Start must be called on the UI thread."));
        _display.Changed += OnDisplayChanged;
    }

    /// <summary>
    /// Restores every window and stops tiling: events are ignored and no timer runs until <see cref="Resume"/>.
    /// Also the exit path (quit, logoff, UI-thread crash), so nothing re-tiles or re-writes the state file afterwards.
    /// </summary>
    public void Pause()
    {
        if (Paused) return;
        Paused = true;
        RestoreAll();
        Log.Info("Paused.");
    }

    public void Resume()
    {
        if (!Paused) return;
        Paused = false;
        _saved = [];
        AdoptExisting();
        Log.Info("Resumed.");
    }

    public void ApplySettings(Settings s)
    {
        UseSettings(s);
        RelayoutAll();
    }

    /// <summary>
    /// Restores every window we adopted to its original rect, forgets all windows, and deletes the state file.
    /// Safe to call more than once and from crash handlers: each step is guarded.
    /// </summary>
    public void RestoreAll()
    {
        KeyValuePair<nint, (Rect Original, bool WasMaximized)>[] snapshot;
        try { snapshot = _originals.ToArray(); }
        catch (InvalidOperationException) { snapshot = []; }
        IReadOnlyList<MonitorInfo> monitors = [];
        if (snapshot.Length > 0)
        {
            try { monitors = Monitors.All(); }
            catch (Exception ex) { Log.Error("Enumerating monitors for restore failed.", ex); }
        }

        foreach (var (hwnd, (recorded, wasMaximized)) in snapshot)
        {
            try
            {
                if (!_query.Exists(hwnd)) continue;
                var original = RestoreTarget(recorded, monitors);
                // Moving a minimized window would only move its icon; set its restore position instead.
                if (_query.IsMinimized(hwnd)) _mover.RestoreMinimized(hwnd, original, wasMaximized);
                else _mover.Restore(hwnd, original, wasMaximized);
            }
            catch (Exception ex)
            {
                Log.Error($"Restoring 0x{hwnd:X} failed.", ex);
            }
        }

        _originals.Clear();
        _names.Clear();
        _snap.Clear();
        _drags.Clear(); // a drag interrupted by Pause never gets its MOVESIZEEND handled
        _pinCheck.Clear();
        _pinned.Clear();
        _pendingLayout.Clear();
        _workspace = new Workspace();
        _saved = [];
        try
        {
            _layoutTimer.Stop();
            _saveTimer.Stop();
            _pinTimer.Stop();
            if (File.Exists(_statePath)) StateStore.Delete(_statePath);
        }
        catch (Exception ex)
        {
            Log.Error("Cleaning up after restore failed.", ex);
        }
    }

    public void OnHotkey(HotkeyAction action)
    {
        if (action == HotkeyAction.TogglePause)
        {
            if (Paused) Resume(); else Pause();
            return;
        }
        if (Paused || HotkeyTarget() is not { } target || target.Strip.Focused is not { } focused) return;
        var (key, strip) = target;

        switch (action)
        {
            case HotkeyAction.FocusLeft:
            case HotkeyAction.FocusRight:
                if (strip.Neighbor(action == HotkeyAction.FocusLeft ? -1 : 1) is not { } next) return;
                strip.Focus(next);
                RequestLayout(key);
                _mover.Activate(next);
                break;
            case HotkeyAction.MoveLeft:
            case HotkeyAction.MoveRight:
                if (strip.MoveFocused(action == HotkeyAction.MoveLeft ? -1 : 1)) RequestLayout(key);
                break;
            case HotkeyAction.CycleWidth:
                focused.Width = WidthSteps.Next(focused.Width, _settings.WidthSteps);
                RequestLayout(key);
                break;
            case HotkeyAction.SendToNextMonitor:
                var monitors = Monitors.All();
                if (monitors.Count < 2) return;
                int i = monitors.ToList().FindIndex(m => m.DevicePath == key.Monitor);
                var nextKey = key with { Monitor = monitors[(i + 1) % monitors.Count].DevicePath };
                _workspace.MoveToStrip(focused.Hwnd, nextKey);
                RequestLayout(key);
                RequestLayout(nextKey);
                break;
        }
    }

    public void Dispose()
    {
        _desktops.CurrentChanged -= OnDesktopChanged;
        _hooks?.Dispose();
        _hooks = null;
        if (_display is not null) _display.Changed -= OnDisplayChanged;
        _display?.Dispose();
        _display = null;
        _layoutTimer.Dispose();
        _saveTimer.Dispose();
        _pinTimer.Dispose();
    }

    private void UseSettings(Settings s)
    {
        _settings = s;
        _ignore = new IgnoreList(s.Ignore);
        _layout = new LayoutSettings(s.Gap, s.EdgeSliver);
    }

    // ---- Adoption ----

    /// <summary>Startup / resume: adopt every manageable window, ordered by the state file or by screen position.</summary>
    private void AdoptExisting()
    {
        _currentDesktop = _desktops.Current();
        var monitors = Monitors.All();
        var matched = new List<(nint Hwnd, WindowFacts Facts, WindowState State)>();
        var fresh = new List<(nint Hwnd, WindowFacts Facts, Rect Bounds)>();

        foreach (var hwnd in _query.TopLevelWindows())
        {
            if (_workspace.Find(hwnd) is not null) continue;
            var facts = _query.Facts(hwnd, _currentDesktop);
            if (!Eligibility.IsManageable(facts, _ignore, _query.SelfElevated)) continue;

            if (StateStore.Match(_saved, hwnd, facts.ProcessName, facts.ClassName) is { } state)
            {
                matched.Add((hwnd, facts, state));
                continue;
            }

            var bounds = _query.VisibleBounds(hwnd);
            if (IsMostlyOffScreen(bounds, monitors))
            {
                var work = Monitors.ForWindow(hwnd).WorkArea;
                bounds = bounds with { X = work.X, Y = work.Y };
                _mover.Apply([new WindowPlacement(hwnd, bounds)]);
                Log.Info($"Pulled off-screen window 0x{hwnd:X} back to ({work.X},{work.Y}).");
            }
            fresh.Add((hwnd, facts, bounds));
        }

        foreach (var (hwnd, facts, state) in matched
                     .OrderBy(m => m.State.Desktop)
                     .ThenBy(m => m.State.Monitor, StringComparer.Ordinal)
                     .ThenBy(m => m.State.Order))
            AddWindow(hwnd, facts, afterFocused: false, state, null, monitors);

        foreach (var (hwnd, facts, bounds) in fresh.OrderBy(f => f.Bounds.X))
            AddWindow(hwnd, facts, afterFocused: false, null, bounds, monitors);

        var foreground = _query.Foreground();
        foreach (var strip in _workspace.Strips.Values)
            if (!strip.Focus(foreground) && strip.Columns.Count > 0) strip.Focus(strip.Columns[0].Hwnd);

        Log.Info($"Adopted {matched.Count + fresh.Count} windows ({matched.Count} from the state file).");
        // Seeded homes whose monitor is already back (re-docked before the restart) go home now.
        if (matched.Any(m => m.State.HomeMonitor is not null)) OnDisplayChanged();
        RelayoutAll();
    }

    private void Adopt(nint hwnd, bool afterFocused)
    {
        if (_workspace.Find(hwnd) is not null || _pinned.Contains(hwnd) || !_query.IsTopLevel(hwnd)) return;
        // Fresh, not the cache: mid-switch the cache is stale and the pinned rule would reject the window.
        var facts = _query.Facts(hwnd, CurrentDesktopNow());
        if (!Eligibility.IsManageable(facts, _ignore, _query.SelfElevated)) return;
        var match = StateStore.Match(_saved, hwnd, facts.ProcessName, facts.ClassName);
        AddWindow(hwnd, facts, afterFocused, match, null, Monitors.All());
    }

    private void AddWindow(nint hwnd, WindowFacts facts, bool afterFocused, WindowState? match, Rect? bounds,
        IReadOnlyList<MonitorInfo> monitors)
    {
        bool maximized = _query.IsMaximized(hwnd);
        if (match is not null)
            _originals[hwnd] = (match.Original, match.WasMaximized);
        else if (!_originals.ContainsKey(hwnd)) // keep the first original across minimize/restore
            _originals[hwnd] = (bounds ?? _query.VisibleBounds(hwnd), maximized);
        _names[hwnd] = (facts.ProcessName, facts.ClassName);

        // An off-screen column's body can sit on a neighboring monitor, so trust the saved monitor if it still exists.
        var monitor = match is not null && monitors.Any(m => m.DevicePath == match.Monitor)
            ? match.Monitor
            : Monitors.ForWindow(hwnd).DevicePath;
        if (maximized) _mover.Unmaximize(hwnd);

        var key = new StripKey(facts.DesktopId, monitor);
        _workspace.Add(hwnd, key, match?.Width ?? _settings.DefaultWidth, afterFocused);
        // After a crash while undocked: keep the home monitor, so the window goes back when that monitor returns.
        if (match?.HomeMonitor is { } home) _workspace.SeedHome(hwnd, home, match.Order);
        RequestLayout(key);
    }

    private static bool IsMostlyOffScreen(Rect r, IReadOnlyList<MonitorInfo> monitors)
    {
        long area = (long)r.Width * r.Height;
        if (area <= 0) return false;
        foreach (var m in monitors)
        {
            var b = m.Bounds;
            long w = Math.Max(0, Math.Min(r.Right, b.Right) - Math.Max(r.X, b.X));
            long h = Math.Max(0, Math.Min(r.Bottom, b.Bottom) - Math.Max(r.Y, b.Y));
            if (w * h * 2 >= area) return false;
        }
        return true;
    }

    // ---- Events ----

    private void OnWinEvent(uint evt, nint hwnd)
    {
        if (Paused) return;
        switch (evt)
        {
            case EventHooks.ObjectShow:
            case EventHooks.MinimizeEnd:
                Adopt(hwnd, afterFocused: true);
                break;
            case EventHooks.ObjectUncloaked:
                // A known window uncloaking may have been moved onto this desktop (Task View).
                if (_workspace.Find(hwnd) is not null) FollowToItsDesktop(hwnd, CurrentDesktopNow());
                else Adopt(hwnd, afterFocused: true);
                break;
            case EventHooks.ObjectDestroy:
                OnGone(hwnd, destroyed: true);
                break;
            case EventHooks.ObjectHide:
            case EventHooks.MinimizeStart:
                OnGone(hwnd, destroyed: false);
                break;
            case EventHooks.ObjectCloaked:
                // Moved to another desktop (Task View) while we stay here: it leaves this strip now.
                if (_workspace.Find(hwnd) is not null
                    && FollowToItsDesktop(hwnd, CurrentDesktopNow()) == Follow.Stays
                    && _desktops.DesktopOf(hwnd) == _currentDesktop
                    && (_query.CloakOf(hwnd) & CloakKind.Shell) == 0)
                    OnGone(hwnd, destroyed: false);
                break;
            case EventHooks.SystemForeground:
                // Cheap re-check: a switch can show up here before the registry watcher reports it.
                if (_desktops.Current() is var current && current != Guid.Empty && current != _currentDesktop)
                    OnDesktopChanged();
                OnForeground(hwnd);
                break;
            case EventHooks.MoveSizeStart:
                _drags.OnMoveSizeStart(hwnd);
                break;
            case EventHooks.MoveSizeEnd:
                OnMoveSizeEnd(hwnd);
                break;
            case EventHooks.ObjectLocationChange:
                OnLocationChange(hwnd);
                break;
        }
    }

    private void OnGone(nint hwnd, bool destroyed)
    {
        if (destroyed)
        {
            // The handle may be reused by a new window, so forget everything about it.
            _originals.Remove(hwnd);
            _names.Remove(hwnd);
            _snap.Forget(hwnd);
            _drags.OnMoveSizeEnd(hwnd);
            _pinned.Remove(hwnd);
        }

        if (_workspace.Find(hwnd) is not { } found) return;
        // Hidden by a desktop switch: it stays in its strip on the other desktop.
        if (!destroyed && (_query.CloakOf(hwnd) & CloakKind.Shell) != 0 && _desktops.DesktopOf(hwnd) != _currentDesktop) return;

        bool wasFocused = found.Strip.Focused?.Hwnd == hwnd;
        _workspace.Remove(hwnd);
        RequestLayout(found.Key);
        if (wasFocused && found.Key.Desktop == _currentDesktop && found.Strip.Focused is { } next
            && ShouldHandFocusTo(next.Hwnd, hwnd, found.Key))
            _mover.Activate(next.Hwnd);
    }

    /// <summary>
    /// Hand focus to the strip's neighbor only when the user's focus was on the removed window (or on nothing,
    /// the shell, or a window Windows picked from the same strip, which would make the strip jump). Never steal it
    /// from an app elsewhere, and never during a mass minimize (the neighbor is already minimized).
    /// </summary>
    private bool ShouldHandFocusTo(nint next, nint removed, StripKey key)
    {
        if (_query.IsMinimized(next)) return false;
        var foreground = _query.Foreground();
        if (foreground == 0 || foreground == removed) return true;
        if (_workspace.Find(foreground) is { } owner) return owner.Key == key;
        // Unmanaged foreground: Windows fell back to the shell / desktop on this monitor, or the user is elsewhere.
        return !_query.IsMinimized(foreground)
            && Monitors.ForWindow(foreground).DevicePath == key.Monitor
            && IsShellWindow(foreground);
    }

    private bool IsShellWindow(nint hwnd) =>
        _query.ClassName(hwnd) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";

    private void OnForeground(nint hwnd)
    {
        if (_workspace.Find(hwnd) is not { } found)
        {
            Adopt(hwnd, afterFocused: true);
            return;
        }

        if (FollowToItsDesktop(hwnd, _currentDesktop) == Follow.Moved) found = _workspace.Find(hwnd)!;
        found.Strip.Focus(hwnd);
        RequestLayout(found.Key);
    }

    private void OnMoveSizeEnd(nint hwnd)
    {
        if (!_drags.OnMoveSizeEnd(hwnd) || _workspace.Find(hwnd) is not { } found) return;

        if (_query.IsMaximized(hwnd))
        {
            found.Column.IsMaximized = true;
            RequestLayout(found.Key);
            return;
        }

        var monitor = Monitors.ForWindow(hwnd);
        if (monitor.DevicePath != found.Key.Monitor)
        {
            var target = found.Key with { Monitor = monitor.DevicePath };
            _workspace.MoveToStrip(hwnd, target);
            RequestLayout(found.Key);
            RequestLayout(target);
            return;
        }

        var visible = _query.VisibleBounds(hwnd);
        var work = monitor.WorkArea;
        found.Column.Width = WidthSteps.Nearest(visible.Width, work.Width, _settings.Gap, _settings.WidthSteps);
        found.Strip.MoveTo(hwnd, Layout.DropIndex(found.Strip, work, _layout, visible.X + visible.Width / 2));
        RequestLayout(found.Key);
    }

    private void OnLocationChange(nint hwnd)
    {
        if (_workspace.Find(hwnd) is not { } found || _query.IsMinimized(hwnd)) return;

        bool maximized = _query.IsMaximized(hwnd);
        if (maximized != found.Column.IsMaximized)
        {
            found.Column.IsMaximized = maximized;
            RequestLayout(found.Key);
            return;
        }

        // Keyboard Snap / Snap Layouts: a resize we didn't cause, outside a user drag. SnapDetector ignores our
        // own moves (including events delivered re-entrantly during Apply) and windows that refuse a size.
        // While a display change settles, Windows itself moves and resizes windows; that is not a Snap.
        if (maximized || _drags.IsActive(hwnd) || _display?.Settling == true) return;
        var visible = _query.VisibleBounds(hwnd);
        if (!_snap.IsUserResize(hwnd, visible.Width, Environment.TickCount64)) return;
        if (Monitors.All().FirstOrDefault(m => m.DevicePath == found.Key.Monitor) is not { } monitor) return;

        var width = WidthSteps.Nearest(visible.Width, monitor.WorkArea.Width, _settings.Gap, _settings.WidthSteps);
        // Same step as now: a slow app settling near its column width (or refusing it). Re-laying out would loop.
        if (Math.Abs(width - found.Column.Width) < 1e-6) return;
        found.Column.Width = width;
        RequestLayout(found.Key);
    }

    private (StripKey Key, Strip Strip)? HotkeyTarget()
    {
        if (_workspace.Find(_query.Foreground()) is { } found) return (found.Key, found.Strip);
        var key = new StripKey(_currentDesktop, Monitors.UnderCursor().DevicePath);
        return _workspace.Strips.TryGetValue(key, out var strip) ? (key, strip) : null;
    }

    // ---- Layout and state ----

    private void RelayoutAll()
    {
        foreach (var key in _workspace.KeysForDesktop(_currentDesktop)) RequestLayout(key);
    }

    private void RequestLayout(StripKey key)
    {
        _pendingLayout.Add(key);
        if (!_layoutTimer.Enabled) _layoutTimer.Start();
    }

    private void RunPendingLayouts()
    {
        _layoutTimer.Stop();
        var keys = _pendingLayout.ToList();
        _pendingLayout.Clear();
        var monitors = Monitors.All();

        foreach (var key in keys)
        {
            // Strips on other desktops are laid out when their desktop becomes current.
            if (key.Desktop != _currentDesktop || !_workspace.Strips.TryGetValue(key, out var strip)) continue;
            if (monitors.FirstOrDefault(m => m.DevicePath == key.Monitor) is not { } monitor) continue;

            // Maximized windows are left alone, and so is a window the user is dragging (MOVESIZEEND re-lays out).
            var skip = strip.Columns.Where(c => c.IsMaximized || _drags.IsActive(c.Hwnd)).Select(c => c.Hwnd).ToHashSet();
            var placements = Layout.Compute(strip, monitor.WorkArea, _layout)
                .Where(p => !skip.Contains(p.Hwnd))
                .ToList();

            // Recorded before moving: LOCATIONCHANGE can be delivered while SetWindowPos is still running.
            _snap.BeginApply(placements.Select(p => (p.Hwnd, p.Rect.Width)), Environment.TickCount64);
            try { _mover.Apply(placements); }
            finally { _snap.EndApply(Environment.TickCount64); }
        }

        // Every workspace change ends in a layout request, so this is where the state file is refreshed.
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveState()
    {
        var states = new List<WindowState>();
        foreach (var (key, strip) in _workspace.Strips)
        {
            for (int i = 0; i < strip.Columns.Count; i++)
            {
                var column = strip.Columns[i];
                if (!_originals.TryGetValue(column.Hwnd, out var o) || !_names.TryGetValue(column.Hwnd, out var n)) continue;
                states.Add(new WindowState(column.Hwnd, n.Process, n.Class, o.Original, o.WasMaximized,
                    key.Desktop, key.Monitor, _workspace.HomeMonitorOf(column.Hwnd), i, column.Width));
            }
        }

        try
        {
            StateStore.Save(_statePath, states);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Saving the state file failed.", ex);
        }
    }
}
