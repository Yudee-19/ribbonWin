using RibbonWin.Core;
using RibbonWin.Core.Ui;

namespace RibbonWin.Ui.Preferences;

/// <summary>Settings › Help and about: version, put windows back, diagnostics, report, the tour, reset, the settings file.</summary>
internal sealed class HelpModel(SettingsSession session, Func<bool> showWelcome)
{
    private IUiController C => session.Controller;

    public string VersionLine => $"Version {AppInfo.Version} · Updates come from the Microsoft Store";

    /// <summary>Report a problem is hidden while the build has no URL for it.</summary>
    public bool CanReport => !string.IsNullOrWhiteSpace(AppInfo.ReportProblemUrl);

    public bool Paused => C.Paused;

    public string PutBack()
    {
        C.Pause();
        var resume = SettingsSession.ShortcutName(session.Current, HotkeyAction.TogglePause, "");
        return "Windows put back. Tiling is paused. Resume it from the tray"
            + (resume.Length > 0 ? $" or with {resume}." : ".");
    }

    /// <summary>The text for the clipboard (titles removed by <see cref="Diagnostics.Build"/>).</summary>
    public string DiagnosticInfo() => C.DiagnosticInfo();

    /// <summary>Opens the report page; false if Windows couldn't.</summary>
    public bool OpenReportPage() => CanReport && AppInfo.OpenUri(AppInfo.ReportProblemUrl);

    /// <summary>Opens the tour (false only while RibbonWin is quitting).</summary>
    public bool ShowWelcome() => showWelcome();

    /// <summary>
    /// Writes the defaults (ui-state.json, with "tour seen", is a separate file and is kept). False when settings.json
    /// couldn't be written (the defaults still apply this run).
    /// </summary>
    public bool ResetAll() => session.Save(Settings.Defaults).Saved;

    public void OpenSettingsFile()
    {
        session.Flush();
        C.OpenSettingsFile();
    }

    public void ReloadSettings() => C.ReloadSettings();
}
