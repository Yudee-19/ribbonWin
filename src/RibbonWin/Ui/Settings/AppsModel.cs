using RibbonWin.Core;
using RibbonWin.Core.Ui;

namespace RibbonWin.Ui.Preferences;

/// <summary>
/// Settings › Apps: the apps with open windows and the apps turned off (even when not running), each with a Tile
/// switch that edits the ignore list by process name; windows RibbonWin can never tile show why instead.
/// </summary>
internal sealed class AppsModel(SettingsSession session)
{
    /// <summary>RibbonWin itself (its Settings window is never tiled and isn't listed).</summary>
    private static readonly string OwnProcessName = Path.GetFileNameWithoutExtension(Environment.ProcessPath) ?? "RibbonWin";

    public IReadOnlyList<AppRow> Rows { get; private set; } = [];

    /// <summary>Lists the windows open now. Reads window facts on the UI thread (fast); icons load later.</summary>
    public void Load()
    {
        Rows = AppsList.Build(session.Controller.AppWindows(), session.Current.Ignore,
            hidden: [OwnProcessName, "RibbonWin"], system: Settings.Defaults.Ignore);
    }

    /// <summary>The Tile switch. Returns what to show: the confirmation (mockup wording), or the not-saved warning.</summary>
    public (string Message, bool Warning) SetTiled(AppRow row, string displayName, bool tiled)
    {
        var result = session.Save(session.Current with { Ignore = SettingsUi.SetTiled(session.Current.Ignore, row.ProcessName, tiled) });
        Rows = Rows.Select(r => r == row ? r with { Tiled = tiled } : r).ToList();
        if (!result.Saved) return (SettingsUi.NotSavedText, true);
        return (tiled
            ? $"{displayName} is tiled again. Its windows join the strip."
            : $"{displayName} won't be tiled. Its windows stay wherever you put them.", false);
    }

    public bool IsTiled(string processName) =>
        !session.Current.Ignore.Contains(processName, StringComparer.OrdinalIgnoreCase);
}
