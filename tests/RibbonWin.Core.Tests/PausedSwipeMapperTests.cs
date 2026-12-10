using RibbonWin.Core;
using Xunit;
using K = RibbonWin.Core.PausedKey;

namespace RibbonWin.Core.Tests;

public class PausedSwipeMapperTests
{
    /// <summary>The mapper's clock (ms). Starts at 0: row tests move it past the arrow delay.</summary>
    private double _now;

    private PausedSwipeMapper Mapper(PausedSwipes mode, VerticalSwipe? vertical = null) =>
        new(vertical ?? new VerticalSwipe(), () => _now) { Mode = mode };

    /// <summary>Lets the switcher's row arrows through (the opening Tab was at time 0).</summary>
    private void PastRowDelay() => _now = PausedSwipeMapper.RowArrowDelayMs;

    private static List<PausedKey> Run(PausedSwipeMapper m, params GestureEvent[] events)
    {
        var keys = new List<PausedKey>();
        foreach (var e in events) keys.AddRange(m.On(e));
        return keys;
    }

    // ---- Nothing ----

    [Fact]
    public void Nothing_EmitsNothing_ForAnyGesture()
    {
        var m = Mapper(PausedSwipes.Nothing);
        Assert.Empty(Run(m, new SlideStarted(), new SlideMoved(0.03), new SlideMoved(0.5), new SlideMoved(-0.9), new SlideEnded(2)));
        Assert.Empty(Run(m, new SwipedUp(), new VerticalMoved(-0.5)));
        Assert.Empty(Run(m, new SwipedDown(), new VerticalMoved(0.5)));
        Assert.False(m.AltHeld);
        Assert.Empty(m.Cancel());
    }

    // ---- Switch apps ----

    [Fact]
    public void SwitchApps_Start_SendsAltDownThenTab_AndHoldsAlt()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        Assert.Equal([K.AltDown, K.Tab], Run(m, new SlideStarted()));
        Assert.True(m.AltHeld);
    }

    [Fact]
    public void SwitchApps_LockTravel_DoesNotStep()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        // The recognizer's first SlideMoved is the lock travel (from the touch start): not a further step.
        Assert.Equal([K.AltDown, K.Tab], Run(m, new SlideStarted(), new SlideMoved(0.031)));
    }

    [Fact]
    public void SwitchApps_StepsEveryAppStepOfWidth_Tab()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        double w = PausedSwipeMapper.AppStep;
        Run(m, new SlideStarted(), new SlideMoved(0.03));
        Assert.Empty(Run(m, new SlideMoved(w - 0.001)));
        Assert.Equal([K.Tab], Run(m, new SlideMoved(0.002)));                  // just past one step
        Assert.Empty(Run(m, new SlideMoved(w - 0.002)));
        Assert.Equal([K.Tab], Run(m, new SlideMoved(0.002)));
        // One big jump: one Tab per step crossed.
        Assert.Equal([K.Tab, K.Tab, K.Tab], Run(m, new SlideMoved(3 * w + 0.001)));
    }

    [Fact]
    public void SwitchApps_StepIsShort_LikeWindows() =>
        Assert.InRange(PausedSwipeMapper.AppStep, 0.04, 0.08);

    [Fact]
    public void SwitchApps_FingersLeft_StepsWithShiftTab()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        double w = PausedSwipeMapper.AppStep;
        Assert.Equal([K.AltDown, K.Tab], Run(m, new SlideStarted(), new SlideMoved(-0.03)));
        Assert.Empty(Run(m, new SlideMoved(-(w - 0.01))));
        Assert.Equal([K.ShiftTab], Run(m, new SlideMoved(-0.02)));
        Assert.Equal([K.ShiftTab, K.ShiftTab], Run(m, new SlideMoved(-2 * w)));
    }

    [Fact]
    public void SwitchApps_ChangingDirection_StepsBack()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        double w = PausedSwipeMapper.AppStep;
        Run(m, new SlideStarted(), new SlideMoved(0.03));
        Assert.Equal([K.Tab], Run(m, new SlideMoved(w + 0.01)));   // one Tab, 0.01 into the next
        Assert.Empty(Run(m, new SlideMoved(-w)));                    // back to -(w - 0.01)
        Assert.Equal([K.ShiftTab], Run(m, new SlideMoved(-0.02)));
    }

    [Fact]
    public void SwitchApps_SlideEnded_ReleasesAlt()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        var keys = Run(m, new SlideStarted(), new SlideMoved(0.03), new SlideMoved(0.2), new SlideEnded(1.5));
        Assert.Equal(K.AltUp, keys[^1]);
        Assert.Single(keys, K.AltUp);
        Assert.False(m.AltHeld);
    }

    [Fact]
    public void SwitchApps_SlideEnded_ReleasesAlt_EvenIfModeChangedMidGesture()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        Run(m, new SlideStarted());
        m.Mode = PausedSwipes.Nothing;
        Assert.Equal([K.AltUp], Run(m, new SlideEnded(0)));
        Assert.False(m.AltHeld);
    }

    [Fact]
    public void SwitchApps_Cancel_ReleasesAlt_Once()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        Run(m, new SlideStarted(), new SlideMoved(0.03));
        Assert.Equal([K.AltUp], m.Cancel());
        Assert.False(m.AltHeld);
        Assert.Empty(m.Cancel());
        // Moves and the end after a cancel do nothing (no stray arrow without Alt, no second Alt up).
        Assert.Empty(Run(m, new SlideMoved(0.5), new SlideEnded(0)));
    }

    [Fact]
    public void SwitchApps_SecondSlideStarted_WhileHeld_ReleasesFirst()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        Run(m, new SlideStarted());
        Assert.Equal([K.AltUp, K.AltDown, K.Tab], Run(m, new SlideStarted()));
    }

    // ---- Switch apps: rows (fingers down / up while the switcher is open) ----

    [Fact]
    public void SwitchApps_FingersDown_StepsDownARow_EveryRowStepOfHeight()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        Run(m, new SlideStarted(), new SlideMoved(0.03, 0.01));
        PastRowDelay();
        double s = PausedSwipeMapper.AppRowStep;
        Assert.Empty(Run(m, new SlideMoved(0, s - 0.001)));
        Assert.Equal([K.SwitcherDown], Run(m, new SlideMoved(0, 0.002)));
        Assert.Equal([K.SwitcherDown, K.SwitcherDown], Run(m, new SlideMoved(0, 2 * s)));
    }

    [Fact]
    public void SwitchApps_FingersUp_StepsUpARow()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        Run(m, new SlideStarted(), new SlideMoved(-0.03, 0));
        PastRowDelay();
        double s = PausedSwipeMapper.AppRowStep;
        Assert.Empty(Run(m, new SlideMoved(0, -(s - 0.001))));
        Assert.Equal([K.SwitcherUp], Run(m, new SlideMoved(0, -0.002)));
    }

    [Fact]
    public void SwitchApps_RowStep_IsANamedFractionOfThePadHeight() =>
        Assert.InRange(PausedSwipeMapper.AppRowStep, 0.1, 0.2);

    [Fact]
    public void SwitchApps_LockMove_DoesNotStepARow()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        // The lock travel is never a step, even with a large vertical part.
        Assert.Equal([K.AltDown, K.Tab], Run(m, new SlideStarted(), new SlideMoved(0.5, 0.5)));
    }

    [Fact]
    public void SwitchApps_Diagonal_StepsBothAxesIndependently()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        Run(m, new SlideStarted(), new SlideMoved(0.03, 0));
        PastRowDelay();
        double w = PausedSwipeMapper.AppStep, s = PausedSwipeMapper.AppRowStep;
        // Down-right a little (steeper than the drift ratio): nothing yet on either axis.
        Assert.Empty(Run(m, new SlideMoved(w - 0.02, s - 0.01)));
        // Down crosses its step, right doesn't.
        Assert.Equal([K.SwitcherDown], Run(m, new SlideMoved(0.01, 0.02)));
        // Right crosses its step; the row travel (0.01) carries on, not reset.
        Assert.Equal([K.Tab], Run(m, new SlideMoved(0.02, 0)));
        Assert.Equal([K.SwitcherDown], Run(m, new SlideMoved(0, s - 0.01 + 0.001)));
        // One diagonal frame crossing both: both keys.
        var both = Run(m, new SlideMoved(-(2 * w + 0.01), -(s + 0.01)));
        Assert.Equal(2, both.Count(k => k == K.ShiftTab));
        Assert.Single(both, K.SwitcherUp);
    }

    [Fact]
    public void SwitchApps_DriftWhileSlidingSideways_DoesNotChangeRows()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        Run(m, new SlideStarted(), new SlideMoved(0.03, 0.005));
        PastRowDelay();
        // A long sideways slide drifting down: more than a row of drift in all, but every frame mostly sideways.
        var keys = Run(m, Enumerable.Range(0, 30).Select(_ => (GestureEvent)new SlideMoved(0.021, 0.006)).ToArray());
        Assert.DoesNotContain(K.SwitcherDown, keys);
        Assert.DoesNotContain(K.SwitcherUp, keys);
        Assert.Equal((int)(0.63 / PausedSwipeMapper.AppStep), keys.Count(k => k == K.Tab));
    }

    [Fact]
    public void SwitchApps_NoArrows_BeforeTheSwitcherOpened()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        Assert.Empty(Run(m, new SlideMoved(0.5, 0.5), new SlideMoved(-0.5, -0.5)));
        Assert.False(m.AltHeld);
    }

    [Fact]
    public void SwitchApps_RowTravel_DoesNotCarryIntoTheNextSlide()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        Run(m, new SlideStarted(), new SlideMoved(0.03, 0));
        PastRowDelay();
        Run(m, new SlideMoved(0, PausedSwipeMapper.AppRowStep - 0.01), new SlideEnded(0));
        Run(m, new SlideStarted(), new SlideMoved(0.03, 0));
        _now += PausedSwipeMapper.RowArrowDelayMs;
        Assert.Empty(Run(m, new SlideMoved(0, 0.02)));
    }

    [Fact]
    public void SwitchApps_SlideEnded_AfterRowSteps_ReleasesAlt_AndNoArrowsAfter()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        Run(m, new SlideStarted(), new SlideMoved(0.03, 0));
        PastRowDelay();
        var keys = Run(m, new SlideMoved(0, 0.5), new SlideEnded(0));
        Assert.Equal(K.AltUp, keys[^1]);
        Assert.Contains(K.SwitcherDown, keys);
        Assert.False(m.AltHeld);
        Assert.Empty(Run(m, new SlideMoved(0.5, 0.5)));
    }

    [Fact]
    public void SwitchApps_Cancel_AfterRowSteps_ReleasesAlt_AndNoArrowsAfter()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        Run(m, new SlideStarted(), new SlideMoved(0.03, 0));
        PastRowDelay();
        Run(m, new SlideMoved(0, 0.5));
        Assert.Equal([K.AltUp], m.Cancel());
        Assert.Empty(Run(m, new SlideMoved(0.5, 0.5), new SlideEnded(0)));
    }

        [Fact]
    public void SwitchApps_RowReversal_DownThenUp_StepsBack()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        Run(m, new SlideStarted(), new SlideMoved(0.03, 0));
        PastRowDelay();
        double s = PausedSwipeMapper.AppRowStep;
        Assert.Equal([K.SwitcherDown], Run(m, new SlideMoved(0, s + 0.01)));  // one down, 0.01 into the next
        Assert.Empty(Run(m, new SlideMoved(0, -s)));                         // back to -(s - 0.01)
        Assert.Equal([K.SwitcherUp], Run(m, new SlideMoved(0, -0.02)));
    }

    // ---- Switch apps: the row arrows wait for the switcher ----

    [Fact]
    public void SwitchApps_RowArrowDelay_IsAboutAFifthOfASecond() =>
        Assert.InRange(PausedSwipeMapper.RowArrowDelayMs, 150, 300);

    [Fact]
    public void SwitchApps_ColumnSteps_AreTabAndShiftTab_WithNoDelay()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        double w = PausedSwipeMapper.AppStep;
        Run(m, new SlideStarted(), new SlideMoved(0.03, 0));
        _now = 10; // a fast flick, well inside the row delay
        Assert.Equal([K.Tab, K.Tab], Run(m, new SlideMoved(2 * w + 0.01, 0)));
        Assert.Equal([K.ShiftTab], Run(m, new SlideMoved(-(w + 0.02), 0)));
    }

    [Fact]
    public void SwitchApps_RowTravel_BeforeTheDelay_IsDeferred_NotLost()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        Run(m, new SlideStarted(), new SlideMoved(0.03, 0));
        double s = PausedSwipeMapper.AppRowStep;
        _now = 50;
        // Down past a row right after the switcher opened: no arrow yet (it could reach the app in front).
        Assert.Empty(Run(m, new SlideMoved(0, s + 0.01)));
        _now = PausedSwipeMapper.RowArrowDelayMs - 1;
        Assert.Empty(Run(m, new SlideMoved(0, 0)));
        // Once the delay has passed, the next move sends it.
        _now = PausedSwipeMapper.RowArrowDelayMs;
        Assert.Equal([K.SwitcherDown], Run(m, new SlideMoved(0, 0)));
        Assert.Empty(Run(m, new SlideMoved(0, 0)));
    }

    [Fact]
    public void SwitchApps_Tick_SendsTheDeferredRow_WhenTheFingersRest()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        Run(m, new SlideStarted(), new SlideMoved(0.03, 0));
        _now = 40;
        Assert.Empty(Run(m, new SlideMoved(0, PausedSwipeMapper.AppRowStep + 0.01)));
        _now = 100;
        Assert.Empty(m.Tick());
        _now = PausedSwipeMapper.RowArrowDelayMs + 5;
        Assert.Equal([K.SwitcherDown], m.Tick());
        Assert.Empty(m.Tick());
    }

    [Fact]
    public void SwitchApps_Tick_DoesNothing_WhenTheSwitcherIsNotOpen()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        _now = 10_000;
        Assert.Empty(m.Tick());
        Run(m, new SlideStarted(), new SlideMoved(0.03, 0), new SlideMoved(0, 0.5));
        Assert.Equal([K.AltUp], m.Cancel());
        _now = 20_000;
        Assert.Empty(m.Tick());
    }

    [Fact]
    public void SwitchApps_RowDelay_CountsFromEachSlidesOwnOpeningTab()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        Run(m, new SlideStarted(), new SlideEnded(0));
        _now = 1000;
        Run(m, new SlideStarted(), new SlideMoved(0.03, 0));
        _now = 1050;
        Assert.Empty(Run(m, new SlideMoved(0, 0.5)));
    }

[Theory]
    [InlineData(PausedSwipes.SwitchDesktops)]
    [InlineData(PausedSwipes.Audio)]
    [InlineData(PausedSwipes.Nothing)]
    public void OtherModes_IgnoreVerticalSlideMoves(PausedSwipes mode)
    {
        var m = Mapper(mode);
        var keys = Run(m, new SlideStarted(), new SlideMoved(0.03, 0), new SlideMoved(0, 0.5), new SlideMoved(0, -0.9), new SlideEnded(0));
        Assert.DoesNotContain(keys, k => k is K.SwitcherUp or K.SwitcherDown or K.ShiftTab or K.Tab or K.AltDown or K.VolumeUp or K.VolumeDown);
    }

    [Fact]
    public void SwitchApps_UpDown_UseVerticalSwipe()
    {
        var v = new VerticalSwipe();
        var m = Mapper(PausedSwipes.SwitchApps, v);
        Assert.Equal([K.TaskView], Run(m, new SwipedUp()));
        Assert.Equal([K.CloseTaskView], Run(m, new SwipedDown()));
        Assert.Equal([K.ShowDesktop], Run(m, new SwipedDown()));
        Assert.Equal([K.RestoreWindows], Run(m, new SwipedUp()));
        Assert.Equal([K.TaskView], Run(m, new SwipedUp()));
        v.OnWindowActivated();
        Assert.Equal([K.ShowDesktop], Run(m, new SwipedDown()));
        Assert.Equal([K.RestoreWindows], Run(m, new SwipedDown()));
    }

    [Fact]
    public void SwitchApps_VerticalMoves_AfterSwipe_DoNothing()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        Assert.Equal([K.TaskView], Run(m, new SwipedUp(), new VerticalMoved(-0.4)));
    }

    // ---- Switch desktops ----

    [Theory]
    [InlineData(-0.03, K.CtrlWinLeft)]
    [InlineData(0.03, K.CtrlWinRight)]
    public void SwitchDesktops_OncePerSwipe_FingersLeftIsPrevious(double first, K expected)
    {
        var m = Mapper(PausedSwipes.SwitchDesktops);
        var keys = Run(m, new SlideStarted(), new SlideMoved(first), new SlideMoved(first * 20), new SlideMoved(-first * 40), new SlideEnded(3));
        Assert.Equal([expected], keys);
        Assert.False(m.AltHeld);
    }

    [Fact]
    public void SwitchDesktops_UpDown_UseVerticalSwipe()
    {
        var m = Mapper(PausedSwipes.SwitchDesktops);
        Assert.Equal([K.ShowDesktop], Run(m, new SwipedDown()));
        Assert.Equal([K.RestoreWindows], Run(m, new SwipedUp()));
        Assert.Equal([K.TaskView], Run(m, new SwipedUp()));
        Assert.Equal([K.CloseTaskView], Run(m, new SwipedDown()));
    }

    // ---- Audio ----

    [Theory]
    [InlineData(-0.03, K.MediaPrev)]
    [InlineData(0.03, K.MediaNext)]
    public void Audio_Tracks_OncePerSwipe_FingersLeftIsPrevious(double first, K expected)
    {
        var m = Mapper(PausedSwipes.Audio);
        var keys = Run(m, new SlideStarted(), new SlideMoved(first), new SlideMoved(first * 20), new SlideEnded(3));
        Assert.Equal([expected], keys);
    }

    [Fact]
    public void Audio_Up_RaisesVolume_ThenEvery6PercentOfHeight()
    {
        var m = Mapper(PausedSwipes.Audio);
        Assert.Equal([K.VolumeUp], Run(m, new SwipedUp()));
        Assert.Empty(Run(m, new VerticalMoved(-0.03), new VerticalMoved(-0.029)));   // -0.059
        Assert.Equal([K.VolumeUp], Run(m, new VerticalMoved(-0.002)));             // -0.061
        Assert.Equal([K.VolumeUp, K.VolumeUp], Run(m, new VerticalMoved(-0.12)));
    }

    [Fact]
    public void Audio_Down_LowersVolume_ThenEvery6PercentOfHeight()
    {
        var m = Mapper(PausedSwipes.Audio);
        Assert.Equal([K.VolumeDown], Run(m, new SwipedDown()));
        Assert.Empty(Run(m, new VerticalMoved(0.059)));
        Assert.Equal([K.VolumeDown], Run(m, new VerticalMoved(0.002)));
    }

    [Fact]
    public void Audio_FingersReverse_StepsTheOtherWay()
    {
        var m = Mapper(PausedSwipes.Audio);
        Run(m, new SwipedUp(), new VerticalMoved(-0.07)); // up, up (0.01 into the next step)
        Assert.Empty(Run(m, new VerticalMoved(0.06)));    // back to +0.05
        Assert.Equal([K.VolumeDown], Run(m, new VerticalMoved(0.02)));
    }

    [Fact]
    public void Audio_UpDown_NeverTouchVerticalSwipe()
    {
        var v = new VerticalSwipe();
        var m = Mapper(PausedSwipes.Audio, v);
        Run(m, new SwipedDown(), new SwipedUp());
        Assert.Equal(VerticalAction.TaskView, v.OnUp()); // no show-desktop state left behind
    }

    [Fact]
    public void VerticalMoves_WithoutASwipe_DoNothing()
    {
        var m = Mapper(PausedSwipes.Audio);
        Assert.Empty(Run(m, new VerticalMoved(-0.5)));
    }

    [Fact]
    public void Audio_NewSwipe_StartsItsOwnSteps()
    {
        var m = Mapper(PausedSwipes.Audio);
        Run(m, new SwipedUp(), new VerticalMoved(-0.05));
        // A new gesture (the fingers lifted between): the earlier 0.05 doesn't carry over.
        Run(m, new SlideStarted(), new SlideMoved(0.03), new SlideEnded(0));
        Assert.Equal([K.VolumeUp], Run(m, new SwipedUp(), new VerticalMoved(-0.02)));
    }
    [Fact]
    public void Audio_VolumeStartsAtTheVerticalLock_AndTheSwipeAddsNoExtraStep()
    {
        var m = Mapper(PausedSwipes.Audio);
        Assert.Equal([K.VolumeUp], Run(m, new VerticalStarted(Up: true)));
        Assert.Empty(Run(m, new VerticalMoved(-0.05), new SwipedUp()));
        Assert.Equal([K.VolumeUp], Run(m, new VerticalMoved(-0.02)));
        Assert.Equal([K.VolumeDown], Run(m, new VerticalStarted(Up: false)));
    }

    [Fact]
    public void SwitchApps_VerticalStarted_DoesNothing_SwipeStillActs()
    {
        var m = Mapper(PausedSwipes.SwitchApps);
        Assert.Empty(Run(m, new VerticalStarted(Up: true), new VerticalMoved(-0.05)));
        Assert.Equal([K.TaskView], Run(m, new SwipedUp()));
    }

    [Fact]
    public void Audio_Cancel_ClearsVolume_NoStrayStepsAfter()
    {
        var m = Mapper(PausedSwipes.Audio);
        Run(m, new VerticalStarted(Up: true));
        Assert.Empty(m.Cancel());
        Assert.Empty(Run(m, new VerticalMoved(-0.5), new VerticalMoved(0.5)));
    }
}
