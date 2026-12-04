namespace RibbonWin.Core;

/// <summary>What re-reading a Store app frame's app name means for the tiler.</summary>
public enum NameUpdate { Same, Renamed, RenamedAndIgnored }

/// <summary>
/// Store (UWP) apps live in an ApplicationFrameWindow of ApplicationFrameHost; the app's own process is only known once
/// its CoreWindow is inside the frame, which can be after the frame was adopted. These rules decide when to read the
/// name again and what a new name means.
/// </summary>
public static class HostedApps
{
    public const string FrameClass = "ApplicationFrameWindow";
    public const string FrameHostProcess = "ApplicationFrameHost";

    public static bool IsFrame(string className) => className == FrameClass;

    /// <summary>On window events: only frames still known by the frame host's name (resolved ones keep their app).</summary>
    public static bool ShouldResolve(string storedProcess, string className) =>
        IsFrame(className) && string.Equals(storedProcess, FrameHostProcess, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The stored name vs the one read now. Unknown ("") and the frame host's own name (the app's CoreWindow is detached
    /// while suspended or minimized) never replace a name: an app doesn't change frames.
    /// </summary>
    public static NameUpdate Check(string storedProcess, string resolvedProcess, string className, IgnoreList ignore)
    {
        if (resolvedProcess.Length == 0
            || string.Equals(resolvedProcess, FrameHostProcess, StringComparison.OrdinalIgnoreCase)
            || string.Equals(resolvedProcess, storedProcess, StringComparison.OrdinalIgnoreCase))
            return NameUpdate.Same;
        return ignore.Matches(resolvedProcess, className) ? NameUpdate.RenamedAndIgnored : NameUpdate.Renamed;
    }
}
