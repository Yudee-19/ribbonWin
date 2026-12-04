namespace RibbonWin.Core;

/// <summary>Matches DWM_CLOAKED_* values.</summary>
[Flags]
public enum CloakKind { None = 0, App = 1, Shell = 2, Inherited = 4 }

public sealed record WindowFacts(
    nint Hwnd, bool Visible, bool Minimized, CloakKind Cloak, bool HasCaption,
    bool IsToolWindow, bool HasOwner, bool IsPopup, bool Resizable, bool Fullscreen,
    string ProcessName, string ClassName, bool Elevated, Guid DesktopId, Guid CurrentDesktopId);

public sealed class IgnoreList(IEnumerable<string> names)
{
    private readonly HashSet<string> _names = new(names, StringComparer.OrdinalIgnoreCase);

    public bool Matches(string processName, string className) =>
        _names.Contains(processName) || _names.Contains(className);
}

public static class Eligibility
{
    public static bool IsManageable(WindowFacts f, IgnoreList ignore, bool selfElevated)
    {
        if (!f.Visible || f.Minimized || !f.HasCaption || f.IsToolWindow
            || f.HasOwner || !f.Resizable || f.Fullscreen) return false;
        if (ignore.Matches(f.ProcessName, f.ClassName)) return false;
        if (f.Elevated && !selfElevated) return false;
        if (f.DesktopId == Guid.Empty) return false;

        return f.Cloak == CloakKind.None
            || (f.Cloak == CloakKind.Shell && f.DesktopId != f.CurrentDesktopId);
    }
}
