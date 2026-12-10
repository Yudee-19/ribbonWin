using RibbonWin.Core;
using RibbonWin.Core.Ui;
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
    /// <summary>As <see cref="WindowQuery"/> names processes: the image file name without extension.</summary>
    private static readonly string OwnProcessName = Path.GetFileNameWithoutExtension(Environment.ProcessPath) ?? "RibbonWin";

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
    /// <summary>What the state file holds now, so plain focus scrolls don't rewrite it.</summary>
    private List<WindowState>? _lastSaved;
    private Settings _settings = null!;
    private IgnoreList _ignore = null!;
    private LayoutSettings _layout = null!;
    private Guid _currentDesktop;

    public bool Paused { get; private set; }

    /// <summary>Windows in the current desktop's strips (for the status text).</summary>
    public int TiledWindowCount => _workspace.KeysForDesktop(_currentDesktop).Sum(k => _workspace.Strips[k].Columns.Count);

    /// <summary>Monitors with at least one tiled window on the current desktop.</summary>
    public int TiledMonitorCount => _workspace.KeysForDesktop(_currentDesktop).Count(k => _workspace.Strips[k].Columns.Count > 0);

    /// <summary>Raised on the UI thread when <see cref="TiledWindowCount"/> or <see cref="TiledMonitorCount"/> changed.</summary>
    public event Action? CountsChanged;

    private (int Windows, int Monitors) _lastCounts;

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

    /// <summary>
    /// Loads the crash state file, adopts existing windows, and starts listening for events (<see cref="StartupMode.Tile"/>).
    /// Paused modes (a true first run, before the welcome tour's Start tiling; or the user had paused) adopt nothing:
    /// windows stay where they are until <see cref="Resume"/>. <see cref="StartupMode.PausedRestoringCrash"/> first puts
    /// the crash state file's windows back where they were, and deletes the file.
    /// </summary>
    public void Start(StartupMode mode = StartupMode.Tile)
    {
        if (_hooks is not null) return;
        if (PauseMemory.StartsPaused(mode))
        {
            Paused = true;
            _currentDesktop = _desktops.Current();
            if (mode == StartupMode.PausedRestoringCrash) RestoreSaved(StateStore.Load(_statePath));
            Log.Info(mode switch
            {
                StartupMode.FirstRunPaused => "Starting paused (first run: the welcome tour starts tiling).",
                StartupMode.PausedRestoringCrash => "Starting paused (paused before; the crash state file's windows were put back).",
                _ => "Starting paused (paused before quitting; resume from the tray, the shortcut or Settings).",
            });
            RaisePausedChanged();
        }
        else
        {
            AdoptExisting(StateStore.Load(_statePath));
        }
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
        UpdateSlidableAreas([]);
        Log.Info("Paused.");
        RaisePausedChanged();
    }

    public void Resume()
    {
        if (!Paused) return;
        Paused = false;
        AdoptExisting([]);
        Log.Info("Resumed.");
        RaisePausedChanged();
    }

    /// <summary>
    /// Uses new settings. Apps turned off (added to the ignore list) leave the strip now, back where they were; apps
    /// turned on again join it now.
    /// </summary>
    public void ApplySettings(Settings s)
    {
        var before = _settings.Ignore;
        UseSettings(s);
        if (!Paused)
        {
            ReleaseIgnored();
            var turnedOn = new HashSet<string>(before.Except(s.Ignore, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
            if (turnedOn.Count > 0) AdoptTurnedOn(turnedOn);
        }
        RelayoutAll();
    }

    /// <summary>
    /// Known windows whose app is now ignored leave their strip, back where they were, and are forgotten. Store app frames
    /// have their app's name read again first (it may have been unknown when they were adopted). The foreground window
    /// is given back afterwards.
    /// </summary>
    private void ReleaseIgnored()
    {
        var foreground = _query.Foreground();
        foreach (var (hwnd, names) in _names.ToList())
        {
            bool ignored = _ignore.Matches(names.Process, names.Class)
                || (HostedApps.IsFrame(names.Class) && RecheckHostedName(hwnd, names));
            if (ignored) Release(hwnd, "its app was turned off in Settings");
        }
        try { GiveForegroundBack(foreground); }
        catch (Exception ex) { Log.Error("Re-activating the foreground window failed.", ex); }
    }

    /// <summary>
    /// Stops managing one window and puts it back where it was before RibbonWin: in a strip, through
    /// <see cref="Unmanage"/>; hidden (an app in the tray, minimized or not), only its placement, so it is never shown or
    /// activated here; minimized and visible, its restore position.
    /// </summary>
    private void Release(nint hwnd, string why)
    {
        if (_workspace.Find(hwnd) is { } found)
        {
            Unmanage(hwnd, found.Key, why);
            return;
        }
        if (_originals.Remove(hwnd, out var o))
        {
            try
            {
                if (_query.Exists(hwnd))
                {
                    var target = RestoreTarget(o.Original, Monitors.All());
                    // Hidden first: a minimize-to-tray window is minimized AND hidden, and SW_SHOWMINNOACTIVE would show
                    // it again (its taskbar button comes back); SW_HIDE keeps it hidden and minimized.
                    if (!_query.IsVisible(hwnd)) _mover.RestoreHidden(hwnd, target, o.WasMaximized);
                    else if (_query.IsMinimized(hwnd)) _mover.RestoreMinimized(hwnd, target, o.WasMaximized);
                    else _mover.Restore(hwnd, target, o.WasMaximized, IsOnCurrentDesktopOrFalse(hwnd));
                }
            }
            catch (Exception ex)
            {
                Log.Error($"Restoring 0x{hwnd:X} failed.", ex);
            }
        }
        _workspace.Forget(hwnd);
        _names.Remove(hwnd);
        Log.Info($"0x{hwnd:X} (not in a strip) is no longer managed: {why}.");
    }

    /// <summary>
    /// A Store app frame (<see cref="HostedApps"/>): reads the name of the app inside it again and keeps a new one (one
    /// log line). True when that app is ignored, so the caller releases the window.
    /// </summary>
    private bool RecheckHostedName(nint hwnd, (string Process, string Class) names)
    {
        var resolved = WindowQuery.AppProcessName(hwnd);
        var update = HostedApps.Check(names.Process, resolved, names.Class, _ignore);
        if (update == NameUpdate.Same) return false;
        _names[hwnd] = (resolved, names.Class);
        Log.Info($"0x{hwnd:X} is {resolved}, not {names.Process}{(update == NameUpdate.RenamedAndIgnored ? "; that app is turned off" : "")}.");
        return update == NameUpdate.RenamedAndIgnored;
    }

    /// <summary>
    /// Apps turned on again (<paramref name="names"/>: process or class names just removed from the ignore list): only
    /// their open windows join the strip, like new windows. Other unmanaged windows are left alone.
    /// </summary>
    private void AdoptTurnedOn(HashSet<string> names)
    {
        var current = CurrentDesktopNow();
        foreach (var hwnd in _query.TopLevelWindows())
        {
            if (_workspace.Find(hwnd) is not null || !_query.IsVisible(hwnd)) continue;
            var facts = _query.Facts(hwnd, current);
            if (names.Contains(facts.ProcessName) || names.Contains(facts.ClassName)) Adopt(hwnd, afterFocused: false);
        }
    }

    /// <summary>
    /// Restores every window we adopted to its original rect, forgets all windows, and deletes the state file.
    /// Safe to call more than once and from crash handlers: each step is guarded. Re-maximizing activates windows,
    /// so the window that had the foreground gets it back at the end.
    /// </summary>
    public void RestoreAll()
    {
        KeyValuePair<nint, (Rect Original, bool WasMaximized)>[] snapshot;
        try { snapshot = _originals.ToArray(); }
        catch (InvalidOperationException) { snapshot = []; }
        IReadOnlyList<MonitorInfo> monitors = [];
        nint foreground = 0;
        if (snapshot.Length > 0)
        {
            try { monitors = Monitors.All(); }
            catch (Exception ex) { Log.Error("Enumerating monitors for restore failed.", ex); }
            try { foreground = _query.Foreground(); }
            catch (Exception ex) { Log.Error("Reading the foreground window failed.", ex); }
        }

        foreach (var (hwnd, (recorded, wasMaximized)) in snapshot)
        {
            try
            {
                if (!_query.Exists(hwnd)) continue;
                var original = RestoreTarget(recorded, monitors);
                // Moving a minimized window would only move its icon; set its restore position instead.
                if (_query.IsMinimized(hwnd)) _mover.RestoreMinimized(hwnd, original, wasMaximized);
                else _mover.Restore(hwnd, original, wasMaximized, IsOnCurrentDesktopOrFalse(hwnd));
            }
            catch (Exception ex)
            {
                Log.Error($"Restoring 0x{hwnd:X} failed.", ex);
            }
        }

        try { GiveForegroundBack(foreground); }
        catch (Exception ex) { Log.Error("Re-activating the foreground window failed.", ex); }

        _originals.Clear();
        _names.Clear();
        _snap.Clear();
        _drags.Clear(); // a drag interrupted by Pause never gets its MOVESIZEEND handled
        _pinCheck.Clear();
        _pinned.Clear();
        _pendingLayout.Clear();
        _slide = null;
        ClearLayouts();
        _workspace = new Workspace();
        _lastSaved = null;
        RaiseCountsIfChanged();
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
        if (Paused || OnLayoutHotkey(action)) return;
        if (HotkeyTarget() is not { } target || target.Strip.Focused is not { } focused) return;
        var (key, strip) = target;
        if (OnLayoutStripHotkey(action, key, strip)) return;

        switch (action)
        {
            case HotkeyAction.FocusLeft:
            case HotkeyAction.FocusRight:
                FocusAndActivate(key, strip, strip.NeighborGroupWindow(action == HotkeyAction.FocusLeft ? -1 : 1));
                break;
            case HotkeyAction.MoveLeft:
            case HotkeyAction.MoveRight:
                if (strip.MoveFocused(action == HotkeyAction.MoveLeft ? -1 : 1)) RequestLayout(key);
                break;
            case HotkeyAction.CycleWidth:
                strip.SetGroupWidth(focused.Hwnd, WidthSteps.Next(focused.Width, _settings.WidthSteps));
                RequestLayout(key);
                break;
            case HotkeyAction.StackLeft:
            case HotkeyAction.Unstack:
            case HotkeyAction.FocusUp:
            case HotkeyAction.FocusDown:
                OnStackHotkey(action, key, strip, focused);
                break;
            case HotkeyAction.SendToNextMonitor:
                var monitors = Monitors.All();
                if (monitors.Count < 2) return;
                int i = monitors.ToList().FindIndex(m => m.DevicePath == key.Monitor);
                var nextKey = key with { Monitor = monitors[(i + 1) % monitors.Count].DevicePath };
                MoveToStrip(focused.Hwnd, nextKey);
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
        // RibbonWin's own windows (Settings, the flyout) are never tiled.
        _ignore = new IgnoreList([.. s.Ignore, OwnProcessName]);
        _layout = new LayoutSettings(s.Gap, s.EdgeSliver);
    }

    // ---- Adoption ----

    /// <summary>
    /// Startup / resume: adopt every manageable window, ordered by the state file or by screen position. The state
    /// file is used only here: each entry matches at most once, and entries for windows that exist but aren't
    /// adopted now (minimized, hidden) only keep their original rect, so they are restored correctly later.
    /// </summary>
    private void AdoptExisting(IReadOnlyList<WindowState> saved)
    {
        var foreground = _query.Foreground();
        _currentDesktop = _desktops.Current();
        var monitors = Monitors.All();
        var unmatched = saved.ToList();
        var matched = new List<(nint Hwnd, WindowFacts Facts, WindowState State)>();
        var fresh = new List<(nint Hwnd, WindowFacts Facts, Rect Bounds)>();

        foreach (var hwnd in _query.TopLevelWindows())
        {
            if (_workspace.Find(hwnd) is not null) continue;
            var facts = _query.Facts(hwnd, _currentDesktop);
            if (!Eligibility.IsManageable(facts, _ignore, _query.SelfElevated)) continue;

            var state = StateStore.Match(unmatched, hwnd, facts.ProcessName, facts.ClassName);
            if (state is not null) unmatched.Remove(state);
            if (state is { Tiled: true })
            {
                matched.Add((hwnd, facts, state));
                continue;
            }
            // Minimized or hidden at the crash: its saved original is the real one, the current rect may not be.
            if (state is not null) _originals[hwnd] = (state.Original, state.WasMaximized);
            fresh.Add((hwnd, facts, _query.VisibleBounds(hwnd)));
        }

        var stacks = StateStore.StacksToRestore(saved, matched.Select(m => m.State.Hwnd).ToList());
        foreach (var (hwnd, facts, state) in matched
                     .OrderBy(m => m.State.Desktop)
                     .ThenBy(m => m.State.Monitor, StringComparer.Ordinal)
                     .ThenBy(m => m.State.Order))
        {
            AddWindow(hwnd, facts, afterFocused: false, state, null, monitors);
            if (stacks.TryGetValue(state.Hwnd, out var above)) RejoinSavedStack(hwnd, (nint)above);
        }

        foreach (var (hwnd, facts, bounds) in fresh.OrderBy(f => f.Bounds.X))
            AddWindow(hwnd, facts, afterFocused: false, null, bounds, monitors);

        int kept = KeepSavedOriginals(unmatched);

        foreach (var strip in _workspace.Strips.Values)
            if (!strip.Focus(foreground) && strip.Columns.Count > 0) strip.Focus(strip.Columns[0].Hwnd);
        GiveForegroundBack(foreground);

        Log.Info($"Adopted {matched.Count + fresh.Count} windows ({matched.Count} from the state file); "
            + $"kept the original rect of {kept} more.");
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
        bool restored = _workspace.SlotOf(hwnd) is not null; // coming back from minimized
        AddWindow(hwnd, facts, afterFocused, null, null, Monitors.All());
        // New or restored, it must be visible: back in its slot it isn't a cell window and would be parked.
        OnAdoptedIntoLayout(hwnd, restored ? "a window was restored" : "a new window opened");
    }

    /// <summary>
    /// Leftover state-file entries whose window still exists (minimized, hidden): remember the original rect, so
    /// adopting the window later doesn't take its current (possibly off-screen) rect as the original, and Quit
    /// restores it. Its strip position is not kept: when it comes back it is adopted like a new window.
    /// </summary>
    private int KeepSavedOriginals(IEnumerable<WindowState> leftovers)
    {
        int kept = 0;
        foreach (var state in leftovers)
        {
            var hwnd = (nint)state.Hwnd;
            if (_originals.ContainsKey(hwnd) || !_query.Exists(hwnd)) continue;
            var facts = _query.Facts(hwnd, _currentDesktop);
            if (StateStore.Match([state], hwnd, facts.ProcessName, facts.ClassName) is null) continue;
            _originals[hwnd] = (state.Original, state.WasMaximized);
            _names[hwnd] = (facts.ProcessName, facts.ClassName);
            kept++;
        }
        return kept;
    }

    /// <summary>
    /// Starting paused with a crash state file: every saved window that still exists goes back to its original rect,
    /// without being adopted, and the file is deleted (<see cref="RestoreAll"/>).
    /// </summary>
    private void RestoreSaved(IReadOnlyList<WindowState> saved)
    {
        try
        {
            int kept = KeepSavedOriginals(saved);
            Log.Info($"Paused with a crash state file: putting {kept} window(s) back where they were.");
        }
        catch (Exception ex)
        {
            Log.Error("Reading the crash state file's windows failed.", ex);
        }
        RestoreAll();
    }

    /// <summary>For restore paths (also crash handlers): an unknown desktop must not stop the restore itself.</summary>
    private bool IsOnCurrentDesktopOrFalse(nint hwnd)
    {
        try { return _desktops.IsOnCurrentDesktop(hwnd); }
        catch (Exception ex)
        {
            Log.Error($"Reading the desktop of 0x{hwnd:X} failed.", ex);
            return false;
        }
    }

    /// <summary>Re-activates the window that had the foreground if something we did took it away.</summary>
    private void GiveForegroundBack(nint foreground)
    {
        if (foreground == 0 || _query.Foreground() == foreground || !_query.Exists(foreground)) return;
        _mover.Activate(foreground);
    }

    private void AddWindow(nint hwnd, WindowFacts facts, bool afterFocused, WindowState? match, Rect? bounds,
        IReadOnlyList<MonitorInfo> monitors)
    {
        bool maximized = _query.IsMaximized(hwnd);
        var current = bounds ?? _query.VisibleBounds(hwnd);
        // Not from the state file and mostly off-screen (an app reopening at a saved off-screen spot, or one of our
        // parked or sliver positions): pull it back first, so neither the strip nor a later restore leaves it there.
        if (match is null && Geometry.IsMostlyOffScreen(current, monitors.Select(m => m.Bounds)))
        {
            var work = Monitors.ForWindow(hwnd).WorkArea;
            current = current with { X = work.X, Y = work.Y };
            _mover.Apply([new WindowPlacement(hwnd, current)]);
            Log.Info($"Pulled off-screen window 0x{hwnd:X} back to ({work.X},{work.Y}).");
        }

        if (match is not null)
            _originals[hwnd] = (match.Original, match.WasMaximized);
        else if (!_originals.ContainsKey(hwnd)) // keep the first original across minimize/restore
            _originals[hwnd] = (current, maximized);
        _names[hwnd] = (facts.ProcessName, facts.ClassName);

        // A column parked at a sliver fallback may count as on a neighboring monitor, so trust the saved monitor.
        var monitor = match is not null && monitors.Any(m => m.DevicePath == match.Monitor)
            ? match.Monitor
            : Monitors.ForWindow(hwnd).DevicePath;
        // Restored from minimized: back into its remembered slot if its strip is still here (same desktop, monitor present).
        if (match is null && _workspace.SlotOf(hwnd) is { } slot && slot.Key.Desktop == facts.DesktopId
            && monitors.Any(m => m.DevicePath == slot.Key.Monitor))
            monitor = slot.Key.Monitor;

        var key = new StripKey(facts.DesktopId, monitor);
        bool restored = match is null && _workspace.TryRestore(hwnd, key, maximized);
        // A column that was maximized in the strip comes back maximized; anything else is un-maximized to tile it.
        if (maximized && !(restored && _workspace.Find(hwnd)?.Column.IsMaximized == true)) _mover.Unmaximize(hwnd);
        if (!restored) _workspace.Add(hwnd, key, match?.Width ?? _settings.DefaultWidth, afterFocused);
        // After a crash while undocked: keep the home monitor, so the window goes back when that monitor returns.
        if (match?.HomeMonitor is { } home) _workspace.SeedHome(hwnd, home, match.Order);
        RequestLayout(key);
    }

    // ---- Events ----

    private void OnWinEvent(uint evt, nint hwnd)
    {
        if (Paused)
        {
            // Paused swipes still track Task View / show desktop: a window the user activates resets them.
            if (evt == EventHooks.SystemForeground) RaiseActivated(hwnd);
            return;
        }
        // A Store app frame may have been adopted before its app was known (named ApplicationFrameHost): read the name
        // again on its next events, and let it go if that app is turned off.
        if (evt is EventHooks.ObjectShow or EventHooks.MinimizeEnd or EventHooks.ObjectUncloaked
                or EventHooks.SystemForeground or EventHooks.ObjectLocationChange
            && _names.TryGetValue(hwnd, out var names) && HostedApps.ShouldResolve(names.Process, names.Class)
            && RecheckHostedName(hwnd, names))
        {
            var foreground = _query.Foreground();
            Release(hwnd, "its app is turned off in Settings");
            try { GiveForegroundBack(foreground); }
            catch (Exception ex) { Log.Error("Re-activating the foreground window failed.", ex); }
            return;
        }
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
                OnGone(hwnd, destroyed: false);
                break;
            case EventHooks.MinimizeStart:
                OnGone(hwnd, destroyed: false, minimized: true);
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
                RaiseActivated(hwnd);
                OnForeground(hwnd);
                break;
            case EventHooks.MoveSizeStart:
                // The start rect tells a border resize from a move at MOVESIZEEND.
                _drags.OnMoveSizeStart(hwnd, _workspace.Find(hwnd) is null ? null : _query.VisibleBounds(hwnd));
                break;
            case EventHooks.MoveSizeEnd:
                OnMoveSizeEnd(hwnd);
                break;
            case EventHooks.ObjectLocationChange:
                OnLocationChange(hwnd);
                break;
        }
    }

    /// <param name="minimized">The window was minimized: it keeps its slot (see <see cref="Workspace.Minimize"/>) and
    /// goes back there when restored.</param>
    private void OnGone(nint hwnd, bool destroyed, bool minimized = false)
    {
        if (destroyed)
        {
            _workspace.Forget(hwnd); // a minimized window's slot
            // The handle may be reused by a new window, so forget everything about it.
            _originals.Remove(hwnd);
            _names.Remove(hwnd);
            _snap.Forget(hwnd);
            _drags.OnMoveSizeEnd(hwnd);
            _pinned.Remove(hwnd);
            ForgetRecency(hwnd);
        }

        if (_workspace.Find(hwnd) is not { } found) return;
        // Hidden by a desktop switch: it stays in its strip on the other desktop.
        if (!destroyed && (_query.CloakOf(hwnd) & CloakKind.Shell) != 0 && _desktops.DesktopOf(hwnd) != _currentDesktop) return;

        bool wasFocused = found.Strip.Focused?.Hwnd == hwnd;
        if (minimized) _workspace.Minimize(hwnd);
        else _workspace.Remove(hwnd);
        RequestLayout(found.Key);
        if (OnLayoutWindowGone(hwnd, found.Key, wasFocused)) return;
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
            TouchIfManaged(hwnd);
            return;
        }

        if (FollowToItsDesktop(hwnd, _currentDesktop) == Follow.Moved) found = _workspace.Find(hwnd)!;
        if (!OnLayoutForeground(hwnd, found.Key)) return;
        _snap.Rearm(hwnd);
        found.Strip.Focus(hwnd);
        RequestLayout(found.Key);
    }

    private void OnMoveSizeEnd(nint hwnd)
    {
        // Mid-slide the drop isn't read as a reorder; EndSlide re-lays out the strip.
        if (!_drags.OnMoveSizeEnd(hwnd, out var start) || _workspace.Find(hwnd) is not { } found || IsSliding(found.Key))
            return;
        _snap.Rearm(hwnd);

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
            MoveToStrip(hwnd, target);
            RequestLayout(found.Key);
            RequestLayout(target);
            return;
        }
        // With a layout on, the strip isn't changed: a dragged window only leaves its cell (or stays parked). If it
        // was the last cell window, the layout ends here and the drop below applies as usual.
        if (HasLayout(found.Key) && ReleaseFromLayout(hwnd, found.Key, found.Strip, "dragged") != ReleaseResult.NoCellWindowLeft)
        {
            RequestLayout(found.Key);
            return;
        }

        var visible = _query.VisibleBounds(hwnd);
        var work = monitor.WorkArea;
        // A border resize keeps the window's place and stack; Width sets its whole group's (the next layout re-splits
        // the heights). A move leaves its stack first, since DropIndex, MoveTo and Width act on whole groups.
        bool resized = start is { } before && DragClassifier.Classify(before, visible) == DragKind.Resize;
        if (!resized) LeaveStack(found.Strip, hwnd, "dragged");
        found.Column.Width = WidthSteps.Nearest(visible.Width, work.Width, _settings.Gap, _settings.WidthSteps);
        if (!resized) found.Strip.MoveTo(hwnd, Layout.DropIndex(found.Strip, work, _layout, visible.X + visible.Width / 2));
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

        // Keyboard Snap / Snap Layouts / Win+Shift+Arrow: a resize or move we didn't cause, outside a user drag.
        // SnapDetector ignores our own moves (including events delivered re-entrantly during Apply) and windows
        // that refuse a rect, and counts a change once, so the one layout below can't loop. A parked window never
        // counts: its late DPI rescale must not be read as the user sending it to the neighbor monitor.
        // While a display change settles, Windows itself moves and resizes windows; that is not a Snap. Nor is anything
        // during a gesture slide of this strip.
        if (maximized || _drags.IsActive(hwnd) || _display?.Settling == true || IsSliding(found.Key)) return;
        var visible = _query.VisibleBounds(hwnd);
        if (!_snap.IsUserChange(hwnd, visible, Environment.TickCount64, out var before)) return;

        var monitor = Monitors.ForWindow(hwnd);
        if (monitor.DevicePath != found.Key.Monitor) // sent to another monitor: it joins that monitor's strip
        {
            var target = found.Key with { Monitor = monitor.DevicePath };
            MoveToStrip(hwnd, target);
            RequestLayout(found.Key);
            RequestLayout(target);
            return;
        }
        // With a layout on, the strip isn't changed: a snapped cell window only leaves its cell. If it was the last
        // cell window, the layout ends here and the usual Snap rules below apply.
        if (HasLayout(found.Key))
        {
            switch (ReleaseFromLayout(hwnd, found.Key, found.Strip, "snapped"))
            {
                case ReleaseResult.Released: return;
                case ReleaseResult.NotACellWindow: RequestLayout(found.Key); return;
            }
        }

        var width = WidthSteps.Nearest(visible.Width, monitor.WorkArea.Width, _settings.Gap, _settings.WidthSteps);
        bool sameStep = Math.Abs(width - found.Column.Width) < 1e-6;
        // A stacked window moved sideways or to another width step (Win+Left/Right) leaves its stack first, so Width
        // below sets only its own column. A height-only change (an app resizing itself, Win+Shift+Up) keeps it stacked.
        bool unstacked = (!sameStep || Math.Abs(visible.X - before.X) > SnapThresholdPx)
            && LeaveStack(found.Strip, hwnd, "snapped");
        if (sameStep)
        {
            // Same step (a snap to the other half overlaps the neighbors): re-lay out once, so an app that moves
            // itself back after our move can't loop. Leaving a stack is a one-time change, so it always re-lays out.
            if (unstacked || _snap.TrySameStepRelayout(hwnd)) RequestLayout(found.Key);
            return;
        }
        _snap.Rearm(hwnd);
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
        var allBounds = monitors.Select(m => m.Bounds).ToList();

        foreach (var key in keys)
        {
            // Strips on other desktops are laid out when their desktop becomes current.
            if (key.Desktop != _currentDesktop || !_workspace.Strips.TryGetValue(key, out var strip)) continue;
            if (monitors.FirstOrDefault(m => m.DevicePath == key.Monitor) is not { } monitor) continue;
            if (IsSliding(key)) continue; // EndSlide / CancelSlide requests this strip's layout again

            var edges = StripEdges.For(monitor.Bounds, allBounds, _settings.Gap);
            if (LayoutStillOn(key, strip) is { } layout) ApplyActiveLayout(strip, layout, monitor.WorkArea, edges);
            else ApplyLayout(strip, Layout.Compute(strip, monitor.WorkArea, _layout, edges));
        }
        UpdateSlidableAreas(monitors);
        RaiseCountsIfChanged();

        // Every workspace change ends in a layout request, so this is where the state file is refreshed.
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void RaiseCountsIfChanged()
    {
        var counts = (TiledWindowCount, TiledMonitorCount);
        if (counts == _lastCounts) return;
        _lastCounts = counts;
        // Also reached from RestoreAll (the exit path): a listener's failure must not stop it.
        try { CountsChanged?.Invoke(); }
        catch (Exception ex) { Log.Error("A status listener failed.", ex); }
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
                    key.Desktop, key.Monitor, _workspace.HomeMonitorOf(column.Hwnd), i, column.Width)
                    { StackedOnPrevious = column.StackedOnPrevious });
            }
        }
        // Known windows outside every strip (minimized, hidden): only their original rect matters after a crash.
        foreach (var (hwnd, o) in _originals)
        {
            if (_workspace.Find(hwnd) is not null || !_names.TryGetValue(hwnd, out var n)) continue;
            states.Add(new WindowState(hwnd, n.Process, n.Class, o.Original, o.WasMaximized,
                Guid.Empty, "", null, -1, _settings.DefaultWidth, Tiled: false));
        }

        if (_lastSaved is not null && states.SequenceEqual(_lastSaved)) return;
        try
        {
            StateStore.Save(_statePath, states);
            _lastSaved = states;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Saving the state file failed.", ex);
        }
    }
}
