using RibbonWin.Core;
using RibbonWin.Core.Ui;

namespace RibbonWin.Ui.Preferences;

/// <summary>Settings › Gestures: readiness, three-finger gestures, slide distance, swipes while paused and Alt + mouse wheel.</summary>
internal sealed class GesturesModel(SettingsSession session)
{
    private IUiController C => session.Controller;
    private Settings S => session.Current;

    public ReadinessState Readiness { get; private set; } = ReadinessState.Ready;

    /// <summary>Reads the touchpad and Windows' swipe setting again (each time the page is shown).</summary>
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
    /// <summary>False when settings.json couldn't be written (likewise below).</summary>
    public bool SetGestures(bool on) => session.Save(S with { Gestures = on }).Saved;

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

    public bool SlideIsCustom => SettingsUi.StepForSensitivity(S.GestureSensitivity) == 0;

    /// <summary>The slider moved, or "Use Normal" was clicked: replaces a custom value too.</summary>
    public void SetStep(int step, Action<bool> saved)
    {
        var value = SettingsUi.SensitivityForStep(Math.Clamp(step, 1, 5));
        if (Math.Abs(value - S.GestureSensitivity) > 1e-9)
            session.SaveSoon(S with { GestureSensitivity = value }, r => saved(r.Saved));
    }

    /// <summary>The paused-swipes dropdown's items: Windows' own names, in Windows' order.</summary>
    public static IReadOnlyList<string> PausedSwipesNames { get; } = [.. SettingsUi.PausedSwipesChoices.Select(c => c.Name)];

    /// <summary>The dropdown's selected index for the stored value.</summary>
    public int PausedSwipesIndex => Array.FindIndex(SettingsUi.PausedSwipesChoices, c => c.Value == S.PausedSwipes);

    /// <summary>Saves and applies (a paused RibbonWin uses it at once). False when settings.json couldn't be written.</summary>
    public bool SetPausedSwipesIndex(int index)
    {
        if (index < 0 || index >= SettingsUi.PausedSwipesChoices.Length) return true;
        var value = SettingsUi.PausedSwipesChoices[index].Value;
        return value == S.PausedSwipes || session.Save(S with { PausedSwipes = value }).Saved;
    }

    public bool AltWheel => S.AltWheel;
    public bool SetAltWheel(bool on) => session.Save(S with { AltWheel = on }).Saved;
}
