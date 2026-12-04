using System.Diagnostics.CodeAnalysis;
using RibbonWin.Core;
using RibbonWin.Win32;

namespace RibbonWin.App;

/// <summary>One gesture-driven slide of one strip, from <see cref="TilingController.BeginSlide"/> to EndSlide / CancelSlide.</summary>
internal sealed class SlideSession(StripKey key, Rect workArea, StripEdges edges, int startOffset, int maxScroll)
{
    public StripKey Key { get; } = key;
    public Rect WorkArea { get; } = workArea;
    public StripEdges Edges { get; } = edges;
    /// <summary>The strip's scroll offset when the slide began.</summary>
    public int StartOffset { get; } = startOffset;
    /// <summary>Re-measured on every SlideTo / SettleTarget: windows can open or close mid-slide.</summary>
    public int MaxScroll { get; internal set; } = maxScroll;
    public int WorkWidth => WorkArea.Width;
    /// <summary>A display change made the session's monitor geometry stale: no more moves, and EndSlide only re-lays out.</summary>
    public bool Stale { get; internal set; }
    /// <summary>
    /// Per group (stack), its remembered window when the settle target was picked, so EndSlide focuses that window
    /// even if the strip changed since. Indexed like the settle FocusIndex, a group index.
    /// </summary>
    internal IReadOnlyList<nint> SettleColumns { get; set; } = [];
}

/// <summary>Gesture-driven scrolling of one strip (see GestureController), plus the pause and activation events it listens to.</summary>
internal sealed partial class TilingController
{
    private SlideSession? _slide;
    private IReadOnlyList<Rect> _slidable = [];

    /// <summary>Raised after Pause and Resume.</summary>
    public event Action? PausedChanged;

    /// <summary>Raised when any non-shell window (managed or not) gets the foreground; carries that window.</summary>
    public event Action<nint>? WindowActivated;

    /// <summary>Bounds of the monitors whose current-desktop strip can slide now (empty while paused).</summary>
    public IReadOnlyList<Rect> SlidableAreas => _slidable;

    /// <summary>Raised on the UI thread when <see cref="SlidableAreas"/> changes.</summary>
    public event Action<IReadOnlyList<Rect>>? SlidableAreasChanged;

    /// <summary>
    /// Starts sliding the strip under the cursor on the current desktop. False if paused, the strip is empty, or
    /// everything already fits. Until EndSlide / CancelSlide, that strip's normal layouts, snap detection and drag
    /// reordering are suspended. A temporary layout on that strip ends first (only if the slide starts).
    /// </summary>
    public bool BeginSlide([NotNullWhen(true)] out SlideSession? session)
    {
        session = null;
        if (Paused) return false;
        if (_slide is not null) CancelSlide(_slide);

        var monitor = Monitors.UnderCursor();
        var key = new StripKey(_currentDesktop, monitor.DevicePath);
        if (!_workspace.Strips.TryGetValue(key, out var strip) || strip.Columns.Count == 0) return false;
        int max = Layout.MaxScroll(strip, monitor.WorkArea, _layout);
        if (max == 0) return false; // nothing can slide: a layout stays on (Alt+wheel isn't even caught there)
        EndLayout(key, "gesture slide"); // three-finger slide and Alt+wheel: back to the strip first

        var edges = StripEdges.For(monitor.Bounds, Monitors.All().Select(m => m.Bounds).ToList(), _settings.Gap);
        session = _slide = new SlideSession(key, monitor.WorkArea, edges, Math.Clamp(strip.ScrollOffset, 0, max), max);
        return true;
    }

    /// <summary>Places the strip at <paramref name="offset"/> (clamped), minus maximized and dragged columns; hung windows are skipped.</summary>
    public void SlideTo(SlideSession s, double offset)
    {
        if (!IsLive(s, out var strip)) return;
        s.MaxScroll = Layout.MaxScroll(strip, s.WorkArea, _layout);
        ApplyLayout(strip, Layout.ComputeAt(strip, s.WorkArea, _layout, s.Edges, offset));
    }

    /// <summary>
    /// Where a release at <paramref name="offset"/> settles (<see cref="Carousel.SettleTarget"/>), using the strip as it
    /// is now. Velocity is in strip px/s, positive growing the offset.
    /// </summary>
    public (double Offset, int FocusIndex) SettleTarget(SlideSession s, double offset, double velocityPxPerSec)
    {
        if (!IsLive(s, out var strip)) return (Carousel.Clamp(offset, s.MaxScroll), -1);
        s.MaxScroll = Layout.MaxScroll(strip, s.WorkArea, _layout);
        s.SettleColumns = Enumerable.Range(0, strip.Groups.Count).Select(g => strip.RememberedWindow(g) ?? 0).ToList();
        return Settle(strip, s, offset, velocityPxPerSec, s.MaxScroll);
    }

    /// <summary>True if a new gesture now would pick another strip (pointer on another monitor, or another desktop).</summary>
    public bool IsElsewhere(SlideSession s) =>
        s.Key != new StripKey(_currentDesktop, Monitors.UnderCursor().DevicePath);

    /// <summary>
    /// Ends the slide: the strip keeps <paramref name="offset"/>, the group picked by <see cref="SettleTarget"/> has its
    /// remembered window focused and
    /// activated (unless <paramref name="focus"/> is false: the user activated a window mid-slide and keeps it), and
    /// normal layout resumes. The strip is re-read, since windows may have changed mid-slide.
    /// </summary>
    /// <returns>The window activated, or 0.</returns>
    public nint EndSlide(SlideSession s, double offset, int focusIndex, bool focus)
    {
        bool live = IsLive(s, out var strip);
        if (_slide != s) return 0;
        _slide = null;
        if (Paused) return 0;
        nint activated = 0;
        if (live && strip!.Columns.Count > 0)
        {
            int max = Layout.MaxScroll(strip, s.WorkArea, _layout);
            strip.ScrollOffset = (int)Math.Round(Carousel.Clamp(offset, max), MidpointRounding.AwayFromZero);
            if (!focus)
            {
                RequestLayout(s.Key);
                return 0;
            }
            nint target = focusIndex >= 0 && focusIndex < s.SettleColumns.Count ? s.SettleColumns[focusIndex] : 0;
            if (target == 0 || strip.IndexOf(target) < 0) // gone since the release: the group nearest the center now
                target = strip.RememberedWindow(Math.Max(0, Settle(strip, s, strip.ScrollOffset, 0, max).FocusIndex))
                    ?? strip.Columns[0].Hwnd;
            strip.Focus(target);
            if (!_query.IsMinimized(target) && !_query.IsHung(target))
            {
                _mover.Activate(target);
                activated = target;
            }
        }
        RequestLayout(s.Key);
        return activated;
    }

    /// <summary>Drops the slide without settling; the strip goes back to a normal layout at its own scroll offset.</summary>
    public void CancelSlide(SlideSession s)
    {
        if (_slide != s) return;
        _slide = null;
        if (!Paused) RequestLayout(s.Key);
    }

    /// <summary>
    /// <see cref="Carousel.SettleTarget"/> for this strip, per group (stack): FocusIndex is a group index, and focus only
    /// goes to a group the normal layout keeps in place.
    /// </summary>
    private (double Offset, int FocusIndex) Settle(Strip strip, SlideSession s, double offset, double velocity, int max) =>
        Carousel.SettleTarget(Layout.ColumnStarts(strip, s.WorkArea, _layout), Layout.ColumnXs(strip, s.WorkArea, _layout),
            Layout.ColumnWidths(strip, s.WorkArea, _layout), s.WorkWidth, offset, velocity, max, _settings.Gap);

    /// <summary>True while a (non-stale) slide owns this strip: its normal layouts, Snap detection and drag reordering wait.</summary>
    private bool IsSliding(StripKey key) => _slide is { Stale: false } s && s.Key == key;

    private bool IsLive(SlideSession s, [NotNullWhen(true)] out Strip? strip)
    {
        strip = null;
        return _slide == s && !Paused && !s.Stale && s.Key.Desktop == _currentDesktop
            && _workspace.Strips.TryGetValue(s.Key, out strip) && strip.Columns.Count > 0;
    }

    /// <summary>Moves a strip's windows, minus maximized ones and any the user is dragging (MOVESIZEEND re-lays out).</summary>
    private void ApplyLayout(Strip strip, IEnumerable<WindowPlacement> placements)
    {
        var skip = strip.Columns.Where(c => c.IsMaximized || _drags.IsActive(c.Hwnd)).Select(c => c.Hwnd).ToHashSet();
        var moves = placements.Where(p => !skip.Contains(p.Hwnd)).ToList();
        // Recorded before moving: LOCATIONCHANGE can be delivered while SetWindowPos is still running.
        _snap.BeginApply(moves, Environment.TickCount64);
        try { _mover.Apply(moves); }
        finally { _snap.EndApply(Environment.TickCount64); }
    }

    private void RaisePausedChanged()
    {
        // Pause is also the crash / exit path: a listener's failure must not stop it.
        try { PausedChanged?.Invoke(); }
        catch (Exception ex) { Log.Error("A pause listener failed.", ex); }
    }

    private void RaiseActivated(nint hwnd)
    {
        if (hwnd != 0 && !IsShellWindow(hwnd)) WindowActivated?.Invoke(hwnd);
    }

    /// <summary>
    /// Recomputes which monitors' current-desktop strips can slide (the Alt+wheel hook swallows only there) and raises
    /// <see cref="SlidableAreasChanged"/> if that changed.
    /// </summary>
    private void UpdateSlidableAreas(IReadOnlyList<MonitorInfo> monitors)
    {
        var areas = new List<Rect>();
        if (!Paused)
            foreach (var m in monitors)
                if (_workspace.Strips.TryGetValue(new StripKey(_currentDesktop, m.DevicePath), out var strip)
                    && strip.Columns.Count > 0 && Layout.MaxScroll(strip, m.WorkArea, _layout) > 0)
                    areas.Add(m.Bounds);
        if (areas.SequenceEqual(_slidable)) return;
        _slidable = areas;
        SlidableAreasChanged?.Invoke(areas);
    }
}
