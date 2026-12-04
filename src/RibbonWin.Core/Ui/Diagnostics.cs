using System.Text;
using System.Text.RegularExpressions;

namespace RibbonWin.Core.Ui;

public static class Diagnostics
{
    // title=<value> runs to a double-space / " | " / end of line; quoted "..." titles are replaced whole.
    private static readonly Regex TitleField = new(@"title=(?:"".*""(?=\s{2,}|$)|.*?(?=\s{2,}|\s\|\s|$))", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    // --diag window rows: `[class]  "title"  bounds=...`. Greedy to the LAST quote followed by a field gap, so titles holding quotes are covered.
    private static readonly Regex ClassThenTitle = new(@"(\[[^\]]*\]\s{2})"".*""(?=\s{2,}|$)", RegexOptions.Compiled);
    private static readonly Regex Quoted = new(@"""[^""\r\n]*""", RegexOptions.Compiled);

    public static string Redact(string line) =>
        Quoted.Replace(TitleField.Replace(ClassThenTitle.Replace(line, "$1[title]"), "title=[title]"), "[title]");

    public static string Build(IEnumerable<string> monitors, string touchpad, string settingsJson, string appVersion, IEnumerable<string> logLines)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"RibbonWin {appVersion}");
        sb.AppendLine("Monitors:");
        foreach (var m in monitors) sb.AppendLine("  " + m);
        sb.AppendLine($"Touchpad: {touchpad}");
        sb.AppendLine("Settings:");
        sb.AppendLine(settingsJson);
        sb.AppendLine("Log:");
        foreach (var l in logLines) sb.AppendLine("  " + Redact(l));
        return sb.ToString();
    }
}
