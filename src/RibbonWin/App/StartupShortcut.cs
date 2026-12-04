using System.Runtime.InteropServices;

namespace RibbonWin.App;

/// <summary>"Start with Windows": a RibbonWin.lnk in the user's Startup folder, pointing at this executable.</summary>
internal static class StartupShortcut
{
    private static string LinkPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Microsoft", "Windows", "Start Menu", "Programs", "Startup", "RibbonWin.lnk");

    public static bool IsEnabled() => File.Exists(LinkPath);

    /// <summary>Creates or deletes the shortcut. Throws on failure (COM, IO); the caller reports it.</summary>
    public static void Set(bool enabled) =>
        Set(enabled, LinkPath, Environment.ProcessPath ?? throw new InvalidOperationException("The executable path is unknown."));

    /// <summary>Same as <see cref="Set(bool)"/> with an explicit shortcut and target path.</summary>
    internal static void Set(bool enabled, string linkPath, string targetPath)
    {
        if (!enabled)
        {
            File.Delete(linkPath); // no error if it doesn't exist
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(linkPath)!);
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("WScript.Shell is not available.");
        object? shell = null;
        object? link = null;
        try
        {
            shell = Activator.CreateInstance(shellType)!;
            link = ((dynamic)shell).CreateShortcut(linkPath);
            dynamic shortcut = link!;
            shortcut.TargetPath = targetPath;
            shortcut.WorkingDirectory = Path.GetDirectoryName(targetPath) ?? "";
            shortcut.Description = "RibbonWin scrolling window manager";
            shortcut.Save();
        }
        finally
        {
            if (link is not null && Marshal.IsComObject(link)) Marshal.FinalReleaseComObject(link);
            if (shell is not null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
        }
    }
}
