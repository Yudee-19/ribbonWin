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
    /// <summary>The strip's columns when the settle target was picked, so EndSlide focuses that window even if the strip changed since.</summary>
    internal IReadOnlyList<nint> SettleColumns { get; set; } = [];
}

/// <summary>Gesture-driven scrolling of one strip (see GestureController), plus the pause and activation events it listens to.</summary>
internal sealed partial class TilingController
{
    private SlideSession? _slide;

    /// <summary>Raised after Pause and Resume.</summary>
    public event Action? PausedChanged;

    /// <summary>Raised when any non-shell window (managed or not) gets the foreground.</summary>
    public event Action? WindowActivated;

    /// <summary>
    /// Starts sliding the strip under the cursor on the current desktop. False if paused, the strip is empty, or
    /// everything already fits. Until EndSlide / CancelSlide, that strip's normal layouts, snap detection and drag
    /// reordering are suspended.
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
        if (max == 0) return false;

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
        s.SettleColumns = strip.Columns.Select(c => c.Hwnd).ToList();
        return Settle(strip, s, offset, velocityPxPerSec, s.MaxScroll);
    }

    /// <summary>True if a new gesture now would pick another strip (pointer on another monitor, or another desktop).</summary>
    public bool IsElsewhere(SlideSession s) =>
        s.Key != new StripKey(_currentDesktop, Monitors.UnderCursor().DevicePath);

    /// <summary>
    /// Ends the slide: the strip keeps <paramref name="offset"/>, the column picked by <see cref="SettleTarget"/> is focused
    /// and activated, and normal layout resumes. The strip is re-read, since windows may have changed mid-slide.
    /// </summary>
    public void EndSlide(SlideSession s, double offset, int focusIndex)
    {
        bool live = IsLive(s, out var strip);
        if (_slide != s) return;
        _slide = null;
        if (Paused) return;
        if (live && strip!.Columns.Count > 0)
        {
            int max = Layout.MaxScroll(strip, s.WorkArea, _layout);
            strip.ScrollOffset = (int)Math.Round(Carousel.Clamp(offset, max), MidpointRounding.AwayFromZero);
            nint target = focusIndex >= 0 && focusIndex < s.SettleColumns.Count ? s.SettleColumns[focusIndex] : 0;
            if (strip.IndexOf(target) < 0) // gone since the release: the column nearest the center now
                target = strip.Columns[Math.Max(0, Settle(strip, s, strip.ScrollOffset, 0, max).FocusIndex)].Hwnd;
            strip.Focus(target);
            if (!_query.IsMinimized(target) && !_query.IsHung(target)) _mover.Activate(target);
        }
        RequestLayout(s.Key);
    }

    /// <summary>Drops the slide without settling; the strip goes back to a normal layout at its own scroll offset.</summary>
    public void CancelSlide(SlideSession s)
    {
        if (_slide != s) return;
        _slide = null;
        if (!Paused) RequestLayout(s.Key);
    }

    /// <summary><see cref="Carousel.SettleTarget"/> for this strip; focus only goes to a column the normal layout keeps in place.</summary>
    private (double Offset, int FocusIndex) Settle(Strip strip, SlideSession s, double offset, double velocity, int max)
    {
        var widths = strip.Columns.Select(c => WidthSteps.ColumnPixelWidth(c.Width, s.WorkWidth, _settings.Gap)).ToList();
        return Carousel.SettleTarget(Layout.ColumnStarts(strip, s.WorkArea, _layout), Layout.ColumnXs(strip, s.WorkArea, _layout),
            widths, s.WorkWidth, offset, velocity, max, _settings.Gap);
    }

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
        if (hwnd != 0 && !IsShellWindow(hwnd)) WindowActivated?.Invoke();
    }
}
