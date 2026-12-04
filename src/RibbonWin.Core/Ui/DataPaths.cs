namespace RibbonWin.Core.Ui;

/// <summary>
/// Where RibbonWin's files really are. Packaged (MSIX), the app keeps using %APPDATA%\RibbonWin, but Windows
/// redirects the files it creates there to the package's LocalCache\Roaming folder (deleted on uninstall); files that
/// already existed in the real %APPDATA% (from a built-from-source run) are changed in place and stay after an
/// uninstall. The app sees both merged; another app (Notepad, File Explorer) only sees real paths.
/// </summary>
public static class DataPaths
{
    private static readonly char[] Separators = ['\\', '/'];

    /// <summary>
    /// The path to hand to another app for <paramref name="path"/> (a file or folder under %APPDATA%): the file the
    /// app is actually using.
    /// </summary>
    /// <param name="appData">%APPDATA% as the app sees it.</param>
    /// <param name="redirectedAppData">The package's LocalCache\Roaming folder, or null when unpackaged.</param>
    /// <param name="exists">File or folder existence (for <paramref name="path"/>: as the app sees it, merged).</param>
    /// <param name="inUse">
    /// Given the redirected path (which exists): true when it is what the app sees at <paramref name="path"/> (the
    /// caller compares the two; a folder is always in use).
    /// </param>
    /// <returns>
    /// The redirected copy when it exists and is the one in use; else the path itself when it exists (a file in the
    /// real %APPDATA%, changed in place); else the redirected path (where the app will create it).
    /// </returns>
    public static string Real(string path, string appData, string? redirectedAppData, Func<string, bool> exists,
        Func<string, bool> inUse)
    {
        if (redirectedAppData is null) return path;
        var root = appData.TrimEnd(Separators);
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return path;
        var rest = path[root.Length..];
        if (rest.Length > 0 && Array.IndexOf(Separators, rest[0]) < 0) return path; // a sibling such as "RoamingX"
        var redirected = redirectedAppData.TrimEnd(Separators) + rest;
        if (exists(redirected) && (!exists(path) || inUse(redirected))) return redirected;
        return exists(path) ? path : redirected;
    }
}
