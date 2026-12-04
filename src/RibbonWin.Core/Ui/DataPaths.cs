namespace RibbonWin.Core.Ui;

/// <summary>
/// Where RibbonWin's files really are. Packaged (MSIX), Windows redirects the files the app creates under
/// %APPDATA% to the package's LocalCache\Roaming folder; the app keeps using %APPDATA%\RibbonWin and sees both merged,
/// but another app (Notepad, File Explorer) only sees the real location.
/// </summary>
public static class DataPaths
{
    private static readonly char[] Separators = ['\\', '/'];

    /// <summary>
    /// The path to hand to another app for <paramref name="path"/> (a file or folder under %APPDATA%).
    /// </summary>
    /// <param name="appData">%APPDATA% as the app sees it.</param>
    /// <param name="redirectedAppData">The package's LocalCache\Roaming folder, or null when unpackaged.</param>
    /// <param name="exists">File or folder existence, as the app sees it (the merged view).</param>
    /// <returns>
    /// The redirected copy when it exists; else the path itself when it exists (a file in the real %APPDATA%, from
    /// before the app was packaged); else the redirected path (where the app will create it).
    /// </returns>
    public static string Real(string path, string appData, string? redirectedAppData, Func<string, bool> exists)
    {
        if (redirectedAppData is null) return path;
        var root = appData.TrimEnd(Separators);
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return path;
        var rest = path[root.Length..];
        if (rest.Length > 0 && Array.IndexOf(Separators, rest[0]) < 0) return path; // a sibling such as "RoamingX"
        var redirected = redirectedAppData.TrimEnd(Separators) + rest;
        if (exists(redirected)) return redirected;
        return exists(path) ? path : redirected;
    }
}
