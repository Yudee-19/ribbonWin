namespace RibbonWin.Core;

public readonly record struct Rect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
}

public static class Geometry
{
    /// <summary>
    /// Converts a screen rect to the workspace coordinates GetWindowPlacement/SetWindowPlacement use:
    /// screen minus the offset of the monitor's work area from the monitor's origin.
    /// </summary>
    public static Rect ScreenToWorkspace(Rect screen, Rect monitorBounds, Rect workArea) =>
        screen with { X = screen.X - (workArea.X - monitorBounds.X), Y = screen.Y - (workArea.Y - monitorBounds.Y) };
}
