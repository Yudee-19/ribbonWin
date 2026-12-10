using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class GestureRecognizerTests
{
    private static List<GestureEvent> FeedAll(GestureRecognizer r, IEnumerable<TouchFrame> frames)
    {
        var all = new List<GestureEvent>();
        foreach (var f in frames) all.AddRange(r.Feed(f));
        return all;
    }

    private static IEnumerable<TouchFrame> Path(int contacts, double t0, int steps, double x0, double y0, double x1, double y1)
    {
        for (int i = 0; i <= steps; i++)
        {
            double a = (double)i / steps;
            yield return new TouchFrame(t0 + i * 10, contacts, x0 + (x1 - x0) * a, y0 + (y1 - y0) * a);
        }
    }

    [Fact]
    public void ThreeFingerHorizontal_StartsSlide_ThenMoves_ThenEndsWithVelocity()
    {
        var r = new GestureRecognizer();
        var ev = FeedAll(r, Path(3, 0, 10, 0.5, 0.5, 0.6, 0.5));
        ev.AddRange(r.Feed(new TouchFrame(110, 2, 0.6, 0.5)));

        Assert.IsType<SlideStarted>(ev[0]);
        double sum = ev.OfType<SlideMoved>().Sum(m => m.DeltaX);
        Assert.Equal(0.1, sum, 9);
        var end = Assert.IsType<SlideEnded>(ev[^1]);
        Assert.InRange(end.VelocityX, 0.95, 1.05);
    }

    [Fact]
    public void SmallJitter_BelowLockThreshold_EmitsNothing()
    {
        var r = new GestureRecognizer();
        var ev = FeedAll(r, Path(3, 0, 10, 0.5, 0.5, 0.52, 0.51));
        ev.AddRange(r.Feed(new TouchFrame(110, 0, 0.52, 0.51)));
        Assert.Empty(ev);
    }

    [Fact]
    public void ThreeFingerUp_EmitsSwipedUpOnce()
    {
        var r = new GestureRecognizer();
        var ev = FeedAll(r, Path(3, 0, 10, 0.5, 0.6, 0.5, 0.4));
        ev.AddRange(FeedAll(r, Path(3, 110, 10, 0.5, 0.4, 0.5, 0.2)));
        ev.AddRange(r.Feed(new TouchFrame(300, 0, 0.5, 0.2)));
        Assert.Single(ev);
        Assert.IsType<SwipedUp>(ev[0]);
    }

    [Fact]
    public void ThreeFingerDown_EmitsSwipedDownOnce()
    {
        var r = new GestureRecognizer();
        var ev = FeedAll(r, Path(3, 0, 10, 0.5, 0.4, 0.5, 0.6));
        ev.AddRange(FeedAll(r, Path(3, 110, 10, 0.5, 0.6, 0.5, 0.8)));
        ev.AddRange(r.Feed(new TouchFrame(300, 2, 0.5, 0.8)));
        Assert.Single(ev);
        Assert.IsType<SwipedDown>(ev[0]);
    }

    [Fact]
    public void OneFingerLiftsMidSlide_EndsSlide()
    {
        var r = new GestureRecognizer();
        var ev = FeedAll(r, Path(3, 0, 5, 0.4, 0.5, 0.5, 0.5));
        ev.AddRange(r.Feed(new TouchFrame(60, 2, 0.9, 0.5)));
        var ended = Assert.IsType<SlideEnded>(ev[^1]);
        Assert.Single(ev.OfType<SlideEnded>());
        // 0.4 -> 0.5 over 50 ms; the 2-contact frame (X 0.9) must not be used.
        Assert.InRange(ended.VelocityX, 1.95, 2.05);
        Assert.Equal(0.1, ev.OfType<SlideMoved>().Sum(m => m.DeltaX), 9);
        // Remaining two fingers keep moving: nothing more.
        Assert.Empty(r.Feed(new TouchFrame(70, 2, 0.95, 0.5)));
    }

    [Fact]
    public void TwoFingers_Ignored()
    {
        var r = new GestureRecognizer();
        Assert.Empty(FeedAll(r, Path(2, 0, 10, 0.2, 0.5, 0.8, 0.5)));
    }

    [Fact]
    public void FourFingers_Ignored()
    {
        var r = new GestureRecognizer();
        Assert.Empty(FeedAll(r, Path(4, 0, 10, 0.2, 0.5, 0.8, 0.5)));
    }

    [Fact]
    public void FourthFingerMidSlide_EndsSlide_NoMoreUntilZero()
    {
        var r = new GestureRecognizer();
        var ev = FeedAll(r, Path(3, 0, 5, 0.4, 0.5, 0.5, 0.5));
        ev.AddRange(r.Feed(new TouchFrame(60, 4, 0.5, 0.5)));
        Assert.IsType<SlideEnded>(ev[^1]);
        Assert.Single(ev.OfType<SlideEnded>());

        // Back to 3 or down to 2: nothing until all fingers lift.
        Assert.Empty(FeedAll(r, Path(3, 70, 10, 0.5, 0.5, 0.8, 0.5)));
        Assert.Empty(r.Feed(new TouchFrame(200, 2, 0.8, 0.5)));
        Assert.Empty(FeedAll(r, Path(3, 210, 10, 0.5, 0.5, 0.8, 0.5)));

        r.Feed(new TouchFrame(400, 0, 0, 0));
        var fresh = FeedAll(r, Path(3, 500, 10, 0.3, 0.5, 0.5, 0.5));
        Assert.IsType<SlideStarted>(fresh[0]);
    }

    [Fact]
    public void FourThenThree_FromIdle_NothingUntilZero()
    {
        var r = new GestureRecognizer();
        Assert.Empty(r.Feed(new TouchFrame(0, 4, 0.5, 0.5)));
        // Dropping to three fingers (sideways, then up and down) never starts a gesture while any finger stays down.
        Assert.Empty(FeedAll(r, Path(3, 10, 10, 0.5, 0.5, 0.8, 0.5)));
        Assert.Empty(FeedAll(r, Path(3, 120, 10, 0.8, 0.5, 0.8, 0.1)));
        Assert.Empty(FeedAll(r, Path(3, 230, 10, 0.8, 0.1, 0.8, 0.9)));

        r.Feed(new TouchFrame(400, 0, 0, 0));
        var fresh = FeedAll(r, Path(3, 500, 10, 0.3, 0.5, 0.5, 0.5));
        Assert.IsType<SlideStarted>(fresh[0]);
    }

    [Fact]
    public void BlockUntilLift_MidSlide_NoEventsUntilZero_ThenFresh()
    {
        var r = new GestureRecognizer();
        var ev = FeedAll(r, Path(3, 0, 5, 0.4, 0.5, 0.5, 0.5));
        Assert.IsType<SlideStarted>(ev[0]);

        r.BlockUntilLift(); // the controller already settled the slide: no SlideEnded follows
        // A resting hand that then drifts up or down, or keeps sliding: nothing.
        Assert.Empty(FeedAll(r, Path(3, 2000, 10, 0.5, 0.5, 0.5, 0.1)));
        Assert.Empty(FeedAll(r, Path(3, 2110, 10, 0.5, 0.1, 0.9, 0.9)));
        Assert.Empty(r.Feed(new TouchFrame(2300, 2, 0.9, 0.9)));
        Assert.Empty(FeedAll(r, Path(3, 2310, 10, 0.5, 0.5, 0.5, 0.9)));

        Assert.Empty(r.Feed(new TouchFrame(2500, 0, 0, 0)));
        var fresh = FeedAll(r, Path(3, 2600, 10, 0.5, 0.5, 0.5, 0.3));
        Assert.Single(fresh.OfType<SwipedUp>());
    }

    [Fact]
    public void NewGesture_AfterRelease_StartsFresh()
    {
        var r = new GestureRecognizer();
        var first = FeedAll(r, Path(3, 0, 10, 0.5, 0.5, 0.6, 0.5));
        first.AddRange(r.Feed(new TouchFrame(110, 0, 0, 0)));
        Assert.IsType<SlideEnded>(first[^1]);

        var second = FeedAll(r, Path(3, 1000, 10, 0.8, 0.5, 0.7, 0.5));
        second.AddRange(r.Feed(new TouchFrame(1110, 1, 0.7, 0.5)));
        Assert.IsType<SlideStarted>(second[0]);
        Assert.Equal(-0.1, second.OfType<SlideMoved>().Sum(m => m.DeltaX), 9);
        Assert.IsType<SlideEnded>(second[^1]);
    }

    [Fact]
    public void PauseBeforeLift_VelocityZero()
    {
        var r = new GestureRecognizer();
        var ev = FeedAll(r, Path(3, 0, 10, 0.5, 0.5, 0.6, 0.5));
        ev.AddRange(r.Feed(new TouchFrame(300, 2, 0.6, 0.5)));
        Assert.Equal(0.0, Assert.IsType<SlideEnded>(ev[^1]).VelocityX);
    }

    [Fact]
    public void LeftwardSlide_NegativeVelocity()
    {
        var r = new GestureRecognizer();
        var ev = FeedAll(r, Path(3, 0, 10, 0.6, 0.5, 0.5, 0.5));
        ev.AddRange(r.Feed(new TouchFrame(110, 0, 0, 0)));
        Assert.InRange(Assert.IsType<SlideEnded>(ev[^1]).VelocityX, -1.05, -0.95);
    }
    [Fact]
    public void VerticalMoves_Off_ByDefault_NothingAfterSwipe()
    {
        var r = new GestureRecognizer();
        var ev = FeedAll(r, Path(3, 0, 20, 0.5, 0.6, 0.5, 0.1));
        Assert.Single(ev);
    }

    [Fact]
    public void VerticalMoves_On_AfterSwipedUp_ReportsEachDeltaY_UntilLift()
    {
        var r = new GestureRecognizer(verticalMoves: true);
        var ev = FeedAll(r, Path(3, 0, 10, 0.5, 0.6, 0.5, 0.35));  // 0.025 a frame: the swipe fires on y=0.5 (dy -0.1)
        int swipe = ev.FindIndex(e => e is SwipedUp);
        Assert.True(swipe >= 0);
        Assert.Single(ev.OfType<SwipedUp>());
        var moves = ev.Skip(swipe + 1).ToList();
        Assert.All(moves, e => Assert.IsType<VerticalMoved>(e));
        // From the frame the swipe fired on (y=0.5) to the last (0.35).
        Assert.Equal(-0.15, moves.OfType<VerticalMoved>().Sum(m => m.DeltaY), 9);

        // Back down a little: positive deltas; lifting ends it quietly.
        var back = FeedAll(r, Path(3, 110, 2, 0.5, 0.35, 0.5, 0.39));
        Assert.Equal(0.04, back.OfType<VerticalMoved>().Sum(m => m.DeltaY), 9);
        Assert.Empty(r.Feed(new TouchFrame(200, 0, 0, 0)));
        Assert.Empty(FeedAll(r, Path(3, 300, 1, 0.5, 0.5, 0.5, 0.5)));
    }

    [Fact]
    public void VerticalMoves_On_DownSwipe_AndSlidesUnchanged()
    {
        var r = new GestureRecognizer(verticalMoves: true);
        var ev = FeedAll(r, Path(3, 0, 10, 0.5, 0.4, 0.5, 0.6));
        Assert.Single(ev.OfType<SwipedDown>());
        Assert.True(ev.OfType<VerticalMoved>().Sum(m => m.DeltaY) > 0);
        r.Feed(new TouchFrame(200, 0, 0, 0));

        // A horizontal slide never reports vertical moves.
        var slide = FeedAll(r, Path(3, 300, 10, 0.5, 0.5, 0.6, 0.55));
        Assert.Empty(slide.OfType<VerticalMoved>());
        Assert.IsType<SlideStarted>(slide[0]);
    }

    [Fact]
    public void VerticalMoves_On_BlockUntilLift_Silences()
    {
        var r = new GestureRecognizer(verticalMoves: true);
        FeedAll(r, Path(3, 0, 10, 0.5, 0.6, 0.5, 0.4));
        r.BlockUntilLift();
        Assert.Empty(FeedAll(r, Path(3, 200, 5, 0.5, 0.4, 0.5, 0.1)));
    }
    [Fact]
    public void VerticalMoves_On_ReportsTheVerticalLock_ThenMovesFromIt()
    {
        var r = new GestureRecognizer(verticalMoves: true);
        // 0.02 a frame up: the lock is at y=0.56 (dy -0.04 > 0.03), the swipe at y=0.5 (dy -0.1 > 0.08).
        var ev = FeedAll(r, Path(3, 0, 5, 0.5, 0.6, 0.5, 0.5));
        var start = Assert.IsType<VerticalStarted>(ev[0]);
        Assert.True(start.Up);
        int swipe = ev.FindIndex(e => e is SwipedUp);
        Assert.True(swipe > 0);
        // From the lock frame (0.56) to the last (0.5).
        Assert.Equal(-0.06, ev.OfType<VerticalMoved>().Sum(m => m.DeltaY), 9);

        r.Feed(new TouchFrame(100, 0, 0, 0));
        var down = FeedAll(r, Path(3, 200, 2, 0.5, 0.5, 0.5, 0.54));
        Assert.False(Assert.IsType<VerticalStarted>(Assert.Single(down)).Up);
    }

    [Fact]
    public void VerticalMoves_Off_NoVerticalStarted()
    {
        var r = new GestureRecognizer();
        Assert.Empty(FeedAll(r, Path(3, 0, 5, 0.5, 0.6, 0.5, 0.5)).OfType<VerticalStarted>());
    }

    [Fact]
    public void ForModeSwitch_FingersDown_IgnoresThemUntilAllLift()
    {
        var r = GestureRecognizer.ForModeSwitch(fingersDown: true);
        Assert.Empty(FeedAll(r, Path(3, 0, 10, 0.5, 0.5, 0.9, 0.5)));
        Assert.Empty(FeedAll(r, Path(3, 200, 10, 0.5, 0.6, 0.5, 0.2)));
        r.Feed(new TouchFrame(400, 0, 0, 0));
        Assert.IsType<SlideStarted>(FeedAll(r, Path(3, 500, 10, 0.3, 0.5, 0.5, 0.5))[0]);
    }

    [Fact]
    public void ForModeSwitch_NoFingers_StartsAtOnce_WithVerticalMoves()
    {
        var r = GestureRecognizer.ForModeSwitch(fingersDown: false);
        Assert.IsType<SlideStarted>(FeedAll(r, Path(3, 0, 10, 0.3, 0.5, 0.5, 0.5))[0]);
        r.Feed(new TouchFrame(200, 0, 0, 0));
        Assert.IsType<VerticalStarted>(FeedAll(r, Path(3, 300, 5, 0.5, 0.6, 0.5, 0.5))[0]);
    }

    // ---- Slide moves carry DeltaY (the paused app switcher's rows) ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Slide_ThenFingersMoveDown_SlideMovedCarriesDeltaY_AndNoSwipe(bool verticalMoves)
    {
        var r = new GestureRecognizer(verticalMoves);
        var ev = FeedAll(r, Path(3, 0, 10, 0.3, 0.5, 0.5, 0.5));       // horizontal lock
        ev.AddRange(FeedAll(r, Path(3, 110, 10, 0.5, 0.5, 0.5, 0.8)));  // then straight down, fingers still down
        ev.AddRange(r.Feed(new TouchFrame(300, 0, 0.5, 0.8)));

        Assert.IsType<SlideStarted>(ev[0]);
        Assert.Equal(0.3, ev.OfType<SlideMoved>().Sum(m => m.DeltaY), 9);
        Assert.Equal(0.2, ev.OfType<SlideMoved>().Sum(m => m.DeltaX), 9);
        // Still one slide: no swipe, no vertical events, one end.
        Assert.DoesNotContain(ev, e => e is SwipedUp or SwipedDown or VerticalStarted or VerticalMoved);
        Assert.Single(ev.OfType<SlideEnded>());
    }

    [Fact]
    public void Slide_DiagonalMove_ReportsBothAxesPerFrame()
    {
        var r = new GestureRecognizer();
        FeedAll(r, Path(3, 0, 10, 0.3, 0.5, 0.5, 0.5));
        var m = Assert.Single(r.Feed(new TouchFrame(200, 3, 0.55, 0.45)).OfType<SlideMoved>());
        Assert.Equal(0.05, m.DeltaX, 9);
        Assert.Equal(-0.05, m.DeltaY, 9); // Y grows downward: fingers up is negative
    }

    [Fact]
    public void Slide_LockMove_CarriesTheLockTravelOnBothAxes()
    {
        var r = new GestureRecognizer();
        r.Feed(new TouchFrame(0, 3, 0.5, 0.5));
        var ev = r.Feed(new TouchFrame(10, 3, 0.54, 0.52));
        Assert.IsType<SlideStarted>(ev[0]);
        var m = Assert.IsType<SlideMoved>(ev[1]);
        Assert.Equal(0.04, m.DeltaX, 9);
        Assert.Equal(0.02, m.DeltaY, 9);
    }

    [Fact]
    public void SlideMoved_DeltaY_DefaultsToZero() => Assert.Equal(0, new SlideMoved(0.1).DeltaY);
}
