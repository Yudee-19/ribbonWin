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

    /// <summary>The slider's position for the stored gap (a custom gap sits at the nearest end).</summary>
    public int GapStep => Math.Clamp(S.Gap, 0, SettingsUi.GapMax);

    public bool GapIsCustom => SettingsUi.GapIsCustom(S.Gap);

    /// <summary>The slider moved, or "Use 24 px" was clicked: replaces a custom gap too. <paramref name="saved"/> gets
    /// whether settings.json was written.</summary>
    public void SetGap(int gap, Action<bool> saved)
    {
        gap = Math.Clamp(gap, 0, SettingsUi.GapMax);
        if (gap != S.Gap) session.SaveSoon(S with { Gap = gap }, r => saved(r.Saved));
    }

    public double NewWidth => S.DefaultWidth;
    public string? NewWidthCustom => SettingsUi.CustomLabel(S.DefaultWidth, SettingsUi.NewWidthValues);
    /// <summary>False when settings.json couldn't be written.</summary>
    public bool SetNewWidth(double width) => session.Save(S with { DefaultWidth = width }).Saved;

    public ChipState Chips => SettingsUi.WidthChips(S.WidthSteps);
    public string? StepsCustom => SettingsUi.CustomStepsLabel(S.WidthSteps);

    public string WidthsTitle => "Widths for " + SettingsSession.ShortcutName(S, HotkeyAction.CycleWidth, "the resize shortcut");

    /// <summary>Flips a width chip. Returns a warning for the row: refused (no width would be left) or not saved; null when fine.</summary>
    public string? ToggleChip(double chip)
    {
        if (SettingsUi.Toggle(S.WidthSteps, chip) is not { } steps) return "Keep at least one width.";
        return session.Save(S with { WidthSteps = steps }).Saved ? null : SettingsUi.NotSavedText;
    }

    /// <summary>The last state read (cheap); <see cref="RefreshStartWithWindows"/> reads it again off the UI thread.</summary>
    public bool StartWithWindows
    {
        get => C.StartWithWindows;
        set => C.StartWithWindows = value;
    }

    public void RefreshStartWithWindows() => C.RefreshStartWithWindows();
}
