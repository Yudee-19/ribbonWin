using RibbonWin.Core;
using RibbonWin.Core.Ui;

namespace RibbonWin.Ui.Preferences;

/// <summary>Settings › Strip: the status banner, spacing, widths and Start with Windows.</summary>
internal sealed class StripModel(SettingsSession session)
{
    private IUiController C => session.Controller;
    private Settings S => session.Current;

    public bool Paused => C.Paused;
    public string BannerTitle => StatusText.ToggleTitle(Paused);
    public string BannerSubtitle => StatusText.BannerSubtitle(Paused, C.WindowCount, C.MonitorCount);
    public string PauseButton => StatusText.PauseButton(Paused);

    public void TogglePause()
    {
        if (C.Paused) C.Resume(); else C.Pause();
    }

    public int Gap => S.Gap;
    public string GapLabel => SettingsUi.GapLabel(S.Gap);

    /// <summary>The slider moved (by the user): replaces a custom gap too.</summary>
    public void SetGap(int gap)
    {
        gap = Math.Clamp(gap, 0, SettingsUi.GapMax);
        if (gap != S.Gap) session.SaveSoon(S with { Gap = gap });
    }

    public double NewWidth => S.DefaultWidth;
    public string? NewWidthCustom => SettingsUi.CustomLabel(S.DefaultWidth, SettingsUi.NewWidthValues);
    public void SetNewWidth(double width) => session.Save(S with { DefaultWidth = width });

    public ChipState Chips => SettingsUi.WidthChips(S.WidthSteps);
    public string? StepsCustom => SettingsUi.CustomStepsLabel(S.WidthSteps);

    public string WidthsTitle => "Widths for " + SettingsSession.ShortcutName(S, HotkeyAction.CycleWidth, "the resize shortcut");

    /// <summary>Flips a width chip. False (and nothing saved) when that would leave no width at all.</summary>
    public bool ToggleChip(double chip)
    {
        if (SettingsUi.Toggle(S.WidthSteps, chip) is not { } steps) return false;
        session.Save(S with { WidthSteps = steps });
        return true;
    }

    public bool StartWithWindows
    {
        get => C.StartWithWindows;
        set => C.StartWithWindows = value;
    }
}
