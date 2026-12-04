using RibbonWin.Core;
using RibbonWin.Core.Ui;

namespace RibbonWin.Ui.Preferences;

/// <summary>Settings › Gestures: readiness, three-finger gestures, slide distance and Alt + mouse wheel.</summary>
internal sealed class GesturesModel(SettingsSession session)
{
    private IUiController C => session.Controller;
    private Settings S => session.Current;

    public ReadinessState Readiness { get; private set; } = ReadinessState.Ready;

    /// <summary>Reads the touchpad and Windows' swipe setting again (on show, and when the window gets focus back).</summary>
    public void CheckReadiness() => Readiness = C.GestureReadiness();

    public (string Title, string Text) ReadinessText => Readiness switch
    {
        ReadinessState.Ready => ("Ready", "Your touchpad works with RibbonWin, and Windows' three-finger swipes are off."),
        ReadinessState.WindowsSwipesOn => ("Windows' three-finger swipes are on",
            "They would fire along with RibbonWin's. In touchpad settings, set Three-finger gestures › Swipes to Nothing."),
        _ => ("No Precision Touchpad found", "Three-finger gestures need one. Alt + mouse wheel still slides the strip."),
    };

    public void OpenTouchpadSettings() => C.OpenTouchpadSettings();

    public bool Gestures => S.Gestures;
    public void SetGestures(bool on) => session.Save(S with { Gestures = on });

    public double Sensitivity => S.GestureSensitivity;

    /// <summary>The slider step 1–5; a custom value sits at the nearest step, labelled Custom, until the slider moves.</summary>
    public int Step
    {
        get
        {
            int step = SettingsUi.StepForSensitivity(S.GestureSensitivity);
            if (step > 0) return step;
            return Enumerable.Range(1, 5).MinBy(s => Math.Abs(SettingsUi.SensitivityForStep(s) - S.GestureSensitivity));
        }
    }

    public string SlideLabel => SettingsUi.SlideDistanceLabel(S.GestureSensitivity);

    /// <summary>The slider moved (by the user): replaces a custom value too.</summary>
    public void SetStep(int step)
    {
        var value = SettingsUi.SensitivityForStep(Math.Clamp(step, 1, 5));
        if (Math.Abs(value - S.GestureSensitivity) > 1e-9) session.SaveSoon(S with { GestureSensitivity = value });
    }

    public bool AltWheel => S.AltWheel;
    public void SetAltWheel(bool on) => session.Save(S with { AltWheel = on });
}
