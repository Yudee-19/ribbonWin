using System.Drawing;
using RibbonWin.Core;
using RibbonWin.Win32;

namespace RibbonWin.App;

/// <summary>
/// Temporary layouts: a placement override per strip (<see cref="ActiveLayout"/>). The strip is never changed by a
/// layout, so back to the strip is a normal layout pass. Recency (which windows a layout takes) is fed here too.
/// </summary>
internal sealed partial class TilingController
{
    private readonly Dictionary<StripKey, ActiveLayout> _layouts = [];
    private Recency _recency = new();

    /// <summary>The cursor position when the tray menu opened: tray items act on the strip under it.</summary>
    public Point? TrayPointer { get; set; }

    public bool HasLayout(StripKey key) => _layouts.ContainsKey(key);

    /// <summary>The current-desktop strip key of the monitor at a screen point.</summary>
    public StripKey StripAt(Point p) => new(_currentDesktop, Monitors.AtPoint(p.X, p.Y).DevicePath);

    /// <summary>The layout hotkeys (layoutTwo..layoutSix, layoutBack); false for any other action.</summary>
    private bool OnLayoutHotkey(HotkeyAction action)
    {
        LayoutShape? shape = action switch
        {
            HotkeyAction.LayoutTwo => LayoutShape.Two,
            HotkeyAction.LayoutThree => LayoutShape.Three,
            HotkeyAction.LayoutStackLeft => LayoutShape.StackLeft,
            HotkeyAction.LayoutStackRight => LayoutShape.StackRight,
            HotkeyAction.LayoutFour => LayoutShape.Four,
            HotkeyAction.LayoutFive => LayoutShape.Five,
            HotkeyAction.LayoutSix => LayoutShape.Six,
            _ => null,
        };
        if (shape is { } s) ApplyPreset(s, fromTray: false);
        else if (action == HotkeyAction.LayoutBack) BackToStrip();
        else return false;
        return true;
    }

    /// <summary>
    /// Lays out the target strip as <paramref name="shape"/> (or the shape that fits fewer windows), replacing any
    /// layout it has. Hotkeys target the focused window's strip if it is managed, else the strip under the pointer;
    /// tray items the strip under <see cref="TrayPointer"/>.
    /// </summary>
    public void ApplyPreset(LayoutShape shape, bool fromTray)
    {
        if (Paused) return;
        (StripKey Key, Strip Strip)? target = fromTray
            ? TrayPointer is { } p && StripAt(p) is var k && _workspace.Strips.TryGetValue(k, out var s) ? (k, s) : null
            : HotkeyTarget();
        if (target is not { } t) return;
        var (key, strip) = t;
        if (key.Desktop != _currentDesktop
            || Monitors.All().FirstOrDefault(m => m.DevicePath == key.Monitor) is not { } monitor) return;

        bool Eligible(nint h) => h != 0 && strip.IndexOf(h) >= 0 && !_query.IsMinimized(h) && !_query.IsMaximized(h)
            && !_query.IsHung(h);
        var order = strip.Columns.Select(c => c.Hwnd).ToList();
        int eligible = order.Count(Eligible);
        if (eligible == 0) return;

        var foreground = _query.Foreground();
        nint focused = strip.IndexOf(foreground) >= 0 ? foreground : strip.Focused?.Hwnd ?? 0;
        var fit = Presets.FitFor(shape, eligible);
        var picked = _recency.Pick(focused, order, Math.Max(0, strip.IndexOf(focused)), Eligible, Presets.Cells(fit));
        if (_slide is { } slide && slide.Key == key) CancelSlide(slide);

        _layouts[key] = new ActiveLayout(fit, picked, monitor.WorkArea);
        Log.Info($"Layout {fit} on, {picked.Count} windows (asked {shape}, {(fromTray ? "tray" : "hotkey")}).");
        strip.Focus(picked[0]);
        RequestLayout(key);
        // Above any maximized window of the strip (it keeps its place): cells in reverse order, then cell 1 activated.
        foreach (var h in picked.AsEnumerable().Reverse()) _mover.Raise(h);
        if (foreground != picked[0]) _mover.Activate(picked[0]);
    }

    /// <summary>Ends the layout of <paramref name="key"/> (default: the hotkey target strip); the strip re-lays out normally.</summary>
    public void BackToStrip(StripKey? key = null)
    {
        if (Paused) return;
        if ((key ?? HotkeyTarget()?.Key) is not { } k || !HasLayout(k)) return;
        if (_workspace.Strips.TryGetValue(k, out var strip)) strip.Focus(_query.Foreground()); // no-op if not in it
        EndLayout(k, "back to the strip");
    }

    /// <param name="relayout">False only from inside the layout pass, which lays the strip out normally itself.</param>
    private void EndLayout(StripKey key, string reason, bool relayout = true)
    {
        if (!_layouts.Remove(key, out var layout)) return;
        Log.Info($"Layout {layout.Shape} off ({reason}), {layout.CellWindows.Count(h => h != 0)} windows in cells.");
        if (relayout) RequestLayout(key);
    }

    /// <summary>
    /// The strip's layout, unless no cell window is left in the strip (all closed, minimized, snapped out or sent
    /// away): then the layout ends here, as an empty screen with every other window parked helps nobody.
    /// </summary>
    private ActiveLayout? LayoutStillOn(StripKey key, Strip strip)
    {
        if (!_layouts.TryGetValue(key, out var layout)) return null;
        if (layout.HasCellWindowIn(h => strip.IndexOf(h) >= 0)) return layout;
        EndLayout(key, "no cell windows left", relayout: false);
        return null;
    }

    /// <summary>
    /// Every move of a known window into another strip (Ctrl+Alt+N, a drag or snap to another monitor, a desktop
    /// move): like a new window, it arrives focused and must be visible, so the target strip's layout ends.
    /// </summary>
    private void MoveToStrip(nint hwnd, StripKey target)
    {
        _workspace.MoveToStrip(hwnd, target);
        EndLayout(target, "a window moved in");
    }

    /// <summary>Desktop switch: every layout ends.</summary>
    private void DropAllLayouts(string reason)
    {
        foreach (var key in _layouts.Keys.ToList()) EndLayout(key, reason);
    }

    /// <summary>
    /// A display change (already applied to the strips): layouts whose monitor is gone, whose work area changed or
    /// whose strip was re-keyed end; the others stay (a wallpaper change or a resume also raises the event).
    /// </summary>
    private void EndLayoutsForDisplayChange(IReadOnlyList<MonitorInfo> monitors, IReadOnlyList<StripKey> rekeyed)
    {
        Rect? WorkAreaNow(StripKey key) => monitors.FirstOrDefault(m => m.DevicePath == key.Monitor)?.WorkArea;
        foreach (var key in ActiveLayout.EndedByDisplayChange(_layouts.ToList(), WorkAreaNow, rekeyed))
            EndLayout(key, "display change");
    }

    /// <summary>
    /// Hotkeys on a strip with a layout: FocusUp/Down move between cells (true: handled). The strip shortcuts end the
    /// layout first and then act as usual (false).
    /// </summary>
    private bool OnLayoutStripHotkey(HotkeyAction action, StripKey key, Strip strip)
    {
        if (!_layouts.TryGetValue(key, out var layout)) return false;
        switch (action)
        {
            case HotkeyAction.FocusUp:
            case HotkeyAction.FocusDown:
                var next = layout.UpDown(_query.Foreground(), action == HotkeyAction.FocusUp ? -1 : 1,
                    h => strip.IndexOf(h) >= 0);
                if (next != 0) FocusAndActivate(key, strip, next);
                return true;
            case HotkeyAction.FocusLeft:
            case HotkeyAction.FocusRight:
            case HotkeyAction.MoveLeft:
            case HotkeyAction.MoveRight:
            case HotkeyAction.CycleWidth:
            case HotkeyAction.StackLeft:
            case HotkeyAction.Unstack:
                EndLayout(key, $"strip shortcut {action}");
                return false;
            default:
                return false;
        }
    }

    /// <summary>
    /// A managed window got the foreground. Feeds recency. A parked window of a strip with a layout ends the layout,
    /// except as Windows' fallback right after a cell window went away: then focus goes to the most recent cell
    /// window instead (false: the caller does nothing more). With no cell window left, the layout ends either way.
    /// </summary>
    private bool OnLayoutForeground(nint hwnd, StripKey key)
    {
        if (!_layouts.TryGetValue(key, out var layout) || !layout.IsParked(hwnd))
        {
            _recency.Touch(hwnd);
            return true;
        }
        long now = Environment.TickCount64;
        // The fallback FOREGROUND can arrive before the cell window's hide / minimize / destroy event.
        VacateGoneCells(layout, now);
        string reason = "a parked window was activated";
        if (layout.InGrace(now))
        {
            if (MostRecentCellWindow(key, layout) is not { } cell) reason = "no cell windows left";
            else if (_mover.Activate(cell)) return false;
            // Refused: the parked window keeps the foreground, so it must become visible.
            else reason = $"0x{cell:X} could not be activated";
        }
        _recency.Touch(hwnd);
        EndLayout(key, reason);
        return true;
    }

    /// <summary>Cell windows already gone (closed, minimized, hidden, cloaked by their app) leave their cell and start the grace.</summary>
    private void VacateGoneCells(ActiveLayout layout, long now)
    {
        foreach (var h in layout.CellWindows.Where(h => h != 0).ToList())
        {
            if (_query.Exists(h) && !_query.IsMinimized(h) && _query.IsVisible(h)
                && _query.CloakOf(h) is var cloak && (cloak == CloakKind.None || (cloak & CloakKind.Shell) != 0)) continue;
            layout.Vacate(h, now);
        }
    }

    /// <summary>
    /// A window of a strip with a layout closed, minimized or hid (already out of the strip). A cell window leaves its
    /// cell empty. If it had the focus, the most recent cell window gets it, never a parked one (true: handled).
    /// True for any window of such a strip, not only cell windows: the usual hand-off would activate the strip's
    /// focused neighbor, which is usually parked, and that activation would end the layout. If no cell window is
    /// left, the layout ends and the usual hand-off runs (false).
    /// </summary>
    private bool OnLayoutWindowGone(nint hwnd, StripKey key, bool wasFocused)
    {
        if (!_layouts.TryGetValue(key, out var layout)) return false;
        long now = Environment.TickCount64;
        layout.Vacate(hwnd, now);
        if (wasFocused) layout.StartGrace(now); // e.g. a snapped-out window: Windows' fallback follows here too
        if (!_workspace.Strips.TryGetValue(key, out var strip) || !layout.HasCellWindowIn(h => strip.IndexOf(h) >= 0))
        {
            EndLayout(key, "no cell windows left");
            return false;
        }
        if (wasFocused && key.Desktop == _currentDesktop && MostRecentCellWindow(key, layout) is { } cell
            && ShouldHandFocusTo(cell, hwnd, key))
            _mover.Activate(cell);
        return true;
    }

    /// <summary>
    /// A cell window the user snapped or dragged leaves its cell; it stays where the user put it. If it was the last
    /// cell window of the strip, the layout ends here (<see cref="ReleaseResult.NoCellWindowLeft"/>): the caller then
    /// applies its usual drop / Snap rules, and the strip re-lays out normally with them.
    /// </summary>
    private ReleaseResult ReleaseFromLayout(nint hwnd, StripKey key, Strip strip, string why)
    {
        if (!_layouts.TryGetValue(key, out var layout)) return ReleaseResult.NotACellWindow;
        var result = layout.Release(hwnd, h => strip.IndexOf(h) >= 0);
        if (result == ReleaseResult.NotACellWindow) return result;
        Log.Info($"0x{hwnd:X} was {why}: it left its layout cell.");
        // Re-laid out even when the Snap rules wouldn't (same width step): the parked windows must come back.
        if (result == ReleaseResult.NoCellWindowLeft) EndLayout(key, "no cell windows left");
        return result;
    }

    /// <summary>A newly adopted or restored window must be visible: it ends its strip's layout.</summary>
    private void OnAdoptedIntoLayout(nint hwnd, string reason)
    {
        if (_workspace.Find(hwnd) is { } found && HasLayout(found.Key)) EndLayout(found.Key, reason);
    }

    private nint? MostRecentCellWindow(StripKey key, ActiveLayout layout)
    {
        if (!_workspace.Strips.TryGetValue(key, out var strip)) return null;
        var cells = layout.CellWindows.Where(h => h != 0 && strip.IndexOf(h) >= 0).ToList();
        var pick = _recency.Pick(0, cells, 0, h => cells.Contains(h) && !_query.IsMinimized(h), 1);
        return pick.Count > 0 ? pick[0] : null;
    }

    /// <summary>The layout pass for a strip with a layout: cells, and one shared parked spot for its other windows.</summary>
    private void ApplyActiveLayout(Strip strip, ActiveLayout layout, Rect workArea, StripEdges edges)
    {
        int width = WidthSteps.ColumnPixelWidth(_settings.DefaultWidth, workArea.Width, _settings.Gap);
        var spot = Layout.ParkedSpot(workArea, _layout, edges, width);
        ApplyLayout(strip, layout.Placements(strip.Columns.Select(c => c.Hwnd), _settings.Gap, spot.Rect, spot.Parked));
    }

    private void ForgetRecency(nint hwnd) => _recency.Forget(hwnd);

    /// <summary>A window adopted on its activation counts as used, like any other activation.</summary>
    private void TouchIfManaged(nint hwnd)
    {
        if (_workspace.Find(hwnd) is not null) _recency.Touch(hwnd);
    }

    /// <summary>Pause / RestoreAll: layout state is dropped (the strips are gone too).</summary>
    private void ClearLayouts()
    {
        _layouts.Clear();
        _recency = new Recency();
    }
}
